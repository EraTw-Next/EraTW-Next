#nullable enable
using System;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;
using Godot;

public partial class NextWorkbench
{
    private static string W1ObservedSnapshot(NativeFrame frame, bool includeIdentity = true)
    {
        var region = frame.Region ?? throw new InvalidOperationException("No H04 observation.");
        var position = region.Current ?? throw new InvalidOperationException("No observed position.");
        return JsonSerializer.Serialize(new
        {
            session = includeIdentity ? frame.SessionId : (Guid?)null,
            decision = includeIdentity ? frame.DecisionId : null,
            position,
            // A person ID carries the live session; only the actual observed
            // slot, name, target and public-to-this-menu fields persist.
            people = region.People.Select(p => new
            {
                p.Index, p.Number, p.Name, p.IsTarget,
                fields = p.Fields.Select(f => new { f.Variable, f.Indices, f.Value, f.Unit }),
            }),
        });
    }

    private async Task<NativeFrame> SaveW1WorldAsync(NativeFrame before)
    {
        LeaveW1WorldForReading();
        await PressW1BoundChoiceAsync(before, "600");
        var saved = await WaitFor(f => f.SessionId == before.SessionId && f.RequestId != before.RequestId &&
            f.RequestId >= 0 && f.FunctionName == "MENU" && f.Receipt is { Value: "600", Outcome: "handled" });
        await WaitForPresentationAsync(saved);
        EnsureW1Reading();
        AssertNative(saved.Region?.Current?.Room == 22 &&
            saved.Region.People.Any(p => p.IsTarget && p.Name == "Gardener"),
            "Original save did not follow the completed workbench trip.");
        GD.Print("ERATW_W1_SAVED:" + W1ObservedSnapshot(saved));
        return saved;
    }

