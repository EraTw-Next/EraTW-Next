#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace EraTW.Next.GEmuera;

/// <summary>Translate Godot gestures before GUI dispatch. A confirmed action still
/// belongs to the original button and its press/release validity checks.</summary>
internal sealed partial class HotkeyLayer : Node
{
    private IHotkeyFocusRouter _router = null!;
    private IPresentationSettings _settings = null!;
    private Func<Control?, InputEvent, HotkeyFocus> _context = null!;
    private Func<Control?, int> _index = null!;
    private (Key Key, BaseButton Button)? _accept;
    private (Button Owner, int Device)? _localAccept;
    private readonly FocusedButtonPress _press = new();
    private event Action? CancelChildPress;
    private readonly HashSet<Key> _privacyDown = [];
    private Window.ModeEnum _restore = Window.ModeEnum.Windowed;
    public event Action<bool>? Privacy;
    public event Action? Settings;
    public Action<InputEventKey>? Back { get; set; }
    internal Func<bool>? FocusFloating { get; set; }
    public event Action<PopupMenu, bool>? PopupChanged;

    private void Listen(PopupMenu popup)
    {
        popup.VisibilityChanged += () => PopupChanged?.Invoke(popup, popup.Visible);
        if (popup.Visible) PopupChanged?.Invoke(popup, true);
    }
    public event Action? Preview;
    public event Action? CancelPreview;
    public event Action? FocusLost;
    public event Action? HoldStarted;
    public event Action? FullscreenChanged;
    private bool _covered, _selectingPreview;
    private event Action<bool>? CoverChanged;

    public bool Covered
    {
        get => _covered;
        set { _covered = value; CoverChanged?.Invoke(value); }
    }

    public override void _EnterTree()
    {
        _press.Bind(GetViewport());
        GetTree().NodeAdded += OnAdded;
        GetViewport().GuiFocusChanged += OnFocusChanged;
    }

    public override void _ExitTree()
    {
        _press.Unbind();
        GetTree().NodeAdded -= OnAdded;
        GetViewport().GuiFocusChanged -= OnFocusChanged;
    }

    internal void RefreshPreview()
    {
        _selectingPreview = true;
        try { Preview?.Invoke(); }
        finally { _selectingPreview = false; }
    }

    private void OnFocusChanged(Control owner)
    {
        _localAccept = null;
        // Tab, controller navigation and direct focus transfers supersede
        // numeric input. Moving focus for a new digit must keep its prefix.
        if (!_selectingPreview && (_router.PreviewIndex >= 0 || _router.Digits.Length > 0))
            CancelPreview?.Invoke();
    }

    private void OnAdded(Node node)
    {
        if (node is not Window child || !GetParent().IsAncestorOf(child)) return;
        // A Window has a separate viewport and never bubbles its keys to the main one.
        Callable.From(() =>
        {
            if (!IsInstanceValid(this) || !IsInsideTree() || !IsInstanceValid(child) ||
                !GetParent().IsAncestorOf(child) || child.HasNode("PresentationGuard")) return;
            child.AddChild(new WindowGuard { Name = "PresentationGuard", Layer = 120, Origin = this });
            if (child is PopupMenu popup) Listen(popup);
        }).CallDeferred();
    }

    private sealed partial class WindowGuard : CanvasLayer
    {
        internal HotkeyLayer Origin = null!;
        private readonly FocusedButtonPress _press = new();
        private string? _visibleTitle;
        private readonly ColorRect _cover = new() { Color = new Color("152331"), MouseForcePassScrollEvents = false };

        public override void _EnterTree()
        {
            _press.Bind(GetViewport());
            Origin.CancelChildPress += _press.Cancel;
            Origin.CoverChanged += Cover;
            Cover(Origin.Covered);
        }

        public override void _Ready()
        {
            AddChild(_cover);
            _cover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }

        private void Cover(bool active)
        {
            // The OS or the embedding viewport draws the title outside our canvas.
            var window = GetParent<Window>();
            if (active)
            {
                _press.Cancel();
                _visibleTitle ??= window.Title;
                window.Title = " ";
            }
            else if (_visibleTitle is { } title)
            {
                window.Title = title;
                _visibleTitle = null;
            }
            _cover.Visible = active;
        }
        public override void _ExitTree()
        {
            if (_visibleTitle != null) Cover(false);
            Origin.CoverChanged -= Cover;
            Origin.CancelChildPress -= _press.Cancel;
            _press.Unbind();
        }

        public override void _Input(InputEvent input)
        {
            if (IsInstanceValid(Origin) && Origin.IsInsideTree() && Origin.Handle(input, GetViewport()))
                GetViewport().SetInputAsHandled();
        }
    }

