using System;
using MinorShift.Emuera;

namespace EraTW.Next.GEmuera;

// Native owner entry substitution for the entire pinned CA_RESET_CSV_SLOT, not an
// extra operation at line 12 after ADDCHARA. No kojo-core binding or D1 ordinal.
internal static class W3Tail15ab
{
    private static readonly LegacySite Site = new(new("system", uint.MaxValue, "", "compat",
        "ca.reset_csv_slot", "CA_RESET_CSV_SLOT:12"), 0, 0, 1, "ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB",
        "32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189", 12, 378, 410);

    // # EDGE_VERIFY: dispatch from the verified system owner; no core/author call path.
    // All three guards belong to the scheduler's current activation, never the package.
    internal static bool TryReset(in LegacySite site, long destination, long csv, Func<bool> enabled,
        Func<long, bool> isEntity, Func<long> capacity, out long result)
    {
        result = 0;
        if (site != Site || GlobalStatic.VEvaluator is not { } v) return false;
        if (!enabled() || destination < 1 || destination >= v.CHARANUM || v.ExistCsv(csv, false) == 0
            || isEntity(destination) || v.CHARANUM >= capacity()) return true;
        var tail = v.CHARANUM;
        if (Config.CompatiSPChara) v.AddCharacter_UseSp(csv, false);
        else v.AddCharacter(csv);
        try { v.CopyChara(tail, destination); }
        finally { v.DelCharacter(tail); } // Remove only the new last slot, never renumber another actor.
        result = 1;
        return true;
    }
}
