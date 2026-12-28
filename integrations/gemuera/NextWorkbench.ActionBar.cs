#nullable enable
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private Button _authorKey = null!, _systemKey = null!, _privacyKey = null!;
    private Label _playLabel = null!;

    private void BuildModeStrip(HBoxContainer toolbar)
    {
        _playLabel = new Label { Name = "PlayMode", Text = "EraTW   /   游玩" };
        _playLabel.AddThemeFontSizeOverride("font_size", 16);
        _playLabel.AddThemeColorOverride("font_color", new Color("f1d7a4"));
        toolbar.AddChild(_playLabel);
        _authorKey = UiButtons.Make("AuthorModeKey", "作者工作台", "打开本地故事工程，保留当前会话");
        _authorKey.Pressed += OpenAuthoring;
        toolbar.AddChild(_authorKey);
        toolbar.AddSpacer(false);
    }

    private void BuildUtilities(HBoxContainer utilities)
    {
        _privacyKey = UiButtons.Make("PrivacyKey", "隐私", "老板键 · 隐藏窗口并静音");
        _privacyKey.Pressed += () => TogglePrivacy(false);
        utilities.AddChild(_privacyKey);
        _systemKey = UiButtons.Make("SystemKey", "系统", "存读档管理、运行诊断与退出");
        _systemKey.Pressed += OpenSystemMenu;
        utilities.AddChild(_systemKey);
        foreach (var button in new[] { _worldOpen, _openSettings, _historyOpen, _themeOpen })
        {
            button.AddThemeFontSizeOverride("font_size", 15);
            // ApplyWorkbenchChrome supplies all button states together.
            button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        }
        _toolbarShell.Resized += FitModeStrip;
        FitModeStrip();
    }

    private void FitModeStrip()
    {
        float w = _toolbarShell.Size.X;
        _playLabel.Visible = w >= 960;
        _authorKey.Text = w < 850 ? "工作台" : "作者工作台";
        _sceneToolbar.AddThemeConstantOverride("separation", w < 850 ? 4 : 8);
    }
}
