#nullable enable
using System;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private IPresentationSettings _preferences = null!;
    private SceneMediaSession? _sceneMedia;
    private bool _awaitingSceneSource;
    private string _sceneSource = "默认目录";
    private SceneMediaWindow? _mediaWindow;
    private (Guid Session, long Revision)? _sceneObservation;
    private bool _privacy;
    private Guid? _warnedSceneSession;

    private IWindowMediaPlayer<SnakeMedia> MountSceneMediaWindow()
    {
        var window = _mediaWindow = new SceneMediaWindow { ZIndex = 29 };
        window.SetSafeArea(default);
        _modernSlots.Media.AddChild(window);
        window.GetNode<Button>("Close").Pressed += FloatingClosed;
        window.FocusLostOnFailure += () =>
        {
            if (FloatingAllowed && _shown is { Ended: false, Error: null } shown &&
                shown.Revision != _submittedRevision && NextBridge.Latest?.SameInput(shown) == true)
                LeaveFloating();
        };
        window.PlaybackFailed += error =>
        {
            GD.PushWarning("场景媒体不可用 · " + error);
            if (!FloatingAllowed || _privacy || _closing || _scroll is not { Visible: true } view ||
                _shown is not { } shown || NextBridge.Latest?.SameInput(shown) != true ||
                _warnedSceneSession == shown.SessionId) return;
            _warnedSceneSession = shown.SessionId;
            view.ShowBetaMessage("场景媒体未播放，请检查素材和解码设置。");
        };
        return window;
    }

    private void BuildSceneMedia()
    {
        var choice = SnakeMediaCatalog.ChooseRoot(System.Environment.GetEnvironmentVariable("ERATW_SCENE_MEDIA"),
            ProjectSettings.GlobalizePath("user://media/snake"));
        _sceneSource = choice.Source;
        _awaitingSceneSource = true;
        string? archive = _referenceMedia == null ? null : _referenceMedia.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)
            ? _referenceMedia : System.IO.Path.Combine(_referenceMedia, "resources.pak");
        _sceneMedia = new SceneMediaSession(_modernSlots.Movie(), token => SnakeMediaCatalog.Load(choice.Root, archive, token), _preferences);
        TreeExiting += _sceneMedia.Dispose;
    }

    // The scene player can replace a decorative sprite wait. Pointer surfaces,
    // prompts with commands and unrecognised mixed artwork stay with the host.
    private bool MediaOnlyWait(NativeFrame frame)
    {
        if (NextBridge.Latest is not { Primitive: null, ButtonSurface: null, Choices.Length: 0, TrialTextInputComplete: true,
            SceneMediaKeys: { Length: > 0 } keys } live || !live.SameInput(frame))
            return false;
        bool animation = frame.FunctionName == "PRINT_IMAGE_ANIMATION" && frame.TimeoutMs > 0;
        return (animation || frame.InputType is "EnterKey" or "AnyKey") && _sceneMedia?.Covers(keys, animation) == true;
    }

    private void ObserveSceneMedia()
    {
        if (_sceneMedia == null) return;
        if (_awaitingSceneSource && _sceneMedia.ScanComplete)
        {
            _awaitingSceneSource = false;
            _drawer.RefreshAudioPage();
        }
        _sceneMedia.SetVisible(FloatingAllowed);
        var frame = NextBridge.Latest;
        if (_transitioning || _closing || _presentationFailure != null || frame is null or { Ended: true }
            or { Error: not null } or { AtBuiltInTitle: true } or { AtScriptedTitle: true } ||
            frame.LoadEpoch != _shown?.LoadEpoch ||
            frame.SessionId != _shown.SessionId || frame.Revision == _submittedRevision)
        {
            EndSceneMedia();
            return;
        }
        if (_sceneObservation == (frame.SessionId, frame.Revision)) return;
        var boundary = new MediaBoundary(frame.SessionId, frame.Revision, frame.RequestId, frame.LoadEpoch,
            frame.ContentEpoch, frame.SourceFile, frame.FunctionName, frame.TimeoutMs > 0);
        if (frame.Revision != _shown.Revision)
        {
            if (_sceneObservation != null && !_sceneMedia.ContinuesAnimation(boundary, frame.SceneMediaKeys))
                EndSceneMedia();
            return;
        }
        if (_sceneMedia.Observe(boundary, frame.SceneMediaKeys))
            _sceneObservation = (frame.SessionId, frame.Revision);
    }

    private void EndSceneMedia()
    {
        if (_sceneObservation != null) _sceneMedia?.Invalidate();
        _sceneObservation = null;
    }
}
