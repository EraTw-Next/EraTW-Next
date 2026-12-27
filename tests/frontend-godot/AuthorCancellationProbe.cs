using EraTW.Next.GEmuera;
using Godot;

public partial class FrontendProbe
{
    private sealed class DelayedAuthorHost : IAuthoringWorkbenchHost
    {
        internal readonly TaskCompletionSource<AuthorStory> First = new();
        internal readonly TaskCompletionSource<AuthorProject> Reconnect = new();
        internal readonly AuthorProject Project = new("/fixture", true, ["sample.story", "second.story"], []);
        internal AuthorStory Story = new("/fixture", "sample.story", "1", "utf-8", "原稿",
            new("ok", [], [], "", "", null));
        internal readonly TaskCompletionSource<AuthorStory> Conflict = new(), Saved = new();
        internal TaskCompletionSource<AuthorStory>? Disk;
        internal int Reads;
        internal TaskCompletionSource<AuthorAnalysis>? PendingReview;
        internal string? Reviewing;
        internal int Writes, Conflicts;
        internal string? Submitted;
        private int _connections;
        public bool Connected { get; private set; }
        public Task<AuthorProject> ConnectAsync(string workspace)
        {
            Connected = true;
            return ++_connections == 3 ? Reconnect.Task : Task.FromResult(Project);
        }
        public Task<AuthorStory> OpenAsync(string path)
        {
            Reads++;
            return _connections == 1 ? First.Task : Disk?.Task ?? Task.FromResult(Story);
        }
        public Task<AuthorAnalysis> ReviewAsync(AuthorStory original, string text)
        {
            if (original != Story) throw new AuthorRevisionConflictException();
            Reviewing = text;
            return PendingReview?.Task ?? Task.FromResult(Story.Analysis with { Proposal = "checked", Diff = "+" + text });
        }
        public Task<AuthorStory> SaveAsync(AuthorStory original, string text, string proposal)
        {
            if (Conflicts == 0)
            {
                Conflicts++;
                Story = Story with { Revision = "external", Text = "外部修改" };
                PendingReview = null;
                return Conflict.Task;
            }
            Writes++;
            Submitted = proposal == "checked" && original == Story ? text : null;
            return Saved.Task;
        }
        public void Disconnect() => Connected = false;
        public Task DrainAsync() => Task.CompletedTask;
        public void Dispose() => Disconnect();
    }

