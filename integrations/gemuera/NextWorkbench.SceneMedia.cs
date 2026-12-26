#nullable enable
using System;
using Godot;
using EraTW.Next.GEmuera;

public partial class NextWorkbench
{
    private IPresentationSettings _preferences = null!;
    private SceneMediaSession? _sceneMedia;
    private SceneMediaWindow? _mediaWindow;
    private (Guid Session, long Revision)? _sceneObservation;
    private bool _privacy;

    private void BuildSceneMedia()
    {
        var settings = new PresentationSettings(ProjectSettings.GlobalizePath(PlayerSettingPath("next-frontend.json")));
        settings.SaveFailed += error => GD.PushWarning("显示偏好仅应用到本次会话 · " + error);
        _preferences = settings;
        string root = System.Environment.GetEnvironmentVariable("ERATW_SCENE_MEDIA") ??
            ProjectSettings.GlobalizePath("user://media/snake");
        var window = _mediaWindow = new SceneMediaWindow { ZIndex = 29 };
        AddChild(window);
        window.PlaybackFailed += error => GD.PushWarning("场景媒体不可用 · " + error);
        _sceneMedia = new SceneMediaSession(window, SnakeMediaCatalog.Load(root), _preferences);
        TreeExiting += _sceneMedia.Dispose;
    }

    private void ObserveSceneMedia()
    {
        if (_sceneMedia == null) return;
        _sceneMedia.SetVisible(!_privacy && !ReadingHistory && !EditingPalette && !_checkpointPanel.Visible &&
            !MediaPanelOpen && !Exploring);
        var frame = NextBridge.Latest;
        if (_transitioning || _closing || _presentationFailure != null || frame is null or { Ended: true }
            or { Error: not null } or { AtBuiltInTitle: true } || frame.LoadEpoch != _shown?.LoadEpoch ||
            frame.SessionId != _shown.SessionId || frame.Revision != _shown.Revision ||
            frame.Revision == _submittedRevision)
        {
            if (_sceneObservation != null) _sceneMedia.Invalidate();
            _sceneObservation = null;
            return;
        }
        if (_sceneObservation == (frame.SessionId, frame.Revision)) return;
        _sceneObservation = (frame.SessionId, frame.Revision);
        _sceneMedia.Observe(new MediaBoundary(frame.SessionId, frame.Revision, frame.RequestId, frame.LoadEpoch,
            frame.ContentEpoch, frame.SourceFile, frame.FunctionName, frame.TimeoutMs > 0), frame.SceneMediaKeys);
    }

    private bool ToggleScenePrivacy(InputEvent input)
    {
        if (input is not InputEventKey { Keycode: Key.F10 } key) return false;
        if (key.Pressed && !key.Echo)
        {
            _privacy = !_privacy;
            ObserveSceneMedia();
            RenderCharacterArt();
        }
        GetViewport().SetInputAsHandled();
        return true;
    }
}
