#nullable enable
using System;
using System.Linq;
using System.Collections.Immutable;
using Godot;
using EraTW.Next.GEmuera;

// Read the pinned host's committed render entries, never its input surface.
// No texture path, private resource resolver or guessed clickable rectangle.
public partial class EmueraContent
{
    internal bool NextAnswerIcon(object token, out Texture2D? texture)
    {
        texture = null;
        if (token is not MinorShift.Emuera.Content.ASpriteSingle sprite ||
            GetAnimatedWebpSourcePath(sprite) is not null) return false;
        texture = GetSpriteTexture(sprite, out _);
        return true;
    }

    // Read only the committed renderer nodes. No second animation clock,
    // scroll model, sprite lookup, or independent source of click geometry.
    internal bool NextDrawBoard(NativePrimitiveSurface board, Control surface, out bool moved)
    {
        moved = false;
        int count = board.Layers.Length;
        if (count != renderedCbgLayers.Count || cbgNodes.Count < count) return false;
        for (int i = 0; i < count; ++i)
            if (!ReferenceEquals(board.Layers[i], renderedCbgLayers[i]) || !cbgNodes[i].Visible ||
                cbgNodes[i].SourceTexture is null) return false;
        bool create = surface.GetChildCount() == 0;
        for (int i = 0; i < count; ++i)
        {
            var image = cbgNodes[i];
            var copy = create ? new EmueraImage { MouseFilter = MouseFilterEnum.Ignore } :
                surface.GetChild<EmueraImage>(i);
            if (create) surface.AddChild(copy);
            moved |= copy.Position != image.Position || copy.Size != image.Size ||
                copy.DrawOffset != image.DrawOffset || copy.DrawSize != image.DrawSize ||
                copy.FlipX != image.FlipX || copy.FlipY != image.FlipY;
            copy.Position = image.Position;
            copy.Size = image.Size;
            copy.DrawOffset = image.DrawOffset;
            copy.DrawSize = image.DrawSize;
            copy.FlipX = image.FlipX;
            copy.FlipY = image.FlipY;
            copy.SourceTexture = image.SourceTexture;
            copy.SourceRegion = image.SourceRegion;
            copy.Material = image.Material;
            copy.Modulate = image.Modulate;
        }
        return true;
    }
}

public partial class NextWorkbench
{
    private PanelContainer _primitivePanel = null!;
    private Control _primitiveArea = null!;
    private ColorRect _board = null!;
    private Label _primitiveHint = null!;
    private RichTextLabel _primitivePrompt = null!;
    private NativeFrame? _boardFrame;
    private bool _boardReady;
    private (NativeFrame Frame, NativeInputAccess Access, Key Key, NativeGesture Gesture)? _keyDown;
    private (NativeFrame Frame, NativeInputAccess Access, MouseButton Button, Vector2 Position)? _mouseDown;
    private Guid? _primitiveIntent;
    private float _wheelAmount;
    private NativeInputAccess? _wheelAccess;
    private Texture2D?[] _answerIcons = [], _answerFocus = [];
    private bool _iconsLoading;

    // The cursor may have decoded a state from disk. Only enrich the display
    // copy when the exact same request, source and button identities are live.
    private NativeEvent ProjectInputSurface(NativeEvent entry)
    {
        // Reuse the notice projector’s one-sequence exclusion. A candidate
        // alone changes nothing: the following state must bind the actual receipt.
        if (_scroll is not null && entry is { Kind: "append", Source: { File.Length: > 0, Line: > 0 } site } &&
            _scrollWait is { InputType: "IntValue" or "StrValue" or "IntButton" or "StrButton" } prior &&
            entry.SessionId == prior.SessionId && entry.Sequence == _scrollThrough + 1 &&
            entry.MenuBreaks is not { IsDefaultOrEmpty: false } && entry.KojoSpans is not { IsDefaultOrEmpty: false } &&
            site == new NativeSource(prior.SourceFile, prior.SourceLine, prior.FunctionName))
            _askEcho = entry;
        if (entry.State is not { } frame) return entry;
        _answerIcons = _answerFocus = [];
        _iconsLoading = false;
        if (NextBridge.SurfaceFor(frame) is not { } live) return entry;
        if (live.Primitive is { } board)
            return entry with { State = frame with { Primitive = board } };
        if (!MountedScroll(frame) || frame.TrialScrollInput || live.ButtonSurface is not { } buttons ||
            !frame.Choices.SequenceEqual(live.Choices)) return entry;
        var projected = frame with { TrialScrollInput = true, ButtonSurface = buttons,
            Choices = buttons.Targets.Select(t => t.Choice).ToImmutableArray() };
        // A hidden child must never shadow a formerly unique top-level
        // action. Flat questions retain their existing per-button guards.
        if (!ScrollView.IsNativeConfirmation(projected) ||
            projected.Choices.Length != frame.Choices.Length &&
            projected.Choices.GroupBy(c => c.Value).Any(group => group.Count() > 1)) return entry;
        var icons = new Texture2D?[buttons.Targets.Length];
        var focus = new Texture2D?[icons.Length];
        for (int i = 0; i < icons.Length; ++i)
        {
            if (buttons.Targets[i].Sprite is not { } sprite) continue;
            if (EmueraContent.instance is not { } renderer || renderer.GetViewport() != _viewport ||
                !renderer.NextAnswerIcon(sprite, out icons[i])) return entry;
            if (buttons.Targets[i].FocusSprite is { } selected &&
                !renderer.NextAnswerIcon(selected, out focus[i])) return entry;
            _iconsLoading |= icons[i] is null || buttons.Targets[i].FocusSprite is not null && focus[i] is null;
        }
        _answerIcons = icons;
        _answerFocus = focus;
        return entry with { State = projected };
    }

