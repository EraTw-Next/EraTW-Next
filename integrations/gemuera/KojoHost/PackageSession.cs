#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EraTW.Next.KojoCore;
using static EraTW.Next.GEmuera.PackageReader;

namespace EraTW.Next.GEmuera;

// Values are data only. The host's static schema, not a field spelling or a
// D1 ordinal, determines which fully validated items may reach the scheduler.
public sealed record LegacyValue(byte Tag, long Number = 0, string? Text = null,
    ImmutableArray<LegacyValue> Values = default, ImmutableArray<string> Fields = default);
public readonly record struct LegacyRoute(string Domain, uint ActorNo, string Author, string EventClass,
    string EventKey, string Variant);

// Independent W1 event identities. The sender can also choose other children
// at these lines, so a path or a line alone never confers a root layout.
internal readonly record struct SenderSite(uint Line, string Path, uint Header)
{
    internal const string Sender = "ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB";
    internal const string Digest = "a6c1adb407d491797540f31e75492b0e9ef141d61715c1e6087ffde3a18d59c5";
    private const string Personal = "ERB/口上・メッセージ関連/個人口上/";
    private const string Book = Personal + "049 Satori [さとり]/天空录觉/M_KOJO_K49_";
    internal ImmutableArray<byte> Types => Line == 194 ? [2, 1, 1] : [1, 1];
    // The two EVENT sites also share the frozen-arm table. SPEVENT is
    // matched against the selected physical CALL at full import.
    internal bool Covers(ulong start, ulong stop) => Line switch
    {
        194 => (start, stop) == (6974UL, 7053UL),
        196 => (start, stop) == (7064UL, 7135UL),
        106 => start < stop,
        _ => false
    };

    internal static SenderSite? Find(LegacyRoute route)
    {
        if (route is not { Domain: "kojo", EventClass: "event", Variant: "" }) return null;
        if (route is { ActorNo: 97, Author: "OwO自制正邪", EventKey: "M_KOJO_EVENT_K97_12" })
            return new(196, Personal + "097 Seija [正邪]/OwO自制正邪/NO.1M_KOJO_K97_OwO_事件系.ERB", 1215);
        if (route is not { ActorNo: 49, Author: "天空录觉" }) return null;
        uint header = route.EventKey switch
        {
            "M_KOJO_SPEVENT_K49_1" => 380, "M_KOJO_SPEVENT_K49_2" => 418, "M_KOJO_SPEVENT_K49_3" => 613,
            "M_KOJO_EVENT_K49_5" => 1513, "M_KOJO_EVENT_K49_6" => 1545, "M_KOJO_EVENT_K49_7" => 1712,
            "M_KOJO_EVENT_K49_8" => 1917, "M_KOJO_EVENT_K49_11" => 2439, "M_KOJO_EVENT_K49_12" => 2525,
            "M_KOJO_EVENT_K49_13" => 2732, "M_KOJO_EVENT_K49_14" => 2778, "M_KOJO_EVENT_K49_15" => 2852,
            "M_KOJO_EVENT_K49_16" => 3189, "M_KOJO_EVENT_K49_18" => 4040, "M_KOJO_EVENT_K49_19" => 4263,
            "M_KOJO_EVENT_K49_20" => 4429, "M_KOJO_EVENT_K49_21" => 4582, "M_KOJO_EVENT_K49_22" => 4770,
            "M_KOJO_EVENT_K49_23" => 5605, "M_KOJO_EVENT_K49_24" => 5683, "M_KOJO_EVENT_K49_25" => 5736,
            "M_KOJO_EVENT_K49_26" => 5784, "M_KOJO_EVENT_K49_27" => 6068, "M_KOJO_EVENT_K49_28" => 6213,
            "M_KOJO_EVENT_K49_29" => 6512, "M_KOJO_EVENT_K49_30" => 6558,
            _ => 0
        };
        if (header != 0) return new(header < 1513 ? 106u : 196u, Book + "イベント.ERB", header);
        header = route.EventKey switch
        {
            "M_KOJO_EVENT_K49_CHILD_RAISING_登下校" => 126, "M_KOJO_EVENT_K49_CHILD_RAISING_食事" => 137,
            "M_KOJO_EVENT_K49_CHILD_RAISING_BATH" => 150, "M_KOJO_EVENT_K49_CHILD_RAISING_SLEEPING" => 161,
            "M_KOJO_EVENT_K49_CHILD_RAISING_OYASUMI" => 172, "M_KOJO_EVENT_K49_CHILD_RAISING_TOY" => 177,
            "M_KOJO_EVENT_K49_CHILD_RAISING_OTHER" => 188, _ => 0
        };
        return header == 0 ? null : new(194, Book + "育児イベント.ERB", header);
    }
}

internal readonly record struct SenderRoot(PackageKey Key, NodeRef Entry, NodeRef Child, SenderSite Site,
    ulong Start, ulong Stop, RootInputs Inputs);
public readonly record struct LegacySite(LegacyRoute Route, uint Binding, int Index, int Count,
    string Path, string Digest, uint Line, ulong Start, ulong Stop);
public sealed record LegacyItem(ushort Operation, DataRef Source, LegacyValue Payload, LegacySite Site);
public sealed record LegacyEntry(Binding Binding, ImmutableArray<LegacyItem> Items);

// D1 CALL 16: the native target and both scalar arguments are host-owned.
internal static class TitleLoadSite
{
    internal const string Name = "title.real_time_save", Manage = "shop.real_time_save";
    internal const string Save = "shop.save";
    internal const uint ManageWait = uint.MaxValue - 2;
    internal static LegacySite SaveShop(uint id) => new(new("system", uint.MaxValue, "", "compat", Save, "USERSHOP:412"),
        id, 0, 1, "ERB/SHOP関連/SHOP.ERB", "971dc7b519e98e0888824f5c89a64fda4073dfc3a7ac3aaf5708397ad08c1235", 412, 12736, 12761);
    internal static LegacySite Shop(uint id) => new(new("system", uint.MaxValue, "", "compat", Manage, "USERSHOP:415"),
        id, 0, 1, "ERB/SHOP関連/SHOP.ERB", "971dc7b519e98e0888824f5c89a64fda4073dfc3a7ac3aaf5708397ad08c1235", 415, 12793, 12812);
    internal const uint Wait = uint.MaxValue;
    internal static readonly LegacySite Pin = new(new("system", uint.MaxValue, "", "compat", Name, "SYSTEM_TITLE:120"),
        1, 0, 1, "ERB/TITLE.ERB", "02df4fcf559b7eebd3e42c135d8a4e5930e2676f0847b3fb2e2bc6fa74e47eb5", 120, 3728, 3757);
}

internal static class TitleDemoSite
{
    internal const int Interval = 33, Frames = 6572;
    internal static bool Matches((string Path, string Digest, uint First, uint Last, uint Occurrence,
        ulong Start, ulong Stop) source, uint line) =>
        source.Path == TitleLoadSite.Pin.Path && source.Digest == TitleLoadSite.Pin.Digest &&
        source.First == line && source.Last == line && source.Occurrence == 1 &&
        (line, source.Start, source.Stop) is (145, 4203, 4306) or (166, 5105, 5196) or (167, 5198, 5209);
}

