using System;
using System.Linq;
using EraTW.Next.GEmuera;
using static Program;

internal static class SettingsLogPolicyChecks
{
    public static void Run()
    {
        foreach (bool reverse in new[] { false, true })
        {
            bool sink = true;
            string level = "none";
            var page = new BackendSettingsBridge();
            void Sink() => page.Switch(4, "Log", "Sink", "Sink", "", () => sink, v => sink = v, false);
            void Level() => page.Choice(4, "Log", "Level", "Level", "", () => level, v => level = v,
                ["none", "info"], "info", confirmChange: () => sink && level == "none" ? "Resume logging?" : null);
            if (reverse) { Level(); Sink(); } else { Sink(); Level(); }
            Check(page.Reset(4) && !sink && level == "none", "Reset bypassed initial consent through a linked toggle");
        }

        bool locked = true, paused = true, stored = true, confirm = true;
        int writes = 0, count = 32;
        var bridge = new BackendSettingsBridge();
        bridge.Switch(4, "Log", "Replay", "Replay", "", () => stored, v => { stored = v; ++writes; }, false,
            confirmChange: () => confirm ? "clear replay" : null,
            lockedReason: () => locked ? "linked" : null, stateLabel: () => paused ? "已暂停" : null);
        bridge.Choice(4, "Log", "Count", "Count", "", () => count, v => { count = v; ++writes; }, [16, 32], 16,
            confirmChange: () => confirm ? "clear replay" : null, lockedReason: () => locked ? "linked" : null);
        var toggle = bridge.Items.First();
        var capacity = bridge.Items.Last();
        Check(!toggle.Editable && toggle.Value == "已暂停" && toggle.LockedReason?.Invoke() == "linked",
            "A locked switch lost its saved value");
        Check(!bridge.Change(toggle, 1) && !bridge.Change(capacity, -1) && writes == 0, "Locked setting was changed");
        locked = false;
        Check(toggle.Editable && capacity.Editable && toggle.ConfirmChange?.Invoke() == "clear replay" && writes == 0,
            "Reading confirmation text changed the setting");
        Check(bridge.Reset(4) && writes == 0 && count == 32 && stored, "Page reset bypassed a confirmation");
        Check(!bridge.Change(toggle, 0) && writes == 0, "Single reset bypassed a confirmation");
        Check(!bridge.Change(toggle, 1) && !bridge.Change(capacity, -1) && writes == 0,
            "An ordinary step bypassed recording consent.");
        var stale = bridge.Review(toggle, 1);
        stored = false;
        Check(!bridge.Change(toggle, 1, stale) && writes == 0, "Paused label hid a changed stored value.");
        stored = true;
        Check(!bridge.Change(toggle, 1, stale), "A rejected review became valid again.");
        Check(!bridge.Change(capacity, -1, bridge.Review(toggle, -1)) &&
            !bridge.Change(toggle, -1, bridge.Review(toggle, 1)), "Consent crossed settings or directions.");
        var approved = bridge.Review(toggle, 1);
        Check(bridge.Change(toggle, 1, approved) && !stored && writes == 1 &&
            !bridge.Change(toggle, 1, approved), "Confirmed change was replayed or touched an unrelated setting");
        confirm = paused = false;
        Check(bridge.Reset(4) && count == 16 && !stored && writes == 2, "Unprotected reset no longer works");
    }
}
