using System;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameProc.Function;
using EraTW.Next.GEmuera;
namespace MinorShift.Emuera.GameProc;
internal sealed partial class Process
{
    // Only the system N01Compat instruction dispatcher calls this. No core binding, raw slot,
    // script callback or CSV ID crosses the boundary; the pinned ERB executes both guards itself.
    internal bool CopyCsvResetInSystemFrame(ExpressionMediator exm, InstructionLine site, string manifestPath,
        string verifiedDigest)
    {
        const string Path = "ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB";
        if (!NextBridge.IsOwnerThread || !ReferenceEquals(exm.Process, this) ||
            !ReferenceEquals(GlobalStatic.Process, this) || !ReferenceEquals(state, originalState) ||
            !ReferenceEquals(site, state.CurrentLine) || nextSceneLine != null || manifestPath != Path ||
            !String.Equals(verifiedDigest, "32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189",
                StringComparison.OrdinalIgnoreCase) || site.IsError || site.FunctionCode != FunctionCode.COPYCHARA ||
            site.Position.LineNo != 12 || site.ParentLabelLine is not { IsMethod: false, IsEvent: false,
                LabelName: "CA_RESET_CSV_SLOT", Position.LineNo: 2 } label ||
            !ReferenceEquals(GlobalStatic.LabelDictionary.GetNonEventLabel(label.LabelName), label) ||
            site.Position.Filename != label.Position.Filename ||
            site.NextLine is not InstructionLine { FunctionCode: FunctionCode.DELCHARA, Position.LineNo: 13 } next ||
            !ReferenceEquals(next.ParentLabelLine, label) || site.Argument is not SpSwapCharaArgument
                { X: VariableTerm source, Y: VariableTerm destination } ||
            !ReferenceEquals(source.Identifier, label.GetPrivateVariable("SOURCE_SLOT")) ||
            !ReferenceEquals(destination.Identifier, label.GetPrivateVariable("CHARACTER"))) return false;
        var calls = state.NextRegionCalls;
        if (calls.Count < 2 || !ReferenceEquals(calls[^1].CurrentLabel, label) ||
            calls[^1].ReturnAddress is not InstructionLine { FunctionCode: FunctionCode.TRYCALL,
                Position.LineNo: 390, ParentLabelLine.LabelName: "SOAP_RESET" } caller ||
            !ReferenceEquals(caller.ParentLabelLine, calls[^2].CurrentLabel) ||
            !ReferenceEquals(caller.ParentLabelLine, GlobalStatic.LabelDictionary.GetNonEventLabel("SOAP_RESET")))
            return false;
        long src = source.GetIntValue(exm), dest = destination.GetIntValue(exm);
        // CA_ENTITY_VALID was excluded at line 8. CopyTo mutates the existing object's fields;
        // deleting only the appended last slot on the following original instruction cannot renumber anyone.
        if (src != exm.VEvaluator.CHARANUM - 1 || dest < 1 || dest >= src)
            throw new InvalidOperationException("CA_RESET_CSV_SLOT: character slot drift");
        exm.VEvaluator.CopyChara(src, dest);
        return true;
    }

    // Original system frame only: let E order ties and permute the bound REF, never a script-supplied array.
    internal long? SortDisplayInSystemFrame(ExpressionMediator exm, InstructionLine site, string path,
        string digest, IOperandTerm[] args)
    {
        if (!NextBridge.IsOwnerThread || !ReferenceEquals(GlobalStatic.Process, this) || !ReferenceEquals(exm.Process, this) ||
            !ReferenceEquals(state, originalState) || nextSceneLine != null || !ReferenceEquals(site, state.CurrentLine) ||
            path != "ERB/ステータス表示関連/QOL_能力表示.ERB" || !String.Equals(digest,
                "8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc", StringComparison.OrdinalIgnoreCase) ||
            site.IsError || site.ParentLabelLine is not { LabelName: "QOL_SORT_LIST", Position.LineNo: 272 } label ||
            !ReferenceEquals(GlobalStatic.LabelDictionary.GetNonEventLabel(label.LabelName), label)) return null;
        string method = site.Position.LineNo switch { 300 => "EXISTVAR", 302 => "GETVAR", 309 => "ARRAYMSORTEX", _ => "" };
        bool Private(int i, string name) => args[i] is VariableTerm t && ReferenceEquals(t.Identifier, label.GetPrivateVariable(name));
        if (method == "ARRAYMSORTEX")
        {
            if (args.Length != 4 || !Private(0,"SORT_VALUES") || !Private(1,"LINKED_ARRAYS") || !Private(2,"IS_ASC") ||
                !Private(3,"CHARA_CNT") || label.GetPrivateVariable("LINKED_ARRAYS").GetLength(0) != 1 ||
                args[1].GetStrValue(exm) != "CHARA_LIST" || label.GetPrivateVariable("CHARA_LIST") is not { IsReference: true }) return null;
        }
        else
        {
            if (method == "" || args.Length != (method == "EXISTVAR" ? 2 : 1) || !Private(0,"VAR_STR")) return null;
            string key = args[0].GetStrValue(exm);
            if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"\A(?:BASE|ABL|MARK|TALENT|CFLAG):-?[0-9]+:-?[0-9]+\z")) return null;
            args = method == "EXISTVAR" ? [new SingleTerm(key), new SingleTerm(1L)] : [new SingleTerm(key)];
        }
        var native = MinorShift.Emuera.GameData.Function.FunctionMethodCreator.GetMethodList(Program.Compatibility)[method];
        return native.GetIntValue(exm, args);
    }
}