// D1 11. Never infer a destination from package arguments or a label suffix.
internal static class PhaseSite
{
    internal const uint Wait = uint.MaxValue - 1, SnapshotWait = uint.MaxValue - 3;
    internal static readonly LegacySite Snapshot = new(new("system", uint.MaxValue, "", "scene", "COM444", "COM444:94"),
        0, 0, 1, "ERB/コマンド関連/COMF/日常系/COMF444 女の子を物色.ERB",
        "bca8869a19eba5bf48e33b3b2ff1118f32b5169790cdad3efaa981a33365531a", 94, 2513, 2578);
    internal const string First = "begin.first", Shop = "begin.shop", Train = "begin.train";
    internal const string After = "begin.aftertrain", End204 = "begin.aftertrain.end204",
        End527 = "begin.aftertrain.end527", Sleep = "begin.aftertrain.sleep";
    internal static readonly ImmutableArray<string> AfterSites = [After, End204, End527, Sleep];
    internal static bool IsAfter(string name) => AfterSites.Contains(name);
    internal static bool IsBegin(string name) => name is First or Shop or Train || IsAfter(name);
    internal static LegacySite Pin(string name, uint id)
    {
        LegacySite Site(string owner, string path, string hash, uint line, ulong start, ulong end) =>
            new(new("system", uint.MaxValue, "", "compat", name, owner + ":" + line.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                id, 0, 1, path, hash, line, start, end);
        return name switch
        {
            After => Site("COM403", "ERB/コマンド関連/COMF/日常系/COMF403 休憩.ERB", "9079a2e03d6b0b592a0394bec9e4913fe1293996dfb8a8e1d4b9f3741bde917d", 35, 897, 913),
            Sleep => Site("OYASUMI", "ERB/コマンド関連/COMF/日常系/COMF402 就寝.ERB", "f6142b434978cc08d682679bc62fab63c527d4d4fb9867e3b290993073427bb0", 166, 4364, 4380),
            End204 => Site("EVENTCOMEND", "ERB/イベント関連/EVENTCOMEND.ERB", "c2b31ac69523074a8b4efd3810d7e1f29200619ab581914e1948961e9e13e006", 204, 8239, 8255),
            End527 => Site("EVENTCOMEND", "ERB/イベント関連/EVENTCOMEND.ERB", "c2b31ac69523074a8b4efd3810d7e1f29200619ab581914e1948961e9e13e006", 527, 21500, 21516),
            First => Site("SYSTEM_TITLE", TitleLoadSite.Pin.Path, TitleLoadSite.Pin.Digest, 115, 3663, 3674),
            Shop => Site("EVENTFIRST", "ERB/SYSTEM.ERB", "406566e961eabf2ec4cb566457b97cf44e52068ee43b59029756a35871183825", 30, 599, 609),
            Train => Site("USERSHOP", "ERB/SHOP関連/SHOP.ERB", "971dc7b519e98e0888824f5c89a64fda4073dfc3a7ac3aaf5708397ad08c1235", 325, 10130, 10141),
            _ => throw new PackageException("PACK_CAPABILITY")
        };
    }
}

// The D1 item names the stripped instruction. Core provenance still includes
// the physical indentation; neither record carries a path or slot argument.
internal static class RestoreSite
{
    internal const string Character = "load-character", Mob = "load-character.mob", Live = "load-live";
    internal const uint CharacterWait = 0xfffffffb, MobWait = 0xfffffffa, LiveWait = 0xfffffff9;
    internal const string SavePath = "ERB/魔改内容/qol/隨時操作存檔.ERB";
    internal const string SaveHash = "8ed1a3ec8946ece6ce2461f2927cfe7109b5e0f2fcf8d3cb41739d09e4c20d92";
    internal const string GeneratorPath = "ERB/コマンド関連/COMF/日常系/MOBGIRL_GENERATOR.ERB";
    internal const string GeneratorHash = "43a3055d4055c34a505288ed0fe195dc2db5f8bda46471b77f2be1b8cc0988b2";
    internal const string CsvPath = "ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB";
    internal const string CsvHash = "32575487432ea3f60f1f62b623d0d28059127c457db00066ee908ecdee64a189";
    internal const string CommonHash = "2d9835abb58299c7913d7e573f4bd30f168e988e07a0cbd30cd0a1f27d1a479c";
    internal static LegacySite Pin(string name, uint id)
    {
        LegacySite Site(string variant, string path, string hash, uint line, ulong start, ulong stop) =>
            new(new("system", uint.MaxValue, "", "compat", name, variant), id, 0, 1, path, hash, line, start, stop);
        return name switch
        {
            Character when id is >= 1 and <= 14 => Site("CA_LOAD_CSV_SLOT:28", CsvPath, CsvHash, 28, 797, 811),
            Mob when id is >= 1 and <= 15 => Site("COM444:122", PhaseSite.Snapshot.Path, PhaseSite.Snapshot.Digest, 122, 3240, 3260),
            Live when id is >= 1 and <= 16 => Site("HANDLE_SAVE_SLOT_ACTION:295", SavePath, SaveHash, 295, 9090, 9117),
            _ => throw new PackageException("PACK_CAPABILITY")
        };
    }
}

// D1 CALL to a closed refusal only. No plugin name or operands cross the wire.
internal static class RefusalSite
{
    // Indexed in the same order as the compiler's reserved wait IDs. No
    // operand, fallback, or execution endpoint belongs to these CALL pins.
    internal const uint First = 0xffffffe0, Last = 0xffffffec;
    private static readonly (string Name, uint Line, ulong Start, ulong Stop)[] Pins =
    [
        ("denied.0150", 150, 7547, 7566), ("denied.0177", 177, 8713, 8732),
        ("denied.0070", 70, 3099, 3152), ("denied.0194", 194, 6974, 7053),
        ("denied.0196", 196, 7064, 7135), ("denied.0267", 267, 9230, 9302),
        ("denied.0361", 361, 12081, 12148), ("denied.0565", 565, 17550, 17615),
        ("denied.0769", 769, 23044, 23129), ("denied.1135", 1135, 33032, 33104),
        ("denied.1179", 1179, 34088, 34169),
        ("denied.1317", 1317, 37971, 38052), ("denied.1322", 1322, 38297, 38379)
    ];
    internal static string Wire(uint wait) => Pins[wait - First].Name;
    internal static bool Known(string name) => Pins.Any(p => p.Name == name);
    internal static LegacySite Pin(string name, uint id)
    {
        var p = Pins.Single(x => x.Name == name);
        bool personal = p.Line is 150 or 177;
        string owner = personal ? "EVENT_49_1014" :
            p.Line is 1317 or 1322 ? "KOJO_MESSAGE_PALAMCNG_CHECK" : "KOJO_MESSAGE_SEND";
        return new(new("system", uint.MaxValue, "", "compat", name, $"{owner}:{p.Line}"), id, 0, 1,
            personal ? "ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント_1014(偷胖次).erb"
                     : "ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB",
            personal ? "c2ad78e3ef2e2be96edeecc4959596e61fbb4977c14aa7aea28d62183d7fd2c8"
                     : "a6c1adb407d491797540f31e75492b0e9ef141d61715c1e6087ffde3a18d59c5",
            p.Line, p.Start, p.Stop);
    }
    internal static IEnumerable<LegacySite> Permits()
    {
        foreach (var p in Pins)
            for (uint id = 1; id <= 20 + Pins.Length; ++id) yield return Pin(p.Name, id);
    }
}

internal static class SharpSite
{
    internal const string First = "callsharp.offline.35", Second = "callsharp.offline.36";
    internal const uint FirstWait = 0xfffffff8, SecondWait = 0xfffffff7;
    internal static LegacySite Pin(string name, uint id)
    {
        LegacySite Site(string variant, uint line, ulong start, ulong stop) =>
            new(new("system", uint.MaxValue, "", "compat", name, variant), id, 0, 1,
                "ERB/DLC/AI对话补丁/对话调用.erb", "c2ae5eb54cd3335c27018d2197c378c90a6e50fea8a5277a8a135ca5f2e25206",
                line, start, stop);
        return name switch
        {
            First when id is >= 1 and <= 19 => Site("CHAT_ACTION:35", 35, 848, 902),
            Second when id is >= 2 and <= 20 => Site("CHAT_ACTION:36", 36, 904, 953),
            _ => throw new PackageException("PACK_CAPABILITY")
        };
    }
}

// Kept with the decoder so even a permissive host callback cannot widen the
// two D1 exceptions. Binding numbers are dense among selected legacy grants.
internal static class TimedSites
{
    internal const string Integer = "timed-int-nofocus", Text = "timed-text-nofocus";
    internal static IEnumerable<(LegacySite Site, ushort Op)> All()
    {
        static LegacySite Pin(uint id, string name, string variant, string path, string hash,
            uint line, ulong start, ulong end) => new(new("system", uint.MaxValue, "", "compat", name, variant),
                id, 0, 1, path, hash, line, start, end);
        const string map = "ERB/魔改内容/qol/qol_MAP.ERB";
        const string digest = "5db8ea36aedf3ddea51ed99e2e48673987531080a1cdcdead9c7089456040777";
        for (uint id = 1; id <= 17; ++id)
            yield return (Pin(id, Integer, "SYSTEM_TITLE:88", "ERB/TITLE.ERB",
                "02df4fcf559b7eebd3e42c135d8a4e5930e2676f0847b3fb2e2bc6fa74e47eb5", 88, 3114, 3151), 192);
        for (uint id = 1; id <= 18; ++id)
        {
            yield return (Pin(id, Text, "QOL_COM400:54", map, digest, 54, 1614, 1645), 194);
            yield return (Pin(id, Text, "QOL_COM604:417", map, digest, 417, 11795, 11826), 194);
        }
    }

    internal static bool Matches(string name, Signature sig) => sig.Result == 0 && (name switch
    {
        Integer => sig.Parameters is [1, 1, 1, 2],
        Text => sig.Parameters is [1, 2, 1, 2],
        _ => false
    });

    internal static bool Valid(string name, LegacyItem item)
    {
        if (item.Site.Route.EventKey != name || !All().Contains((item.Site, item.Operation)) ||
            item.Payload.Values.IsDefault || item.Payload.Number != 0 || item.Payload.Text != null ||
            item.Payload is not { Tag: 4, Values: [var time, var fallback, var display, var caption] } ||
            display != new LegacyValue(1, 0)) return false;
        return item.Operation == 192
            ? time == new LegacyValue(1, 20000) && fallback == new LegacyValue(1, 2) &&
                caption == new LegacyValue(2, Text: "开始播放DEMO")
            : time == new LegacyValue(1, 2000) && fallback == new LegacyValue(2, Text: "UPDATE") &&
                caption == new LegacyValue(2, Text: "");
    }
}

// The W2 verifier takes an immutable graph. Build only a routed entry's static
// closure at run time, and hold its pages until the last frame has returned.
public sealed partial class PackageSession : IDisposable
{
    private readonly PackageReader reader;
    private readonly Dictionary<uint, BlockLease> held = new();
    private readonly Dictionary<uint, (byte Role, string Name)> symbols = new();
    private readonly Dictionary<uint, Signature> signatures = new();
    private readonly List<Binding> bindings = new();
    private readonly Dictionary<string, uint> eventKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<NodeRef, CoreProgram> dispatched = new();
    // Metadata only. These symbols are not dispatch entries and cannot start a graph.
    private readonly HashSet<string> functions = new(StringComparer.OrdinalIgnoreCase);
    internal bool HasFunction(string name, bool ignoreCase) =>
        functions.TryGetValue(name, out var original) && (ignoreCase || original == name);
    private readonly uint dispatchClass;
    internal static bool IsDispatch(string name) => name.StartsWith("dispatch.", StringComparison.Ordinal);
    internal bool RequiresDispatch => bindings.Any(b => b.Mode == 5 && IsDispatch(Name(b)));
    private bool LegacyBinding(Binding b) => b.Mode == 5 && !IsDispatch(Name(b));
    internal bool DispatchRoute(in PackageKey key) => dispatchClass != 0 && key.EventClass == dispatchClass;
    private readonly Dictionary<string, string> paths = new(StringComparer.Ordinal);
    private readonly HashSet<uint> formats = new();
    private readonly Queue<NodeRef> pending = new();
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private string location = "";
    private bool disposed;
    public PackageKey Title { get; private set; }
    public PackageIdentity Identity => reader.Identity;
    public long FirstEntryTicks { get; private set; }
    public PackageIndex Index => reader.Index;
    internal IReadOnlyList<Binding> Grants => bindings;
    internal string Name(Binding binding) => Symbol(binding.NameId, 6);
    internal string VerifiedSignature(Binding binding) => Symbol(binding.SignatureId, 8);
    internal bool IsCompat(NodeRef target) => reader.Kind(target.Block) == 2;

    // Resolve host-owned names once, without walking route leaves or opening
    // any legacy body. Actual dispatch must still verify the selected record.
    internal PackageKey BindSite(LegacyRoute route)
    {
        uint Id(byte role, string name)
        {
            if (name.Length == 0 && role is 2 or 5) return 0;
            foreach (var pair in symbols)
                if (pair.Value.Role == role && pair.Value.Name == name) return pair.Key;
            throw new PackageException("PACK_CAPABILITY", $"missing service symbol {role}:{name}");
        }
        return new(Id(1, route.Domain), route.ActorNo, Id(2, route.Author), Id(3, route.EventClass),
            Id(4, route.EventKey), Id(5, route.Variant));
    }
    internal PackageSession(PackageReader reader)
    {
        this.reader = reader;
        byte previous = 0;
        byte[] last = [];
        uint domain = 0, scene = 0, title = 0;
        foreach (uint id in reader.Catalog)
        {
            if (reader.Kind(id) == 7) continue;
            using var page = reader.Acquire(id);
            for (uint n = 1; n <= page.Count; ++n)
            {
                var r = new Cursor(page.Record(n), this);
                uint code = r.U();
                if (reader.Kind(id) == 5)
                {
                    byte role = r.B();
                    var name = r.Take(r.Count());
                    Check(code == symbols.Count + 1 && role is >= 1 and <= 10 &&
                        (role > previous || role == previous && name.SequenceCompareTo(last) > 0));
                    previous = role; last = name.ToArray();
                    string text = String(name);
                    symbols.Add(code, (role, text));
                    if (role == 8) signatures.Add(code, ParseSignature(code, text));
                    if (role == 9) formats.Add(code);
                    if (role == 1 && text == "system") domain = code;
                    if (role == 3 && text == "scene") scene = code;
                    if (role == 3 && text == "dispatch") dispatchClass = code;
                    if (role == 4 && text.StartsWith('@'))
                        Check(text.Length is > 1 and <= 513 && functions.Add(text[1..]), "PACK_SYMBOL");
                    else if (role == 4) eventKeys.Add(text, code);
                    if (role == 4 && text == "SYSTEM_TITLE") title = code;
                }
                else
                {
                    var b = new Binding(code, r.U(), r.U(), r.B(), r.B(), r.H(), r.U(), r.I());
                    Check(code == bindings.Count + 1 && b.Mode is >= 1 and <= 7 && b.Scope is >= 1 and <= 5 &&
                        b.Permission <= 7 && b.Limit >= 0 && signatures.ContainsKey(b.SignatureId));
                    string name = Symbol(b.NameId, 6);
                    if (RefusalSite.Known(name) || name is RestoreSite.Character or RestoreSite.Mob or RestoreSite.Live or SharpSite.First or SharpSite.Second)
                        Check(b.Mode == 5 && signatures[b.SignatureId] is { Parameters.IsEmpty: true, Result: 0 }, "PACK_CAPABILITY");
                    if (b.Mode == 3 && (reader.Caps & 16) == 0 ||
                        reader.Authorize?.Invoke(b, name, signatures[b.SignatureId]) != true)
                    {
                        string label = name.Length <= 128 && !name.Any(char.IsControl) ? name : $"symbol#{b.NameId}";
                        throw new PackageException("PACK_CAPABILITY",
                            $"block={id} offset={reader.Offset(id)} record={n} binding={code} name={label} mode={b.Mode} signature={b.SignatureId}");
                    }
                    if (b.Mode == 5) Check(b is { Scope: 1, Permission: 4, Owner: 0, Limit: 0 } &&
                        (reader.Caps & 2) != 0 && (IsDispatch(name)
                            ? CoreProgram.DispatchSignature(name, signatures[b.SignatureId])
                            : reader.ApproveItem != null), "PACK_CAPABILITY");
                    bindings.Add(b);
                }
                r.End();
            }
        }
        var sharp = bindings.Where(b => Name(b) is SharpSite.First or SharpSite.Second).ToArray();
        Check(sharp.Length == 0 || sharp.Length == 2 && Name(sharp[0]) == SharpSite.First &&
            Name(sharp[1]) == SharpSite.Second && sharp[1].Id == sharp[0].Id + 1, "PACK_CAPABILITY");
        Check(domain != 0 && scene != 0 && title != 0, "PACK_ROUTE");
        Title = new(domain, uint.MaxValue, 0, scene, title, 0);
    }

