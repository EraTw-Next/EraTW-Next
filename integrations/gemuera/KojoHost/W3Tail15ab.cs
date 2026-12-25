using System;
using MinorShift.Emuera.Sub;
using EraTW.Next.KojoCore;
using Host = EraTW.Next.GEmuera;

namespace MinorShift.Emuera.GameProc;

internal sealed partial class ErbLoader
{
    // System scheduler only, NOT an IAtomicHost / package binding. Both source refs come from
    // the active transition; isEntity is the scheduler's original CA_ENTITY_VALID method.
    internal static long W3TailReset(Host.CompatDispatch.Continuation parent, DataRef caller, DataRef copy,
        Func<long, bool> isEntity)
    {
        if (parent == null || isEntity == null ||
            !BinarySource(caller, 390, 14293, 14355, "A35E86AC9147B4D003B7154B5998C2383AF47AEC18BE6E20C7BEBA0AEEC92704",
                "ERB/コマンド関連/COMF/日常系/MOBGIRL_NEWPLAN.ERB"u8) ||
            !BinarySource(copy, 12, 378, 410, "32575487432EA3F60F1F62B623D0D28059127C457DB00066EE908ECDEE64A189",
                "ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB"u8)) throw new CoreException("CAPABILITY_DENIED");
        var ids = GlobalStatic.IdentifierDictionary;
        var exm = GlobalStatic.EMediator;
        if (!BinaryGlobals.TryGetValue("CA_ENABLED", out var enabled) || !BinaryCell(enabled, "CA_ENABLED", false, 1)
            || enabled != ids.GetVariableToken("CA_ENABLED", null, false)) throw new CoreException("CAPABILITY_DENIED");
        if (enabled.GetIntValue(exm, [0]) == 0) return 0;
        var vm = GlobalStatic.VEvaluator;
        long actor = NextMobIdentity(), count = vm.CHARANUM; // existing verified RANDOM_CHARANUM; rejects MASTER
        if (actor < 1 || actor >= count) return 0;
        var no = GlobalStatic.VariableData.GetSystemVariableToken("NO");
        var limit = ids.GetVariableToken("人物数量上限", null, false);
        if (no == null || limit == null || !limit.IsConst || !limit.IsInteger || limit.IsPrivate || limit.IsReference)
            throw new CoreException("CAPABILITY_DENIED");
        long csv = no.GetIntValue(exm, [actor]);
        if (vm.ExistCsv(csv, false) == 0 || isEntity(actor) || count >= limit.GetIntValue(exm, [0])) return 0;
        if (vm.CHARANUM != count) throw new CoreException("CAPABILITY_DENIED");
        if (Config.CompatiSPChara) vm.AddCharacter_UseSp(csv, false); else vm.AddCharacter(csv);
        try {
            if (vm.CHARANUM != count + 1) throw new CoreException("HOST_FAULT");
            vm.CopyChara(count, actor); // copy into original slot, no swap or renumber
        } finally {
            if (vm.CHARANUM == count + 1) vm.DelCharacter(count);
        }
        return 1;
    }
    // Called after the original DISP_MEMO selector checked the index; never parse VAR_STR or accept arbitrary banks.
    internal static long W3TailSort(Host.CompatDispatch.Continuation parent, DataRef sort, string bank, long column,
        MinorShift.Emuera.GameData.Variable.VariableTerm list, long count, bool ascending)
    {
        var target = list?.Identifier;
        if (parent == null || !BinarySource(sort,309,9722,9780,"8F871ACEFA95FAA22F3058F314A26ECC36D079E0191491529B1F55F1F92E12CC",
                "ERB/ステータス表示関連/QOL_能力表示.ERB"u8) || bank is not ("BASE" or "ABL" or "MARK" or "TALENT" or "CFLAG")
            || target is not { IsReference:true, IsInteger:true, IsArray1D:true, Name:"CHARA_LIST" }
            || target.GetArray() is not long[] linked || count < 0 || count > 300 || count > linked.Length)
            throw new CoreException("CAPABILITY_DENIED");
        var token = GlobalStatic.VariableData.GetSystemVariableToken(bank);
        if (token == null || token.IsForbid || count == 0) return 0;
        var rows = new System.Collections.Generic.List<(long Key,long Actor)>((int)count);
        for (int i=0;i<count;i++) rows.Add((token.GetIntValue(GlobalStatic.EMediator,[linked[i],column]),linked[i]));
        rows.Sort((a,b) => ascending ? a.Key.CompareTo(b.Key) : b.Key.CompareTo(a.Key));
        for (int i=0;i<rows.Count;i++) linked[i]=rows[i].Actor;
        return 1;
    }
}