    private async Task ProbeAuthorReadFocus(bool moveAway, bool readOnly = false)
    {
        var host = new DelayedAuthorHost();
        var workbench = new AuthoringWorkbench(() => false) { Size = new(1280, 720) };
        AddChild(workbench);
        workbench.Bind(host, host.Project.Root);
        workbench.Activate();
        Button Find(string name) => (Button)workbench.FindChild(name, true, false);
        Find("AuthorConnect").EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        workbench.RequestClose();
        Require(!workbench.Visible, "Reading blocked leaving the author workspace");
        workbench.Activate();
        var cancel = Find("AuthorCancelRead");
        var close = Find("AuthorClose");
        var editor = (CodeEdit)workbench.FindChild("AuthorEditor", true, false);
        Require(cancel.HasFocus(), "Returning to a pending read lost its cancel action");
        if (moveAway) close.GrabFocus();
        host.First.SetResult(host.Story);
        await Frame();
        Require(!cancel.Visible && editor.Editable && host.Writes == 0 &&
            (moveAway ? close.HasFocus() : editor.HasFocus()), "Completed read lost or stole workspace focus");
        // A dirty reconnect has its own completion path. The second
        // connection is immediate, the third waits for Reconnect.
        Find("AuthorConnect").EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        editor.InsertTextAtCaret("改");
        editor.EmitSignal(TextEdit.SignalName.TextChanged);
        var draft = editor.Text;
        int caret = editor.GetCaretColumn();
        Find("AuthorConnect").EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        workbench.RequestClose();
        workbench.Activate();
        Require(cancel.HasFocus() && workbench.HasDraft, "Pending draft reconnect lost cancel");
        void Tap(Key code, bool ctrl = false)
        {
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = code, Pressed = down, CtrlPressed = ctrl };
                GetViewport().PushInput(key, true);
            }
        }
        if (moveAway)
        {
            Tap(Key.Tab);
            await Frame();
            Require(close.HasFocus(), "Tab did not reach return during draft reconnect");
        }
        if (readOnly) host.Story = host.Story with { Revision = "C", Text = "磁盘版本 C" };
        host.Reconnect.SetResult(host.Project with { Writable = !readOnly });
        await Frame();
        if (readOnly)
        {
            var save = Find("AuthorSave");
            var review = (TextEdit)workbench.FindChild("AuthorReview", true, false);
            Require(!editor.Editable && !save.Disabled && save.Text == "核对磁盘",
                "Read-only conflict cannot inspect the current revision");
            Tap(Key.S, true);
            await Frame();
            Require(review.IsVisibleInTree() && review.Text.Contains(host.Story.Text) && host.Writes == 0,
                "Read-only comparison did not show the current disk text");
            workbench.RequestClose();
            Require(editor.HasFocus() && !save.Disabled && editor.Text == draft && editor.HasUndo() &&
                editor.GetCaretColumn() == caret, "Cancelling a read-only comparison changed the draft");
            Tap(Key.S, true);
            await Frame();
            Find("AuthorConfirm").GrabFocus();
            Tap(Key.Enter);
            await Frame();
            Tap(Key.S, true);
            await Frame();
            var status = (Label)workbench.FindChild("AuthorStatus", true, false);
            Require(!editor.Editable && save.Disabled && !review.IsVisibleInTree() && status.Text.Contains("只读") &&
                host.Reviewing == null && host.Conflicts == 0 && host.Writes == 0,
                "Read-only comparison offered a write or requested a proposal");
        }
        else Require(editor.Editable && (moveAway ? close.HasFocus() : editor.HasFocus()),
            $"Draft reconnect moved focus to {GetViewport().GuiGetFocusOwner()?.Name}");
        if (moveAway) Tap(Key.Enter);
        else workbench.RequestClose();
        await Frame();
        Require(!workbench.Visible && workbench.HasDraft && editor.Text == draft && editor.HasUndo() &&
            editor.GetCaretColumn() == caret && host.Writes == 0, "Leaving after reconnect mutated the draft");
        workbench.QueueFree();
        await Frame();
    }

    private async Task ProbeAuthorCancellation()
    {
        await ProbeAuthorReadFocus(false);
        await ProbeAuthorReadFocus(true);
        await ProbeAuthorReadFocus(false, readOnly: true);
        var service = new DelayedAuthorHost();
        bool composing = false;
        bool composingField = false;
        var panel = new AuthoringWorkbench(() => composing, _ => composingField) { Size = new(1280, 720) };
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
        var files = (Tree)panel.FindChild("AuthorFiles", true, false);
        var search = (LineEdit)panel.FindChild("AuthorFilter", true, false);
        var inspector = (TabContainer)panel.FindChild("AuthorInspector", true, false);
        int initialTab = inspector.CurrentTab;
        search.GrabFocus();
        void FieldKey(Key code)
        {
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = code, Pressed = down, CtrlPressed = code != Key.Tab };
                GetViewport().PushInput(key, true);
            }
        }
        composingField = true;
        foreach (var code in new[] { Key.Tab, Key.Key2, Key.O })
        {
            FieldKey(code);
            Require(search.HasFocus() && inspector.CurrentTab == initialTab && !panel.HasDraft &&
                !panel.GetChildren().OfType<FileDialog>().Any(dialog => dialog.Visible),
                "A workspace shortcut interrupted filter composition.");
        }
        composingField = false;
        FieldKey(Key.Tab);
        Require(files.HasFocus() && !editor.HasUndo() && !panel.HasDraft, "Unexpected initial author focus or draft");
        foreach (var (down, echo) in new[] { (true, false), (true, true), (true, true), (false, false) })
        {
            using var tab = new InputEventKey { Keycode = Key.Tab, Pressed = down, Echo = echo };
            GetViewport().PushInput(tab, true);
        }
        await Frame();
        Require(editor.HasFocus() && editor.Text == "原稿" && !editor.HasUndo() && !panel.HasDraft,
            "Held Tab changed the document or skipped the editor");
        composing = true;
        panel.RequestClose();
        panel.ConfirmExit(() => throw new InvalidOperationException("Composition was discarded."));
        Require(panel.HasDraft && panel.IsVisibleInTree() && editor.HasFocus() &&
            !KeyButton("AuthorConfirm").IsVisibleInTree(), "Uncommitted composition was treated as a clean exit");
        composing = false;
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
        Require(files.IsVisibleInTree(), "Reconnected project lost its files.");
        panel.Hide();
        service.Disconnect();
        panel.Show();
        files.GrabFocus();
        await Frame();
        await Frame();
        Require(!files.Visible && files.GetRoot().GetChildCount() == 0 && connect.HasFocus(),
            "A disconnected project left stale files or lost focus.");
        Require(!editor.Editable && panel.HasDraft && editor.Text == draft && editor.HasUndo() && service.Writes == 0,
            "A concealed disconnect changed the draft.");
        var projectPath = (LineEdit)panel.FindChild("AuthorProject", true, false);
        projectPath.Text = service.Project.Root + "/";
        projectPath.EmitSignal(LineEdit.SignalName.TextSubmitted, projectPath.Text);
        await Frame();
        Require(projectPath.Text == service.Project.Root && panel.HasDraft &&
            files.IsVisibleInTree() && editor.Editable && editor.Text == draft && editor.HasUndo() &&
            service.Writes == 0, "Reconnect did not restore files and the unmodified draft.");
        service.Disconnect();
        await Frame();
        await Frame();
        projectPath.Text = "/abandoned";
        Shortcut(Key.O);
        await Frame();
        var reconnect = panel.GetChildren().OfType<FileDialog>().Single(dialog => dialog.Visible);
        reconnect.Hide();
        reconnect.EmitSignal(FileDialog.SignalName.DirSelected, service.Project.Root);
        await Frame();
        Require(service.Connected && projectPath.Text == service.Project.Root && panel.HasDraft &&
            files.IsVisibleInTree() && editor.Editable && editor.Text == draft && editor.HasUndo() &&
            service.Writes == 0, "Re-selecting the offline project did not reconnect its unmodified draft.");
        var filter = (LineEdit)panel.FindChild("AuthorFilter", true, false);
        filter.Text = "second";
        filter.EmitSignal(LineEdit.SignalName.TextChanged, filter.Text);
        var second = files.GetRoot().GetChildren().Single();
        for (int attempt = 0; attempt < 2; attempt++)
        {
            second.Select(0);
            await Frame();
            Require(KeyButton("AuthorConfirm").IsVisibleInTree(), "Filtered sibling skipped draft confirmation");
            KeyButton("AuthorCancel").EmitSignal(BaseButton.SignalName.Pressed);
            await Frame();
            Require(files.GetSelected() == null && filter.Text == "second" && editor.HasFocus() &&
                editor.Text == draft && editor.HasUndo() && panel.HasDraft && service.Writes == 0,
                "Cancelled switch highlighted an unopened sibling or changed the draft");
        }
        filter.Text = "";
        filter.EmitSignal(LineEdit.SignalName.TextChanged, filter.Text);
        Require(files.GetSelected()?.GetText(0) == "sample.story", "Clearing filter lost the open story");
        var save = KeyButton("AuthorSave");
        var confirm = KeyButton("AuthorConfirm");
        editor.GrabFocus();
        composing = true;
        using (var shortcut = new InputEventKey { Keycode = Key.S, CtrlPressed = true, Pressed = true })
            GetViewport().PushInput(shortcut, true);
        save.EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        await Frame();
        Require(!confirm.IsVisibleInTree() && editor.HasFocus() && service.Writes == 0,
            "Save reviewed an incomplete composition");
        composing = false;
        service.PendingReview = new();
        editor.InsertTextAtCaret("稿");
        draft = editor.Text;
        void Shortcut(Key code)
        {
            foreach (bool down in new[] { true, false })
            {
                using var key = new InputEventKey { Keycode = code, CtrlPressed = code != Key.Enter, Pressed = down };
                GetViewport().PushInput(key, true);
            }
        }
        Shortcut(Key.S);
        await Frame();
        await Frame();
        Require(service.Reviewing == draft && !confirm.IsVisibleInTree(), "Save did not await draft review");
        panel.Hide();
        service.PendingReview.SetResult(service.Story.Analysis with { Proposal = "checked", Diff = "+" + draft });
        await Frame();
        panel.Show();
        Require(!confirm.IsVisibleInTree(), "A concealed review opened a confirmation before restoration");
        panel.FocusWorkspace();
        await Frame();
        await Frame();
        Require(confirm.IsVisibleInTree() && KeyButton("AuthorCancel").HasFocus() &&
            service.Writes == 0 && service.Conflicts == 0, "Restoring a reviewed draft lost its cancel-first prompt");
        panel.RequestClose();
        await Frame();
        Require(!confirm.IsVisibleInTree() && panel.Visible && editor.HasFocus() && editor.HasUndo() &&
            editor.Text == draft && service.Writes == 0 && service.Conflicts == 0, "Restored review repeated or wrote a draft");
        service.PendingReview = new();
        editor.InsertTextAtCaret("件");
        draft = editor.Text;
        Shortcut(Key.S);
        await Frame();
        await Frame();
        Require(service.Reviewing == draft && !confirm.IsVisibleInTree(), "Second draft skipped review");
        Shortcut(Key.O);
        await Frame();
        var picker = panel.GetChildren().OfType<FileDialog>().Single();
        Require(picker.Visible, "Project picker did not open during review");
        service.PendingReview.SetResult(service.Story.Analysis with { Proposal = "checked", Diff = "+" + draft });
        await Frame();
        Require(picker.Visible && !confirm.IsVisibleInTree() && service.Writes == 0, "Review prompted behind picker");
        panel.CancelPicker();
        Shortcut(Key.O);
        var fresh = panel.GetChildren().OfType<FileDialog>().Single(dialog => dialog.Visible);
        picker.EmitSignal(FileDialog.SignalName.DirSelected, "/cancelled");
        Require(fresh.Visible && !confirm.IsVisibleInTree() && editor.Text == draft && service.Writes == 0,
            "A retired directory picker triggered a project switch");
        picker = fresh;
        picker.Hide();
        var caret = (editor.GetCaretLine(), editor.GetCaretColumn());
        picker.EmitSignal(FileDialog.SignalName.DirSelected, service.Project.Root);
        await Frame();
        Require(!confirm.IsVisibleInTree() && editor.Text == draft && editor.HasUndo() && editor.HasFocus() &&
            (editor.GetCaretLine(), editor.GetCaretColumn()) == caret && service.Writes == 0,
            "Choosing the active directory asked to discard the current draft or lost the editor");
        Shortcut(Key.O);
        await Frame();
        picker = panel.GetChildren().OfType<FileDialog>().Single();
        Require(picker.Visible, "Cannot switch after choosing active directory");
        picker.Hide();
        picker.EmitSignal(FileDialog.SignalName.DirSelected, "/other");
        await Frame();
        Require(confirm.IsVisibleInTree() && confirm.Text == "放弃修改", "Directory selection lost draft guard");
        KeyButton("AuthorCancel").EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        Require(editor.Text == draft && editor.HasUndo() && editor.HasFocus() && service.Writes == 0,
            "Cancelled directory change lost draft or focus");
        save.EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        await Frame();
        Require(confirm.IsVisibleInTree() && service.Writes == 0, "Save skipped review");
        void Approve()
        {
            confirm.GrabFocus();
            Shortcut(Key.Enter);
        }
        Approve();
        await Frame();
        void SelectSibling()
        {
            files.GetRoot().GetChildren().Single(item => item.GetText(0) == "second.story").Select(0);
        }
        int reads = service.Reads;
        Require(panel.Saving, "Delayed save did not begin");
        SelectSibling();
        await Frame();
        Require(files.GetSelected()?.GetText(0) == "sample.story" && service.Reads == reads,
            "A pending save highlighted or opened a sibling");
        service.Conflict.SetException(new AuthorRevisionConflictException());
        await Frame();
        Require(files.GetSelected()?.GetText(0) == "sample.story" && service.Conflicts == 1 && service.Writes == 0 && save.Text == "核对磁盘" &&
            editor.Text == draft && editor.HasUndo() && editor.Editable, "Conflict lost the editable draft");
        panel.Suspend();
        panel.Activate();
        await Frame();
        Require(files.GetSelected()?.GetText(0) == "sample.story" && editor.HasFocus() && editor.Text == draft &&
            editor.HasUndo() && service.Reads == reads, "Reopening a conflicted draft lost selection or focus");
        while (editor.HasUndo()) editor.Undo();
        await Frame();
        Require(editor.Text == "原稿" && panel.HasDraft && editor.HasRedo(), "Undo bypassed conflict protection");
        connect.EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        Require(editor.Text == "原稿" && panel.HasDraft && editor.HasRedo() && save.Text == "核对磁盘",
            "Reconnect replaced unresolved draft or lost redo");
        panel.ConfirmExit(() => throw new InvalidOperationException("Conflict exited without approval"));
        Require(confirm.IsVisibleInTree() && confirm.Text == "放弃并退出", "Conflict skipped exit guard");
        KeyButton("AuthorCancel").EmitSignal(BaseButton.SignalName.Pressed);
        while (editor.HasRedo()) editor.Redo();
        await Frame();
        Require(editor.Text == draft && editor.HasUndo() && service.Writes == 0, "Conflict lost redo");
        service.Disk = new();
        reads = service.Reads;
        Shortcut(Key.S);
        await Frame();
        SelectSibling();
        service.Disk.SetException(new IOException("disk unavailable"));
        service.Disk = null;
        await Frame();
        Require(files.GetSelected()?.GetText(0) == "sample.story" && service.Reads == reads + 1 &&
            editor.Text == draft && editor.HasUndo() && editor.Editable && service.Writes == 0,
            "Disk read failure switched the active file or lost the draft");
        Shortcut(Key.S);
        await Frame();
        Require(confirm.IsVisibleInTree() && confirm.Text == "用此版本比较", "Conflict reused old proposal");
        KeyButton("AuthorCancel").EmitSignal(BaseButton.SignalName.Pressed);
        await Frame();
        Shortcut(Key.S);
        await Frame();
        Require(confirm.Text == "用此版本比较" && service.Writes == 0, "Cancel silently accepted new baseline");
        service.Reviewing = null;
        Approve();
        await Frame();
        await Frame();
        Require(service.Reviewing == draft && editor.HasUndo() && service.Writes == 0 &&
            !confirm.IsVisibleInTree(), "Comparison skipped fresh review or submitted directly");
        Shortcut(Key.S);
        await Frame();
        Require(confirm.IsVisibleInTree() && confirm.Text == "确认保存" && service.Writes == 0,
            "Fresh proposal needs separate approval");
        Approve();
        await Frame();
        Require(panel.Saving && !stop.Visible && save.Disabled && !editor.Editable &&
            service.Writes == 1 && service.Submitted == draft, "Confirmed write was cancellable or changed");
        panel.RequestClose();
        Require(panel.IsVisibleInTree() && service.Connected, "Close interrupted a pending save");
        panel.Suspend();
        panel.Activate();
        Require(panel.Saving && !stop.Visible && !editor.Editable, "Reopening exposed cancellation during save");
        service.Saved.SetResult(service.Story with { Revision = "2", Text = draft });
        await Frame();
        Require(!panel.Saving && !panel.HasDraft && editor.Editable && editor.Text == draft &&
            service.Writes == 1, "Save receipt did not settle exactly once");
        panel.QueueFree();
        await Frame();
        GD.Print("ERATW_AUTHOR_CANCEL:PASS delayedRead=true delayedConnect=true undo=true retry=true protectedWrite=true compositionGuard=true");
    }
}