    private static string String(ReadOnlySpan<byte> bytes)
    {
        Check(!bytes.IsEmpty && !bytes.StartsWith("\uFEFF"u8) && !bytes.Contains((byte)0));
        return Utf8.GetString(bytes);
    }
    private string Symbol(uint id, byte role) => symbols.TryGetValue(id, out var s) && s.Role == role ? s.Name :
        throw new PackageException("PACK_DECODE", $"symbol={id} role={role}");
    private static Signature ParseSignature(uint id, string name)
    {
        static byte TypeOf(string t) => t switch { "Void" => 0, "I64" => 1, "Text" => 2, "Bool" => 3,
            _ => throw new PackageException("PACK_DECODE", "signature") };
        int split = name.IndexOf(")->", StringComparison.Ordinal);
        Check(split >= 1 && name[0] == '(');
        var args = split == 1 ? ImmutableArray<byte>.Empty : name[1..split].Split(',').Select(TypeOf).ToImmutableArray();
        Check(!args.Contains((byte)0));
        return new(id, args, TypeOf(name[(split + 3)..]));
    }
    private (string Path, string Digest, uint First, uint Last, uint Occurrence, ulong Start, ulong Stop) Source(ReadOnlySpan<byte> data)
    {
        var r = new Cursor(data, this);
        string path = Symbol(r.U(), 7);
        var digest = r.Take(32);
        string hex = Hex(digest);
        uint first = r.U(), last = r.U(), occurrence = r.U();
        ulong start = r.L(), end = r.L();
        r.End();
        location = $"source={path}:{first}-{last}";
        Check(!path.Contains('\\') && !path.Contains(':') && path.Split('/').All(p => p is not ("" or "." or "..")) &&
            digest.ContainsAnyExcept((byte)0) && (paths.TryAdd(path, hex) || paths[path] == hex) &&
            first != 0 && first <= last && occurrence != 0 && start < end);
        return (path, hex, first, last, occurrence, start, end);
    }
    internal (string Path, string Digest, uint First, uint Last, uint Occurrence, ulong Start, ulong Stop)
        ExecutedSource(DataRef reference) => Source(Data(reference, 7));

    // Record provenance while decoding the actual graph, not a package-supplied
    // list of privileged functions. A shared callee reachable through an authored
    // edge cannot acquire the authority of its other (system) callers.
    private readonly HashSet<NodeRef> systemWaits = new();
    private readonly HashSet<uint> systemEffects = new();
    private readonly HashSet<NodeRef> wideEntries = new();
    private readonly HashSet<NodeRef> nonSceneRoots = new();
    internal bool WideEntry(NodeRef entry) => wideEntries.Contains(entry);

    // Unlike core frame.* (always <=1000), wide.* is an atomic host service.
    // Its only storage is the declaration of the active physical entry.
    private void CheckWide(Dictionary<NodeRef, Node> nodes, HashSet<NodeRef> unsafeNodes)
    {
        var sites = nodes.Where(p => p.Value is Effect { Capability: > 0 } e &&
            Name(bindings[(int)e.Capability - 1]).StartsWith("wide.", StringComparison.Ordinal))
            .Select(p => p.Key).ToHashSet();
        if (sites.Count == 0) return;
        // A foreign source anywhere in a calling entry taints that entire
        // entry, not only the suffix reachable from that statement. A pure
        // expression call cannot reach an Effect (checked by CoreProgram).
        var parents = new Dictionary<NodeRef, List<NodeRef>>();
        var foreign = new HashSet<NodeRef>(nonSceneRoots);
        var seenOwners = new HashSet<string>();
        foreach (var (entry, start) in nodes)
        {
            if (start.Entry == null) continue;
            var src = ExecutedSource(start.Sources[0]);
            bool graph = src.Path == "ERB/魔改内容/qol/qol_graph_init.ERB" &&
                src.Digest == "d4596a29a017f9b68ab4cefa6ee6a4e53782683cadeae351070c52f239130426";
            bool menu = src.Path == "ERB/fromEN/QOL/QoL_ALCOHOLMENU.ERB" &&
                src.Digest == "c6dd81fbf84ce48ccef9c783b7b36cfc297d8c85d080f70dbe0ab779af5cc327";
            var pin = graph ? (172u, 7804UL, 7864UL) : (12u, 399UL, 441UL);
            int pins = graph || menu ? start.Sources.Skip(1).Count(r => ExecutedSource(r) ==
                (src.Path, src.Digest, pin.Item1, pin.Item1, 1u, pin.Item2, pin.Item3)) : 0;
            if (pins != 0) Check(pins == 1 && seenOwners.Add(src.Path), "PACK_CAPABILITY");
            var todo = new Stack<NodeRef>();
            var visited = new HashSet<NodeRef>();
            bool guarded = false, used = false;
            long bank = graph ? 19 : 10;
            void Push(NodeRef n) { if (n != default && visited.Add(n)) todo.Push(n); }
            Push(entry);
            while (todo.TryPop(out var key))
            {
                var node = nodes[key];
                if (unsafeNodes.Contains(key)) foreign.Add(entry);
                foreach (var reference in node.Sources)
                {
                    var s = ExecutedSource(reference);
                    if (s.Path.Split('/').Contains("口上・メッセージ関連")) foreign.Add(entry);
                    if (pins != 0) Check(s.Path == src.Path && s.Digest == src.Digest && s.Occurrence == 1 &&
                        s.First == s.Last && (graph ? s.First is >= 148 and <= 248 : s.First is >= 2 and <= 89),
                        "PACK_CAPABILITY");
                }
                switch (node)
                {
                    case Say s: Push(s.Next); break;
                    case Branch b: foreach (var a in b.Arms) Push(a.Target); Push(b.Otherwise); break;
                    case Pool p: foreach (var g in p.Groups) Push(g.Target); break;
                    case Interact w:
                        foreach (var o in w.Options) Push(o.Target);
                        Push(w.Accepted); Push(w.Retry); Push(w.Expired); Push(w.Refresh); break;
                    case Call c:
                        if (!parents.TryGetValue(c.Target, out var callers)) parents[c.Target] = callers = [];
                        callers.Add(entry);
                        Push(c.Next); break;
                    case Effect e:
                        Push(e.Next);
                        if (pins == 0 || e.Capability == 0) break;
                        var grant = bindings[(int)e.Capability - 1];
                        string name = Name(grant);
                        if (name.StartsWith("frame.", StringComparison.Ordinal))
                        {
                            Check(e.Args[0] is Literal cell && cell.Value.Scalar != bank, "PACK_CAPABILITY");
                            if (name == "frame.s.s.captures")
                                Check(e.Args is [_, _, Literal count, _, _] && count.Value.Scalar != bank, "PACK_CAPABILITY");
                            guarded |= grant.Mode == 2; // core dynamic checkpoint barrier on this entry
                        }
                        if (!name.StartsWith("wide.", StringComparison.Ordinal)) break;
                        Check(sites.Remove(key) && name.StartsWith("wide.d.i.", StringComparison.Ordinal) &&
                            e.Args[0] is Literal id && id.Value.Scalar == bank && e.Args[1] is Literal,
                            "PACK_CAPABILITY");
                        long size = ((Literal)e.Args[1]).Value.Scalar;
                        Check(size == (graph ? 1500 : 1200), "PACK_CAPABILITY");
                        if (name.EndsWith(".offset", StringComparison.Ordinal))
                            Check(graph && e.Args[2] is Literal { Value.Scalar: 15 }, "PACK_CAPABILITY");
                        used = true;
                        break;
                }
            }
            if (used) { Check(guarded, "PACK_CAPABILITY"); wideEntries.Add(entry); }
        }
        Check(sites.Count == 0, "PACK_CAPABILITY");
        var ancestors = new HashSet<NodeRef>(wideEntries);
        var pendingParents = new Stack<NodeRef>(ancestors);
        while (pendingParents.TryPop(out var target))
        {
            Check(!foreign.Contains(target), "PACK_CAPABILITY");
            if (parents.TryGetValue(target, out var callers))
                foreach (var caller in callers) if (ancestors.Add(caller)) pendingParents.Push(caller);
        }
    }
    private CoreProgram? systemProgram;
    private PackageKey systemRoot;
    private bool SystemSource(DataRef reference)
    {
        var origin = ExecutedSource(reference);
        return origin.Occurrence == 1 && origin.Path.StartsWith("ERB/", StringComparison.Ordinal) &&
            origin.Path.EndsWith(".ERB", StringComparison.OrdinalIgnoreCase) &&
            !origin.Path.Any(char.IsControl) && origin.Path.Split('/').All(p =>
                p != "個人口上" && p == p.Trim() && !p.EndsWith('.'));
    }

    internal bool SystemGraph(CoreProgram program, PackageKey root) =>
        ReferenceEquals(program, systemProgram) && root == systemRoot;
    internal bool CanEnterSystem(uint capability) => systemEffects.Contains(capability);
    internal bool SystemWaitAt(NodeRef cursor) => systemWaits.Contains(cursor);
    private NodeRef mobGenerator;
    internal bool MobGeneratorAt(NodeRef target) => mobGenerator != default && mobGenerator == target;

    internal (string Path, string Digest, uint First, uint Last, uint Occurrence, ulong Start, ulong Stop)
        WaitSource(NodeRef cursor)
    {
        if (!held.TryGetValue(cursor.Block, out var page) || reader.Kind(cursor.Block) != 1) return default;
        var r = new Cursor(page.Record(cursor.Node), this);
        if (r.B() != 4 || r.B() > 1 || r.H() != 1) return default;
        return ExecutedSource(new(r.U(), r.U()));
    }

    // v1 has no IntButton kind. Only these physical SP_INPUT instructions
    // may narrow an ordinary integer wait to E's current button generation.
    internal bool ButtonInputAt(NodeRef cursor, long fallback)
    {
        var source = WaitSource(cursor);
        return ButtonInputSource(source, fallback);
    }

    // The isolated four-file reader has no interactive host. Only the host
    // build supplies the additional W4 daily sites.
    static partial void MatchDailyButton((string Path, string Digest, uint First, uint Last,
        uint Occurrence, ulong Start, ulong Stop) source, long fallback, ref bool accepted);

    internal static bool ButtonInputSource((string Path, string Digest, uint First, uint Last,
        uint Occurrence, ulong Start, ulong Stop) source, long fallback)
    {
        bool daily = false;
        MatchDailyButton(source, fallback, ref daily);
        if (daily) return true;
        if (source.Path != "ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB" ||
            source.Digest != "ef0eeb7ec3386787ea3a40a5361e9715ba23877bf4e59d73eee9684f3504c157" ||
            source.Occurrence != 1 || source.First != source.Last) return false;
        return (source.First, source.Start, source.Stop, fallback) is (974, 52814, 52832, 1) or
            (1158, 67202, 67223, 1) or (1324, 79918, 79939, 0) or (2030, 126914, 126931, 1) or
            (2595, 170879, 170896, 1) or (3030, 208304, 208323, 1) or (4075, 284802, 284819, 1);
    }