    // MustKeepNativeVisible also checks Latest, which is never mutated by the presentation.
    private bool ModernInputSurface(NativeFrame frame) =>
        frame is { Ended: false, RequestId: >= 0, Primitive: not null } ||
        frame.ButtonSurface is { } panel && _shown is { } shown && shown.SameInput(frame) &&
        ReferenceEquals(panel, shown.ButtonSurface);

    private void BuildPrimitiveInput()
    {
        _primitivePanel = new PanelContainer { Name = "GameInteraction", Visible = false,
            MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false };
        AddChild(_primitivePanel);
        _primitivePanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var column = new VBoxContainer();
        _primitivePanel.AddChild(column);
        _primitiveHint = new Label { HorizontalAlignment = HorizontalAlignment.Center,
            FocusMode = FocusModeEnum.All, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _primitiveHint.AddThemeFontSizeOverride("font_size", 20);
        column.AddChild(_primitiveHint);
        _primitiveArea = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true,
            MouseForcePassScrollEvents = false, FocusMode = FocusModeEnum.All, AccessibilityName = "游戏交互区" };
        column.AddChild(_primitiveArea);
        _board = new ColorRect { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        _primitiveArea.AddChild(_board);
        _primitivePrompt = new RichTextLabel { ScrollActive = true, FocusMode = FocusModeEnum.All,
            MouseForcePassScrollEvents = false, CustomMinimumSize = new Vector2(0, 112) };
        _primitivePrompt.AddThemeFontSizeOverride("normal_font_size", 19);
        column.AddChild(_primitivePrompt);
        _primitiveArea.GuiInput += PrimitiveInput;
        _primitiveArea.Resized += FitBoard;
        _primitiveArea.FocusExited += CancelPrimitive;
        _primitiveArea.MouseExited += () => { _mouseDown = null; _wheelAmount = 0; };
        GetWindow().FocusExited += CancelPrimitive;
    }

    private void FitBoard()
    {
        CancelPrimitive();
        if (_boardFrame?.Primitive is not { } board) return;
        _board.Size = new Vector2(board.Width, board.Height);
        var ratio = _primitiveArea.Size / _board.Size;
        _board.Scale = Vector2.One * Math.Min(ratio.X, ratio.Y);
        _board.Position = (_primitiveArea.Size - _board.Size * _board.Scale) / 2;
    }

    private bool SyncPrimitiveInput()
    {
        if (_iconsLoading && _shown is { ButtonSurface: { } targets } current && _scroll is { } ui &&
            ScrollReady() && targets.Targets.Length == _answerIcons.Length &&
            EmueraContent.instance is { } renderer && renderer.GetViewport() == _viewport)
        {
            _iconsLoading = false;
            for (int i = 0; i < targets.Targets.Length; ++i)
            {
                var target = targets.Targets[i];
                if (target.Sprite is not { } sprite) continue;
                if (_answerIcons[i] is null)
                {
                    renderer.NextAnswerIcon(sprite, out _answerIcons[i]);
                    if (_answerIcons[i] is { } icon) ui.ShowReadyIcon(current, i, icon);
                    else _iconsLoading = true;
                }
                if (target.FocusSprite is { } selected && _answerFocus[i] is null)
                {
                    renderer.NextAnswerIcon(selected, out _answerFocus[i]);
                    if (_answerFocus[i] is null) _iconsLoading = true;
                    else ui.RefreshAnswerIcon(current, i);
                }
            }
        }
        if (_shown is not { Primitive: { } board } frame || NativeSurfaceActive || Exploring || _closing ||
            _transitioning || _presentationFailure is not null || NextBridge.Latest is not { } live ||
            !live.SameInput(frame) || !ReferenceEquals(board, live.Primitive))
        {
            if (_boardFrame is not null)
            {
                CancelPrimitive();
                _boardFrame = null;
                _primitivePanel.Hide();
                _hostArea.GetParent<Control>().Show();
                foreach (var child in _board.GetChildren()) child.Free();
            }
            return false;
        }
        if (!ReferenceEquals(_boardFrame, frame))
        {
            _scroll?.LeaveScrollWait();
            _scroll?.Hide();
            _boundScroll = null;
            _hostArea.GetParent<Control>().Hide();
            _boardFrame = frame;
            _boardReady = board.Layers.IsEmpty;
            foreach (var child in _board.GetChildren()) child.Free();
            var panel = new Color(CurrentPalette.Frame, 1f);
            _primitivePanel.AddThemeStyleboxOverride("panel", Surface(panel, 14, 8));
            WorkbenchSurface.Label(_primitiveHint, CurrentPalette.FrameAccent, panel);
            _primitivePrompt.AddThemeColorOverride("default_color", WorkbenchSurface.Legible(Colors.White, panel));
            _board.Color = new Color(((board.Background >> 16) & 255) / 255f,
                ((board.Background >> 8) & 255) / 255f, (board.Background & 255) / 255f);
            _primitivePrompt.Text = MountedScroll(frame) ? string.Join("\n", new[] { _scrollText, _scrollNotice }
                .Where(t => !string.IsNullOrWhiteSpace(t)).Distinct()) : _screen.Last?.Value.Raw ?? "";
            _primitivePrompt.Visible = !string.IsNullOrWhiteSpace(_primitivePrompt.Text);
            _primitivePanel.Show();
            FitBoard();
            if (GetWindow().HasFocus() && !PrimitiveBlocked()) _primitiveArea.GrabFocus();
        }
        SyncBoard(board);
        if (PrimitiveBlocked()) CancelPrimitive();
        string hint = _primitiveIntent.HasValue ? "等待回应…" :
            !NextBridge.CanSubmitPlayer(frame) ? "等待游戏交还操作" :
            !_boardReady ? "图像尚未就绪 · 可使用游戏按键" :
            _keyDown.HasValue || _mouseDown.HasValue ? "松开提交" :
            _primitiveArea.HasFocus() ? "游戏交互区 · 按键、点击或滚轮操作" : "游戏交互区 · 按 Tab 聚焦后可使用按键";
        if (live.AuthorShowsTimer && NextBridge.RemainingMs(frame) is long ms)
            hint += $"　剩余 {(ms + 999) / 1000} 秒";
        _primitiveHint.Text = hint;
        return true;
    }

    private bool SyncBoard(NativePrimitiveSurface board)
    {
        bool moved = false;
        _boardReady = board.Layers.IsEmpty ||
            EmueraContent.instance is { } host && host.GetViewport() == _viewport &&
            host.NextDrawBoard(board, _board, out moved);
        if (moved || !_boardReady) { _mouseDown = null; _wheelAmount = 0; }
        _board.Visible = _boardReady;
        return _boardReady && !moved;
    }

    private bool PrimitiveBlocked() => !GetWindow().HasFocus() || _checkpointPanel.Visible || ReadingHistory ||
        MediaPanelOpen || EditingPalette || _readingDialog.Visible || _playerInfo.Dialog.Visible ||
        _targetInfo.Dialog.Visible || _checkpointAction is { IsCompleted: false } || _closing || _transitioning;

    private void CancelPrimitive()
    {
        _keyDown = null;
        _mouseDown = null;
        _wheelAmount = 0;
        if (_primitiveIntent is { } intent) NextBridge.CancelGesture(intent);
        _primitiveIntent = null;
    }

    private static int MouseVk(MouseButton button) => button switch
    {
        MouseButton.Left => 1, MouseButton.Right => 2, MouseButton.Middle => 4, _ => 0
    };

    private void PrimitiveInput(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.Tab }) return;
        _primitiveArea.AcceptEvent();
        if (PrimitiveBlocked() || _boardFrame is not { } frame || !ReferenceEquals(frame, _shown) ||
            !_primitivePanel.IsVisibleInTree() || _primitiveIntent.HasValue || NextBridge.RemainingMs(frame) == 0 ||
            NextBridge.Observe() is not { InputControl: { Owner: "player", Pending: false, Permit: null } access } live ||
            !frame.SameInput(live) || !NextBridge.CanSubmitPlayer(frame)) return;
        if (input is InputEventKey key)
        {
            if (!_primitiveArea.HasFocus() || key.Echo || !TryPrimitiveKeyCode(key, out int code, out int data)) return;
            _mouseDown = null;
            _wheelAmount = 0;
            if (key.Pressed) _keyDown = (frame, access, key.Keycode, new(code, data, 0, 0));
            else if (_keyDown is { } down && down.Key == key.Keycode)
            {
                _keyDown = null;
                if (ReferenceEquals(frame, down.Frame) && down.Access == access)
                    _primitiveIntent = NextBridge.SubmitPrimitive(frame, access, down.Gesture, 0, 0);
            }
            return;
        }
        if (!_boardReady || _board.Scale.X <= 0) return;
        var bounds = new Rect2(_board.Position, _board.Size * _board.Scale);
        if (input is InputEventMouseMotion move)
        {
            if (!bounds.HasPoint(move.Position)) { _mouseDown = null; _wheelAmount = 0; }
            if (_mouseDown is { } held && held.Position.DistanceTo(move.Position) > 8) _mouseDown = null;
            return;
        }
        if (input is not InputEventMouseButton mouse) return;
        _keyDown = null;
        // The renderer may have followed a scroll since the last _Process.
        if (frame.Primitive is not { } board || !SyncBoard(board)) return;
        var press = _mouseDown;
        _mouseDown = null;
        if (!bounds.HasPoint(mouse.Position) || mouse.DoubleClick) return;
        Vector2I Client(Vector2 pos) => (Vector2I)((pos - _board.Position) / _board.Scale);
        var point = Client(mouse.Position);
        if (mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (!mouse.Pressed) return;
            int sign = mouse.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
            if (_wheelAccess != access || sign * _wheelAmount < 0) _wheelAmount = 0;
            _wheelAccess = access;
            _wheelAmount += sign * (mouse.Factor > 0 ? mouse.Factor : 1);
            if (Math.Abs(_wheelAmount) < 1) return;
            _wheelAmount = 0;
            _primitiveIntent = NextBridge.SubmitPrimitive(frame, access, new(0, 0, point.X, point.Y, sign * 120), point.X, point.Y);
            return;
        }
        _wheelAmount = 0;
        int vk = MouseVk(mouse.ButtonIndex);
        if (vk == 0) return;
        if (mouse.Pressed)
        {
            _primitiveArea.GrabFocus();
            _mouseDown = (frame, access, mouse.ButtonIndex, mouse.Position);
        }
        else if (_primitiveArea.HasFocus() && press is { } hit && ReferenceEquals(frame, hit.Frame) &&
            hit.Access == access && hit.Button == mouse.ButtonIndex && hit.Position.DistanceTo(mouse.Position) <= 8)
        {
            var start = Client(hit.Position);
            _primitiveIntent = NextBridge.SubmitPrimitive(frame, access, new(0, vk, point.X, point.Y), start.X, start.Y);
        }
    }

    private static bool TryPrimitiveKeyCode(InputEventKey key, out int code, out int data)
    {
        // INPUTMOUSEKEY RESULT:1/2 use WinForms Keys KeyCode/KeyData, not a
        // Godot enum, typed Unicode, a scan code, or a WM_KEYDOWN lParam.
        int n = (int)key.Keycode;
        code = n >= (int)Key.A && n <= (int)Key.Z || n >= '0' && n <= '9' ? n :
            n >= (int)Key.F1 && n <= (int)Key.F12 ? 0x70 + n - (int)Key.F1 :
            key.Keycode switch
            {
                Key.Backspace => 0x08, Key.Enter or Key.KpEnter => 0x0D,
                Key.Escape => 0x1B, Key.Space => 0x20, Key.Left => 0x25,
                Key.Up => 0x26, Key.Right => 0x27, Key.Down => 0x28,
                Key.Pageup => 0x21, Key.Pagedown => 0x22, Key.End => 0x23, Key.Home => 0x24,
                Key.Insert => 0x2D, Key.Delete => 0x2E,
                _ => 0
            };
        data = code | (key.ShiftPressed ? 0x10000 : 0) | (key.CtrlPressed ? 0x20000 : 0) |
            (key.AltPressed ? 0x40000 : 0);
        return code != 0 && !key.MetaPressed;
    }
}
