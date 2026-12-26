using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    private sealed class DelayedAuthorHost : IAuthoringWorkbenchHost
    {
        internal readonly TaskCompletionSource<AuthorStory> First = new();
        internal readonly TaskCompletionSource<AuthorProject> Reconnect = new();
        internal readonly AuthorProject Project = new("/fixture", true, ["sample.story"], []);
        internal readonly AuthorStory Story = new("/fixture", "sample.story", "1", "utf-8", "原稿",
            new("ok", [], [], "", "", null));
        private int _connections;
        public bool Connected { get; private set; }
        public Task<AuthorProject> ConnectAsync(string workspace)
        {
            Connected = true;
            return ++_connections == 3 ? Reconnect.Task : Task.FromResult(Project);
        }
        public Task<AuthorStory> OpenAsync(string path) => _connections == 1 ? First.Task : Task.FromResult(Story);
        public Task<AuthorAnalysis> ReviewAsync(AuthorStory original, string text) => Task.FromResult(Story.Analysis);
        public Task<AuthorStory> SaveAsync(AuthorStory original, string text, string proposal) =>
            throw new InvalidOperationException("Cancellation attempted a save.");
        public void Disconnect() => Connected = false;
        public Task DrainAsync() => Task.CompletedTask;
        public void Dispose() => Disconnect();
    }

    private async Task ProbeAuthorCancellation()
    {
        var service = new DelayedAuthorHost();
        var panel = new AuthoringWorkbench { Size = new(1280, 720) };
        AddChild(panel);
        panel.Bind(service, service.Project.Root);
        panel.Activate();
        Button KeyButton(string name) => (Button)panel.FindChild(name, true, false);
        var connect = KeyButton("AuthorConnect");
        var stop = KeyButton("AuthorCancelRead");
        var editor = (CodeEdit)panel.FindChild("AuthorEditor", true, false);
        async Task Cancel()
        {
            await Frame();
            Require(stop.IsVisibleInTree() && connect.Disabled, "Blocked read has no cancel control");
            stop.GrabFocus();
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = Key.Enter, Pressed = down };
                GetViewport().PushInput(key, true);
            }
            await Frame();
            Require(!service.Connected && !stop.Visible && connect.HasFocus(), "Cancel failed to detach and return focus");
        }
        connect.EmitSignal(BaseButton.SignalName.Pressed);
        await Cancel();
        connect.EmitSignal(BaseButton.SignalName.Pressed);
        service.First.SetResult(service.Story with { Text = "迟到的回复" });
        await Frame();
        Require(editor.Editable && editor.Text == "原稿", "A stale read replaced the new project");
        editor.InsertTextAtCaret("改");
        editor.EmitSignal(TextEdit.SignalName.TextChanged);
        string draft = editor.Text;
        connect.EmitSignal(BaseButton.SignalName.Pressed);
        await Cancel();
        service.Reconnect.SetResult(service.Project);
        await Frame();
        Require(!editor.Editable && panel.HasDraft && editor.Text == draft && editor.HasUndo(),
            "Cancelled reconnect lost the draft or enabled a stale service");
        connect.EmitSignal(BaseButton.SignalName.Pressed);
        Require(editor.Editable && panel.HasDraft && editor.Text == draft, "Retry did not preserve the draft");
        panel.QueueFree();
        await Frame();
        GD.Print("ERATW_AUTHOR_CANCEL:PASS delayedRead=true delayedConnect=true undo=true retry=true");
    }
}
