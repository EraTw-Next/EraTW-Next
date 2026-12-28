#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Loader = MinorShift.Emuera.GameProc.ErbLoader;

public partial class NextWorkbench
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private bool _transitioning, _closing;
    private int _failureExitCode;

    private Task ExitPlayerAsync(int code) =>
        _nativeMain == null ? CloseStartupAsync(code) : CloseAsync(code);

    private async Task StopSessionAsync()
    {
        await _nativeMain.NextStopAsync();
        ClosePackage();
        await EraTW.Next.GEmuera.TitleDemo.DrainAsync();
    }

    private int _transitionNumber;

    private void TraceTransition(string phase)
    {
        if (_traceProjection)
            GD.Print($"ERATW_SESSION_TRANSITION id={_transitionNumber} phase={phase}");
    }

    private async Task<bool> TransitionAsync(bool restart)
    {
        // Repeated UI restart clicks are one operation, not queued resets.
        if (_transitioning || _closing || _failureExitCode != 0) return false;
        await _lifecycle.WaitAsync();
        try
        {
            _transitioning = true;
            ++_transitionNumber;
            TraceTransition(restart ? "restart" : "stop");
            _scroll?.SuspendAi();
            EndTitle();
            ObserveSceneMedia();
            SyncPanelInput();
            RenderChoices(); RenderInput();
            TraceTransition("prepared");
            await StopSessionAsync();
            TraceTransition("stopped");
            if (!restart || _closing) return !restart;
            if (Loader.BinarySelected && !await OpenPackageAsync(_gameRoot)) return false;
            await _nativeMain.NextStartAsync();
            TraceTransition("started");
            return true;
        }
        catch (Exception error)
        {
            TraceTransition("failed");
            _state.Text = "会话切换未完成，请查看诊断信息：" + error.Message;
            if (Loader.BinarySelected) ShowStartupRecovery("session_restart", _state.Text);
            else ShowDiagnostics();
            GD.PushError(error.ToString());
            return false;
        }
        finally
        {
            _transitioning = false;
            try
            {
                SyncPanelInput();
                RenderChoices(); RenderInput();
                TraceTransition("rebound");
            }
            finally
            {
                _lifecycle.Release();
            }
        }
    }

    private Task<bool> RestartAsync() => TransitionAsync(true);
    private Task<bool> StopAsync() => TransitionAsync(false);

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest)
        {
            if (!_closing && !_privacy && _shortcuts != null)
            {
                using var back = new InputEventKey { Keycode = Key.Escape, Pressed = true };
                BackFromPresentation(back);
            }
            return;
        }
        if (what != NotificationWMCloseRequest) return;
        _ = ExitPlayerAsync(_startupRecovery != null ? 2 : 0);
    }

    private async Task QuitAfterBindingsAsync(int code)
    {
        // Godot 4.7 can finish the C# language while finalizers are still
        // dropping transient StyleBox/Tween bindings. Drain only on exit,
        // after producers stop, and let deferred native releases run while
        // the scene tree and its main-thread dispatcher are still alive.
        var tree = GetTree();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await Task.Run(() =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        });
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        // Acknowledging a failed package in the UI must not publish its saves.
        tree.Quit(code == 0 ? _failureExitCode : code);
    }

    private async Task CloseStartupAsync(int code)
    {
        if (_closing || !AllowAuthorExit(code)) return;
        _closing = true;
        if (_workbench != null) await _workbench.ShutdownAsync();
        if (_boot != null) await _boot.ShutdownAsync();
        while (_openingBinary) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await QuitAfterBindingsAsync(code);
    }

    private async Task CloseAsync(int code)
    {
        if (_closing || !AllowAuthorExit(code)) return;
        _closing = true;
        _scroll?.SuspendAi();
        EndTitle();
        ObserveSceneMedia();
        await _lifecycle.WaitAsync();
        _transitioning = true;
        SyncPanelInput();
        try
        {
            // No new preset checks can start while closing. Finish their native
            // image decoding before Godot tears down its runtime.
            await Task.WhenAll(DrainMediaPresetChecksAsync(), _boot.ShutdownAsync(),
                _workbench?.ShutdownAsync() ?? Task.CompletedTask,
                _mediaWindow?.ShutdownAsync() ?? Task.CompletedTask);
            await StopSessionAsync();
            // Quit is deferred until the iteration ends. Stop the owner before
            // releasing its cursor; _ExitTree may safely run afterward.
            SetProcess(false);
            await _backdropWorkingSet.StopAsync();
            _reader?.Dispose();
            _reader = null;
            if ((_test || _control is not null) && code == 0 && _failureExitCode == 0)
            {
                // Exercise the real scene tree after disposal, not just Stop().
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertNative(!EmueraThread.instance.IsSessionActive, "Worker survived shutdown.");
                AssertNative(!IsProcessing() && _reader is null, "Presentation owner survived shutdown.");
                AssertNative(_presentationFailure is null, "Presentation failed during shutdown.");
                GD.Print("ERATW_NATIVE_SHUTDOWN:PASS " +
                    System.Text.Json.JsonSerializer.Serialize(new
                    {
                        nativeStopped = true, processingStopped = true, readerReleased = true
                    }));
            }
            await QuitAfterBindingsAsync(code);
        }
        catch (Exception error)
        {
            _closing = false;
            _state.Text = "退出未完成，原运行时仍需处理：" + error.Message;
            ShowDiagnostics();
            GD.PushError(error.ToString());
            if (_test) GetTree().Quit(3);
        }
        finally { _transitioning = false; _lifecycle.Release(); }
    }
}