    public void Bind(IHotkeyFocusRouter router, IPresentationSettings settings,
        Func<Control?, InputEvent, HotkeyFocus> context, Func<Control?, int> index)
    {
        _router = router;
        _settings = settings;
        _context = context;
        _index = index;
        Name = "PresentationShortcuts";
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && _router != null)
        {
            _privacyDown.Clear();
            _router.Reset(true);
            _accept = null;
            FocusLost?.Invoke();
        }
    }

    internal void CancelHeldButton()
    {
        _accept = null;
        _localAccept = null;
        _press.Cancel();
        CancelChildPress?.Invoke();
    }

    // The caller limits this to local reading tools. Native choices and
    // toggles must keep their own press, release and permission checks.
    internal bool RouteLocalButton(InputEvent input, Button target)
    {
        if (Covered || target.ToggleMode || input is not InputEventJoypadButton pad ||
            !UiButtons.LocalPadAccept(pad)) return false;
        if (UiButtons.ReleasedOn(pad, target, ref _localAccept))
            target.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    public override void _Input(InputEvent input)
    {
        if (Handle(input)) GetViewport().SetInputAsHandled();
    }

    private bool Handle(InputEvent input, Viewport? child = null)
    {
        if (input is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true })
            _localAccept = null;
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            CancelPreview?.Invoke();
        bool dialog = child != null;
        var key = input as InputEventKey;
        if (!dialog && key is { Keycode: Key.Escape } && Back != null)
        {
            if (!Covered && key.Pressed && !key.Echo) Back(key);
            return true; // also swallow echoes and the release after the panel has gone
        }
        if (!dialog && !Covered && key is { Keycode: Key.V, AltPressed: true, CtrlPressed: false, MetaPressed: false })
            return key.Echo || !key.Pressed || FocusFloating?.Invoke() == true;
        var mouse = input as InputEventMouseButton;
        if (key == null && mouse == null) return Covered;
        var mods = (InputEventWithModifiers)input;
        bool modified = mods.ShiftPressed || mods.MetaPressed || mods.CtrlPressed && key?.Keycode != Key.Ctrl;
        bool pressed = key?.Pressed ?? mouse!.Pressed;
        var code = key?.Keycode ?? Key.None;
        bool privacy = code == (Key)((long)Key.F1 + _settings.Current.PrivacyKey - 1);
        if (privacy && pressed) _privacyDown.Add(code);
        if (!pressed && _privacyDown.Remove(code)) privacy = true;
        if (Covered && !privacy && pressed) return true;
        // Releases can arrive in a child viewport opened while a key was down.
        if (dialog && pressed && !privacy && code is not (Key.F11 or Key.Enter or Key.KpEnter))
            return Covered;

        Hotkey? hotkey = privacy ? Hotkey.Privacy : code switch
        {
            >= Key.Key0 and <= Key.Key9 => Hotkey.D0 + (int)(code - Key.Key0),
            >= Key.Kp0 and <= Key.Kp9 => Hotkey.D0 + (int)(code - Key.Kp0),
            Key.Up => Hotkey.Up, Key.Down => Hotkey.Down,
            Key.Left => Hotkey.Left, Key.Right => Hotkey.Right,
            Key.Backspace => Hotkey.Backspace, Key.Escape => Hotkey.Escape,
            Key.Enter => Hotkey.Enter, Key.KpEnter => Hotkey.KpEnter,
            Key.Ctrl => Hotkey.Ctrl, Key.F11 => Hotkey.F11, Key.F2 => Hotkey.Settings,
            _ when mouse?.ButtonIndex == MouseButton.Right => Hotkey.RightMouse,
            _ when mods.CtrlPressed && pressed => Hotkey.Chord,
            _ => null
        };
        if (hotkey == null)
        {
            // After privacy is rebound the default menu shortcut must not
            // displace a focused editor. Leave modified keys to the editor.
            return Covered || code == Key.F10 && !modified && !mods.AltPressed &&
                (child ?? GetViewport()).GuiGetFocusOwner() is LineEdit or TextEdit;
        }
        var owner = (child ?? GetViewport()).GuiGetFocusOwner();
        var focus = Covered ? HotkeyFocus.Curtain : owner is LineEdit or TextEdit ? HotkeyFocus.Editing :
            dialog ? HotkeyFocus.Overlay : _context(owner, input);
        if (key is { Keycode: Key.F2, Pressed: true } && modified &&
            (!key.CtrlPressed || key.MetaPressed || key.ShiftPressed)) return true;
        var action = _router.Route(hotkey.Value, focus, (long)Time.GetTicksMsec(), pressed,
            key?.Echo == true, mods.AltPressed, modified, _index(owner), privacy ? (int)code : 0);
        if (!pressed && _accept is { } accept && code == accept.Key)
        {
            _accept = null;
            return owner != accept.Button || focus != HotkeyFocus.Choices;
        }
        if (pressed && !modified && !mods.AltPressed && focus == HotkeyFocus.Reading &&
            hotkey is Hotkey.Ctrl or Hotkey.RightMouse) HoldStarted?.Invoke();
        switch (action)
        {
            case HotkeyAction.Privacy:
                _accept = null;
                Privacy?.Invoke(modified || mods.AltPressed);
                return true;
            case HotkeyAction.Settings:
                _accept = null;
                Settings?.Invoke();
                return true;
            case HotkeyAction.Fullscreen:
                var window = GetWindow();
                if (window.Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen)
                    window.Mode = _restore;
                else
                {
                    _restore = window.Mode;
                    window.Mode = Window.ModeEnum.Fullscreen;
                }
                FullscreenChanged?.Invoke();
                return true;
            case HotkeyAction.Preview:
                RefreshPreview();
                return true;
            case HotkeyAction.Confirm:
                if (owner is not BaseButton { Disabled: false } button || _index(owner) != _router.PreviewIndex)
                    return true;
                _accept = (code, button);
                return false;
            default:
                return action == HotkeyAction.Consume;
        }
    }
}
