#nullable enable
using System.Linq;
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private readonly Label _chapter = Text("", 16, "a8c7c7");
    private readonly PanelContainer _inspector = new() { Name = "SettingsOverview", Visible = false };
    private readonly Label _inspectorTitle = Text("", 15, "f1d398");
    private readonly Label _summary = Text("", 17, "d1eae4");
    private VBoxContainer _readingCard = null!, _inspectorBody = null!;

    private void BuildInspector(Container rail)
    {
        rail.AddChild(_inspector);
        _inspector.AddThemeStyleboxOverride("panel", Box("10272d", "36545a", 1, 8, 12, 12));
        _inspectorBody = Column(_inspector);
        _inspectorBody.AddThemeConstantOverride("separation", 8);
        _inspectorBody.AddChild(_inspectorTitle);
        Rule(_inspectorBody);
        _summary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _summary.AddThemeConstantOverride("line_spacing", 5);
        _inspectorBody.AddChild(_summary);
    }

    // Compact windows keep the exact same sample in the scrollable list.
    private void PlaceInspector(bool docked)
    {
        bool entering = !_inspector.Visible && docked;
        _inspector.Visible = docked;
        var host = docked ? _inspectorBody : _readingCard;
        if (_sample.GetParent() != host) _sample.Reparent(host, false);
        _sample.Text = docked ? "风过疏竹\n一灯照卷" : "风过疏竹，一灯照卷。";
        _sample.Visible = !docked || CurrentPage == 0;
        if (entering && Visible) RefreshInspector();
    }

    private void RefreshInspector()
    {
        if (!_inspector.Visible) return;
        _sample.Visible = CurrentPage == 0;
        _summary.Visible = CurrentPage != 0;
        var prefs = _settings.Current;
        switch (CurrentPage)
        {
            case 0:
                // Reuse the value painted by ShowReading, including in the launcher where a read touches disk.
                int points = _sample.GetThemeFontSize("normal_font_size");
                _inspectorTitle.Text = $"排版预览     {points} px";
                break;
            case 1:
                _inspectorTitle.Text = "声道设置";
                _summary.Text = $"主音量     {prefs.MasterVolume:0%}\n背景音乐  {prefs.BackgroundVolume:0%}\n媒体音量  {prefs.MediaVolume:0%}";
                break;
            case 2:
                _inspectorTitle.Text = $"隐私快捷键     F{prefs.PrivacyKey}";
                _summary.Text = (prefs.PrivacyCurtain ? "遮住正文并静音" : "隐藏媒体并静音") +
                    $"\n视频缩放  {prefs.MediaLayout.Scale:0%}\n图文缩放  {prefs.ArtLayout.Scale:0%}";
                break;
            case 3:
                _inspectorTitle.Text = "设置中心快捷键";
                _summary.Text = "Ctrl + 1–5    选择分类\nCtrl + G       分组直达\nEsc              返回上层";
                break;
            case 4:
                _inspectorTitle.Text = "高级选项";
                var items = _backend?.Items.Where(i => i.Page == CurrentPage).ToArray() ?? [];
                int readOnly = items.Count(i => i.Write == null || i.Timing is BackendTiming.ReadOnly or BackendTiming.SaveBound);
                int editable = items.Count(i => i.Editable);
                _summary.Text = $"可调整     {editable} 项\n只读         {readOnly} 项\n当前受限  {items.Length - readOnly - editable} 项";
                break;
        }
    }
}
