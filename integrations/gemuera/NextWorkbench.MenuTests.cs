#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private static T UiControl<T>(Node scene, string name) where T : Control =>
        (T)(scene.FindChild(name, true, false) ?? throw new InvalidOperationException($"Missing {name}"));

    private async Task TestMenusUiAsync(NativeFrame title)
    {
        var open = UiControl<Button>(_boot, "TitleMore");
        open.GrabFocus();
        TapShortcut(Key.Space);
        await WaitForLayout(4);
        AssertNative(_tools.Visible && _overlays.Top == UiLayer.Tools, "System did not open");
        var quit = UiControl<Button>(_tools, "SystemExit");
        var saves = UiControl<Button>(_tools, "SystemSaves");
        AssertNative(saves.Disabled && !string.IsNullOrWhiteSpace(saves.TooltipText), "Disabled without reason");
        foreach (var size in UiSizes)
        {
            await UiResize(size);
            await UiShot($"system-{size.X}", UiLeaves(_tools));
        }
        await UiResize(UiSizes[0]);
        TapShortcut(Key.Right);
        AssertNative(FocusOwner == UiControl<Button>(_tools, "SystemMute"), "System arrow navigation");
        TapShortcut(Key.Tab);
        AssertNative(quit.HasFocus(), "Tab stopped at a disabled option");
        TapShortcut(Key.Enter);
        await WaitForLayout(4);
        var cancel = UiControl<Button>(_confirm, "SheetBack");
        AssertNative(_confirm.Visible && cancel.HasFocus() && _overlays.Top == UiLayer.Confirmation,
            "Confirmation must begin on cancel");
        await UiShot("confirm-1280", UiLeaves(_confirm));
        TapShortcut(Key.F10);
        await WaitForLayout(2);
        AssertNative(!cancel.IsVisibleInTree() && !quit.IsVisibleInTree() && AudioServer.IsBusMute(0),
            "Privacy leaked a system sheet");
        TapShortcut(Key.F10);
        await WaitForLayout(3);
        AssertNative(cancel.HasFocus() && quit.IsVisibleInTree(), "Confirmation focus was lost");
        TapShortcut(Key.Escape);
        await WaitForLayout(2);
        AssertNative(_tools.Visible && !_confirm.Visible && quit.HasFocus(), "Back skipped system");
        TapShortcut(Key.Escape);
        await WaitForLayout(2);
        AssertNative(!SheetOpen && open.HasFocus() && NextBridge.Latest?.SameInput(title) == true,
            "Back reached the engine or lost title focus");
        GD.Print("ERATW_SHEETS:PASS arrows=true tab=true enter=true space=true cancel=true privacy=true wait=true");
    }

    private async Task TestAuthorFocusAsync(NativeFrame waiting)
    {
        var origin = UiControl<Button>(_scroll!, "ScrollAuthor");
        origin.GrabFocus();
        origin.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout();
        AssertNative(AuthorOpen && _overlays.Top == UiLayer.Authoring, "Author tab did not open.");
        var panel = _workbench!;
        var path = UiControl<LineEdit>(panel, "AuthorProject");
        var editor = UiControl<CodeEdit>(panel, "AuthorEditor");
        var status = UiControl<Label>(panel, "AuthorStatus");
        UiControl<Button>(panel, "AuthorConnect").EmitSignal(BaseButton.SignalName.Pressed);
        var stop = UiControl<Button>(panel, "AuthorCancelRead");
        stop.GrabFocus();
        AssertNative(stop.HasFocus(), "Pending connection did not expose cancellation.");
        TapShortcut(Key.F10);
        AssertNative(_privacy && !panel.IsVisibleInTree(), "Connection progress leaked under privacy.");
        await UiWait(() => editor.Editable || status.Text.Contains("失败"), "Author connection timed out.", 15);
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(!_privacy && !stop.Visible && editor.HasFocus() && !panel.HasDraft &&
            NextBridge.Latest?.SameInput(waiting) == true && NextBridge.Latest.Receipt == waiting.Receipt,
            "A completed hidden read restored a retired button or changed the live wait.");
        AssertNative(editor.Editable && !path.Editable && path.Text.Length > 0, "Author connection: " + status.Text);
        var document = editor.Text;
        path.GrabFocus();
        AssertNative(path.HasFocus(), "Read-only project path cannot be selected.");
        TapShortcut(Key.F10, ctrl: true);
        AssertNative(_privacy && !panel.IsVisibleInTree(), "Author tab leaked during privacy.");
        TapShortcut(Key.F10);
        await WaitForLayout();
        AssertNative(path.HasFocus() && !path.Editable && _overlays.Top == UiLayer.Authoring &&
            editor.Text == document && !panel.HasDraft, "Lost project focus or changed document.");
        TapShortcut(Key.Tab);
        AssertNative(UiControl<Button>(panel, "AuthorBrowse").HasFocus(), "Path Tab skipped browse.");
        var browse = UiControl<Button>(panel, "AuthorBrowse");
        browse.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout(4);
        var picker = panel.FindChildren("*", "FileDialog", true, false).OfType<FileDialog>().Single();
        AssertNative(picker.Visible && picker.HasNode("PresentationGuard"), "Project picker skipped shortcut protection.");
        using (var down = new InputEventKey { Keycode = Key.F10, CtrlPressed = true, Pressed = true })
            picker.PushInput(down, true);
        SendShortcut(Key.F10, false);
        await WaitForLayout();
        AssertNative(_privacy && !IsInstanceValid(picker) && !panel.IsVisibleInTree() && AudioServer.IsBusMute(0),
            "Author project picker escaped privacy.");
        TapShortcut(Key.F10);
        await WaitForLayout(3);
        AssertNative(!_privacy && !IsInstanceValid(picker) && browse.HasFocus() && editor.Text == document &&
            !panel.HasDraft, $"Project picker lost return focus: {FocusOwner?.Name}");
        AssertPendingScroll(waiting);
        var disconnect = UiControl<Button>(panel, "AuthorDisconnect");
        var approve = UiControl<Button>(panel, "AuthorConfirm");
        editor.SetCaretLine(0);
        editor.SetCaretColumn(0);
        editor.InsertTextAtCaret("\n");
        editor.EmitSignal(TextEdit.SignalName.TextChanged);
        editor.SetCaretLine(1);
        editor.SetCaretColumn(2);
        string active = path.Text;
        var connect = UiControl<Button>(panel, "AuthorConnect");
        foreach (string candidate in new[] { active + "-missing", active + "-broken" })
        {
            browse.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForLayout(3);
            picker = panel.FindChildren("*", "FileDialog", true, false).OfType<FileDialog>().Single();
            AssertNative(picker.Visible, "Changing projects requires a fresh picker");
            picker.EmitSignal(FileDialog.SignalName.DirSelected, candidate);
            await WaitForLayout();
            AssertNative(approve.IsVisibleInTree(), "Project switch bypassed draft review.");
            PhysicalClick(approve);
            await UiWait(() => !connect.Disabled && !approve.IsVisibleInTree(), "Project switch hung.", 15);
            AssertNative(path.Text == active && panel.HasDraft && !editor.Editable && editor.HasUndo() &&
                editor.Text == "\n" + document && editor.GetCaretLine() == 1 && editor.GetCaretColumn() == 2,
                $"Switch recovery: original={path.Text == active} draft={panel.HasDraft} editable={editor.Editable} " +
                $"undo={editor.HasUndo()} caret={editor.GetCaretLine()}/{editor.GetCaretColumn()}");
            AssertPendingScroll(waiting);
            TapShortcut(Key.Escape);
            await WaitForLayout();
            origin.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForLayout();
            connect.EmitSignal(BaseButton.SignalName.Pressed);
            await UiWait(() => !connect.Disabled, "Draft reconnect timed out.", 15);
            AssertNative(editor.Editable && editor.HasUndo() && editor.Text == "\n" + document &&
                panel.HasDraft && path.Text == active, "Reconnecting replaced the retained draft.");
        }
        editor.Undo();
        AssertNative(editor.Text == document && !panel.HasDraft, "Undo failed after project switch.");
        editor.Redo();
        AssertNative(panel.HasDraft, "Redo failed after project switch.");
        editor.SetCaretLine(1);
        editor.SetCaretColumn(2);
        disconnect.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout();
        AssertNative(approve.IsVisibleInTree() && UiControl<Button>(panel, "AuthorCancel").HasFocus(),
            "Discarding a draft did not start on Cancel.");
        await CancelFromController();
        AssertNative(AuthorOpen && !approve.IsVisibleInTree() && panel.HasDraft && editor.HasFocus() &&
            editor.GetCaretLine() == 1 && editor.GetCaretColumn() == 2,
            "Controller dismissed the author tab instead of the draft question.");
        await CancelFromController();
        AssertNative(!AuthorOpen && origin.HasFocus() && panel.HasDraft && NextBridge.Latest?.SameInput(waiting) == true &&
            NextBridge.Latest.Receipt == waiting.Receipt, "Controller lost draft, author opener or active wait");
        origin.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout();
        AssertNative(AuthorOpen && editor.HasFocus() && editor.Text == "\n" + document && editor.HasUndo() &&
            editor.GetCaretLine() == 1 && editor.GetCaretColumn() == 2, "Resumed author tab lost draft history");
        disconnect.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitForLayout();
        var hit = approve.GetGlobalRect().GetCenter();
        ReadingPointer(hit, true);
        foreach (var point in new[] { Vector2.Zero, hit })
        {
            using var move = new InputEventMouseMotion { Position = point, GlobalPosition = point,
                ButtonMask = MouseButtonMask.Left, Relative = point - hit };
            GetViewport().PushInput(move, true);
        }
        ReadingPointer(hit, false);
        await WaitForLayout();
        AssertNative(approve.HasFocus() && approve.IsVisibleInTree() && panel.HasDraft &&
            editor.Text == "\n" + document && editor.GetCaretLine() == 1 && editor.GetCaretColumn() == 2,
            "A returning drag discarded an author draft or lost its caret.");
        AssertPendingScroll(waiting);
        PhysicalClick(approve);
        await WaitForLayout();
        AssertNative(!approve.IsVisibleInTree() && !panel.HasDraft && path.Editable && !editor.Editable,
            "A fresh approval did not disconnect the temporary project.");
        path.Text = active + "-broken";
        connect.EmitSignal(BaseButton.SignalName.Pressed);
        await UiWait(() => !connect.Disabled && status.Text.Contains("失败"), "Broken document did not fail.", 15);
        var files = UiControl<Tree>(panel, "AuthorFiles");
        AssertNative(files.IsVisibleInTree() && files.HasFocus() && !path.Editable &&
            !editor.Editable && !panel.HasDraft, "A broken first document hid the rest of the project.");
        var sibling = files.GetRoot().GetChildren().Single(item => item.GetText(0) == "valid.story");
        sibling.Select(0);
        await UiWait(() => editor.Text == document && !connect.Disabled, "Could not open a valid sibling.", 15);
        AssertNative(!editor.Editable && !panel.HasDraft && UiControl<Button>(panel, "AuthorSave").Disabled,
            "A read-only sibling became writable.");
        AssertPendingScroll(waiting);
        disconnect.EmitSignal(BaseButton.SignalName.Pressed);
        TapShortcut(Key.Escape);
        await WaitForLayout();
        AssertNative(!AuthorOpen && origin.HasFocus() && NextBridge.Latest?.SameInput(waiting) == true,
            "Closing the author tab lost the original wait or focus.");
        GD.Print("ERATW_AUTHOR_FOCUS:PASS readOnly=true privacy=true tab=true sameWait=true draftGuard=true sibling=true");
    }

    private async Task TestAuthorUiAsync(Button key, NativeFrame waiting, bool connect)
    {
        key.GrabFocus();
        PhysicalClick(key);
        await WaitForLayout(4);
        AssertNative(AuthorOpen && _overlays.Top == UiLayer.Authoring, "Workbench unavailable");
        var panel = _workbench!;
        var editor = UiControl<CodeEdit>(panel, "AuthorEditor");
        var status = UiControl<Label>(panel, "AuthorStatus");
        var issues = UiControl<ItemList>(panel, "AuthorDiagnostics");
        if (connect)
        {
            var help = UiControl<Label>(panel, "AuthorHelp");
            AssertNative(help.Text.Contains("Tab") && !help.Text.Contains("F6"), "Author help advertises a rebindable privacy key");
            var profile = _preferences.Current;
            _preferences.Update(profile with { PrivacyKey = 6 }, persist: false);
            UiControl<LineEdit>(panel, "AuthorProject").GrabFocus();
            TapShortcut(Key.Tab);
            var browse = UiControl<Button>(panel, "AuthorBrowse");
            AssertNative(browse.HasFocus(), "Author keyboard navigation did not advance focus");
            TapShortcut(Key.F6);
            AssertNative(_privacy && !panel.IsVisibleInTree(), "Author navigation intercepted privacy");
            TapShortcut(Key.F6);
            AssertNative(!_privacy && browse.HasFocus(), "Author privacy did not restore the selected tool");
            _preferences.Update(profile, persist: false);
            await UiShot("author-start", UiLeaves(panel));
            PhysicalClick(UiControl<Button>(panel, "AuthorConnect"));
            await UiWait(() => editor.Editable && issues.ItemCount > 0 || status.Text.Contains("失败"),
                "Workbench service timeout", 15);
            AssertNative(editor.Text.Contains("MORNING") && issues.GetItemText(0).Contains("第 5 行") &&
                UiControl<TextEdit>(panel, "AuthorPreview").Text.Contains("晨风") &&
                UiControl<ItemList>(panel, "AuthorOutline").ItemCount == 2, "Workbench analysis: " + status.Text);
            await WaitForLayout(3);
            PhysicalClickAt(issues.GetGlobalRect().Position + issues.GetItemRect(0).GetCenter());
            await WaitForLayout(2);
            AssertNative(editor.HasFocus() && editor.GetCaretLine() == 4, "W1 click did not locate the line");
            TapShortcut(Key.F10);
            AssertNative(!_privacy, "Text input shortcut leak");
            foreach (var size in UiSizes)
            {
                await UiResize(size);
                await UiShot($"author-{size.X}", UiLeaves(panel));
            }
            await UiResize(UiSizes[0]);
            editor.GrabFocus();
            TapShortcut(Key.F10, ctrl: true);
            AssertNative(_privacy && !panel.IsVisibleInTree(), "Author privacy");
            TapShortcut(Key.F10);
            await WaitForLayout(3);
            AssertNative(editor.HasFocus() && panel.IsVisibleInTree(), "Author privacy restore");
            editor.Text = "\n" + editor.Text;
            editor.EmitSignal(TextEdit.SignalName.TextChanged);
            await UiWait(() => issues.ItemCount > 0 && issues.GetItemText(0).Contains("第 6 行"), "W1 stale");
            TapShortcut(Key.S, ctrl: true);
            await WaitForLayout(3);
            var confirm = UiControl<Button>(panel, "AuthorConfirm");
            AssertNative(confirm.IsVisibleInTree(), "No review before save");
            var path = UiControl<LineEdit>(panel, "AuthorProject");
            var details = UiControl<TextEdit>(panel, "AuthorReview");
            AssertNative(!path.Editable && details.Text.Contains(path.Text) && details.Text.Contains("01_晨间.story"),
                "Review missing the connected target");
            await UiShot("author-review", UiLeaves(panel));
            TapShortcut(Key.Escape);
            await WaitForLayout(2);
            AssertNative(AuthorOpen && !confirm.IsVisibleInTree() && editor.Text.StartsWith('\n'), "Lost author draft");
            string active = path.Text;
            PhysicalClick(UiControl<Button>(panel, "AuthorBrowse"));
            await WaitForLayout(3);
            var picker = panel.FindChildren("*", "FileDialog", true, false).OfType<FileDialog>().Single();
            picker.Hide();
            picker.EmitSignal(FileDialog.SignalName.DirSelected, active + "_other");
            await WaitForLayout(3);
            AssertNative(confirm.IsVisibleInTree(), "Changing the project dropped draft protection");
            TapShortcut(Key.Escape);
            await WaitForLayout(3);
            AssertNative(path.Text == active && !path.Editable && editor.Text.StartsWith('\n'),
                "Cancelled switch showed the wrong project");
            editor.SetCaretLine(5);
            editor.SetCaretColumn(2);
            TapShortcut(Key.Escape);
            await WaitForLayout(3);
            AssertNative(!AuthorOpen && key.HasFocus() && !panel.IsProcessingInput() &&
                NextBridge.Latest?.SameInput(waiting) == true, "Switching to play did not suspend the editor");
            AssertNative(!AllowAuthorExit(0), "Dirty draft allowed silent game exit");
            await WaitForLayout(3);
            AssertNative(AuthorOpen && confirm.IsVisibleInTree(), "Hidden draft did not prompt on game exit");
            TapShortcut(Key.Escape);
            await WaitForLayout(3);
            AssertNative(editor.Editable && editor.Text.StartsWith('\n') && editor.HasFocus() &&
                editor.GetCaretLine() == 5 && editor.GetCaretColumn() == 2, "Tab lost draft, caret or connection");
            TapShortcut(Key.Escape);
            await WaitForLayout(3);
            PhysicalClick(key);
            await WaitForLayout(3);
            AssertNative(editor.Editable && editor.Text.StartsWith('\n') && editor.HasFocus() &&
                editor.GetCaretLine() == 5 && editor.GetCaretColumn() == 2, "Tab lost the suspended draft");
            PhysicalClick(UiControl<Button>(panel, "AuthorDisconnect"));
            await WaitForLayout(3);
            AssertNative(confirm.IsVisibleInTree(), "Dirty disconnect missing confirmation");
            TapShortcut(Key.Escape);
            await WaitForLayout(2);
            AssertNative(editor.Editable && editor.Text.StartsWith('\n'), "Disconnect cancellation lost draft");
            TapShortcut(Key.Escape);
        }
        else
        {
            AssertNative(editor.Editable && editor.Text.StartsWith('\n') && editor.GetCaretLine() == 5,
                "Author draft lost between title and game");
            var confirm = UiControl<Button>(panel, "AuthorConfirm");
            PhysicalClick(UiControl<Button>(panel, "AuthorDisconnect"));
            await WaitForLayout(3);
            AssertNative(confirm.IsVisibleInTree(), "Dirty disconnect did not ask");
            PhysicalClick(confirm);
            await WaitForLayout(3);
            AssertNative(AuthorOpen && !editor.Editable && UiControl<LineEdit>(panel, "AuthorProject").Editable,
                "Disconnect failed");
            TapShortcut(Key.Escape);
        }
        await WaitForLayout(4);
        AssertNative(!AuthorOpen && key.HasFocus() && NextBridge.Latest?.SameInput(waiting) == true &&
            NextBridge.Latest.Receipt == waiting.Receipt, "Tab exit lost focus or changed the host decision");
        GD.Print($"ERATW_EDITOR:PASS connected={connect} focus=true wait=true");
    }

    private void PhysicalClickAt(Vector2 point)
    {
        var pos = point * GetWindow().ContentScaleFactor;
        foreach (bool down in new[] { true, false })
        {
            using var e = new InputEventMouseButton { Position = pos, GlobalPosition = pos, Pressed = down,
                ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0 };
            GetViewport().PushInput(e, false);
        }
    }
}
