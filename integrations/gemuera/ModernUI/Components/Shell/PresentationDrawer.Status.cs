#nullable enable
using Godot;

namespace EraTW.Next.GEmuera;

internal sealed partial class PresentationDrawer
{
    private CanvasLayer? _notice;
    private string _lastStatus = "";
    private int _noticeVersion;
    private const string Unsaved = "设置未保存 · 仅本次有效";
    private string PageHint => CurrentPage < 3 ? "调整后自动保存" :
        CurrentPage == 3 ? "输入时保留编辑快捷键" : "全局设置与只读状态";

    private void Status(string text)
    {
        _lastStatus = text;
        bool failed = text == Unsaved || _settings.SavePending && !IsProcessing();
        _status.Text = failed ? Unsaved : text;
        _status.ThemeTypeVariation = failed ? "FolioWarning" : "FolioValue";
    }

    // The overlay stack has already removed the drawer when Dismiss runs.
    // An input-transparent sibling can still report the failed final flush.
    private async void NotifySaveFailure()
    {
        if (_notice == null)
        {
            _notice = new CanvasLayer { Name = "SettingsSaveNotice", Layer = Layer + 1 };
            GetParent().AddChild(_notice);
            var dock = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            _notice.AddChild(dock);
            dock.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
            var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", _skin.Plate(_skin.Solid, _skin.Warning, 1, 16, 10));
            dock.AddChild(box);
            var message = Text(Unsaved, 17, "FolioWarning");
            message.MouseFilter = Control.MouseFilterEnum.Ignore;
            message.Theme = _panel.Theme;
            box.AddChild(message);
        }
        _notice.Show();
        int version = ++_noticeVersion;
        await ToSignal(GetTree().CreateTimer(3), SceneTreeTimer.SignalName.Timeout);
        if (IsInstanceValid(_notice) && version == _noticeVersion) _notice.Hide();
    }
}
