using System;
using System.Text;
using System.Text.RegularExpressions;
using EraTW.Next.KojoCore;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Function;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameView;
using MinorShift.Emuera.Sub;
using Host = EraTW.Next.GEmuera;
namespace MinorShift.Emuera.GameProc;
internal sealed partial class ErbLoader
{
    private const string IntervalWire = "host.boot22.anime_timer";
    private const string ListWire = "qol.w52.boot22_list.";
    private const string ListView = "ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT.ERB";
    private const string ListSave = "ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB";
    private const string ViewDigest = "34BD0AA95F255AB9694892A8E9003D55F55A89E55F594B242831319A4292915A";
    private const string SaveDigest = "9EF4A9C1E4E822954CB9FDAFBF8B952ED76DCFBBEDD0F76E75687272F9363F5D";
    private static bool Boot22Allows(Binding b, string n, Signature s) {
        if (b.Owner != 0 || b.Limit != 0 || b.Scope != 1 || b.Permission != 4 || s.Role != 8 || s.Id != b.SignatureId) return false;
        if (n == "GETANIMETIMER") return b.Mode == 1 && s.Result == 1 && s.Parameters.IsEmpty;
        if (n == IntervalWire) return b.Mode == 6 && s.Result == 0 && s.Parameters is [1];
        if (n == Host.PackageSession.PlayerInput) return b.Mode == 4 && s.Result == 0 && s.Parameters is [1];
        if (n == "host.boot22.continue_error") return b.Mode == 4 && s.Result == 0 && s.Parameters.IsEmpty;
        if (n.StartsWith(ListWire, StringComparison.Ordinal)) return b.Mode == 4 && s.Result == 1 && (n switch {
            ListWire + "get" or ListWire + "getattr" => s.Parameters is [2],
            ListWire + "add" or ListWire + "column" => s.Parameters is [2, 2],
            ListWire + "attr" => s.Parameters is [2, 2, 2],
            ListWire + "cell" => s.Parameters is [2, 1, 1, 1, 1, 2, 2],
            _ => false });
        return b.Mode == 6 && (Boot22Pattern(n) != null ? s.Result == 1 && s.Parameters is [2] :
            n is ("host.boot22.left" or "host.boot22.center" or "host.boot22.right" or "host.boot22.resetbg" or
                "host.boot22.clearbox" or "host.boot22.timer100") && s.Result == 0 && s.Parameters.IsEmpty);
    }
    private static string Boot22Pattern(string n) => n switch {
        "qol.w52.boot22_sprite.child" => @"\Amob_appearance_-?[0-9]{1,19}_-?[0-9]{1,19}\z",
        "qol.w52.boot22_sprite.mob" => @"\A(立絵|顔絵)_(服|裸)_(通常|笑顔|憤怒)_-?[0-9]{1,19}\z",
        "qol.w52.boot22_sprite.shop" => @"\A(顔絵|立絵)_(服|裸)_(通常|笑顔|憤怒)_MOB_-?[0-9]{1,19}\z",
        "qol.w52.boot22_sprite.cache" => @"\ADAIRICN_((立絵|顔絵)_(服|裸)_[0-5]|(底|前)_(服|裸)|脸_[0-5])\z",
        _ => null
    };
    private static IAtomicHost Boot22Endpoint(string n) => n == "GETANIMETIMER" ? new Boot22Read() :
        n == Host.PackageSession.PlayerInput ? new PlayerEntry() :
        n.StartsWith(ListWire, StringComparison.Ordinal) ||
        n.StartsWith("host.boot22.", StringComparison.Ordinal) || Boot22Pattern(n) != null ? new Boot22Ui(n) : null;
    private sealed class PlayerEntry : IAtomicHost {
        private readonly long[] zero = [0];
        public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocation) {
            var token = GlobalStatic.VariableData.GetSystemVariableToken("PLAYER");
            if (args is not [{ Kind: 1 }] || token is not { Code: VariableCode.PLAYER, IsInteger: true,
                    Dimension: 1, IsCharacterData: false, IsForbid: false, IsPrivate: false, IsLocal: false,
                    IsReference: false, IsConst: false, IsCalc: false } || token.GetLength(0) != 200 ||
                !ReferenceEquals(token, GlobalStatic.IdentifierDictionary.GetVariableToken("PLAYER", null, false)))
                return new(1, default, "CAPABILITY_DENIED");
            token.SetValue(args[0].Scalar, zero);
            return new(0, default, "OK");
        }
    }
    private sealed class Boot22Read : IAtomicHost {
        public ServiceResult Invoke(uint c, ReadOnlySpan<Value> a, ulong call) => a.IsEmpty ?
            new(0, Value.I64(GlobalStatic.Console.AnimeTimer), "OK") : new(1, default, "CAPABILITY_DENIED");
    }
    // Only the installed ERH cells, not a system VariableCode or a same-shaped replacement.
    private static bool ListStorage(string name, out VariableToken token)
    {
        if (!BinaryGlobals.TryGetValue(name, out token) || token is not UserDefinedVariableToken {
                IsStatic: true, IsPrivate: false, IsLocal: false, IsReference: false, IsConst: false,
                IsCalc: false, IsForbid: false, IsCharacterData: false, IsGlobal: false } || token.Name != name ||
            !ReferenceEquals(token, GlobalStatic.IdentifierDictionary.GetVariableToken(name, null, false))) return false;
        return name switch {
            "CHRLIST" => !token.IsSavedata && token.IsInteger && token.VariableType == typeof(long) &&
                token.Dimension == 1 && token.GetLength(0) == 310,
            "COLUMN_NAME" => !token.IsSavedata && token.IsString && token.VariableType == typeof(string) &&
                token.Dimension == 2 && token.GetLength(0) == 10 && token.GetLength(1) == 12,
            "LIST_BY_DT_XML" => token.IsSavedata && token.IsString && token.VariableType == typeof(string) &&
                token.Dimension == 1 && token.GetLength(0) == 1,
            _ => false
        };
    }

    private static bool ListXmlPath(string path, bool attribute)
    {
        // CNT+1 comes from XML_GET's node count. A short or empty result is still a valid read.
        const string index = @"\[(?<i>[1-9][0-9]{0,9})\]";
        const string group = "XML_COLUMN_GROUP" + index + "/";
        const string column = "XML_COLUMN_NAME" + index + "/";
        const string read = @"XML_PER_PAGE/text\(\)|XML_LIST_COLOR" + index + @"/text\(\)|" +
            "XML_FILTER_(?:TARGET|OPR|NUMBER)" + index + "|" + group + @"(?:text\(\)|@CG_NAME_FIX|" + column + @"text\(\))";
        const string attr = group + column + "@(?:VAR|TYPE|LEN|FIX)";
        var match = Regex.Match(path, @"\A/ROOT/(?:" + (attribute ? attr : read) + @")\z");
        if (!match.Success) return false;
        foreach (Capture i in match.Groups["i"].Captures)
            if (!int.TryParse(i.Value, out _)) return false;
        return true;
    }

    private static bool ListNumber(string text) => long.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign,
        System.Globalization.CultureInfo.InvariantCulture, out long n) && n.ToString(System.Globalization.CultureInfo.InvariantCulture) == text;

    private static bool ListXmlNode(string xml)
    {
        // Only the three active /ROOT writers. Names are text, never another subtree.
        var match = Regex.Match(xml, @"\A(?:<(?<tag>XML_PER_PAGE|XML_LIST_COLOR)>(?<n>-?[0-9]{1,19})</\k<tag>>|" +
            @"<XML_COLUMN_GROUP CG_NAME_FIX='(?<n>-?[0-9]{1,19})'>[^<]*</XML_COLUMN_GROUP>)\z");
        return match.Success && ListNumber(match.Groups["n"].Value);
    }

    // The pinned helper at TEMP_CHARA_LIST_BY_DT_FUNC:305 only reads these
    // seven character arrays. Keep its lookup *inside* E's DT_CELL_SET try.
    private sealed class ListValue(VariableTerm actor, string name, FunctionMethodTerm element) : IOperandTerm(EraType.Integer)
    {
        public override long GetIntValue(ExpressionMediator exm)
        {
            // Evaluate the actuals before the helper's SELECTCASE, even for a bad name.
            long index = actor.GetIntValue(exm);
            long field = element.GetIntValue(exm);
            if (name is not ("ABL" or "TALENT" or "CFLAG" or "BASE" or "MAXBASE" or "MARK" or "TCVAR"))
                throw new CodeEE("ARG_VARNAME未定义为变量名 ARG_VARNAME=" + name);
            var bank = GlobalStatic.VariableData.GetSystemVariableToken(name);
            if (!BinaryCell(bank, name, false, 2)) throw new CodeEE("invalid character array");
            return new VariableTerm(bank, [new SingleTerm(index), new SingleTerm(field)]).GetIntValue(exm);
        }
        public override string GetStrValue(ExpressionMediator exm) => new SingleTerm(GetIntValue(exm)).Str;
        public override double GetFloatValue(ExpressionMediator exm) => new SingleTerm(GetIntValue(exm)).GetFloatValue(exm);
    }

    private static ServiceResult ListEffect(string wire, ReadOnlySpan<Value> args)
    {
        ServiceResult denied = new(1, default, "CAPABILITY_DENIED");
        if (!Host.NextBridge.IsOwnerThread) return denied;
        var med = GlobalStatic.EMediator;
        var methods = FunctionMethodCreator.GetMethodList(Program.Compatibility);
        string operation;
        IOperandTerm[] terms;
        if (wire == ListWire + "cell") {
            if (args is not [{Kind: 2, Text: "DATATABLE_FOR_CHARALIST"}, {Kind: 1}, {Kind: 1}, {Kind: 1}, {Kind: 1},
                             {Kind: 2, Text: not null}, {Kind: 2, Text: not null}] || !Config.DisableBeforeErrorThrow ||
                !ListStorage("COLUMN_NAME", out var col) || !ListStorage("CHRLIST", out var actors) ||
                !methods.TryGetValue("TOINT", out var convert) || convert.ReturnType != EraType.Integer) return denied;
            // No eager axis checks: E reads the column after the table lookup, outside its value catch.
            var column = new VariableTerm(col, [new SingleTerm(args[2].Scalar), new SingleTerm(args[3].Scalar)]);
            var actor = new VariableTerm(actors, [new SingleTerm(args[4].Scalar)]);
            var element = new FunctionMethodTerm(convert, [new SingleTerm(args[6].Text)]);
            operation = "DT_CELL_SET";
            terms = [new SingleTerm(args[0].Text), new SingleTerm(args[1].Scalar), column,
                     new ListValue(actor, args[5].Text, element), new SingleTerm(1L)];
        } else {
            // E uses LoadXml on the in-memory string. Reject DTDs before either document can be parsed.
            static bool DeclaresEntities(string xml) => xml.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
                xml.Contains("<!ENTITY", StringComparison.OrdinalIgnoreCase);
            if (args.IsEmpty || !ListStorage("LIST_BY_DT_XML", out var token)) return denied;
            foreach (var a in args)
                if (a.Kind != 2 || a.Text == null || DeclaresEntities(a.Text)) return denied;
            string path = args[0].Text;
            var xpath = new SingleTerm(path);
            var zero = new SingleTerm(0L);
            var one = new SingleTerm(1L);
            var doc = new VariableTerm(token, [zero]);
            if (DeclaresEntities(doc.GetStrValue(med))) return denied;
            const string group = "/ROOT/XML_COLUMN_GROUP[last()]";
            switch (wire) {
                case ListWire + "get" or ListWire + "getattr" when args.Length == 1 && ListXmlPath(path, wire == ListWire + "getattr"):
                    operation = "XML_GET";
                    // Use the source's actual destination. E writes only the matching prefix (none on an empty set).
                    var results = GlobalStatic.VariableData.GetSystemVariableToken("RESULTS");
                    if (!BinaryCell(results, "RESULTS", true, 1) ||
                        !ReferenceEquals(results, GlobalStatic.IdentifierDictionary.GetVariableToken("RESULTS", null, false))) return denied;
                    var dest = new VariableTerm(results, [zero]);
                    terms = wire == ListWire + "get" ? [doc, xpath, dest] : [doc, xpath, dest, one];
                    break;
                case ListWire + "add" when args.Length == 2 && path == "/ROOT" && ListXmlNode(args[1].Text):
                    operation = "XML_ADDNODE";
                    terms = [doc, xpath, new SingleTerm(args[1].Text)];
                    break;
                case ListWire + "column" when args.Length == 2 && path == group &&
                        Regex.IsMatch(args[1].Text, @"\A<XML_COLUMN_NAME>[^<]*</XML_COLUMN_NAME>\z"):
                    operation = "XML_ADDNODE";
                    terms = [doc, xpath, new SingleTerm(args[1].Text), zero, one];
                    break;
                case ListWire + "attr" when args.Length == 3 && path == group + "/XML_COLUMN_NAME[last()]" &&
                        (args[1].Text == "VAR" || args[1].Text is ("LEN" or "TYPE" or "FIX") && ListNumber(args[2].Text)):
                    operation = "XML_ADDATTRIBUTE";
                    terms = [doc, xpath, new SingleTerm(args[1].Text), new SingleTerm(args[2].Text), zero, one];
                    break;
                default: return denied;
            }
        }
        if (!methods.TryGetValue(operation, out var method) || method.ReturnType != EraType.Integer ||
            method.CheckArgumentType(operation, terms) != null) return denied;
        return new(0, Value.I64(method.GetIntValue(med, terms)), "OK");
    }

    private sealed class Boot22Ui(string n) : IAtomicHost, Host.IPinnedEffect {
        private static readonly string TitleDigest = Host.TitleLoadSite.Pin.Digest.ToUpperInvariant();
        // The packer reads the same literal list. Only active 4.981 statements
        // are included, with their original spelling before comment stripping.
        private static (string Hash, string Path, (uint Row, ulong Start, ulong Stop, string Text)[] Sites)[] AlignmentFiles() =>
        [
            ("34BD0AA95F255AB9694892A8E9003D55F55A89E55F594B242831319A4292915A", "ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT.ERB",
             [(1053, 43565, 43581, "ALIGNMENT CENTER"),
              (1056, 43638, 43652, "ALIGNMENT LEFT")]),
            ("F8CBD0782E2512F5D752F3AE064A9EE4024AF27DA8AE671B5634333F333617EF", "ERB/DLC/SEX_TATTOO/SEX_TATTOO.ERB",
             [(741, 19339, 19357, "ALIGNMENT CENTER"),
              (745, 19440, 19456, "ALIGNMENT LEFT")]),
            ("02DF4FCF559B7EEBD3E42C135D8A4E5930E2676F0847B3FB2E2BC6FA74E47EB5", "ERB/TITLE.ERB",
             [(63, 1676, 1693, "ALIGNMENT CENTER"),
              (75, 2301, 2316, "ALIGNMENT LEFT"),
              (95, 3228, 3247, "ALIGNMENT CENTER"),
              (111, 3593, 3610, "ALIGNMENT LEFT")]),
            ("A49AB9A582FC16A9574FD2984F2E5479DC5C7E080EACE77EC3C30EC285E47B33", "ERB/fromEN/MISC.ERB",
             [(183, 5608, 5625, "ALIGNMENT RIGHT"),
              (199, 6165, 6180, "ALIGNMENT LEFT")]),
            ("83F78A7B95089499BC78B030E9D59E622614FDE3995347167B060EDA339E480C", "ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/雾雨迷境/M_KOJO_K11_2_イベント.ERB",
             [(4401, 168789, 168808, "ALIGNMENT CENTER"),
              (4405, 168989, 169006, "ALIGNMENT LEFT"),
              (4467, 172925, 172946, "ALIGNMENT CENTER"),
              (4470, 173030, 173049, "ALIGNMENT LEFT"),
              (4473, 173129, 173149, "ALIGNMENT RIGHT"),
              (4476, 173232, 173253, "ALIGNMENT CENTER"),
              (4479, 173334, 173353, "ALIGNMENT LEFT")]),
            ("473B1674DFA499CB754FDFD6DC2B0108D0255E8084BC051FF7F7BD3875471132", "ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/雾雨迷境/帮助少女行动☆！/M_KOJO_K11_1_帮助行动代码.ERB",
             [(29, 741, 761, "alignment center"),
              (34, 949, 967, "alignment LEFT")]),
            ("A9198A850172DDA94107080112EE73B6EFA8273E65C085BEE213FC16B10B0E6B", "ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/雾雨迷境/自定义类/M_KOJO_K11_2_自制.ERB",
             [(90, 2654, 2670, "ALIGNMENT CENTER"),
              (95, 2738, 2752, "ALIGNMENT LEFT")]),
            ("E6A7CEBB16C7E1E678A440C4BBD5ACE227625CC8A27C1DD5F622CC582FA68189", "ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント_1001(UPDATE.erb",
             [(18, 628, 645, "ALIGNMENT CENTER"),
              (19, 647, 662, "ALIGNMENT LEFT")]),
            ("7698AF05BB43C41A2BB68DAE76089008711DB090734D7C4B59DEA1F6EE2A6EDA", "ERB/口上・メッセージ関連/個人口上/062 Kaguya [輝夜]/輝夜-天朝自制/M_KOJO_K62_1_日常系コマンド.ERB",
             [(2396, 96423, 96442, "ALIGNMENT CENTER"),
              (2399, 96557, 96574, "ALIGNMENT LEFT")]),
            ("1513188967267A0FBE545E2A4E0BD9386C2A0147C67B9D1DCAF25923DBC7AAB9", "ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_02_日常系コマンド.ERB",
             [(9931, 399757, 399776, "ALIGNMENT CENTER"),
              (9934, 399903, 399920, "ALIGNMENT LEFT")]),
            ("E95E23B5C337A81FBB567A3FD038053BC44560DF276CAD6D5E3B3B56B223C35C", "ERB/口上・メッセージ関連/個人口上/111 Clownpiece [クラウンピース]/クラウンピース/M_KOJO_K111_日常系コマンド.ERB",
             [(5689, 217955, 217973, "ALIGNMENT CENTER"),
              (5692, 218095, 218111, "ALIGNMENT LEFT")]),
            ("83EF80BF7280FA9C926677FEA4260C0D8770A04F6003348E160D8F738CF32298", "ERB/口上・メッセージ関連/個人口上/140 Megumu [龍]/夜空的碎片龙/M_KOJO_K140_イベント.ERB",
             [(222, 11606, 11622, "ALIGNMENT CENTER"),
              (237, 12119, 12133, "ALIGNMENT LEFT"),
              (241, 12318, 12334, "ALIGNMENT CENTER"),
              (255, 12942, 12956, "ALIGNMENT LEFT")]),
            ("3A86CCDB0EEDC3AE346BDB041092C1AAF96E1ACB4D77266DE6B151FAA46BF5B1", "ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB",
             [(816, 25497, 25567, "ALIGNMENT CENTER"),
              (868, 27215, 27229, "ALIGNMENT LEFT")]),
        ];

        private static readonly (string Hash, byte[] Path, (uint, ulong, ulong, string)[] Sites)[] AlignmentPins =
            Array.ConvertAll(AlignmentFiles(), f => (f.Hash, Encoding.UTF8.GetBytes(f.Path), f.Sites));

        private static bool AlignmentSource(DataRef src, string text) {
            foreach (var (hash, path, sites) in AlignmentPins)
                foreach (var (row, start, stop, original) in sites)
                    if (original.Equals(text, Config.SCVariable) && BinarySource(src, row, start, stop, hash, path))
                        return true;
            return false;
        }

        public bool Allows(DataRef src) {
            bool pin(string path, string hash, params (uint row, ulong start, ulong stop)[] spans) {
                foreach (var (r,a,b) in spans)
                    if (BinarySource(src,r,a,b,hash,Encoding.UTF8.GetBytes(path))) return true;
                return false;
            }
            return n switch {
                ListWire + "get" => pin(ListView, ViewDigest, (195,8462,8544),(201,8696,8774),(203,8810,8885),(205,8918,8996),
                    (210,9081,9151),(217,9316,9400),(219,9440,9541),(222,9695,9811)),
                ListWire + "getattr" => pin(ListView, ViewDigest, (224,9852,9981),(226,10021,10151),(228,10198,10327),(230,10373,10502)),
                ListWire + "cell" => pin(ListView, ViewDigest, (325,14330,14471),(327,14485,14634)),
                "host.boot22.continue_error" => pin(ListView, ViewDigest, (931,38975,38985)),
                ListWire + "add" => pin(ListSave, SaveDigest, (863,27165,27251),(870,27371,27536),(904,29346,29446)),
                ListWire + "column" => pin(ListSave, SaveDigest, (875,27624,27768)),
                ListWire + "attr" => pin(ListSave, SaveDigest, (876,27770,27915),(877,27917,28069),(878,28071,28225),(879,28227,28382)),
                "qol.w52.boot22_sprite.child" => pin("ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_APPEARANCE.ERB","0B58BA623F9020FE868C964094FB1AEE271ABCD82FDA77C14C50675E5D246B4D",(206,6684,6736)),
                "host.boot22.center" => AlignmentSource(src, "ALIGNMENT CENTER"),
                "host.boot22.left" => AlignmentSource(src, "ALIGNMENT LEFT"),
                "host.boot22.right" => AlignmentSource(src, "ALIGNMENT RIGHT"),
                "host.boot22.clearbox" => pin("ERB/DLC/开锁系统.ERB","C4998D8834EF6EF7554681060A732F2D91ABE468973CE84C3058F4AA0486A722",(230,10803,10817)),
                "host.boot22.resetbg" => pin(Host.TitleLoadSite.Pin.Path, TitleDigest, (19,303,315)) ||
                    pin("ERB/SHOP関連/TUTORIAL.ERB","347FB282609423AE6AC9C19A55E371741DF3750557A7CAB53E04EFD3161ACDDF",(901,78464,78476)),
                IntervalWire =>
                    pin("ERB/キャラデータ/Chara_data_25_藍.ERB","618C03BD01D0A5D11A4A7274AA449682C6B0E525348DB1A9BA6CDEE60D036078",
                        (280,9611,9630),(282,9640,9664)) ||
                    pin("ERB/キャラデータ/Chara_data_2_る～こと.ERB","E3F0E33690AED513C8A63ADAC06B7CFB6DE2EBBAE85AD864D672EBE2EAED866D",
                        (255,8619,8638),(257,8648,8672)) ||
                    pin("ERB/魔改内容/PRINT系/Toolkits.ERB","D49E3EF66A0E56C5F09E9286EA27FA77D16EE6552E9A3966F24135CB6541988C",
                        (318,9767,9783),(325,9955,9976)),
                "host.boot22.timer100" => pin(Host.TitleLoadSite.Pin.Path, TitleDigest, (22,337,354)) ||
                    pin("ERB/イベント関連/EVENTCOMEND.ERB","C2B31AC69523074A8B4EFD3810D7E1F29200619AB581914E1948961E9E13E006",(24,769,786)) ||
                    pin("ERB/SHOP関連/OPTION.ERB","07ED5482621572A6305A7DDE5BBE5565517B433D23CEEDDAC8BDDA8220CE362B",(1005,29231,29249)),
                "qol.w52.boot22_sprite.mob" => pin("ERB/ステータス表示関連/モブ子表示.ERB","BBEF87154FAEDA98D7FD83615CDC779BA0C7DD4A0A9CC45E3D32E085A720082D",(159,6714,6764),(160,6766,6816),(161,6818,6868),(162,6870,6920),(163,6922,6972),(164,6974,7024),(165,7026,7076),(166,7078,7128),(167,7130,7180),(168,7182,7232),(169,7234,7284),(170,7286,7336)),
                "qol.w52.boot22_sprite.shop" => pin("ERB/ステータス表示関連/モブ店員関連.ERB","52D7D2912E27802FDFAFBDF38B13931731C1DC61E5277BE3FAA8E9FC6C01DB24",(568,21701,21749),(569,21751,21799),(570,21801,21849),(571,21851,21899),(572,21901,21949),(573,21951,21999)),
                "qol.w52.boot22_sprite.cache" => pin("ERB/魔改内容/DAIRICN_PLAYER_SPRITE.ERB","91D22A4A21F5061B91EB97F404954DE64B7CD7977381552F1E480B0D36556BB5",(70,3644,3715),(79,3836,3884),(84,3962,4010),(91,4111,4148)),
                _ => false
            };
        }
        public ServiceResult Invoke(uint c, ReadOnlySpan<Value> a, ulong call) {
            ServiceResult denied = new(1,default,"CAPABILITY_DENIED");
            if (n == "host.boot22.continue_error" && a.IsEmpty)
                throw new CodeEE("REPEAT, FOR, WHILE, DOの中以外でCONTINUE文が使われました");
            if (n.StartsWith(ListWire, StringComparison.Ordinal)) return ListEffect(n, a);
            if (n == IntervalWire) {
                if (a is not [{ Kind: 1, Scalar: >= 0 and <= short.MaxValue }]) return denied;
                GlobalStatic.Console.setRedrawTimer((int)a[0].Scalar);
                return new(0, default, "OK");
            }
            if (Boot22Pattern(n) is {} pattern) {
                if (a is not [{ Kind: 2 }] || a[0].Text is not {} name || name.Length > 80 || !Regex.IsMatch(name, pattern)) return denied;
                if (!FunctionMethodCreator.GetMethodList(Program.Compatibility).TryGetValue("SPRITEDISPOSE",out var f) ||
                    f.ReturnType != EraType.Integer) return denied;
                return new(0, Value.I64(f.GetIntValue(GlobalStatic.EMediator, [new SingleTerm(name)])), "OK");
            }
            if (!a.IsEmpty) return denied;
            switch (n) {
                case "host.boot22.left": GlobalStatic.Console.Alignment = DisplayLineAlignment.LEFT; break;
                case "host.boot22.center": GlobalStatic.Console.Alignment = DisplayLineAlignment.CENTER; break;
                case "host.boot22.right": GlobalStatic.Console.Alignment = DisplayLineAlignment.RIGHT; break;
                case "host.boot22.clearbox": GlobalStatic.MainWindow.clear_richText(); break;
                case "host.boot22.resetbg": GlobalStatic.Console.SetBgColor(Config.BackColor); break;
                case "host.boot22.timer100": GlobalStatic.Console.setRedrawTimer(100); break;
                default: return denied;
            }
            return new(0,default,"OK");
        }
    }
}
