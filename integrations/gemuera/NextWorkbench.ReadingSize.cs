#nullable enable
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private static readonly int[] ReadingSizes = ReadingScale.Sizes;
    private static readonly int[] ReadingSpacings = [0, 4, 8];
    private static readonly int[] ReadingGutters = [4, 12, 24];
    private static readonly int[] ReadingThemes = [0, 1, 2, 3];
    private Button _readingLarge = null!;
    private int _readingLayoutTheme;
    private OptionButton _themePicker = null!;
    private int _readingPoints = 18, _readingSpacing = 4, _readingGutter = 12;
    private Button _readingSize = null!;
    private ConfirmationDialog _readingDialog = null!;
    private OptionButton _readingPicker = null!, _spacingPicker = null!, _gutterPicker = null!;
    private MarginContainer _readingMargins = null!, _previewMargins = null!;
    private RichTextLabel _readingSample = null!;

    private void BuildReadingSize()
    {
        _readingDialog = new ConfirmationDialog
        {
            Title = "阅读设置", OkButtonText = "应用", CancelButtonText = "取消"
        };
        AddChild(_readingDialog);
        _readingDialog.VisibilityChanged += () =>
        {
            if (!_readingDialog.Visible && _readingSize.IsVisibleInTree()) _readingSize.GrabFocus();
        };
        // Keep the platform's Apply/Cancel row outside the scrollable preview.
        var port = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true
        };
        _readingDialog.AddChild(port);
        var controls = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        controls.AddThemeConstantOverride("separation", 8);
        port.AddChild(controls);
        _readingDialog.AboutToPopup += () => port.ScrollVertical = 0;
        Resized += FitReadingDialog;
        _readingPicker = AddReadingPicker(controls, "字号", ReadingSizes);
        _spacingPicker = AddReadingPicker(controls, "行距", ReadingSpacings);
        _gutterPicker = AddReadingPicker(controls, "页边距", ReadingGutters);
        _themePicker = new OptionButton { AccessibilityName = "\u9605\u8bfb\u4e3b\u9898" };
        _themePicker.AddItem("跟随界面", 0);
        _themePicker.AddItem("暖纸", 1);
        _themePicker.AddItem("高对比度", 2);
        _themePicker.AddItem("深色", 3);
        controls.AddChild(_themePicker);
        _themePicker.ItemSelected += _ => ShowReadingSizePreview();
        _previewMargins = new MarginContainer();
        controls.AddChild(_previewMargins);
        _readingSample = new RichTextLabel
        {
            BbcodeEnabled = false, FitContent = true, ScrollActive = false,
            Text = "预览：灯影落在纸上。\n[1] 继续阅读",
            CustomMinimumSize = new Vector2(300, 100)
        };
        _previewMargins.AddChild(_readingSample);
        string path = PlayerSettingPath("next-reading.cfg");
        using var settings = new ConfigFile();
        if (settings.Load(path) == Error.Ok)
        {
            _readingPoints = ReadLayoutValue(settings, "points", ReadingSizes, _readingPoints);
            _readingSpacing = ReadLayoutValue(settings, "spacing", ReadingSpacings, _readingSpacing);
            _readingGutter = ReadLayoutValue(settings, "gutter", ReadingGutters, _readingGutter);
            _readingLayoutTheme = ReadLayoutValue(settings, "theme", ReadingThemes, _readingLayoutTheme);
        }
        _readingDialog.Confirmed += () => SaveReadingLayout(_readingPicker.GetSelectedId(),
            _spacingPicker.GetSelectedId(), _gutterPicker.GetSelectedId(), _themePicker.GetSelectedId());
        ApplyReadingLayout(_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme);
        var exchange = new HBoxContainer();
        controls.AddChild(exchange);
        AddReadingFileAction(exchange, "导入预览", FileDialog.FileModeEnum.OpenFile, file =>
        {
            using var imported = new ConfigFile();
            if (imported.Load(file) != Error.Ok) { GD.PushWarning("Reading layout could not be imported."); return; }
            _readingPicker.Select(System.Array.IndexOf(ReadingSizes,
                ReadLayoutValue(imported, "points", ReadingSizes, _readingPoints)));
            _spacingPicker.Select(System.Array.IndexOf(ReadingSpacings,
                ReadLayoutValue(imported, "spacing", ReadingSpacings, _readingSpacing)));
            _gutterPicker.Select(System.Array.IndexOf(ReadingGutters,
                ReadLayoutValue(imported, "gutter", ReadingGutters, _readingGutter)));
            _themePicker.Select(ReadLayoutValue(imported, "theme", ReadingThemes, _readingLayoutTheme));
            ShowReadingSizePreview();
        });
        AddReadingFileAction(exchange, "导出布局", FileDialog.FileModeEnum.SaveFile, file =>
        {
            using var exported = new ConfigFile();
            WriteReadingValues(exported);
            if (exported.Save(file) != Error.Ok) GD.PushWarning("Reading layout could not be exported.");
        });
    }

    private void WriteReadingValues(ConfigFile output)
    {
        output.SetValue("reading", "points", _readingPoints);
        output.SetValue("reading", "spacing", _readingSpacing);
        output.SetValue("reading", "gutter", _readingGutter);
        output.SetValue("reading", "theme", _readingLayoutTheme);
    }

    private void AddReadingFileAction(HBoxContainer row, string label, FileDialog.FileModeEnum mode,
        System.Action<string> fileSelected)
    {
        var dialog = new FileDialog
        {
            Title = label, Access = FileDialog.AccessEnum.Filesystem, FileMode = mode,
            Filters = ["*.cfg ; Reading layout"]
        };
        _readingDialog.AddChild(dialog);
        dialog.FileSelected += fileSelected.Invoke;
        var button = new Button { Text = label };
        button.Pressed += () => dialog.PopupCenteredRatio(.7f);
        row.AddChild(button);
    }

    private static int ReadLayoutValue(ConfigFile settings, string key, int[] choices, int fallback)
    {
        var value = settings.GetValue("reading", key, fallback);
        if (value.VariantType != Variant.Type.Int) return fallback;
        long number = value.AsInt64();
        foreach (int choice in choices)
            if (choice == number) return choice;
        return fallback;
    }

    private OptionButton AddReadingPicker(VBoxContainer parent, string text, int[] sizes)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        row.AddChild(new Label { Text = text });
        var picker = new OptionButton { AccessibilityName = text };
        foreach (int size in sizes)
            picker.AddItem(size == 36 ? "36（200%）" : size.ToString(), size);
        row.AddChild(picker);
        picker.ItemSelected += _ => ShowReadingSizePreview();
        return picker;
    }

    private void OpenReadingSize()
    {
        _readingPicker.Select(System.Array.IndexOf(ReadingSizes, _readingPoints));
        _spacingPicker.Select(System.Array.IndexOf(ReadingSpacings, _readingSpacing));
        _gutterPicker.Select(System.Array.IndexOf(ReadingGutters, _readingGutter));
        _themePicker.Select(_readingLayoutTheme);
        ShowReadingSizePreview();
        _readingDialog.PopupCenteredClamped(ReadingDialogSize());
    }

    private Vector2I ReadingDialogSize() => new(
        System.Math.Clamp((int)Size.X - 40, 360, 440), System.Math.Clamp((int)Size.Y - 72, 180, 480));

    private void FitReadingDialog()
    {
        if (!_readingDialog.Visible || !_readingDialog.IsEmbedded()) return;
        _readingDialog.Size = ReadingDialogSize();
        _readingDialog.Position = ((Vector2I)Size - _readingDialog.Size) / 2;
    }

    private void ShowReadingSizePreview()
    {
        SetReadingText(_readingSample, _readingPicker.GetSelectedId(), _spacingPicker.GetSelectedId());
        ReadingPaper.Apply(_readingSample, _themePicker.GetSelectedId());
        SetReadingMargins(_previewMargins, _gutterPicker.GetSelectedId());
    }

    private bool SaveReadingLayout(int points, int spacing, int gutter, int theme)
    {
        ApplyReadingLayout(points, spacing, gutter, theme);
        return SaveReadingPreferences();
    }

    private bool SaveReadingPreferences()
    {
        using var settings = new ConfigFile();
        string path = PlayerSettingPath("next-reading.cfg");
        if (!SessionOnlyPreference(path) && settings.Load(path) is Error.Ok or Error.FileNotFound)
        {
            WriteReadingValues(settings);
            if (settings.Save(path) == Error.Ok) return true;
        }
        GD.PushWarning("未能保存阅读偏好，本次会话仍然有效。");
        return false;
    }

    private void ApplyReadingLayout(int points, int spacing, int gutter, int theme)
    {
        (_readingPoints, _readingSpacing, _readingGutter, _readingLayoutTheme) = (points, spacing, gutter, theme);
        _tail.RestoreAfterLayout();
        _readingLarge.SetPressedNoSignal(points >= LargeType);
        SetReadingType(points);
        ReadingPaper.Apply(_transcript, theme);
        _transcript.AddThemeConstantOverride("line_separation", spacing);
        SetReadingMargins(_readingMargins, gutter);
        if (_scroll != null) StyleScrollPassage(_scroll.Passage);
        ApplyHistoryTypography();
    }

    private void ApplyHistoryTypography()
    {
        bool mounted = _playerHistory && _scroll is { Visible: true };
        SetReadingText(_historyText, mounted ? _scroll!.Passage.GetThemeFontSize("normal_font_size") :
            _readingType, _readingSpacing);
        ReadingPaper.Apply(_historyText, _readingLayoutTheme, _readingGutter,
            mounted ? _scroll!.Passage.GetThemeColor("default_color") : null);
        _backlog.RefreshTypography();
    }

    private void StyleScrollPassage(RichTextLabel passage)
    {
        passage.AddThemeConstantOverride("line_separation", _readingSpacing);
        ReadingPaper.Apply(passage, _readingLayoutTheme, _readingGutter, _scroll!.ReadingInk);
    }

    private bool RouteReadingZoom(InputEvent input)
    {
        if (input is not InputEventMouseButton { CtrlPressed: true, AltPressed: false, MetaPressed: false,
            ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel ||
            EditingPalette || _checkpointPanel.Visible || _playerInfo.Dialog.Visible || _targetInfo.Dialog.Visible)
            return false;
        var scroll = _scroll is { Visible: true } ? _scroll : null;
        Control target = ReadingHistory ? _backlog.VisibleText : scroll != null ? scroll.Passage : _transcript;
        if (!target.IsVisibleInTree() || !target.GetGlobalRect().HasPoint(wheel.Position)) return false;
        if (!ReadingHistory && (Exploring || scroll?.BetaBlocked == true ||
            _mediaWindow is { Visible: true } media && media.GetGlobalRect().HasPoint(wheel.Position))) return false;
        if (!wheel.Pressed) return true;
        int direction = wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
        if (scroll != null)
        {
            scroll.CancelPagePress();
            scroll.ZoomReading(direction);
            if (ReadingHistory) ApplyHistoryTypography();
        }
        else
        {
            int next = ReadingScale.Step(_readingType, direction);
            if (next != _readingType) SaveReadingLayout(next, _readingSpacing, _readingGutter, _readingLayoutTheme);
        }
        return true;
    }

    private static void SetReadingText(RichTextLabel label, int points, int spacing)
    {
        label.AddThemeFontSizeOverride("normal_font_size", points);
        label.AddThemeConstantOverride("line_separation", spacing);
    }

    private static void SetReadingMargins(MarginContainer margins, int gutter)
    {
        margins.AddThemeConstantOverride("margin_left", gutter);
        margins.AddThemeConstantOverride("margin_right", gutter);
    }
}
