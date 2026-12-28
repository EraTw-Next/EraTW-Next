#nullable enable
using Godot;

// Channel operations are queued by GenericUtils on the main thread. Their
// implementation is shared with the pinned runtime, without a console view.
internal sealed partial class ModernGameAudio : Node
{
    internal static ModernGameAudio? Current { get; private set; }
    public override void _EnterTree() => Current = this;
    public override void _Process(double delta)
    {
        ProcessPendingBgmLoad();
        PublishAudioPlaybackPositions();
        ProcessAudioStreamCacheCleanup();
    }
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationPaused) SetApplicationPaused(true);
        if (what == NotificationApplicationResumed) SetApplicationPaused(false);
    }
    internal void Reset() => ClearSessionAudioState();
    public override void _ExitTree()
    {
        if (ReferenceEquals(Current, this)) Current = null;
        Reset();
    }
}
