using System;
using System.Text;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Function;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.Sub;
using EraTW.Next.KojoCore;
using Host = EraTW.Next.GEmuera;

namespace MinorShift.Emuera.GameProc;
internal sealed partial class ErbLoader
{
    private const string GfxPath = "ERB/ステータス表示関連/グラフィック特殊効果.ERB";
    private const string GfxSha = "ABC81CCE942113F249ED3F7ECFECC21BD726D2F549BB2D5ACB4413923BB17E8B";
    private static (uint Row, ulong Start, ulong End, string Args, string Method) GfxSite(string wire) => wire switch
    {
        "W52_GFX_FIRST" => (0, 0, 0, "sss", "XML_GET"),
        "qol.w52.gfx136" => (136, 4694, 4727, "si", "SPRITECREATE"),
        "qol.w52.gfx145" => (145, 5066, 5099, "si", "SPRITECREATE"),
        "qol.w52.gfx164" => (164, 5811, 5961, "ss", "XML_ADDNODE"),
        "qol.w52.gfx165" => (165, 5963, 6070, "ss", "XML_ADDNODE"),
        "qol.w52.gfx203" => (203, 7557, 7626, "s", "XML_GET"),
        "qol.w52.gfx209" => (209, 7762, 7821, "s", "XML_GET"),
        "qol.w52.gfx213" => (213, 7963, 8012, "s", "XML_REMOVENODE"),
        _ => default
    };
    private static (string Args, char Result, int Mode) GfxMethod(string wire)
    {
        var site = GfxSite(wire);
        return site.Args == null ? default : (site.Args, site.Row == 0 ? 's' : 'i', site.Row == 0 ? 1 : 6);
    }
    private static IAtomicHost GfxEndpoint(string wire) => GfxSite(wire).Args == null ? null :
        wire == "W52_GFX_FIRST" ? new GfxHost(wire) : new GfxEffect(wire);
    private sealed class GfxEffect(string wire) : GfxHost(wire), Host.IPinnedEffect
    {
        public bool Allows(DataRef source) {
            var s = GfxSite(wire);
            return BinarySource(source, s.Row, s.Start, s.End, GfxSha, Encoding.UTF8.GetBytes(GfxPath));
        }
    }
    private class GfxHost(string wire) : IAtomicHost
    {
        public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocation)
        {
            var site = GfxSite(wire);
            ServiceResult denied = new(1, default, "CAPABILITY_DENIED");
            if (site.Args == null || args.Length != site.Args.Length) return denied;
            for (int i = 0; i < args.Length; i++)
                if (args[i].Kind != (site.Args[i] == 's' ? 2 : 1) || args[i].Kind == 2 && args[i].Text == null) return denied;
            static bool Dtd(string s) => s.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase);
            UserDefinedVariableToken scratch = null;
            try {
                var med = GlobalStatic.EMediator;
                IOperandTerm[] terms;
                if (site.Row == 0) {
                    if (Dtd(args[0].Text)) return denied;
                    // A private one-cell destination: on an empty node set E leaves the previous value intact.
                    scratch = GlobalStatic.VEvaluator.VariableData.CreatePrivateVariable(new UserDefinedVariableData {
                        Name = "N01_GFX_FIRST", TypeIsStr = true, Private = true, Static = false, Lengths = [1] });
                    scratch.In();
                    scratch.SetValue(args[2].Text, [0L]);
                    terms = [new SingleTerm(args[0].Text), new SingleTerm(args[1].Text), new VariableTerm(scratch, [new SingleTerm(0L)])];
                } else if (site.Method == "SPRITECREATE") {
                    terms = [new SingleTerm(args[0].Text), new SingleTerm(args[1].Scalar)];
                } else {
                    if (!BinaryGlobals.TryGetValue("XML_GLIST", out var token) ||
                        token != GlobalStatic.IdentifierDictionary.GetVariableToken("XML_GLIST", null, false) ||
                        !token.IsString || token.IsConst || token.IsPrivate || token.IsLocal || token.IsReference ||
                        token.IsCalc || token.IsForbid || token.IsCharacterData || token.IsSavedata || token.IsGlobal ||
                        token.Dimension != 1 || token.GetLength(0) != 1 || Dtd(token.GetStrValue(med, [0L]) ?? "")) return denied;
                    var cache = new VariableTerm(token, [new SingleTerm(0L)]);
                    var path = new SingleTerm(args[0].Text);
                    if (site.Method == "XML_ADDNODE" && Dtd(args[1].Text)) return denied;
                    terms = site.Method switch {
                        "XML_ADDNODE" => [cache, path, new SingleTerm(args[1].Text), new SingleTerm(0L), new SingleTerm(1L)],
                        "XML_GET" => [cache, path, new SingleTerm(1L)], // E writes the matching RESULTS prefix only.
                        _ => [cache, path]
                    };
                }
                if (!FunctionMethodCreator.GetMethodList(Program.Compatibility).TryGetValue(site.Method, out var method) ||
                    method.ReturnType != EraType.Integer || method.CheckArgumentType(site.Method, terms) != null) return denied;
                long count = method.GetIntValue(med, terms);
                return new(0, scratch == null ? Value.I64(count) : Value.String(scratch.GetStrValue(med, [0L]) ?? ""), "OK");
            } catch (Exception e) when (e is CodeEE or ArgumentException or IndexOutOfRangeException or ArithmeticException) {
                return new(2, default, "HOST_FAULT");
            } finally { scratch?.Out(); }
        }
    }
}
