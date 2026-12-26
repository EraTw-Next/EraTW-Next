#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private async Task TestW1WorldFallbackAsync()
    {
        try
        {
            var start = await WaitFor(f => f.RequestId >= 0 && f.FunctionName is "SYSTEM_TITLE" or "MENU");
            if (start.FunctionName == "SYSTEM_TITLE")
                EmueraThread.instance.Input("710", true); // Explicit original author-title choice.
            var original = await WaitFor(f => f.SessionId == start.SessionId && f.RequestId >= 0 && f.FunctionName == "MENU");
            await WaitForPresentationAsync(original);
            AssertNative(original.Region is not { Status: "observed" }, "Fallback verification accidentally loaded H04.");
            foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
            {
                GetWindow().Size = size;
                for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                PressW1Button(W1Button("WorldOpen"));
                var hint = FindChild("WorldFallbackTitle", true, false) as Label;
                var native = W1Button("WorldFallbackNative");
                AssertNative(hint is not null && hint.IsVisibleInTree() &&
                    hint.Text.Contains("地图和出口", StringComparison.Ordinal) &&
                    GetViewportRect().Grow(1).Encloses(native.GetGlobalRect()) && _worldAtlas is null,
                    "A real game without map projection did not offer an honest fallback.");
                PressW1Button(native);
                AssertNative(_worldPage == WorldPage.Reading && _modern.IsVisibleInTree() && !NativeSurfaceActive &&
                    _worldOpen.HasFocus() && NextBridge.Latest?.RequestId == original.RequestId &&
                    NextBridge.Latest?.Receipt == original.Receipt,
                    "Returning from missing map projection consumed an original choice.");
                PressW1Button(_worldOpen);
                AssertNative(native.IsVisibleInTree() && native.HasFocus() &&
                    NextBridge.Latest?.SessionId == original.SessionId && NextBridge.Latest?.RequestId == original.RequestId &&
                    NextBridge.Latest?.DecisionId == original.DecisionId && NextBridge.Latest?.Receipt == original.Receipt,
                    "Reopening missing map projection lost its safe return focus or changed the wait.");
                PressW1Button(_worldPeople);
                AssertNative(hint!.Text.Contains("人物", StringComparison.Ordinal) && native.IsVisibleInTree() &&
                    _worldRoster is null && NextBridge.Latest?.SessionId == original.SessionId,
                    "Missing projection was misrepresented as a real empty roster.");
                PressW1Button(native);
                AssertNative(_worldPage == WorldPage.Reading && _modern.IsVisibleInTree() && !NativeSurfaceActive &&
                    _worldOpen.HasFocus() && NextBridge.Latest?.RequestId == original.RequestId &&
                    NextBridge.Latest?.DecisionId == original.DecisionId && NextBridge.Latest?.Receipt == original.Receipt,
                    "Returning from missing people projection did not preserve its native wait.");
            }
            await PressW1BoundChoiceAsync(original, "602");
            var after = await WaitFor(f => f.SessionId == original.SessionId && f.FunctionName == "MENU" &&
                f.RequestId != original.RequestId && f.Lines.Any(line => line.Contains("H04_STATE:1:", StringComparison.Ordinal)));
            await WaitForPresentationAsync(after);
            AssertNative(after.Region is not { Status: "observed" } && after.Receipt is { Value: "602", Outcome: "handled" },
                "The projection-free game could not continue using a real native option.");
            GD.Print("ERATW_W1_WORLD_FALLBACK:PASS noSamples=true modernReturn=true sameWait=true nativeOption=true twoSizes=true");
            await CloseAsync(0);
        }
        catch (Exception error)
        {
            GD.PushError("ERATW_W1_WORLD_FALLBACK:FAIL " + error);
            await CloseAsync(1);
        }
    }

    private async Task TestW1AuthoredShopSceneAsync(Guid session, string? capture)
    {
        EmueraThread.instance.Input("606", true); // The original authored demonstration, not a product shortcut.
        var opened = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.RequestId >= 0 && f.Choices.Any(c => c.Source?.Function == "SHOW_SHOP"));
        await WaitForPresentationAsync(opened);
        var oldSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(_stageEyebrow.IsVisibleInTree() && _stageEyebrow.Text.StartsWith("原生商店", StringComparison.Ordinal) &&
                _stageTitle.Text == "Lantern room" && _transcript.Text.Contains("原创摊位 · 河灯陈列", StringComparison.Ordinal) &&
                FindChild("AuthoredShopNote", true, false) is Label { } note && note.IsVisibleInTree() &&
                !_native.IsVisibleInTree() && _readingRail.GetGlobalRect().Grow(1).Encloses(note.GetGlobalRect()) &&
                NextBridge.Latest?.RequestId == opened.RequestId && NextBridge.Latest?.Receipt == opened.Receipt,
                $"The actual authored shop wait did not show its original scene context at {size}.");
        }
        GetWindow().Size = oldSize;
        Button FindOriginal(string label)
        {
            int index = Array.FindIndex(_choiceLabels, visual => visual.Text == label);
            AssertNative(index >= 0, "An original shop choice was lost.");
            return _choiceButtons[index];
        }
        PressW1Button(FindOriginal("查看陈列"));
        var viewed = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.InputType == "EnterKey" && f.Choices.Length == 0 && f.RequestId >= 0 &&
            f.RequestId != opened.RequestId && f.Receipt is { Value: "706", Outcome: "handled" });
        await WaitForPresentationAsync(viewed);
        AssertNative(_transcript.Text.Contains("河灯隔着纸罩透出暖光。", StringComparison.Ordinal) &&
            viewed.Region?.Current == opened.Region?.Current, "Original inspect text or position changed unexpectedly.");
        var pauseNote = FindChild("AuthoredShopNote", true, false) as Label;
        AssertNative(pauseNote is { } && pauseNote.IsVisibleInTree() && _stageEyebrow.Text == "原生商店" &&
            _send.IsVisibleInTree() && !_choiceScroll.IsVisibleInTree() &&
            NextBridge.Latest?.RequestId == viewed.RequestId && NextBridge.Latest?.Receipt == viewed.Receipt,
            "The authored no-choice reading wait lost its shop context or offered a non-native choice.");
        await CaptureW1SurfaceAsync(capture, "shop", pauseNote!);
        PressW1Button(_send);
        var second = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.InputType == "EnterKey" && f.Choices.Length == 0 && f.RequestId >= 0 &&
            f.RequestId != viewed.RequestId && f.Receipt is { Outcome: "handled" } receipt &&
            receipt.RequestId == viewed.RequestId);
        await WaitForPresentationAsync(second);
        AssertNative(_transcript.Text.Contains("河水轻轻拍岸。", StringComparison.Ordinal) &&
            _stageEyebrow.Text != "原生商店" && !pauseNote!.IsVisibleInTree() &&
            _send.IsVisibleInTree() && !_choiceScroll.IsVisibleInTree(),
            "An independent prose wait retained the shop context instead of normal reading.");
        PressW1Button(_send);
        var returned = await WaitFor(f => f.SessionId == session && f.FunctionName == "SHOW_SHOP" &&
            f.InputType == "IntValue" && f.Choices.Any(c => c.Label == "离开摊位") &&
            f.RequestId >= 0 && f.RequestId != viewed.RequestId);
        await WaitForPresentationAsync(returned);
        AssertNative(_stageEyebrow.Text == "原生商店" && returned.Receipt?.RequestId == second.RequestId,
            "Continuing the original prose did not return to the same authored shop menu.");
        PressW1Button(FindOriginal("离开摊位"));
        var left = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" && f.RequestId >= 0 &&
            f.Receipt is { Value: "0", Outcome: "handled" });
        await WaitForPresentationAsync(left);
        AssertNative(!_stageEyebrow.Text.Contains("原生商店", StringComparison.Ordinal) &&
            _stageTitle.Text == "Lantern room" &&
            !(FindChild("AuthoredShopNote", true, false) is Control shopNote && shopNote.IsVisibleInTree()) &&
            NextBridge.Latest?.RequestId == left.RequestId,
            "Leaving the original shop retained its context or switched VM.");
        GD.Print("ERATW_W1_AUTHORED_SHOP:PASS authoredWait=true rawInspect=true rawExit=true sameVM=true twoSizes=true noEconomy=true authorPause=true");
    }

    private Button W1BoundButton(NativeFrame encounter, string value)
    {
        var matches = Enumerable.Range(0, _visibleChoices.Length).Where(i =>
            _visibleChoices[i] is { } bound && bound.Value == value &&
            bound.Frame.SameInput(encounter) && _choiceButtons[i].IsVisibleInTree() &&
            !_choiceButtons[i].Disabled).ToArray();
        AssertNative(matches.Length == 1, $"Modern choice {value} is not uniquely available.");
        return _choiceButtons[matches[0]];
    }

    private void AssertW1Encounter(NativeFrame map, NativeFrame encounter)
    {
        // Test the native invariants independently of the presentation surface.
        AssertNative(encounter.SessionId == map.SessionId && encounter.Region?.Current?.Room == 53 &&
            encounter.Region?.Movement is { Progress: "in-progress", Destination: 22 },
            "Departure predicted arrival or changed the session.");
        AssertNative(!NextBridge.Choose(map.DecisionId!, "22"),
            "The previous map decision accepted a duplicate departure.");
        AssertNative(encounter.DecisionId is { } decision &&
            NativeDecision.Allows(encounter, decision, "1") && NativeDecision.Allows(encounter, decision, "2") &&
            NextBridge.Matches(encounter.SessionId, encounter.RequestId, encounter.Revision),
            "The real encounter did not expose its current Continue and Stop choices.");
        if (NeedsNativePresentation(encounter))
            AssertNative(_native.IsVisibleInTree() && _native.HasFocus() && !_native.InputSuspended,
                "Required original encounter input is not available.");
        else
        {
            AssertNative(!NativeSurfaceActive && _modern.IsVisibleInTree() && _worldPage == WorldPage.Reading,
                "The encounter did not return to modern reading.");
            W1BoundButton(encounter, "1");
            W1BoundButton(encounter, "2");
        }
    }

    private async Task PressW1BoundChoiceAsync(NativeFrame encounter, string value)
    {
        if (NeedsNativePresentation(encounter))
        {
            AssertNative(_native.IsVisibleInTree() && _native.HasFocus() && !_native.InputSuspended,
                "Required original encounter input lost ownership.");
            EmueraThread.instance.Input(value, true);
        }
        else
        {
            // Reach the option as a player would. GrabFocus and Enter in the
            // same frame can target a row still clipped by the scroll area.
            var button = W1BoundButton(encounter, value);
            button.GrabFocus();
            await WaitForLayout();
            AssertNative(button.HasFocus() && _choiceScroll.GetGlobalRect().Intersects(button.GetGlobalRect()) &&
                ReferenceEquals(W1BoundButton(encounter, value), button) &&
                NextBridge.Latest?.SameInput(encounter) == true,
                $"Focusing choice {value} failed to reveal it or changed the waiting input.");
            PressW1Button(button);
        }
    }

    private void LeaveW1WorldForReading()
    {
        var before = NextBridge.Latest!;
        if (_worldPage == WorldPage.People) PressW1Button(_worldBack);
        if (_worldPage == WorldPage.Atlas) PressW1Button(_worldBack);
        AssertNative(_worldPage == WorldPage.Reading && _modern.IsVisibleInTree() && !NativeSurfaceActive &&
            NextBridge.Latest?.SessionId == before.SessionId && NextBridge.Latest?.DecisionId == before.DecisionId &&
            NextBridge.Latest?.Receipt == before.Receipt, "Returning to modern reading consumed a choice.");
    }

    private void ReturnW1ToPeople(NativeFrame wait)
    {
        if (_worldPage != WorldPage.People)
        {
            ReturnW1ToAtlas(wait);
            PressW1Button(_worldPeople);
        }
        AssertNative(_worldPage == WorldPage.People && !NativeSurfaceActive &&
            NextBridge.Latest?.SessionId == wait.SessionId && NextBridge.Latest?.RequestId == wait.RequestId &&
            NextBridge.Latest?.Receipt == wait.Receipt, "Reopening people changed the native wait.");
    }

    private void ReturnW1ToAtlas(NativeFrame wait)
    {
        if (NativeSurfaceActive)
        {
            AssertNative(_inlineToggle.Text == (_explorationReturn?.Page == WorldPage.Atlas ? "返回地图" : "返回阅读"),
                "The original return did not identify its actual destination.");
            PressW1Button(_inlineToggle);
        }
        if (_worldPage == WorldPage.Reading) PressW1Button(_worldOpen);
        AssertNative(_worldPage == WorldPage.Atlas && _worldAtlas is { Visible: true } &&
            !NativeSurfaceActive && NextBridge.Latest?.SessionId == wait.SessionId &&
            NextBridge.Latest?.RequestId == wait.RequestId && NextBridge.Latest?.Receipt == wait.Receipt,
            "Opening the atlas did not preserve the native wait.");
    }

    private async Task TestW1EncounterRouteAsync(NativeFrame encounter)
    {
        var original = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(_inlineNativeNotice.Text.Contains("出发：Lantern room", StringComparison.Ordinal) &&
                _inlineNativeNotice.Text.Contains("拟到：Riverside", StringComparison.Ordinal) &&
                (W1DenseAtlas
                    ? _inlineNativeNotice.Text.Contains("已选路线：沿河绕行，经过芦苇浅滩", StringComparison.Ordinal)
                    : !_inlineNativeNotice.Text.Contains("已选路线：Riverside", StringComparison.Ordinal)) &&
                _inlineNativeNotice.Text.Contains("尚未确认到达", StringComparison.Ordinal) &&
                _stageTitle.Text == "Lantern room" &&
                NextBridge.Latest?.RequestId == encounter.RequestId && NextBridge.Latest?.Receipt == encounter.Receipt,
                $"The encounter lost source-bound route context or native input at {size}.");
            if (NeedsNativePresentation(encounter))
                AssertNative(_inlineNativeNotice.IsVisibleInTree() &&
                    !_inlineNativeNotice.GetGlobalRect().Intersects(_native.GetGlobalRect()) &&
                    _readingRail.GetGlobalRect().Grow(1).Encloses(_inlineNativeNotice.GetGlobalRect()) &&
                    _native.HasFocus() && !_native.InputSuspended,
                    $"Required original encounter layout lost native ownership at {size}.");
            else
            {
                AssertNative(!NativeSurfaceActive && _modern.IsVisibleInTree() &&
                    !_inlineNativeNotice.IsVisibleInTree() && _stageTitle.IsVisibleInTree() &&
                    _stageEyebrow.Text.Contains("途中", StringComparison.Ordinal),
                    $"Modern encounter lost its observed current-place context at {size}.");
                W1BoundButton(encounter, "1");
                W1BoundButton(encounter, "2");
            }
        }
        GetWindow().Size = original;
        for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("ERATW_W1_ENCOUNTER_ROUTE:PASS origin=true intendedNotArrived=true actualInputSurface=true twoSizes=true separateSource=true");
    }

    private async Task<NativeFrame> TestW1ArrivalContextAsync(NativeFrame arrival)
    {
        LeaveW1WorldForReading();
        EmueraThread.instance.Input("602", true);
        var across = await WaitFor(f => f.SessionId == arrival.SessionId &&
            f.FunctionName == "MENU" && f.RequestId >= 0 && f.Region?.Current?.Area == 1);
        await WaitForPresentationAsync(across);
        var acrossArt = await RequireW1BackdropAsync(across, 320);
        ReturnW1ToAtlas(across);
        AssertNative(across.Region?.Movement is { Progress: "arrived", After.Position.Area: 0 } prior &&
            prior.RequestId == arrival.Region?.Movement?.RequestId && across.Region.Current?.Room == 22 &&
            _worldAtlas?.IsVisibleInTree() == true && !_worldStatus.Text.Contains("已确认到达", StringComparison.Ordinal) &&
            !_backdropArrival && _backdropRevealStart == 0,
            "A stale arrival was applied to an authored area switch with the same room number.");
        RequireW1SharedBackdrop("AtlasSceneImage", acrossArt);
        LeaveW1WorldForReading();
        EmueraThread.instance.Input("603", true);
        var back = await WaitFor(f => f.SessionId == arrival.SessionId &&
            f.FunctionName == "MENU" && f.RequestId >= 0 && f.Region?.Current?.Area == 0);
        await WaitForPresentationAsync(back);
        await RequireW1BackdropAsync(back, 256);
        ReturnW1ToAtlas(back);
        AssertNative(back.Region?.Movement?.RequestId == arrival.Region?.Movement?.RequestId &&
            !_backdropArrival && _backdropRevealStart == 0 && _worldAtlas?.IsVisibleInTree() == true &&
            NextBridge.Latest?.RequestId == back.RequestId && NextBridge.Latest?.Receipt == back.Receipt,
            "Returning to the original backdrop replayed an already presented arrival or changed input.");
        GD.Print("ERATW_W1_ARRIVAL_CONTEXT:PASS sameRoomOtherArea=true otherArtImmediate=true noReplay=true sameVM=true");
        return back;
    }

    private async Task TestW1AtlasContextAsync(Guid session)
    {
        EmueraThread.instance.Input("605", true); // Original dense-atlas clock repro.
        var map = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.TimeoutMs == 900 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
        await WaitForPresentationAsync(map);
        PressW1Button(W1Button("WorldOpen"));
        var atlas = _worldAtlas;
        var zoom = W1Button("AtlasFocus");
        var route = map.Region!.Candidates.Single(c => c.Value == "22");
        var row = W1Button($"List_native_{route.ChoiceIndex}");
        PressW1Button(zoom);
        PressW1Button(row);
        AssertNative(_depart.IsVisibleInTree() && !_depart.Disabled && row.HasFocus() && zoom.ButtonPressed,
            "The original map did not start with an inspected route and nearby view.");
        long? initialTime = map.Region.Current?.Time;
        var tick = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.Current?.Time == initialTime + 1);
        await WaitForPresentationAsync(tick);
        var status = FindChild("AtlasCurrentContext", true, false) as Label;
        AssertNative(tick.DecisionId != map.DecisionId && tick.Region!.Current!.Room == map.Region.Current?.Room &&
            !NextBridge.Choose(map.DecisionId!, route.Value) && !_depart.IsVisibleInTree() && _exitIntent is null &&
            _worldAtlas?.Selection is null,
            "The changed native clock should invalidate the queued-capable exit, not move or replay it.");
        AssertNative(ReferenceEquals(atlas, _worldAtlas) && zoom.ButtonPressed && row.HasFocus() &&
            status is not null && status.Text.Contains($"时刻读数 {initialTime + 1}", StringComparison.Ordinal),
            "Native time refresh rebuilt the map and lost view or focus instead of updating the header.");

        LeaveW1WorldForReading();
        await WaitForFreshW1TimedMapAsync(tick);
        EmueraThread.instance.Input("100", true);
        var back = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" && f.RequestId >= 0);
        await WaitForPresentationAsync(back);
        ReturnW1ToAtlas(back);
        PressW1Button(_worldBack);
        GD.Print("ERATW_W1_ATLAS_CONTEXT:PASS nativeClock=true stayedInPlace=true viewPreserved=true focusPreserved=true oldChoiceCleared=true");
    }

    private async Task TestW1WithdrawnAtlasFocusAsync(Guid session)
    {
        var oldSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            EmueraThread.instance.Input("607", true);
            var map = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
                f.TimeoutMs == 900 && f.RequestId >= 0 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
            await WaitForPresentationAsync(map);
            PressW1Button(W1Button("WorldOpen"));
            var atlas = _worldAtlas;
            var candidate = map.Region!.Candidates.Single(c => c.Value == "22");
            var focusRow = W1Button($"List_native_{candidate.ChoiceIndex}");
            PressW1Button(focusRow);
            AssertNative(focusRow.HasFocus() && _depart.IsVisibleInTree() && !_depart.Disabled,
                "The original withdrawal test did not start with an inspected and focused route.");

            var refreshed = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
                f.RequestId > map.RequestId && f.Region is { } region && region.Candidates.All(c => c.Value != "22"));
            await WaitForPresentationAsync(refreshed);
            AssertNative(!ReferenceEquals(atlas, _worldAtlas) && _worldPage == WorldPage.Atlas &&
                !NativeSurfaceActive && refreshed.DecisionId != map.DecisionId &&
                refreshed.Region!.Current!.Room == map.Region.Current?.Room &&
                refreshed.Region.Current.Time == map.Region.Current?.Time + 1 &&
                refreshed.Receipt == map.Receipt && _exitIntent is null &&
                _worldAtlas?.Selection is null && !_depart.IsVisibleInTree(),
                "The original withdrawal must refresh the map without moving, selecting, or consuming an action.");
            AssertNative(GetWindow().Size == size && _worldHeading.HasFocus(),
                $"A withdrawn atlas row left no safe keyboard return at {size}.");

            LeaveW1WorldForReading();
            await WaitForFreshW1TimedMapAsync(refreshed);
            EmueraThread.instance.Input("100", true);
            var back = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" &&
                f.RequestId > refreshed.RequestId);
            await WaitForPresentationAsync(back);
            ReturnW1ToAtlas(back);
            PressW1Button(_worldBack);
        }
        GetWindow().Size = oldSize;
        GD.Print("ERATW_W1_ATLAS_WITHDRAW_FOCUS:PASS nativeWithdrawal=true safeHeading=true twoSizes=true noAction=true");
    }

    private async Task TestW1ExpiredExitAsync(Guid session)
    {
        EmueraThread.instance.Input("400", true);
        var map = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
        await WaitForPresentationAsync(map);
        PressW1Button(W1Button("WorldOpen"));
        var route = map.Region!.Candidates.Single(c => c.Value == "22");
        PressW1Button(W1Button($"List_native_{route.ChoiceIndex}"));
        await WaitForFreshW1TimedMapAsync(map);
        Guid intent = EmueraThread.instance.AssertNextObservedChoiceStales(() =>
            PressW1Button(W1Button("ConfirmWorldExit")));
        var refused = await WaitFor(f => f.Receipt?.IntentId == intent);
        await WaitForPresentationAsync(refused);
        AssertNative(refused.Receipt is { Outcome: "stale-before-consumption", Value: "22" } &&
            refused.Region?.Current == map.Region.Current && refused.Region?.Movement?.Progress != "in-progress",
            "An actual stale native exit changed location or began movement.");
        AssertNative(NativeSurfaceActive
                ? _native.IsVisibleInTree() && _inlineNativeNotice.Text.Contains("出发未开始", StringComparison.Ordinal)
                : _worldPage == WorldPage.Atlas && _worldStatus.IsVisibleInTree() &&
                    _worldStatus.Text.Contains("出发未受理", StringComparison.Ordinal),
            "The current player surface did not explain the refused departure.");
        var refreshed = await WaitFor(f => f.SessionId == session && f.FunctionName == "COM400" &&
            f.RequestId != refused.RequestId && f.Receipt?.IntentId == intent);
        await WaitForPresentationAsync(refreshed);
        AssertNative(_inlineNativeNotice.Text.Contains("出发未开始", StringComparison.Ordinal) &&
            refreshed.Receipt?.IntentId == intent && refreshed.Region?.Current == refused.Region?.Current,
            "A timed redraw erased the refusal or retried the route.");

        // A different, explicit native decision consumes the Back choice.
        EmueraThread.instance.Input("100", true);
        var back = await WaitFor(f => f.SessionId == session && f.FunctionName == "MENU" &&
            f.RequestId >= 0 && f.Receipt is { Value: "100", Outcome: "handled" });
        await WaitForPresentationAsync(back);
        AssertNative(!_inlineNativeNotice.Text.Contains("出发未开始", StringComparison.Ordinal),
            "An unrelated native choice carried a stale exit message.");
        ReturnW1ToAtlas(back);
        PressW1Button(W1Button("WorldBack"));
        Godot.GD.Print("ERATW_W1_EXPIRED_EXIT:PASS realReceipt=true noMove=true redrawStable=true explicitBack=true");
    }

    // Scope: successful scripted inputs in this original timed fixture.
    // A request merely different from the map-opening request can already
    // be about to expire once navigation and resizing have finished.
    private async Task<NativeFrame> WaitForFreshW1TimedMapAsync(NativeFrame opened)
    {
        var anchor = NextBridge.Latest;
        if (anchor is not { Ended: false, FunctionName: "COM400", TimeoutMs: > 0, DecisionId: not null } ||
            anchor.SessionId != opened.SessionId || anchor.DecisionId != opened.DecisionId)
            throw new InvalidOperationException("A timed map action needs the original displayed decision.");
        var ready = await WaitFor(f => f.SessionId == anchor.SessionId &&
            f.DecisionId == anchor.DecisionId && f.RequestId > anchor.RequestId && f.Revision > anchor.Revision &&
            f is { Ended: false, FunctionName: "COM400", TimeoutMs: > 0 } &&
            _shown is { } shown && shown.SessionId == f.SessionId &&
            shown.RequestId == f.RequestId && shown.Revision == f.Revision);
        return ready;
    }

    private async Task TestW1VisibleNamesakesAsync(Guid session)
    {
        EmueraThread.instance.Input("608", true);
        var shared = await WaitFor(f => f.SessionId == session && f.RequestId >= 0 &&
            f.FunctionName == "MENU" && f.Region is { } region && region.People.Count(p => p.Name == "Gardener") == 2);
        await WaitForPresentationAsync(shared);
        PressW1Button(W1Button("WorldOpen"));
        var preview = FindChild("AtlasPeopleEntries", true, false);
        var entries = preview?.GetChildren().OfType<Button>().ToArray() ?? [];
        AssertNative(entries.Length == 2 && entries.All(e => e.IsVisibleInTree()) &&
            entries[0].AccessibilityName != entries[1].AccessibilityName,
            "ATLAS_PERSON_DETAIL_MISSING: two observed namesakes need distinct direct-focus controls.");
        var atlasSize = GetWindow().Size;
        var nativeTarget = shared.Region!.People.SingleOrDefault(p => p.IsTarget)?.Id;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var visited = new HashSet<string>();
            foreach (var entry in entries)
            {
                int atlasScroll = _worldScroll.ScrollVertical;
                PressW1Button(entry);
                var person = _worldRoster?.InspectedId;
                AssertNative(_worldPage == WorldPage.People && person is not null && visited.Add(person) &&
                    _worldRoster!.Entry(person).HasFocus() && entry.AccessibilityName == "查看 " + _worldRoster.InspectedName &&
                    NextBridge.Latest is { } after && after.SessionId == shared.SessionId &&
                    after.RequestId == shared.RequestId && after.Receipt == shared.Receipt &&
                    after.Region?.People.SingleOrDefault(p => p.IsTarget)?.Id == nativeTarget,
                    "Map person shortcut did not open the matching read-only dossier.");
                PressW1Button(W1Button("WorldBack"));
                for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertNative(_worldPage == WorldPage.Atlas && entry.HasFocus() &&
                    _worldScroll.ScrollVertical == atlasScroll && NextBridge.Latest?.Receipt == shared.Receipt,
                    "Map person shortcut did not restore its atlas focus and scroll.");
            }
        }
        GetWindow().Size = atlasSize;
        GD.Print("ERATW_W1_ATLAS_PERSON_DETAILS:PASS namesakes=true sameWait=true focusReturn=true twoSizes=true");
        PressW1Button(W1Button("WorldPeople"));
        var people = shared.Region!.People.Where(p => p.Name == "Gardener").ToArray();
        var firstRow = _worldRoster!.Entry(people[0].Id);
        var secondRow = _worldRoster.Entry(people[1].Id);
        var savedSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(GetWindow().Size == size && firstRow.IsVisibleInTree() && secondRow.IsVisibleInTree() &&
                firstRow.AccessibilityName != secondRow.AccessibilityName &&
                firstRow.AccessibilityName.Contains("同名", StringComparison.Ordinal) &&
                secondRow.AccessibilityName.Contains("同名", StringComparison.Ordinal),
                $"Different live roster identities had an indistinguishable namesake label at {size}.");
            foreach (var (person, row) in new[] { (people[0], firstRow), (people[1], secondRow) })
            {
                PressW1Button(row);
                AssertNative(row.HasFocus() && _worldRoster.InspectedId == person.Id &&
                    _worldRoster.InspectedName.Contains("同名", StringComparison.Ordinal) &&
                    row.AccessibilityName == "查看 " + _worldRoster.InspectedName &&
                    NextBridge.Latest?.RequestId == shared.RequestId && NextBridge.Latest?.Receipt == shared.Receipt,
                    "Inspecting a namesake crossed identity, lost focus, or consumed native input.");
            }
        }
        GetWindow().Size = savedSize;

        LeaveW1WorldForReading();
        EmueraThread.instance.Input("609", true);
        var separated = await WaitFor(f => f.SessionId == session && f.RequestId > shared.RequestId &&
            f.FunctionName == "MENU" && f.Region?.People.Any(p => p.Id == people[0].Id && p.Name == "Visitor") == true);
        await WaitForPresentationAsync(separated);
        ReturnW1ToPeople(separated);
        AssertNative(_worldPage == WorldPage.People && _worldRoster.Entry(people[0].Id) == firstRow &&
            _worldRoster.Entry(people[1].Id) == secondRow && firstRow.AccessibilityName == "查看 Visitor" &&
            secondRow.AccessibilityName == "查看 Gardener",
            "Old same-name labels survived the authoritative visible-name refresh.");
        PressW1Button(W1Button("WorldBack"));
        var withdrawn = FindChild("AtlasPeopleEntries", true, false)!.GetChildren()
            .OfType<Button>().Single(entry => entry.Text == "Gardener");
        EmueraThread.instance.Input("610", true);
        // Keep the atlas one frame behind the actual original VM. This is a
        // controlled UI delivery order, not a claim about physical timing.
        AssertNative(System.Threading.SpinWait.SpinUntil(() =>
            NextBridge.Latest is { } live && live.SessionId == session && live.RequestId > separated.RequestId &&
                live.FunctionName == "MENU" && live.Region is { } region &&
                region.People.All(person => person.Id != people[1].Id), 4000),
            "The original fixture did not withdraw the observed Gardener.");
        var afterDeparture = NextBridge.Latest!;
        PressW1Button(withdrawn);
        AssertNative(_worldPage == WorldPage.Atlas && NextBridge.Latest?.Receipt == afterDeparture.Receipt,
            "A stale map shortcut opened a departed person or submitted another input.");
        await WaitForPresentationAsync(afterDeparture);
        AssertNative(!GodotObject.IsInstanceValid(withdrawn) || !withdrawn.IsInsideTree(),
            "A departed person still had an atlas entry.");
        LeaveW1WorldForReading();
        EmueraThread.instance.Input("611", true);
        var restored = await WaitFor(f => f.SessionId == session && f.RequestId > afterDeparture.RequestId &&
            f.FunctionName == "MENU" && f.Region?.People.Any(person => person.Id == people[1].Id) == true);
        await WaitForPresentationAsync(restored);
        ReturnW1ToAtlas(restored);
        PressW1Button(_worldBack);
        GD.Print("ERATW_W1_ATLAS_PERSON_WITHDRAWN:PASS authoredDeparture=true staleClickIgnored=true");
        GD.Print("ERATW_W1_NAMESAKES:PASS actualObserved=true twoSizes=true separateIdentity=true noConsumedInput=true clearOnRename=true");
    }

    private async Task TestW1TravelRecoveryAsync(NativeFrame first)
    {
        await TestW1VisibleNamesakesAsync(first.SessionId);
        // An ambiguous entry is exercised in the original menu, not guessed
        // by the modern atlas. The switch and return never submit a choice.
        PressW1Button(W1Button("WorldOpen"));
        var untouched = NextBridge.Latest!;
        var peoplePeek = FindChild("AtlasPeoplePreview", true, false) as Label;
        AssertNative(untouched.Region?.People.Any(p => p.Name == "Gardener") == true &&
            untouched.Region.People.All(p => p.Name != "Unseen keeper"),
            "Original map roster check did not begin in the authored visible company.");
        var priorSize = GetWindow().Size;
        foreach (var size in new[] { new Vector2I(720, 600), new Vector2I(1280, 720) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var header = FindChild("AtlasCurrentContext", true, false) as Label;
            var guide = FindChild("AtlasNoObservedExits", true, false) as Label;
            var sideEntry = FindChild("AtlasOpenOriginalMenu", true, false) as Button;
            AssertNative(untouched.Region?.Candidates.All(c => c.Kind != "exit") == true &&
                guide is not null && sideEntry is not null && guide.IsVisibleInTree() &&
                guide.Text.Contains("没有已确认的出口", StringComparison.Ordinal) &&
                sideEntry.IsVisibleInTree() && !sideEntry.Disabled && sideEntry.Text == "返回当前游戏" &&
                _worldScroll.GetGlobalRect().Grow(1).Encloses(sideEntry.GetGlobalRect()) &&
                !_depart.IsVisibleInTree(), $"Map with an observed position but no exit candidates gave no honest way forward at {size}: " +
                $"side {sideEntry?.GetGlobalRect()}, scroll {_worldScroll.GetGlobalRect()}, guide={guide?.Text}, " +
                $"exitCandidates={untouched.Region?.Candidates.Count(c => c.Kind == "exit")}, depart={_depart.IsVisibleInTree()}.");
            PressW1Button(sideEntry!);
            AssertNative(_worldPage == WorldPage.Reading && _modern.IsVisibleInTree() && !NativeSurfaceActive &&
                _worldOpen.HasFocus() && NextBridge.Latest?.SessionId == untouched.SessionId &&
                NextBridge.Latest?.RequestId == untouched.RequestId &&
                NextBridge.Latest?.DecisionId == untouched.DecisionId && NextBridge.Latest?.Receipt == untouched.Receipt,
                "Returning from unavailable map exits must leave the same native wait on modern reading.");
            PressW1Button(W1Button("WorldOpen"));
            AssertNative(_worldPage == WorldPage.Atlas && _worldHeading.HasFocus() &&
                NextBridge.Latest?.RequestId == untouched.RequestId && NextBridge.Latest?.DecisionId == untouched.DecisionId &&
                NextBridge.Latest?.Receipt == untouched.Receipt,
                "Reopening the atlas lost the same unchanged wait or the modern focus.");
            var links = FindChild("AtlasPeopleEntries", true, false)?.GetChildren().OfType<Button>()
                .Where(link => link.IsVisibleInTree()).Select(link => link.Text).ToArray() ?? [];
            AssertNative(peoplePeek is { MouseFilter: MouseFilterEnum.Ignore, ClipText: true } &&
                peoplePeek.IsVisibleInTree() && links.Contains("Gardener") && links.Contains("Visitor") &&
                !links.Contains("Unseen keeper") &&
                header is not null && peoplePeek.GetGlobalRect().Position.Y >= header.GetGlobalRect().End.Y &&
                _worldScroll.GetGlobalRect().Grow(1).Encloses(peoplePeek.GetGlobalRect()) &&
                NextBridge.Latest?.RequestId == untouched.RequestId && NextBridge.Latest?.Receipt == untouched.Receipt,
                $"Known people did not have a read-only, visible atlas preview at {size}.");
        }
        GetWindow().Size = priorSize;
        PressW1Button(W1Button("WorldPeople"));
        AssertNative(_worldRoster is { Visible: true } && !peoplePeek!.IsVisibleInTree() &&
            NextBridge.Latest?.DecisionId == untouched.DecisionId && NextBridge.Latest?.Receipt == untouched.Receipt,
            "Opening the full original roster kept the map preview or consumed a choice.");
        PressW1Button(W1Button("WorldBack"));
        GD.Print("ERATW_W1_ATLAS_ROSTER:PASS originalNames=true unseenHidden=true twoSizes=true sameWait=true fullRoster=true");
        GD.Print("ERATW_W1_ROUTE_PANEL:PASS observedLocation=true candidatesUnknown=true returnToGame=true noInput=true twoSizes=true");
        LeaveW1WorldForReading();
        EmueraThread.instance.Input("400", true);
        var originalMap = await WaitFor(f => f.SessionId == first.SessionId &&
            f.FunctionName == "COM400" && f.RequestId >= 0 && f.Region?.Candidates.Count(c => c.Value == "99") == 2);
        await WaitForPresentationAsync(originalMap);
        var oldSize = GetWindow().Size;
        var exitCount = originalMap.Region!.Candidates.Count(candidate => candidate.Kind == "exit");
        foreach (var size in new[] { new Vector2I(1280, 720), new Vector2I(720, 600) })
        {
            GetWindow().Size = size;
            for (int i = 0; i < 4; ++i) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertNative(_stageTitle.Text == "Lantern room" &&
                _inlineNativeNotice.Text.Contains("当前位置：Lantern room", StringComparison.Ordinal) &&
                _inlineNativeNotice.Text.Contains($"当前有 {exitCount} 个出口选项", StringComparison.Ordinal) &&
                _inlineNativeNotice.Text.Contains("部分路线无法在地图区分，请在场景中选择", StringComparison.Ordinal) &&
                NextBridge.Latest?.DecisionId == originalMap.DecisionId && NextBridge.Latest?.Receipt == originalMap.Receipt,
                $"Timed route context or unchanged wait was lost at {size}.");
            AssertNative(NativeSurfaceActive ? NeedsNativePresentation(NextBridge.Latest!) :
                _modern.IsVisibleInTree() && _choiceScroll.IsVisibleInTree(),
                $"The actual game input surface was missing at {size}.");
        }
        GetWindow().Size = oldSize;
        var alreadyRedisplayed = await WaitFor(f => f.SessionId == originalMap.SessionId &&
            f.DecisionId == originalMap.DecisionId && f.RequestId > originalMap.RequestId);
        var readyToDeliver = await WaitForFreshW1TimedMapAsync(originalMap);
        AssertNative(readyToDeliver.RequestId > alreadyRedisplayed.RequestId,
            $"Expected a new native wait after capturing the redisplay; anchor={alreadyRedisplayed.RequestId} returned={readyToDeliver.RequestId}.");
        EmueraThread.instance.Input("99", true);
        GD.Print($"ERATW_W1_TIMED_FIXTURE:PASS anchor={alreadyRedisplayed.RequestId} ready={readyToDeliver.RequestId}");
        GD.Print("ERATW_W1_NATIVE_MAP_PEEK:PASS observedContext=true duplicatesKept=true scopeReadOnly=true twoSizes=true");
        var denied = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.RequestId != originalMap.RequestId && f.Lines.Any(l => l.Contains("H04_DENIED", StringComparison.Ordinal)));
        await WaitForPresentationAsync(denied);
        AssertNative(denied.Region?.Current?.Room == 53 &&
            denied.Region.Movement is null && denied.Region.Gates.Any(g => g.Kind == "MAP_CAN_MOVE" && g.Result == 0),
            "The real gate denial did not preserve the location.");
        AssertNative(NativeSurfaceActive ? NeedsNativePresentation(denied) : _modern.IsVisibleInTree(),
            "The denied route did not retain the actual game input surface.");
        AssertNative(!_inlineNativeNotice.Text.Contains("个出口选项", StringComparison.Ordinal),
            "The native refusal wait retained the previous map menu context.");
        EmueraThread.instance.Input("0", true);
        var backMenu = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.RequestId != denied.RequestId && f.FunctionName == "COM400");
        await WaitForFreshW1TimedMapAsync(backMenu);
        EmueraThread.instance.Input("100", true);
        var back = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.FunctionName == "MENU" && f.RequestId != first.RequestId);
        await WaitForPresentationAsync(back);
        ReturnW1ToAtlas(back);
        AssertNative(_worldAtlas is { Visible: true } &&
            _worldHeading.HasFocus() && NextBridge.Latest?.RequestId == back.RequestId,
            "Returning after denial did not announce the atlas, restore ordinary focus, or preserve native input.");
        PressW1Button(W1Button("WorldBack"));

        EmueraThread.instance.Input("400", true);
        var map = await WaitFor(f => f.SessionId == first.SessionId && f.FunctionName == "COM400" &&
            f.RequestId >= 0 && f.Region?.Candidates.Any(c => c.Value == "22") == true);
        await WaitForPresentationAsync(map);
        PressW1Button(W1Button("WorldOpen"));
        var route = map.Region!.Candidates.Single(c => c.Value == "22");
        PressW1Button(W1Button($"List_native_{route.ChoiceIndex}"));
        // Observe the next redisplay from this moment, then press just once.
        var confirm = W1Button("ConfirmWorldExit");
        await WaitForFreshW1TimedMapAsync(map);
        PressW1Button(confirm);
        var encounter = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.Region?.Movement?.Progress == "in-progress");
        await WaitForPresentationAsync(encounter);
        AssertW1Encounter(map, encounter);
        await PressW1BoundChoiceAsync(encounter, "2");
        var stopped = await WaitFor(f => f.SessionId == first.SessionId && f.RequestId >= 0 &&
            f.FunctionName == "MENU" && f.Region?.Movement?.Progress == "interrupted-or-diverted");
        await WaitForPresentationAsync(stopped);
        AssertNative(stopped.Region!.Current is { Room: 53, Time: 421 } &&
            stopped.Region.Movement?.Destination == 22, "Stop here should preserve location despite real native time cost.");
        ReturnW1ToAtlas(stopped);
        AssertNative(_worldAtlas is { Visible: true } && !W1Button("ConfirmWorldExit").IsVisibleInTree() &&
            _worldStatus.Text.Contains("当前位置：Lantern room", StringComparison.Ordinal) &&
            _worldStatus.Text.Contains("重新选择路线", StringComparison.Ordinal) &&
            !_worldStatus.Text.Contains("Riverside", StringComparison.Ordinal) &&
            NextBridge.Latest?.RequestId == stopped.RequestId && _worldHeading.HasFocus(),
            "Interrupted atlas did not show the observed place with a safe route back to the original menu.");
        PressW1Button(W1Button("WorldBack"));
        AssertNative(_stageTitle.Text == "Lantern room" && NextBridge.Latest?.RequestId == stopped.RequestId,
            "Returning to reading after native interruption predicted arrival or advanced input.");
        Godot.GD.Print("ERATW_W1_TRAVEL_RECOVERY:PASS deniedNative=true interrupted=true actualLocation=true timeObserved=true safeReturn=true sameVM=true");
    }
}