    private bool RestoreCaller(Call call, uint wait)
    {
        if (call.Sources.Length != 1 || call.Destination != 0) return false;
        var source = ExecutedSource(call.Sources[0]);
        if (wait == RestoreSite.LiveWait)
            return source == (RestoreSite.SavePath, RestoreSite.SaveHash, 68u, 68u, 1u, 1794UL, 1860UL) && call.Args.Length == 3;
        return source == (PhaseSite.Snapshot.Path, PhaseSite.Snapshot.Digest, 117u, 117u, 1u, 3117UL, 3172UL) &&
            call.Args is [Read { Args: [Literal { Value: { Kind: 1, Scalar: 0 } }] } actor,
                Literal { Value: { Kind: 2, Text: "TEMP_MOB" } }] &&
            Name(bindings[checked((int)actor.Binding - 1)]) is "RANDOM_CHARANUM" or "erh.RANDOM_CHARANUM";
    }

    private static uint QolFrameLine(string name) => name switch
    {
        "frame.d.s.qolexists" or "frame.s.s.qolexists" => 300,
        "frame.d.s.qolvalue" or "frame.s.s.qolvalue" => 302,
        "frame.d.i.qolsort" => 309,
        _ => 0
    };

    private void CheckTitleDemo(Dictionary<NodeRef, Node> nodes, Effect play)
    {
        bool At(Node n, uint line) => n.Entry == null && n.Sources.Length == 1 &&
            TitleDemoSite.Matches(ExecutedSource(n.Sources[0]), line);
        bool Action(Node n, string name) => n is Effect { Capability: > 0, Destination: 0, Args.IsEmpty: true } e &&
            Name(bindings[checked((int)e.Capability - 1)]) == name && At(e, 167);
        Check(At(play, 145) && play.Destination == 0 && play.Args is [Literal { Value.Kind: 2, Value.Text: "BADAPPLE" }] &&
            nodes[play.Next] is Interact { Kind: 1, Timing: 1, Prompt.Segments.IsEmpty: true, Options.IsEmpty: true,
                Deadline: Literal { Value.Kind: 1, Value.Scalar: TitleDemoSite.Frames * TitleDemoSite.Interval },
                DefaultValue: Literal { Value.Kind: 0 } } hold && At(hold, 166) &&
            hold.Retry == default && hold.Refresh == default && hold.Expired == hold.Accepted &&
            nodes[hold.Accepted] is Effect close && Action(close, "aa.close") &&
            Action(nodes[close.Next], "host.stop_sound"), "PACK_CAPABILITY");
    }

