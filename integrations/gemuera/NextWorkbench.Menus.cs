#nullable enable
using System;
using System.Linq;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private readonly CommandSheet _tools = new() { Name = "SystemMenu", Layer = 94 };
    private readonly CommandSheet _diagnosticSheet = new() { Name = "RuntimeDiagnostics", Layer = 95 };
    private readonly CommandSheet _confirm = new() { Name = "Confirmation", Layer = 98 };
    private readonly UiConfirmation _intentGate = new();
    private bool SheetOpen => _tools.Visible || _diagnosticSheet.Visible || _confirm.Visible;

    private void BuildCommandSheets()
    {
        var firstSkin = ScrollView.DrawerSkins[ScrollView.DrawerTheme(_scroll)];
        _tools.SetSkin(firstSkin);
        _confirm.SetSkin(firstSkin);
        AddChild(_tools);
        AddChild(_diagnosticSheet);
        _diagnosticSheet.BackRequested += () => { if (_overlays.Top == UiLayer.Diagnostic) _overlays.Back(); };
        AddChild(_confirm);
        _tools.BackRequested += () => _overlays.Back();
        _confirm.BackRequested += () => _overlays.Back();
        _boot.SystemRequested += OpenSystemMenu;
    }

    private void OnSheetChanged()
    {
        InterruptGesture();
        SyncSheetInput();
        _boot.SetDrawerOpen(DrawerOpen || SheetOpen || AuthorOpen);
        if (_nativeMain == null) return;
        SyncPanelInput();
        ObserveSceneMedia();
        RenderCharacterArt();
        PlaceFloatingWindows();
    }

    private void SyncSheetInput()
    {
        bool enabled = !_privacy && !_confirm.Visible;
        _drawer.Suspend(_privacy || AuthorOpen);
        _drawer.SetProcessInput(enabled && !AuthorOpen);
        _mapNavigation?.SetProcessInput(enabled);
        _checkpointPanel?.SetProcessInput(enabled);
        _diagnosticSheet.SetProcessInput(enabled);
        _tools.SetProcessInput(enabled);
    }

    private void ConfirmUi(string title, string details, string label, Action commit)
    {
        if (!OpenPanel(UiLayer.Confirmation, () =>
            { _intentGate.Cancel(); _confirm.Hide(); OnSheetChanged(); }, focusFallback: _confirm.FocusSafeControl)) return;
        long id = _intentGate.Ask(() =>
        {
            _overlays.Back();
            commit();
        });
        _confirm.SetSkin(ScrollView.DrawerSkins[ScrollView.DrawerTheme(_scroll)]);
        _confirm.Present(title, details, true,
            new SheetAction("ConfirmAction", label, details, () => _intentGate.Accept(id), true));
        OnSheetChanged();
    }

    private void CloseTools()
    {
        if (_tools.Visible && _overlays.Top == UiLayer.Tools) _overlays.Back();
    }

    private void OpenSystemMenu()
    {
        if (_tools.Visible) { CloseTools(); return; }
        if (!OpenPanel(UiLayer.Tools, () => { _tools.Hide(); OnSheetChanged(); },
            focusFallback: _tools.FocusSafeControl)) return;
        bool game = !BootOwnsInput && _nativeMain != null;
        bool saves = game && _checkpoints is { Visible: true, Disabled: false };
        _tools.SetSkin(ScrollView.DrawerSkins[ScrollView.DrawerTheme(_scroll)]);
        _tools.Present("系统", "本机偏好与本次会话", false,
            new("SystemSettings", "显示与交互", "打开设置", ToggleSettings),
            new("SystemMute", _mute.Manual == true ? "恢复声音" : "全局静音", "切换本次会话的声音",
                () => { CloseTools(); ChangeMute(); }, Disabled: _mute.Manual == null ? "音频总线未就绪" : null),
            new("SystemSaves", "存读档管理", "打开宿主存读档", () => { CloseTools(); OpenCheckpointModal(); },
                Disabled: saves ? null : "此处没有可用的宿主存档槽，请用游戏提供的存读档入口"),
            new("SystemDiagnostics", "运行诊断", "查看当前宿主请求",
                ShowDiagnostics, Disabled: game ? null : "进入游玩视图后可查看"),
            new("SystemReturn", "返回标题", "结束当前会话并重新开始", () =>
                ConfirmUi("返回标题？", "未保存的本次进度将丢失。", "返回标题", () => { CloseTools(); _ = RestartAsync(); }),
                true, game ? null : "当前已在标题页"),
            new("SystemExit", "退出游戏", "结束会话并关闭窗口", AskToExit, true));
        OnSheetChanged();
    }

    private void AskToExit() => ConfirmUi("退出游戏？", "未保存的进度将丢失。可以取消并返回当前画面。",
        "退出游戏", () => { CloseTools(); _ = _nativeMain == null ? CloseStartupAsync(0) : CloseAsync(0); });

    private bool _pendingDiagnostics, _terminalReported;

    private void ShowDiagnostics()
    {
        if (_diagnosticSheet.Visible) { _pendingDiagnostics = false; return; }
        if (!OpenPanel(UiLayer.Diagnostic, () => { _diagnosticSheet.Hide(); OnSheetChanged(); },
            focusFallback: _diagnosticSheet.FocusSafeControl))
        {
            _pendingDiagnostics = true;
            return;
        }
        _pendingDiagnostics = false;
        _diagnosticSheet.SetSkin(ScrollView.DrawerSkins[ScrollView.DrawerTheme(_scroll)]);
        _diagnosticSheet.Show();
        OnSheetChanged();
        _diagnosticSheet.FocusSafeControl();
    }

    private void ChangeMute()
    {
        if (_mute.Manual is not bool current) return;
        _mute.SetManual(!current);
        _scroll?.RefreshVolumeLabel();
    }
}