    private async Task TestWarmRestoreWorkbenchAsync(NativeFrame saved)
    {
        AssertNative(saved.Region?.ProfileId == "original-neutral-W1", "Warm restore checks use the original fixture only.");
        string[] SaveDigests() => Directory.EnumerateFiles(_gameRoot, "save01.*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal).Select(path => Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(path))))
            .ToArray();
        var bytes = SaveDigests();
        AssertNative(bytes.Length > 0, "The original save did not exist before warm restore.");

        // Move the actual native world away from the saved position before
        // loading. Reopening an unchanged menu would not prove rollback.
        ReturnW1ToAtlas(saved);
        AssertNative(FindChild("RecentConversationObservation", true, false) is not Label { Visible: true },
            "A prior call's player readings survived the next original decision after Save.");
        PressW1Button(W1Button("WorldBack"));
        if (W1ObservedBackdrop)
        {
            SetW1Motion(saved, true);
            AssertNative(ReduceMotion && NextBridge.Latest?.RequestId == saved.RequestId,
                "Enabling reduced motion before travel changed native input.");
        }
        await PressW1BoundChoiceAsync(_shown!, "400");
        var map = await WaitFor(f => f.SessionId == saved.SessionId && f.FunctionName == "COM400" &&
            f.Region?.Candidates.Any(c => c.Kind == "exit" && c.Value == "53") == true);
        await WaitForPresentationAsync(map);
        OpenW1Atlas();
        var lantern = map.Region!.Candidates.Single(c => c.Kind == "exit" && c.Value == "53");
        PressW1Button(W1Button($"List_native_{lantern.ChoiceIndex}"));
        await WaitForFreshW1TimedMapAsync(map);
        PressW1Button(W1Button("ConfirmWorldExit"));
        var encounter = await WaitFor(f => f.SessionId == saved.SessionId && f.Region?.Movement?.Progress == "in-progress");
        await WaitForPresentationAsync(encounter);
        AssertNative(encounter.Region?.Current?.Room == 22 &&
            encounter.Region?.Movement?.Destination == 53 && W1Refuses(KeyOf(map), "53"),
            "Warm-load travel predicted arrival or accepted a repeated departure.");
        await PressW1BoundChoiceAsync(encounter, "1");
        var away = await WaitFor(f => f.SessionId == saved.SessionId && f.FunctionName == "MENU" &&
            f.Region?.Current?.Room == 53 && f.Region.Movement?.Progress == "arrived");
        await WaitForPresentationAsync(away);
        var awayArt = await RequireW1BackdropAsync(away, 192);
        if (awayArt is not null)
        {
            AssertNative(W1Scroll.W1Sky.SelfModulate.A == 1 &&
                (FindChild("AtlasSceneImage", true, false) as TextureRect)?.SelfModulate.A == 1 &&
                (FindChild("PeopleSceneImage", true, false) as TextureRect)?.SelfModulate.A == 1,
                "Reduced motion did not show the new observed backdrop immediately.");
            GD.Print("ERATW_W1_BACKDROP_REDUCED:PASS newSceneImmediate=true");
        }
        var awayRegion = away.Region ?? throw new InvalidOperationException("Missing region after travel.");
        AssertNative(W1Scroll.W1Location.Text == "Lantern room" && awayRegion.Current!.Time != saved.Region!.Current!.Time,
            "The warm-load test did not actually leave the saved world state.");
        ReturnW1ToAtlas(away);
        RequireW1SharedBackdrop("AtlasSceneImage", awayArt);
        PressW1Button(W1Button("WorldPeople"));
        var visitor = awayRegion.People.Single(person => person.Index == 0);
        PressW1Button(_worldRoster!.Entry(visitor.Id));
        AssertNative(_worldRoster.InspectedId == visitor.Id && NextBridge.Latest?.RequestId == away.RequestId,
            "The future person selection was not present before warm load.");
        LeaveW1WorldForReading();
        var existingHost = GetNode<EmueraMain>("SessionHost");
        await PressW1BoundChoiceAsync(away, "601");
        var restored = await WaitFor(f => f.SessionId == saved.SessionId && f.RequestId != away.RequestId &&
            f.FunctionName == "MENU" && f.Region?.Current?.Room == 22);
        await WaitForPresentationAsync(restored);
        var restoredArt = await RequireW1BackdropAsync(restored, 256);
        AssertNative(restoredArt is null || W1Scroll.W1Sky.SelfModulate.A == 1,
            "Native LOAD replayed a travel reveal from a future place.");
        AssertNative(ReferenceEquals(GetNode<EmueraMain>("SessionHost"), existingHost) &&
            restored.DecisionId != away.DecisionId &&
            W1ObservedSnapshot(restored, includeIdentity: false) == W1ObservedSnapshot(saved, includeIdentity: false) &&
            restored.Region!.Movement is null && restored.Region.Action is null &&
            W1Scroll.W1Location.Text == "Riverside" && bytes.SequenceEqual(SaveDigests()) &&
            W1Refuses(KeyOf(away), "300"),
            "Warm load failed to discard the future state, preserve the native save or reject old input.");
        ReturnW1ToPeople(restored);
        RequireW1SharedBackdrop("PeopleSceneImage", restoredArt);
        AssertNative(restored.LoadEpoch != away.LoadEpoch,
            "A successful warm load did not advance the native load epoch.");
        AssertNative(_worldPage == WorldPage.People && _worldRoster is { InspectedId: null } &&
            NextBridge.Latest?.RequestId == restored.RequestId,
            "Warm load revived an obsolete person inspection or changed the current wait.");
        AssertNative(FindChild("RecentConversationHistory", true, false) is not Button { Visible: true } &&
            FindChild("RecentConversationObservation", true, false) is not Label { Visible: true },
            "Warm load revived an obsolete recent-conversation shortcut.");
        PressW1Button(W1Button("WorldBack"));
        RequireW1SharedBackdrop("AtlasSceneImage", restoredArt);
        if (W1ObservedBackdrop)
        {
            LeaveW1WorldForReading();
            SetW1Motion(restored, false);
        }
        GD.Print("ERATW_W1_WARM_RESTORE:PASS sameHost=true sameSession=true newDecision=true " +
            "rewoundPositionAndPeople=true saveBytes=true oldDecisionRefused=true");
    }

    private async Task TestColdRestoreWorkbenchAsync(string oldDecision)
    {
        try
        {
            await ExerciseW1AuthorTitleAsync();
            var fresh = await WaitFor(f => f.FunctionName == "MENU" && f.Region?.Current?.Room == 53 &&
                f.RequestId >= 0);
            await WaitForPresentationAsync(fresh);
            EnsureW1Reading();
            AssertNative(GetWindow().Size == new Vector2I(1280, 720) &&
                GetViewportRect().Size == new Vector2(1280, 720) && W1Scroll.Size == (Vector2)ModernCanvasSize &&
                W1InView(W1Scroll),
                $"Native relaunch changed the requested size: root={GetWindow().Size}, viewport={GetViewportRect().Size}");
            GD.Print($"ERATW_W1_WINDOW:PASS root={GetWindow().Size} viewport={GetViewportRect().Size}");
            AssertNative(fresh.Region!.People.Any(p => p.IsTarget && p.Index == 0) &&
                fresh.Region.Movement is null && fresh.Region.Action is null && W1Scroll.W1Location.Text == "Lantern room",
                "Second process did not open the original fresh-game menu.");
            var initialArt = await RequireW1BackdropAsync(fresh, 192);
            AssertNative(initialArt is null || (!ReduceMotion && W1Scroll.W1Sky.SelfModulate.A == 1),
                "A fresh launch was treated as travel, or test motion leaked across processes.");
            OpenW1Atlas();
            LeaveW1WorldForReading();
            AssertNative(!string.IsNullOrWhiteSpace(oldDecision) && fresh.DecisionId != oldDecision &&
                W1Refuses(KeyOf(fresh) with { Decision = oldDecision }, "300") &&
                !NativeDecision.Allows(fresh, oldDecision, "300"),
                "A previous process's decision could be submitted.");
            await PressW1BoundChoiceAsync(fresh, "601");
            var restored = await WaitFor(f => f.SessionId == fresh.SessionId && f.RequestId >= 0 &&
                f.RequestId != fresh.RequestId && f.FunctionName == "MENU" && f.Region?.Current?.Room == 22);
            await WaitForPresentationAsync(restored);
            var restoredArt = await RequireW1BackdropAsync(restored, 256);
            AssertNative(restoredArt is null || W1Scroll.W1Sky.SelfModulate.A == 1,
                "Cold LOAD was treated as travel despite no arrival.");
            AssertNative(restored.LoadEpoch != fresh.LoadEpoch && restored.DecisionId != fresh.DecisionId &&
                W1Refuses(KeyOf(fresh), "601") && restored.Region!.Movement is null &&
                restored.Region.Action is null && W1Scroll.W1Location.Text == "Riverside",
                "Native load retained a previous action fact or scene title.");
            ReturnW1ToAtlas(restored);
            AssertNative(_worldAtlas is { Visible: true } atlas &&
                atlas.GetChildren().OfType<Label>().Any(label => label.Text.Contains("Riverside", StringComparison.Ordinal)),
                "The loaded location did not reach the existing explorer.");
            RequireW1SharedBackdrop("AtlasSceneImage", restoredArt);
            PressW1Button(W1Button("WorldPeople"));
            RequireW1SharedBackdrop("PeopleSceneImage", restoredArt);
            if (W1ObservedBackdrop) GD.Print("ERATW_W1_BACKDROP_RESTORE:PASS newlyObserved=true");
            AssertNative(FindChild("RecentConversationHistory", true, false) is not Button { Visible: true },
                "A cold load revived a previous process's conversation bookmark.");
            var target = restored.Region!.People.Single(p => p.IsTarget);
            RequireW1Portrait(false, restored);
            PressW1Button(_worldRoster!.Entry(target.Id));
            RequireW1Portrait(true, restored);
            if (W1OriginalPortrait) GD.Print("ERATW_W1_PORTRAIT_RESTORE:PASS freshSelection=true");
            AssertNative(_worldRoster.InspectedName == "Gardener" && target.Id.StartsWith(
                restored.SessionId.ToString("N"), StringComparison.Ordinal) &&
                NextBridge.Latest?.RequestId == restored.RequestId, "Restored roster did not use the new session.");
            var relationship = FindChild("ObservedPersonRelationships", true, false) as Label;
            AssertNative(relationship is not null && relationship.IsVisibleInTree() &&
                relationship.Text.Contains("好感：14", StringComparison.Ordinal) &&
                relationship.Text.Contains("信任：7", StringComparison.Ordinal) &&
                NextBridge.Latest?.RequestId == restored.RequestId,
                "Cold restore did not display the new session's native relationship values.");
            RequireW1UnattributedPersonOutput(restored);
            LeaveW1WorldForReading();
            VerifyW1PersonText(restored);
            GD.Print("ERATW_W1_PERSON_OUTPUT_RESTORE:PASS nativeText=true noAttribution=true");
            GD.Print("ERATW_W1_RESTORED:" + W1ObservedSnapshot(restored));
            await CloseAsync(0);
        }
        catch (Exception error)
        {
            GD.PushError("ERATW_W1_RESTORE:FAIL " + error);
            await CloseAsync(1);
        }
    }
}