    internal const string PlayerInput = "host.boot22.player";
    // A required procedure actual can reach PLAYER:0 only at one of the
    // physical declarations. Verify the decoded entry before exposing it.
    private bool PlayerEntry(Effect effect) =>
        effect is { Entry: { Flags: 1 } signature, Args: [Local { Slot: 1 }], Destination: 0, Sources.Length: 1 }
        && signatures[signature.SignatureId].Parameters is [1]
        && ExecutedSource(effect.Sources[0]) is
            ("ERB/コマンド関連/COMF/700 自慰系/COMF702 セルフフェラ(慰).ERB",
                "8e3b8f8494aee357aff1fb33b961ed20418307946f5d61412c534788ad822bfe", 60, 60, 1, 1905, 1924) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF708 秘貝開帳(慰).ERB",
                "c56713c3511f678d7d7b5e2c9ac42be03c04bf87f18c6190f66c5a220bb23511", 62, 62, 1, 1882, 1901) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF712 胸揉み(慰).ERB",
                "1b609d20cb87fdfdf8a3993a6179bc0e3c12474e8992a951e862a16d6b84d993", 55, 55, 1, 1593, 1614) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF713 アナル開帳(慰).ERB",
                "72aaae5a76e0e1c98b44c602921284ca333f980fa4d17e715f2063f079c95bcc", 62, 62, 1, 1874, 1893) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF742 クリキャップ(慰).ERB",
                "b2ed0745c31bb2562de03ee725a58a6e95f12acb341ab73457f5a97c13091a26", 49, 49, 1, 1370, 1391) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF743 オナホール(慰).ERB",
                "5e4f9b63fc7d773a9dcbf16870b1d86a9a53981c0d25c42c3475f56f68b23d56", 50, 50, 1, 1471, 1492) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF744 バイブ(慰).ERB",
                "6865de13a847f19f04199f9df95f4ee0585687dd0e087be5bea458ff7b46c118", 74, 74, 1, 2035, 2056) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF745 アナルバイブ(慰).ERB",
                "28383ad27070f1fbd120bee0a7ef34ed228afaac81b326f6bce42253ac037a43", 58, 58, 1, 1753, 1774) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF746 アナルビーズ(慰).ERB",
                "72330822f8c6e95a22173eb0334f328bd865e3bb99b8a7eb3150a77bd792e525", 67, 67, 1, 1971, 1992) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF747 ニプルキャップ(慰).ERB",
                "5cb4bfdef331b6e88c0942748035c8160875799ad88bb011aa75e601ddd187ba", 47, 47, 1, 1366, 1387) or
            ("ERB/コマンド関連/COMF/700 自慰系/COMF748 搾乳機(慰).ERB",
                "c72402d5348431ff87d92dee1042533a503b817953013a608a1f66a7fde9f804", 47, 47, 1, 1409, 1430);

    private void CheckSystemEdges(Dictionary<NodeRef, Node> nodes, bool dispatchedGraph, NodeRef entry = default)
    {
        // The dynamic graph contains exactly the resolved target and its entire
        // static closure (including expression calls). Never merge its authority
        // into the caller's, even for an already cached nested dispatch.
        if (dispatchedGraph)
        {
            foreach (var node in nodes.Values)
            {
                Check(node.Sources.All(SystemSource), "PACK_CAPABILITY");
                Check(node is not Interact { WaitId: TitleLoadSite.Wait or TitleLoadSite.ManageWait or
                    PhaseSite.Wait or PhaseSite.SnapshotWait or RestoreSite.CharacterWait or RestoreSite.MobWait or
                    RestoreSite.LiveWait or SharpSite.FirstWait or SharpSite.SecondWait }, "PACK_CAPABILITY");
                if (node is not Effect { Capability: > 0 } effect) continue;
                var binding = bindings[checked((int)effect.Capability - 1)];
                string name = Name(binding);
                Check(!name.StartsWith("wide.", StringComparison.Ordinal) && QolFrameLine(name) == 0 &&
                    !LegacyBinding(binding) && !name.StartsWith("system.", StringComparison.Ordinal) &&
                    !name.StartsWith("qol.", StringComparison.Ordinal) && !name.StartsWith("host.tr_", StringComparison.Ordinal) &&
                    name is not ("aa.play" or PlayerInput or "host.clear_memory" or "write.NO" or "write.erh.NEW_SAVE_MARK"), "PACK_CAPABILITY");
            }
            return;
        }
        bool wide = bindings.Any(b => Name(b).StartsWith("wide.", StringComparison.Ordinal));
        if (!wide && !bindings.Any(b => Name(b) is "aa.play" or PlayerInput || Name(b).StartsWith("system.", StringComparison.Ordinal) || QolFrameLine(Name(b)) != 0 ||
            b.Mode == 5 && Name(b) is RestoreSite.Character or RestoreSite.Mob or RestoreSite.Live or
                SharpSite.First or SharpSite.Second)) return;
        var unsafeNodes = new HashSet<NodeRef>();
        var queue = new Queue<NodeRef>();
        void Visit(NodeRef key)
        {
            if (key != default && unsafeNodes.Add(key)) queue.Enqueue(key);
        }
        foreach (var (key, node) in nodes)
            if (!node.Sources.All(SystemSource)) Visit(key);
        void Drain(uint omitCaller = 0, bool confirm = false, bool rootOnly = false)
        {
            while (queue.TryDequeue(out var key))
            {
                switch (nodes[key])
                {
                    case Say say: Visit(say.Next); break;
                    case Branch branch:
                        foreach (var arm in branch.Arms) Visit(arm.Target);
                        Visit(branch.Otherwise); break;
                    case Pool pool:
                        foreach (var group in pool.Groups) Visit(group.Target);
                        break;
                    case Interact wait:
                        foreach (var choice in wait.Options) Visit(choice.Target);
                        Visit(wait.Accepted); Visit(wait.Retry); Visit(wait.Expired); Visit(wait.Refresh); break;
                    case Effect e:
                        if (omitCaller == RestoreSite.MobWait && e.Capability > 0 &&
                            Name(bindings[checked((int)e.Capability - 1)]) == "system.delete-character" &&
                            e.Sources.Length == 1 && ExecutedSource(e.Sources[0]) == (PhaseSite.Snapshot.Path,
                                PhaseSite.Snapshot.Digest, 121u, 121u, 1u, 3210UL, 3236UL) &&
                            nodes[e.Next] is Interact { WaitId: RestoreSite.MobWait }) break;
                        Visit(e.Next); break;
                    case Call call:
                        if (rootOnly) { Visit(call.Next); break; }
                        if (confirm || omitCaller is not (RestoreSite.CharacterWait or RestoreSite.LiveWait) ||
                            !RestoreCaller(call, omitCaller)) Visit(call.Target);
                        if (call.Sources.Length == 1 && call.Destination == 0)
                        {
                            if (omitCaller == PhaseSite.SnapshotWait && ExecutedSource(call.Sources[0]) ==
                                (PhaseSite.Snapshot.Path, PhaseSite.Snapshot.Digest, 83u, 83u, 1u, 2045UL, 2226UL)) break;
                            if (confirm && ExecutedSource(call.Sources[0]) ==
                                (RestoreSite.SavePath, RestoreSite.SaveHash, 292u, 292u, 1u, 9022UL, 9036UL)) break;
                        }
                        Visit(call.Next); break;
                }
            }
        }
        Drain();
        if (wide) CheckWide(nodes, unsafeNodes);
        // FrameOwner proves the currently executing capability, not a cursor.
        // Require ALL its possible sites in this exact graph to be clean. This
        // also handles statements carrying additional declaration provenance.
        var denied = new HashSet<uint>();
        foreach (var (key, node) in nodes)
        {
            if (entry != default && node is Interact { WaitId: SharpSite.FirstWait or SharpSite.SecondWait })
                Check(!unsafeNodes.Contains(key), "PACK_CAPABILITY");
            if (entry != default && node is Interact && !unsafeNodes.Contains(key)) systemWaits.Add(key);
            if (node is not Effect { Capability: > 0 } effect) continue;
            string service = Name(bindings[checked((int)effect.Capability - 1)]);
            if (service == PlayerInput)
            {
                Check(!unsafeNodes.Contains(key) && !nonSceneRoots.Contains(key) && PlayerEntry(effect), "PACK_CAPABILITY");
                continue;
            }
            if (service == "aa.play")
            {
                Check(!unsafeNodes.Contains(key) && Index.Resolve(Title, out var root) &&
                    (entry == default || root == entry), "PACK_CAPABILITY");
                CheckTitleDemo(nodes, effect);
            }
            if (service == "system.title-globals")
            {
                var pin = TitleLoadSite.Pin;
                Check(Index.Resolve(Title, out var title) && (entry == default || title == entry) &&
                    nodes.TryGetValue(title, out var start) && start is Effect { Capability: > 0, Destination: 0,
                        Args: [Literal { Value.Kind: 1, Value.Scalar: 1 }] } clear &&
                    Name(bindings[checked((int)clear.Capability - 1)]) == "clear-lines" && clear.Next == key &&
                    effect.Sources.Length == 4 &&
                    ExecutedSource(effect.Sources[0]) == (pin.Path, pin.Digest, 12u, 12u, 1u, 212UL, 222UL) &&
                    ExecutedSource(effect.Sources[1]) == (pin.Path, pin.Digest, 13u, 13u, 1u, 224UL, 239UL) &&
                    ExecutedSource(effect.Sources[2]) == (pin.Path, pin.Digest, 14u, 14u, 1u, 241UL, 251UL) &&
                    ExecutedSource(effect.Sources[3]) == (pin.Path, pin.Digest, 15u, 15u, 1u, 253UL, 263UL),
                    "PACK_CAPABILITY");
            }
            uint line = QolFrameLine(service);
            if (line != 0)
            {
                if (unsafeNodes.Contains(key) || effect.Sources.Length != 1 ||
                    ExecutedSource(effect.Sources[0]) is not
                    ("ERB/ステータス表示関連/QOL_能力表示.ERB", "8f871acefa95faa22f3058f314a26ecc36d079e0191491529b1f55f1f92e12cc",
                     var first, var last, 1, _, _) || first != line || last != line)
                    throw new PackageException("PACK_CAPABILITY", "QOL sort source");
            }
            else if (!service.StartsWith("system.", StringComparison.Ordinal)) continue;
            if (entry == default) continue;
            (unsafeNodes.Contains(key) ? denied : systemEffects).Add(effect.Capability);
        }
        if (entry == default) return; // union verification confers no runtime authority
        systemEffects.ExceptWith(denied);
        // A parked callee exposes no arguments to the scheduler. Cut just the
        // audited call edge; any remaining path to it denies that transfer.
        void RequireEdge(uint id, bool confirm = false)
        {
            if (!systemWaits.Any(k => ((Interact)nodes[k]).WaitId == id)) return;
            unsafeNodes.Clear();
            Visit(entry);
            Drain(id, confirm);
            systemWaits.RemoveWhere(k => ((Interact)nodes[k]).WaitId == id && unsafeNodes.Contains(k));
        }
        RequireEdge(PhaseSite.SnapshotWait);
        RequireEdge(RestoreSite.CharacterWait);
        RequireEdge(RestoreSite.MobWait);
        RequireEdge(RestoreSite.LiveWait);
        RequireEdge(RestoreSite.LiveWait, confirm: true);

        // FrameOwner supplies the entry, not the caller. Only a unique direct
        // CALL from COM444:73 can reach this target at depth two. No nested
        // use of MAKE_YUKIZURI may inherit the replacement privilege.
        if (!systemEffects.Any(id => Name(bindings[(int)id - 1]) == "system.delete-character")) return;
        unsafeNodes.Clear();
        Visit(entry);
        Drain(rootOnly: true);
        var direct = unsafeNodes.Select(k => nodes[k]).OfType<Call>().ToArray();
        var generators = direct.Where(c => c.Destination == 0 && c.Args.Length == 3 && c.Sources.Length == 1 &&
            ExecutedSource(c.Sources[0]) == (PhaseSite.Snapshot.Path, PhaseSite.Snapshot.Digest,
                73u, 73u, 1u, 1645UL, 1695UL)).ToArray();
        if (generators is [var generator] && direct.Count(c => c.Target == generator.Target) == 1)
            mobGenerator = generator.Target;
    }

    internal LegacyRoute RouteIdentity(PackageKey key) => new(Symbol(key.Domain, 1), key.ActorNo,
        key.Author == 0 ? "" : Symbol(key.Author, 2), Symbol(key.EventClass, 3), Symbol(key.EventKey, 4),
        key.Variant == 0 ? "" : Symbol(key.Variant, 5));

    internal SenderSite? SenderAt(PackageKey key) =>
        key.ActorNo is 49 or 97 && key.Author != 0 && key.Variant == 0 ? SenderSite.Find(RouteIdentity(key)) : null;
    internal SenderRoot? ActiveSender { get; private set; }

    private SenderRoot CheckSender(Dictionary<NodeRef, Node> nodes, PackageKey key, NodeRef root, SenderSite site)
    {
        if (nodes.GetValueOrDefault(root) is not Call { Entry: { Flags: 1 } entry, Sources.Length: 3 } call ||
            nodes.GetValueOrDefault(call.Next) is not Return { Entry: null, Disposition: 255 } tail ||
            nodes.GetValueOrDefault(call.Target) is not { Entry: { Flags: 1 } child } body ||
            !signatures.TryGetValue(entry.SignatureId, out var sig) ||
            !signatures.TryGetValue(child.SignatureId, out var target))
            throw new PackageException("PACK_CAPABILITY", "sender root shape");
        var source = ExecutedSource(call.Sources[0]);
        var header = ExecutedSource(call.Sources[1]);
        var first = ExecutedSource(call.Sources[2]);
        // Source pools are page-local. A separately encoded body and adapter
        // can refer to the same authenticated span through different DataRefs.
        Check(source.Path == SenderSite.Sender && source.Digest == SenderSite.Digest && source.First == site.Line &&
            source.Last == site.Line && site.Covers(source.Start, source.Stop) && source.Occurrence == 1 && header.Path == site.Path &&
            header.First == site.Header && header.Last == site.Header && header.Occurrence == 1 &&
            first.Path == site.Path && first.Digest == header.Digest && first.First >= site.Header &&
            first.Start >= header.Start && first.Occurrence == 1 && ExecutedSource(body.Sources[0]) == first &&
            call.Sources.AsSpan().SequenceEqual(tail.Sources.AsSpan()), "PACK_CAPABILITY");
        var types = site.Types;
        Check(sig.Parameters.IsEmpty && sig.Result <= 1 && sig.Result == target.Result &&
            target.Parameters.AsSpan().SequenceEqual(types.AsSpan()) &&
            entry.LocalTypes.Length == types.Length + sig.Result && entry.LocalTypes.AsSpan().StartsWith(types.AsSpan()) &&
            call.Args.Length == types.Length && (sig.Result == 0
                ? call.Destination == 0 && tail.Value is Literal { Value.Kind: 0 }
                : call.Destination == types.Length + 1 && entry.LocalTypes[^1] == 1 &&
                  tail.Value is Local result && result.Slot == call.Destination), "PACK_CAPABILITY");
        for (int i = 0; i < types.Length; i++)
            Check(call.Args[i] is Local local && local.Slot == i + 1, "PACK_CAPABILITY");
        return new(key, root, call.Target, site, source.Start, source.Stop, new(root, types));
    }

    // Full import has all physical entries. Require the original selected
    // edge for every adapter and reject disagreement between arms. A cold
    // entry reads only its own graph after the package identity is pinned.
    private void CheckSenderCalls(Dictionary<NodeRef, Node> nodes, Dictionary<NodeRef, SenderRoot> children,
        Dictionary<NodeRef, PackageKey> adapters)
    {
        var reached = new HashSet<NodeRef>();
        uint arg3 = 0, arg4 = 0, args2 = 0;
        foreach (var (cursor, node) in nodes)
        {
            if (node is not Call call) continue;
            Check(!adapters.ContainsKey(call.Target), "PACK_CAPABILITY");
            if (adapters.ContainsKey(cursor) || !children.TryGetValue(call.Target, out var root)) continue;
            var site = ExecutedSource(call.Sources[0]);
            if (site.Path != SenderSite.Sender || site.First != root.Site.Line) continue;
            if (site != (SenderSite.Sender, SenderSite.Digest, root.Site.Line, root.Site.Line, 1u, root.Start, root.Stop) ||
                call.Args.Length != (root.Site.Line == 194 ? 3 : 2) || !reached.Add(call.Target) ||
                call.Args[^2] is not Local { Slot: > 0 and <= 10 } a || call.Args[^1] is not Local { Slot: > 0 and <= 10 } b ||
                a.Slot == b.Slot || arg3 != 0 && (arg3 != a.Slot || arg4 != b.Slot))
                throw new PackageException("PACK_CAPABILITY", "sender integer operands");
            (arg3, arg4) = (a.Slot, b.Slot);
            if (root.Site.Line == 194)
            {
                if (call.Args[0] is not Local { Slot: > 0 and <= 10 } text ||
                    text.Slot == arg3 || text.Slot == arg4 || args2 != 0 && args2 != text.Slot)
                    throw new PackageException("PACK_CAPABILITY", "sender string operand");
                args2 = text.Slot;
            }
        }
        Check(reached.Count == children.Count, "PACK_CAPABILITY");
    }

    internal bool HasTitleLoad => bindings.Count != 0 && bindings[0].Mode == 5 && Name(bindings[0]) == TitleLoadSite.Name;

    // Selecting a menu entry is independent of the D1 CALL for loading.
    // Resolve only a cursor already returned by the live verified title graph.
    // The CALL pin excludes indentation; core spans include the physical tabs.
    internal bool TitleWaitAt(NodeRef cursor, bool call)
    {
        if (call && !HasTitleLoad ||
            !held.TryGetValue(cursor.Block, out var page) || reader.Kind(cursor.Block) != 1) return false;
        var r = new Cursor(page.Record(cursor.Node), this);
        if (r.B() != 4 || r.B() != 0 || r.H() != 1) return false;
        var origin = Source(Data(new DataRef(r.U(), r.U()), 7));
        var pin = TitleLoadSite.Pin;
        if (origin.Path != pin.Path || origin.Digest != pin.Digest || origin.First != origin.Last || origin.Occurrence != 1)
            return false;
        return call ? (origin.First, origin.Start, origin.Stop) == (pin.Line, pin.Start - 3, pin.Stop) && r.U() == TitleLoadSite.Wait
            : (origin.First, origin.Start, origin.Stop) is (88, 3112, 3151) or (90, 3160, 3167);
    }

    internal IEnumerable<(string Name, int Order, bool Priority, bool Later, PackageKey Key)> SceneEntries()
    {
        var entries = new List<(string Name, int Order, bool Priority, bool Later, PackageKey Key)>();
        bool begin = bindings.Any(b => b.Mode == 5 && PhaseSite.IsBegin(Name(b)));
        bool load = bindings.Any(b => b.Mode == 5 && Name(b) == RestoreSite.Live);
        if (!begin && !load) return entries;
        var seen = new HashSet<NodeRef>();
        Check(reader.Index.Resolve(Title, out var title), "PACK_ROUTE");
        reader.Index.Walk((key, target) =>
        {
            if (key.EventClass != Title.EventClass || key.Domain != Title.Domain || key == Title ||
                key.ActorNo != uint.MaxValue || key.Author != 0) return;
            string name = Symbol(key.EventKey, 4);
            // E calls the optional post-load scene after a successful live restore.
            if (name == "SYSTEM_LOADEND" ? !load : !begin) return;
            Check(reader.Kind(target.Block) == 1 && seen.Add(target) && title != target, "PACK_ROUTE");
            int order = 0;
            bool grouped = name is "EVENTFIRST" or "EVENTSHOP" or "EVENTBUY" or "EVENTTRAIN" or "EVENTCOM" or "EVENTCOMEND" or "EVENTEND";
            Check(grouped == (key.Variant != 0), "PACK_ROUTE");
            bool priority = false, later = false;
            if (grouped)
            {
                string variant = Symbol(key.Variant, 5);
                priority = variant.StartsWith("P", StringComparison.Ordinal);
                later = variant.StartsWith("L", StringComparison.Ordinal);
                Check(!later || name is "EVENTTRAIN" or "EVENTCOM" or "EVENTCOMEND" or "EVENTEND", "PACK_ROUTE");
                Check(int.TryParse(priority || later ? variant[1..] : variant, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out order) && order > 0, "PACK_ROUTE");
            }
            entries.Add((name, order, priority, later, key));
        });
        return entries.OrderBy(e => e.Order);
    }

    // The BEGIN instruction remains the primary origin. Only the title site
    // also owns RESETDATA and ADDCHARA 0, in that order, without any arguments.
    private bool PhaseSources(LegacySite pin, ReadOnlySpan<DataRef> sources)
    {
        if (pin.Route.EventKey == PhaseSite.First)
        {
            if (sources.Length != 3 ||
                ExecutedSource(sources[1]) != (pin.Path, pin.Digest, 113u, 113u, 1u, 3628UL, 3641UL) ||
                ExecutedSource(sources[2]) != (pin.Path, pin.Digest, 114u, 114u, 1u, 3643UL, 3657UL)) return false;
        }
        else if (sources.Length != 1) return false;
        ulong indent = pin.Route.EventKey switch
        {
            PhaseSite.First or RestoreSite.Live => 4UL, RestoreSite.Mob => 2UL,
            PhaseSite.Train or PhaseSite.After or PhaseSite.End204 or PhaseSite.End527 or
                TitleLoadSite.Manage or TitleLoadSite.Save or "COM444" => 1UL,
            _ => 0UL
        };
        return ExecutedSource(sources[0]) == (pin.Path, pin.Digest, pin.Line, pin.Line, 1u, pin.Start - indent, pin.Stop);
    }

    private void CheckBegin(Interact wait, ImmutableArray<DataRef> sources)
    {
        Check(wait is { Kind: 1, Timing: 0, Prompt.Segments.IsEmpty: true, Options.IsEmpty: true,
                Deadline: Literal { Value.Kind: 0 }, DefaultValue: Literal { Value.Kind: 0 } } &&
            wait.Retry == default && wait.Expired == default && wait.Refresh == default &&
            bindings.Any(b => b.Mode == 5 && PhaseSite.IsBegin(Name(b)) &&
                PhaseSources(PhaseSite.Pin(Name(b), b.Id), sources.AsSpan())), "PACK_CAPABILITY");
    }

    internal bool PhaseWaitAt(NodeRef cursor, PackageKey root, LegacySite pin)
    {
        if (!held.TryGetValue(cursor.Block, out var page) || reader.Kind(cursor.Block) != 1 ||
            root.Domain != Title.Domain || root.ActorNo != uint.MaxValue || root.Author != 0 ||
            root.EventClass != Title.EventClass) return false;
        string label = Symbol(root.EventKey, 4);
        bool allowedRoot = pin.Route.EventKey switch
        {
            PhaseSite.Shop => label == "EVENTFIRST" && root.Variant != 0,
            PhaseSite.End204 or PhaseSite.End527 => label == "EVENTCOMEND" && root.Variant != 0,
            PhaseSite.Sleep => root.Variant == 0 && label is "COM402" or "COM490" or "USERCOM",
            RestoreSite.Character or RestoreSite.Mob => root.Variant == 0 && label == "COM444",
            RestoreSite.Live => root.Variant == 0 && label is "SYSTEM_TITLE" or "USERSHOP",
            _ => root.Variant == 0 && label == pin.Route.Variant.Split(':')[0]
        };
        if (!allowedRoot) return false;
        var r = new Cursor(page.Record(cursor.Node), this);
        if (r.B() != 4) return false;
        byte flags = r.B();
        int count = r.H();
        if (flags > 1 || count is not (1 or 3) || count == 3 && flags != 0) return false;
        Span<DataRef> sources = stackalloc DataRef[count];
        for (int i = 0; i < count; ++i) sources[i] = new(r.U(), r.U());
        if (!PhaseSources(pin, sources)) return false;
        if (flags == 1)
        {
            if (!reader.Index.Resolve(root, out var entry) || entry != cursor) return false;
            r.U();
            r.Take(r.Count());
        }
        uint wait = pin.Route.EventKey switch
        {
            RestoreSite.Character => RestoreSite.CharacterWait, RestoreSite.Mob => RestoreSite.MobWait,
            RestoreSite.Live => RestoreSite.LiveWait,
            TitleLoadSite.Manage or TitleLoadSite.Save => TitleLoadSite.ManageWait,
            _ => pin == PhaseSite.Snapshot ? PhaseSite.SnapshotWait : PhaseSite.Wait
        };
        return r.U() == wait;
    }

    internal static bool ValidDispatchName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 512) return false;
        foreach (char c in name) if (c != '_' && !char.IsLetterOrDigit(c)) return false;
        string key = name.ToUpperInvariant();
        return !key.StartsWith("SYSTEM_", StringComparison.Ordinal) && !key.StartsWith("EVENT", StringComparison.Ordinal)
            && key is not ("REAL_TIME_SAVE" or "DELETE_SAVE" or "DELETESAVE" or "DO_TRAIN" or "DOTRAIN" or "GCREATE" or "SAVE" or "LOAD"
                or "INIT_RAND" or "INITRAND" or "RANDOMIZE" or "SAVEGLOBAL" or "LOADGLOBAL" or "SWAPCHARA"
                or "ADDVOIDCHARA" or "COPYCHARA" or "DELALLCHARA" or "ADDSPCHARA" or "ADDCOPYCHARA"
                or "CHKDATA" or "SAVEGAME" or "LOADGAME" or "DELDATA" or "SAVECHARA" or "LOADCHARA" or "EVAL"
                or "SORTCHARA" or "DELCHARA" or "ADDCHARA" or "RESETDATA" or "SAVEDATA" or "LOADDATA");
    }

    private void Route(PackageKey key, NodeRef target)
    {
        Symbol(key.Domain, 1);
        string category = Symbol(key.EventClass, 3), name = Symbol(key.EventKey, 4);
        if (category == "compat") Check(IsCompat(target), "PACK_CAPABILITY");
        if (DispatchRoute(key))
            Check(key.Domain == Title.Domain && key.ActorNo == uint.MaxValue && key.Author == 0 &&
                key.Variant == 0 && reader.Kind(target.Block) == 1 && (reader.Caps & 2) != 0 &&
                ValidDispatchName(name), "PACK_CAPABILITY");
        if (key.Author != 0) Symbol(key.Author, 2);
        if (key.Variant != 0) Symbol(key.Variant, 5);
        Check(target.Node != 0 && (reader.Kind(target.Block) == 1 || key != Title && IsCompat(target)), "PACK_ROUTE");
    }
    private BlockLease Hold(uint id)
    {
        if (held.TryGetValue(id, out var existing)) return existing;
        var first = reader.Acquire(id);
        held.Add(id, first);
        var next = new Queue<uint>();
        reader.EnqueueDependencies(id, next);
        while (next.TryDequeue(out var dep))
        {
            if (held.ContainsKey(dep)) continue;
            held.Add(dep, reader.Acquire(dep));
            reader.EnqueueDependencies(dep, next);
        }
        return first;
    }
    private ReadOnlySpan<byte> Data(DataRef reference, ushort kind)
    {
        Check(reference.Record != 0 && reader.Kind(reference.Block) == kind);
        return Hold(reference.Block).Record(reference.Record);
    }
    internal string VerifyAll()
    {
        using var manifest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (uint id in reader.Catalog)
        {
            if (reader.Kind(id) != 7) continue;
            using var page = reader.Acquire(id);
            for (uint n = 1; n <= page.Count; ++n)
            {
                var source = page.Record(n);
                Source(source); manifest.AppendData(source);
            }
        }
        var roots = new HashSet<NodeRef>();
        var dynamicRoots = new HashSet<NodeRef>();
        var senders = new Dictionary<NodeRef, PackageKey>();
        bool trackRoots = bindings.Any(b => Name(b) == PlayerInput || Name(b).StartsWith("wide.", StringComparison.Ordinal));
        var services = new Dictionary<NodeRef, PackageKey>();
        var admitted = new HashSet<uint>();
        var timed = new HashSet<LegacySite>();
        reader.Index.Walk((key, target) =>
        {
            Route(key, target);
            if (SenderAt(key) != null)
                Check(!IsCompat(target) && !roots.Contains(target) && senders.TryAdd(target, key), "PACK_CAPABILITY");
            else Check(!senders.ContainsKey(target), "PACK_CAPABILITY");
            if (IsCompat(target)) Check(services.TryAdd(target, key), "PACK_CAPABILITY");
            else
            {
                // Never let a harmless spelling alias a scene, book entry or another dispatch key.
                if (DispatchRoute(key)) Check(!roots.Contains(target) && dynamicRoots.Add(target), "PACK_CAPABILITY");
                else Check(!dynamicRoots.Contains(target), "PACK_CAPABILITY");
                if (trackRoots && (key.Domain != Title.Domain || key.ActorNo != uint.MaxValue ||
                    key.Author != 0 || key.EventClass != Title.EventClass)) nonSceneRoots.Add(target);
                roots.Add(target);
            }
        });
        Check(Index.Resolve(Title, out var entry) && reader.Boot.Contains(entry.Block), "PACK_ROUTE");
        for (uint id = 1; id <= reader.Blocks; ++id)
        {
            ushort kind = reader.Kind(id);
            if (kind == 2)
            {
                using var legacy = reader.Acquire(id);
                for (uint n = 1; n <= legacy.Count; ++n)
                {
                    var target = new NodeRef(id, n);
                    Check(services.TryGetValue(target, out var route), "PACK_CAPABILITY");
                    var body = DecodeCompat(route, target, legacy.Record(n));
                    admitted.Add(body.Binding.Id);
                    foreach (var item in body.Items)
                        if (item.Operation is 192 or 194) Check(timed.Add(item.Site), "PACK_CAPABILITY");
                    services.Remove(target);
                }
                continue;
            }
            if (kind is not (1 or 3)) continue;
            using var page = reader.Acquire(id);
            for (uint n = 1; n <= page.Count; ++n)
                if (kind == 3) String(page.Record(n)); else pending.Enqueue(new(id, n));
        }
        Check(services.Count == 0 && bindings.All(b => !LegacyBinding(b) || admitted.Contains(b.Id)), "PACK_CAPABILITY");
        foreach (var (site, _) in TimedSites.All())
            if (site.Binding <= bindings.Count && Name(bindings[(int)site.Binding - 1]) == site.Route.EventKey)
                Check(timed.Contains(site), "PACK_CAPABILITY");
        roots.ExceptWith(dynamicRoots);
        _ = Graph(roots, dynamicRoots, senders: senders);
        return Hex(manifest.GetHashAndReset());
    }
    private LegacyEntry DecodeCompat(PackageKey key, NodeRef target, ReadOnlySpan<byte> bytes)
    {
        location = "";
        try
        {
            var cursor = new Cursor(bytes, this);
            var route = RouteIdentity(key);
            var result = cursor.Legacy(route);
            cursor.End();
            return result;
        }
        catch (PackageException error)
        {
            throw new PackageException(error.Code,
                $"event={key} block={target.Block} offset={reader.Offset(target.Block)} record={target.Node} {location}", error);
        }
    }

    public LegacyEntry EnterCompat(in PackageKey route)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!Index.Resolve(route, out var target) || !IsCompat(target))
            throw new PackageException("PACK_ROUTE", $"event={route}");
        return ReadCompat(route, target);
    }

    internal LegacyEntry ReadCompat(in PackageKey route, NodeRef target)
    {
        Route(route, target);
        // Isolate leases from a waiting caller. Materialized scalar/text values
        // survive eviction; waiting core frames retain their own pages.
        using var body = new PackageSession(this);
        return body.DecodeCompat(route, target, body.Hold(target.Block).Record(target.Node));
    }

    private PackageSession(PackageSession source)
    {
        reader = source.reader; Title = source.Title;
        symbols = source.symbols; bindings = source.bindings;
        dispatchClass = source.dispatchClass; eventKeys = source.eventKeys; functions = source.functions;
        signatures = source.signatures; formats = source.formats;
    }

    private CoreProgram Graph(IEnumerable<NodeRef> roots, HashSet<NodeRef>? dynamicRoots = null, bool title = false,
        Dictionary<NodeRef, PackageKey>? senders = null)
    {
        var nodes = new Dictionary<NodeRef, Node>();
        while (pending.TryDequeue(out var key))
        {
            if (nodes.ContainsKey(key)) continue;
            location = "";
            try
            {
                Check(reader.Kind(key.Block) == 1);
                var cursor = new Cursor(Hold(key.Block).Record(key.Node), this);
                var node = cursor.DecodeNode(out bool sender);
                // A source-marked adapter must be its own verified route. It
                // cannot be entered through another name or a nested CALL.
                Check(!sender || senders?.ContainsKey(key) == true, "PACK_CAPABILITY");
                nodes.Add(key, node);
                cursor.End();
            }
            catch (PackageException e)
            {
                throw new PackageException(e.Code, $"block={key.Block} offset={reader.Offset(key.Block)} record={key.Node} {location}", e);
            }
        }
        SenderRoot? selected = null;
        if (senders is { Count: > 0 })
        {
            var children = new Dictionary<NodeRef, SenderRoot>();
            foreach (var (root, key) in senders)
            {
                var verified = CheckSender(nodes, key, root, SenderAt(key)!.Value);
                Check(children.TryAdd(verified.Child, verified), "PACK_CAPABILITY");
                if (dynamicRoots == null) selected = verified;
            }
            if (dynamicRoots != null) CheckSenderCalls(nodes, children, senders);
        }
        if (title && bindings.Any(b => Name(b) == TitleLoadSite.Name))
        {
            var calls = nodes.Where(pair => pair.Value is Interact { WaitId: TitleLoadSite.Wait }).ToArray();
            Check(calls.Length == 1 && calls[0].Value is Interact { Kind: 1, Timing: 0, Options.IsEmpty: true } &&
                TitleWaitAt(calls[0].Key, true) && nodes.Any(pair => pair.Value is Interact { Kind: 3 } &&
                TitleWaitAt(pair.Key, false)), "PACK_CAPABILITY");
        }
        foreach (var root in roots)
        {
            if (!nodes.TryGetValue(root, out var node) || node.Entry is not { } entry ||
                !signatures.TryGetValue(entry.SignatureId, out var signature) || !signature.Parameters.IsEmpty)
                throw new PackageException("PACK_ROUTE", $"block={root.Block} record={root.Node} invalid route entry");
        }
        try
        {
            var program = new CoreProgram(new(Identity.PackageSha256, Identity.HostAbiAndTablesSha256, 0), nodes, roots,
                signatures.Values, bindings, (b, sig) => b == bindings[(int)b.Id - 1] && sig == signatures[b.SignatureId],
                formats, Name, dynamicRoots ?? [], selected?.Inputs);
            // VerifyAll decodes the union of unrelated roots. Only a live
            // Enter/ResolveDispatch graph represents a single execution domain.
            if (dynamicRoots != null && !roots.Any()) CheckSystemEdges(nodes, true);
            else if (dynamicRoots == null) CheckSystemEdges(nodes, false, roots.Single());
            else if (bindings.Any(b => Name(b).StartsWith("wide.", StringComparison.Ordinal) ||
                Name(b) is "system.title-globals" or "aa.play" or PlayerInput || QolFrameLine(Name(b)) != 0))
                CheckSystemEdges(nodes, false);
            if (dynamicRoots is { Count: > 0 })
            {
                var permitted = bindings.Where(b => b.Mode == 5 && IsDispatch(Name(b)))
                    .Select(b => signatures[b.SignatureId]).ToArray();
                foreach (var root in dynamicRoots)
                    Check(permitted.Any(sig => program.MatchesDispatch(root, sig)), "PACK_CAPABILITY");
            }
            if (dynamicRoots == null) ActiveSender = selected;
            return program;
        }
        catch (CoreException e)
        {
            throw new PackageException(e.Code == "CAPABILITY_DENIED" ? "PACK_CAPABILITY" : "PACK_DECODE",
                "W2 verifier", e);
        }
    }

    public CoreProgram Enter(in PackageKey route, out NodeRef entry)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        long started = Stopwatch.GetTimestamp();
        if (!Index.Resolve(route, out entry)) throw new PackageException("PACK_ROUTE", $"event={route}");
        return EnterResolved(route, entry, started);
    }

    internal CoreProgram EnterResolved(in PackageKey route, NodeRef entry, long start)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (held.Count != 0) throw new InvalidOperationException("Release the active graph before switching routes");

        try
        {
            Check(!DispatchRoute(route), "PACK_CAPABILITY");
            Check(!IsCompat(entry), "PACK_ROUTE");
            Route(route, entry);
            if (route == Title)
            {
                Check(reader.Boot.Contains(entry.Block), "PACK_ROUTE");
                foreach (uint id in reader.Boot) Hold(id);
            }
            pending.Enqueue(entry);
            var program = Graph([entry], title: route == Title, senders: SenderAt(route) == null
                ? null : new Dictionary<NodeRef, PackageKey> { [entry] = route });
            if (route.Domain == Title.Domain && route.ActorNo == uint.MaxValue && route.Author == 0 &&
                route.EventClass == Title.EventClass && (wideEntries.Count != 0 || systemEffects.Count != 0 ||
                bindings.Any(b => b.Mode == 5 && Name(b) is RestoreSite.Character or RestoreSite.Mob or RestoreSite.Live)))
            {
                systemRoot = route;
                systemProgram = program;
            }
            Check(wideEntries.Count == 0 || SystemGraph(program, route), "PACK_CAPABILITY");
            if (FirstEntryTicks == 0) FirstEntryTicks = Stopwatch.GetTimestamp() - start;
            return program;
        }
        catch { ReleaseGraph(); throw; }
    }
    // Called only by the host scheduler after its name policy. Reuse the active
    // session's leases: a dynamic child must never replace the caller's graph.
    internal (CoreProgram Program, NodeRef Entry)? ResolveDispatch(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!ValidDispatchName(name)) throw new CoreException("CAPABILITY_DENIED");
        if (!eventKeys.TryGetValue(name, out uint id))
        {
            // An exact known name outside the closed table is not a TRY miss.
            if (HasFunction(name, false)) throw new CoreException("CAPABILITY_DENIED");
            return null;
        }
        var key = new PackageKey(Title.Domain, uint.MaxValue, 0, dispatchClass, id, 0);
        if (dispatchClass == 0 || !Index.Resolve(key, out var entry)) throw new CoreException("CAPABILITY_DENIED");
        if (!dispatched.TryGetValue(entry, out var graph))
        {
            Route(key, entry);
            pending.Enqueue(entry);
            graph = Graph([], [entry]);
            dispatched.Add(entry, graph);
        }
        return (graph, entry);
    }
    internal PackageSession Stage() => new(this);

    internal void InstallGraph(PackageSession staged)
    {
        if (reader != staged.reader || staged == this || staged.disposed || staged.held.Count == 0)
            throw new PackageException("PACK_DIGEST", "wrong restore session");
        ReleaseGraph();
        foreach (var page in staged.held) held.Add(page.Key, page.Value);
        systemProgram = staged.systemProgram;
        ActiveSender = staged.ActiveSender;
        staged.ActiveSender = null;
        systemRoot = staged.systemRoot;
        mobGenerator = staged.mobGenerator;
        wideEntries.UnionWith(staged.wideEntries);
        systemEffects.UnionWith(staged.systemEffects);
        systemWaits.UnionWith(staged.systemWaits);
        staged.held.Clear();
    }

    public void ReleaseGraph()
    {
        foreach (var lease in held.Values) lease.Dispose();
        held.Clear(); pending.Clear(); paths.Clear(); dispatched.Clear();
        ActiveSender = null;
        mobGenerator = default;
        systemProgram = null; wideEntries.Clear(); systemEffects.Clear(); systemWaits.Clear();
    }
    public void Dispose() { ReleaseGraph(); disposed = true; }

    private ref struct Cursor(ReadOnlySpan<byte> bytes, PackageSession session)
    {
        private ReadOnlySpan<byte> rest = bytes;
        private readonly PackageSession owner = session;
        internal ReadOnlySpan<byte> Take(int n)
        {
            Check((uint)n <= (uint)rest.Length, "PACK_BOUNDS");
            var part = rest[..n]; rest = rest[n..]; return part;
        }
        internal void End() => Check(rest.IsEmpty);
        internal byte B() => Take(1)[0];
        internal ushort H() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        internal uint U() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        internal ulong L() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
        internal long I() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        internal int Count(int width = 1)
        {
            uint n = U(); Check(n <= rest.Length / width, "PACK_BOUNDS"); return (int)n;
        }
        private NodeRef Edge()
        {
            var key = new NodeRef(U(), U());
            Check((key.Block == 0) == (key.Node == 0));
            if (key != default) owner.pending.Enqueue(key);
            return key;
        }
        private string Text()
        {
            var data = new DataRef(U(), U());
            return data == default ? "" : String(owner.Data(data, 3));
        }
        private Expr Expression()
        {
            var stack = new Stack<(byte Tag, uint Id, NodeRef Target, int Count, ImmutableArray<Expr>.Builder Args)>();
            Expr value;
            while (true)
            {
                byte tag = B();
                if (tag is 4 or 6 or 7 or 8)
                {
                    uint id = tag switch { 6 => B(), 8 => 0u, _ => U() };
                    NodeRef target = tag == 8 ? Edge() : default;
                    int count = Count();
                    if (count != 0)
                    {
                        // Never reserve an untrusted descendant count at each nesting level.
                        stack.Push((tag, id, target, count, ImmutableArray.CreateBuilder<Expr>(Math.Min(8, count))));
                        continue;
                    }
                    value = Apply(tag, id, target, []);
                }
                else value = tag switch
                {
                    0 => new Literal(default(Value)), 1 => new Literal(Value.I64(I())), 2 => new Literal(Value.String(Text())),
                    3 => new Literal(new Value(3, B(), null)), 5 => new Local(U()),
                    _ => throw new PackageException("PACK_DECODE", "expression tag")
                };
                while (true)
                {
                    if (!stack.TryPeek(out var frame)) return value;
                    frame.Args.Add(value);
                    if (frame.Args.Count != frame.Count) break;
                    stack.Pop();
                    value = Apply(frame.Tag, frame.Id, frame.Target, frame.Args.ToImmutable());
                }
            }
        }
        private static Expr Apply(byte tag, uint id, NodeRef target, ImmutableArray<Expr> args) => tag switch
        {
            4 => new Read(id, args), 6 => new Operator((byte)id, args),
            7 => new Pure(id, args), 8 => new CoreCall(target, args),
            _ => throw new PackageException("PACK_DECODE")
        };
        private ImmutableArray<Expr> Args()
        {
            var result = ImmutableArray.CreateBuilder<Expr>(Count());
            while (result.Count < result.Capacity) result.Add(Expression());
            return result.MoveToImmutable();
        }
        private Template TemplateValue()
        {
            var parts = ImmutableArray.CreateBuilder<Segment>(Count(5));
            while (parts.Count < parts.Capacity)
                parts.Add(B() switch { 1 => new TextSegment(Text()), 2 => new Insert(Expression(), U()),
                    3 => new Style(U()), _ => throw new PackageException("PACK_DECODE", "segment") });
            return new(parts.MoveToImmutable());
        }
        internal LegacyEntry Legacy(LegacyRoute route)
        {
            Check(B() == 1 && B() == 0);
            int origins = H();
            Check(origins > 0 && origins <= rest.Length / 8);
            var refs = new DataRef[origins];
            for (int i = 0; i < origins; ++i) refs[i] = new(U(), U());
            uint id = U();
            Check(id > 0 && id <= owner.bindings.Count, "PACK_CAPABILITY");
            var binding = owner.bindings[(int)id - 1];
            Check(owner.LegacyBinding(binding), "PACK_CAPABILITY");
            int count = Count(11);
            Check(count == origins, "PACK_CAPABILITY");
            var items = ImmutableArray.CreateBuilder<LegacyItem>(count);
            while (items.Count < count)
            {
                ushort op = H();
                // 192 and 194 require the additional exact site and payload check below.
                Check(op is 2 or 3 or 6 or 8 or 9 or 11 or 12 or >= 16 and <= 21 or >= 23 and <= 30 or
                    >= 33 and <= 36 or >= 44 and <= 49 or >= 55 and <= 59 or 63 or >= 65 and <= 69 or 71 or
                    >= 85 and <= 94 or >= 97 and <= 99 or >= 102 and <= 105 or >= 107 and <= 115 or 118 or 119 or
                    121 or 122 or 125 or 126 or 130 or >= 138 and <= 144 or 146 or >= 148 and <= 151 or 153 or 154 or
                    >= 157 and <= 164 or 167 or 169 or >= 172 and <= 179 or >= 182 and <= 186 or 188 or 190 or 192 or 194 or
                    >= 196 and <= 206 or 209 or 210, "PACK_CAPABILITY");
                var source = new DataRef(U(), U());
                Check(source == refs[items.Count], "PACK_CAPABILITY");
                var site = owner.Source(owner.Data(source, 7));
                Check(site.First == site.Last && site.Occurrence == 1, "PACK_CAPABILITY");
                var item = new LegacyItem(op, source, Payload(), new(route, id, items.Count, count,
                    site.Path, site.Digest, site.First, site.Start, site.Stop));
                string name = owner.Name(binding);
                if (op == 11 || PhaseSite.IsAfter(name) || name is PhaseSite.First or PhaseSite.Shop or PhaseSite.Train)
                    Check(op == 11 && item.Site == PhaseSite.Pin(name, id) && item.Payload.Tag == 0 &&
                        owner.signatures[binding.SignatureId] is { Parameters.IsEmpty: true, Result: 0 }, "PACK_CAPABILITY");
                if (RefusalSite.Known(name))
                    Check(op == 16 && item.Site == RefusalSite.Pin(name, id) && item.Payload == new LegacyValue(0),
                        "PACK_CAPABILITY");
                else if (name is SharpSite.First or SharpSite.Second)
                    Check(op == 16 && item.Site == SharpSite.Pin(name, id) && item.Payload == new LegacyValue(0),
                        "PACK_CAPABILITY");
                else if (op == 16 || name is TitleLoadSite.Name or TitleLoadSite.Manage or TitleLoadSite.Save)
                    Check(op == 16 && item.Site == (name switch { TitleLoadSite.Name => TitleLoadSite.Pin,
                        TitleLoadSite.Save => TitleLoadSite.SaveShop(id), TitleLoadSite.Manage => TitleLoadSite.Shop(id),
                        _ => throw new PackageException("PACK_CAPABILITY", "invalid save site") }) && item.Payload.Tag == 0 &&
                        owner.signatures[binding.SignatureId] is { Parameters.IsEmpty: true, Result: 0 }, "PACK_CAPABILITY");
                if (op is 108 or 110 || name is RestoreSite.Character or RestoreSite.Mob or RestoreSite.Live)
                    Check(op == (name == RestoreSite.Live ? 110 : 108) && item.Site == RestoreSite.Pin(name, id) &&
                        item.Payload == new LegacyValue(0) &&
                        owner.signatures[binding.SignatureId] is { Parameters.IsEmpty: true, Result: 0 }, "PACK_CAPABILITY");
                if (op is 192 or 194 || name is TimedSites.Integer or TimedSites.Text)
                    Check(TimedSites.Matches(name, owner.signatures[binding.SignatureId]) &&
                        TimedSites.Valid(name, item), "PACK_CAPABILITY");
                if (owner.reader.ApproveItem?.Invoke(binding, name, item) != true)
                    throw new PackageException("PACK_CAPABILITY", $"binding={id} op={op}");
                items.Add(item);
            }
            return new(binding, items.MoveToImmutable());
        }

        private LegacyValue Payload()
        {
            // Decode nested lists and typed records without recursive host calls.
            var stack = new Stack<(ushort Type, int Count, uint Last, List<string> Names, List<LegacyValue> Values)>();
            while (true)
            {
                if (stack.TryPeek(out var parent) && parent.Type != 0)
                {
                    uint field = U();
                    Check(field > parent.Last);
                    parent.Names.Add(owner.Symbol(field, 10));
                    stack.Pop(); parent.Last = field; stack.Push(parent);
                }
                byte tag = B();
                LegacyValue value;
                switch (tag)
                {
                    case 0: value = new(tag); break;
                    case 1: value = new(tag, I()); break;
                    case 2: value = new(tag, Text: Text()); break;
                    case 3: byte flag = B(); Check(flag <= 1); value = new(tag, flag); break;
                    case 4: case 5:
                        ushort type = tag == 5 ? H() : (ushort)0;
                        Check(tag == 4 || type is 1 or 2 or 3 or 6 or 10 or 11 or 14 or 17 or 18 or 19 or 27 or
                            >= 32 and <= 37 or 40 or 41 or 43 or 47, "PACK_CAPABILITY");
                        int count = Count(tag == 5 ? 5 : 1);
                        if (count > 0) { stack.Push((type, count, 0, [], [])); continue; }
                        value = new(tag, type, Values: [], Fields: []); break;
                    case 6:
                        uint target = U();
                        Check(target > 0 && target <= owner.bindings.Count &&
                            owner.LegacyBinding(owner.bindings[(int)target - 1]), "PACK_CAPABILITY");
                        value = new(tag, target); break;
                    default: throw new PackageException("PACK_DECODE", "LegacyValue tag");
                }
                while (true)
                {
                    if (!stack.TryPeek(out var frame)) return value;
                    frame.Values.Add(value);
                    if (frame.Values.Count != frame.Count) break;
                    stack.Pop();
                    value = new((byte)(frame.Type == 0 ? 4 : 5), frame.Type,
                        Values: [.. frame.Values], Fields: [.. frame.Names]);
                }
            }
        }

        internal Node DecodeNode(out bool sender)
        {
            byte tag = B(), flags = B();
            sender = false;
            int count = H();
            Check(tag is >= 1 and <= 7 && flags is 0 or 1 or 3 && count != 0 && count <= rest.Length / 8);
            var origins = ImmutableArray.CreateBuilder<DataRef>(count);
            while (origins.Count < count)
            {
                var source = new DataRef(U(), U());
                var site = owner.Source(owner.Data(source, 7));
                if (flags == 1 && tag == 7 && origins.Count == 0 &&
                    site.Path == SenderSite.Sender && site.First is 106 or 194 or 196) sender = true;
                origins.Add(source);
            }
            Entry? entry = flags == 0 ? null : new(flags, U(), [.. Take(Count())]);
            if (sender && entry != null && owner.signatures.TryGetValue(entry.SignatureId, out var declared))
                sender = declared.Parameters.IsEmpty;
            Node node;
            switch (tag)
            {
                case 1: node = new Say(TemplateValue(), U(), B(), Edge()); break;
                case 2:
                    var arms = ImmutableArray.CreateBuilder<Arm>(Count(9));
                    while (arms.Count < arms.Capacity) arms.Add(new(Expression(), Edge()));
                    node = new Branch(arms.MoveToImmutable(), Edge()); break;
                case 3:
                    uint site = U();
                    var groups = ImmutableArray.CreateBuilder<Group>(Count(12));
                    while (groups.Count < groups.Capacity) groups.Add(new(U(), Edge()));
                    node = new Pool(site, groups.MoveToImmutable()); break;
                case 4:
                    uint wait = U(); byte kind = B(), timing = B();
                    Check(timing == 0 || (owner.reader.Caps & 8) != 0, "PACK_CAPABILITY");
                    var prompt = TemplateValue(); var deadline = Expression(); var fallback = Expression();
                    var options = ImmutableArray.CreateBuilder<Option>(Count(17));
                    while (options.Count < options.Capacity) options.Add(new(U(), Expression(), TemplateValue(), Edge()));
                    node = new Interact(wait, kind, timing, prompt, deadline, fallback, options.MoveToImmutable(), Edge(), Edge(), Edge(), Edge());
                    if (wait is SharpSite.FirstWait or SharpSite.SecondWait or >= RefusalSite.First and <= RefusalSite.Last)
                    {
                        string wire = wait == SharpSite.FirstWait ? SharpSite.First : wait == SharpSite.SecondWait
                            ? SharpSite.Second : RefusalSite.Wire(wait);
                        var mounted = owner;
                        int index = mounted.bindings.FindIndex(b => b.Mode == 5 && mounted.Name(b) == wire);
                        Check(index >= 0, "PACK_CAPABILITY");
                        var pin = RefusalSite.Known(wire) ? RefusalSite.Pin(wire, mounted.bindings[index].Id)
                            : SharpSite.Pin(wire, mounted.bindings[index].Id);
                        Check(flags == 0 && count == 1 && kind == 1 && timing == 0 && prompt.Segments.IsEmpty &&
                            deadline is Literal { Value.Kind: 0 } && fallback is Literal { Value.Kind: 0 } &&
                            node is Interact { Options.IsEmpty: true, Retry: { Block: 0, Node: 0 },
                                Expired: { Block: 0, Node: 0 }, Refresh: { Block: 0, Node: 0 } } &&
                            mounted.ExecutedSource(origins[0]) == (pin.Path, pin.Digest, pin.Line, pin.Line, 1u, pin.Start, pin.Stop),
                            "PACK_CAPABILITY");
                    }
                    if (wait is RestoreSite.CharacterWait or RestoreSite.MobWait or RestoreSite.LiveWait)
                    {
                        string wire = wait == RestoreSite.LiveWait ? RestoreSite.Live :
                            wait == RestoreSite.MobWait ? RestoreSite.Mob : RestoreSite.Character;
                        var mounted = owner;
                        var pin = RestoreSite.Pin(wire, 1);
                        var origin = mounted.ExecutedSource(origins[0]);
                        ulong indent = wire == RestoreSite.Live ? 4UL : wire == RestoreSite.Mob ? 2UL : 0UL;
                        Check(flags == 0 && count == 1 && kind == 1 && timing == 0 && prompt.Segments.IsEmpty &&
                            deadline is Literal { Value.Kind: 0 } && fallback is Literal { Value.Kind: 0 } &&
                            node is Interact { Options.IsEmpty: true, Retry: { Block: 0, Node: 0 } } &&
                            origin == (pin.Path, pin.Digest, pin.Line, pin.Line, 1u, pin.Start - indent, pin.Stop) &&
                            mounted.bindings.Any(b => b.Mode == 5 && mounted.Name(b) == wire), "PACK_CAPABILITY");
                    }
                    break;
                case 5:
                    uint capability = U();
                    if (capability != 0 && capability <= owner.bindings.Count)
                    {
                        string name = owner.Name(owner.bindings[(int)capability - 1]);
                        Check(!RefusalSite.Known(name) && name is not
                            (RestoreSite.Character or RestoreSite.Mob or RestoreSite.Live or SharpSite.First or SharpSite.Second), "PACK_CAPABILITY");
                        if (name is "system.disable-input-macro" or "system.enable-input-macro")
                        {
                            var origin = owner.ExecutedSource(origins[0]);
                            Check(count == 1 && origin.Path == "ERB/DLC/实用设置补丁/实用设置.ERB" &&
                                origin.Digest == "4c304a830000451fdf6d38f074e4989aed77be9d36931c2a8a894f4cd2955432" &&
                                origin.First == origin.Last && origin.Occurrence == 1 && origin.First is > 782 and < 831 &&
                                (origin.First == 823) == (name == "system.disable-input-macro"), "PACK_CAPABILITY");
                        }
                    }
                    node = new Effect(capability, Args(), U(), Edge()); break;
                case 6: node = new Return(B(), Expression(), B()); break;
                case 7: node = new Call(Edge(), Args(), U(), Edge()); break;
                default: throw new PackageException("PACK_DECODE");
            }
            var sources = origins.MoveToImmutable();
            if (node is Interact { WaitId: PhaseSite.Wait } phase)
            {
                Check(flags <= 1 && (count == 1 || flags == 0), "PACK_CAPABILITY");
                owner.CheckBegin(phase, sources);
            }
            return node with { Entry = entry, Sources = sources };
        }
    }
}
