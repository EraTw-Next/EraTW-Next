#nullable enable
using EraTW.Next.GEmuera;

public partial class EmueraContent
{
    public override void _EnterTree()
    {
        ChildEnteredTree += RouteNextMusic;
        TreeExiting += UnrouteNextMusic;
    }

    private void UnrouteNextMusic()
    {
        ChildEnteredTree -= RouteNextMusic;
        TreeExiting -= UnrouteNextMusic;
    }

    private void RouteNextMusic(Godot.Node child)
    {
        if (ReferenceEquals(child, bgmPlayer) && Godot.AudioServer.GetBusIndex(PresentationBuses.Music) >= 0)
            bgmPlayer.Bus = PresentationBuses.Music;
    }

    // The actual native button callback passes the displayed generation. A stale
    // button is not converted to an empty input that advances another WAIT.
    private bool NextTrySubmitButton(string value, long generation, bool skip, int mouseButton)
    {
        if (!NextBridge.Enabled) return false;
        if (ReferenceEquals(instance, this))
            EmueraThread.instance.TrySubmitNextButton(value, generation, skip, mouseButton);
        return true;
    }

    internal void TestNextNativeButton(string value, long generation) => OnButtonPressed(value, generation);
}
