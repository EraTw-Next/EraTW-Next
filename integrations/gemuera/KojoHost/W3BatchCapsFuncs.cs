using System;
using System.Collections.Generic;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameData.Function;
using MinorShift.Emuera.Sub;
using EraTW.Next.KojoCore;
using Host = EraTW.Next.GEmuera;
namespace MinorShift.Emuera.GameProc;
internal sealed partial class ErbLoader
{
    private record W3Query(string Path, string Digest, uint Line, ulong Start, ulong Stop, string Database, string Args, char Result, string Sql);
    private static W3Query[] QueryDefinitions() => [
        new("ERB/DLC/实用设置补丁/CharaImg_GroupIndex.ERB", "D5B5BD32F19791B10B2ECED2DC62D5B9D758C76BCE8F5B61F9AC5AA4A2F80B8F", 298, 6571, 6697, "img", "s", 'r', "SELECT char_index, pos FROM chara_img_priority WHERE pack_name = @0"),
        new("ERB/DLC/生活系统大修/生活系统_隙间渔获.ERB", "3870E4718DC5524613D23A805CCD2330F47931C6C35AA934D0D0DE1543BF7F50", 308, 9637, 9756, "data", "s", 'i', "SELECT size_a FROM QOL_FISH_DB WHERE fish_id = @0"),
        new("ERB/fromEN/QOL/Qol_DishTaste.ERB", "9341044563374896D6CFA90BC62EBF95B7779422197E08436E2D0365BE11CAD6", 31, 795, 902, "data", "", 'r', "SELECT dish_id, dish_taste FROM QOL_DISH_DB ORDER BY dish_id"),
        new("ERB/コマンド関連/COMF/日常系/DISHDATA.ERB", "99B3CC896E30AB9EEC064EEEF739C536EF25D54A05AB270BA1DE3C146DF41A48", 73, 3029, 3159, "data", "s", 's', "SELECT supply_cond FROM QOL_DISH_DB WHERE dish_id = @0"),
        new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 385, 18819, 18976, "data", "ii", 's', "SELECT ingredients FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1"),
        new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 433, 20425, 20583, "data", "ii", 's', "SELECT ingredients FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1"),
        new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 462, 21637, 21744, "data", "i", 'i', "SELECT rank FROM QOL_ITEM_META WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 492, 22855, 22968, "data", "i", 's', "SELECT cond_type FROM QOL_ITEM_META WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 1054, 41399, 41572, "data", "", 'r', "SELECT product_id, recipe_num, ingredients, amount, water, lot, is_custom FROM QOL_CRAFT_RECIPE ORDER BY product_id, recipe_num"),
        new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 516, 23093, 23256, "data", "", 'r', "SELECT dish_id, dish_name, typecheck, skill_lv, dish_time, dish_maxlimit, owner_no FROM QOL_DISH_DB ORDER BY dish_id"),
        new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 702, 31187, 31331, "data", "ss", 'i', "SELECT dish_id FROM QOL_DISH_DB WHERE owner_no = @0 AND slot = @1"),
        new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 746, 32608, 32729, "data", "s", 'i', "SELECT MAX(slot) FROM QOL_DISH_DB WHERE owner_no = @0"),
        new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 839, 35750, 35861, "data", "", 'r', "SELECT dish_id FROM QOL_DISH_DB WHERE slot >= 2 ORDER BY dish_id"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 42, 1791, 2001, "data", "sss", 'i', "SELECT distance FROM GRAPH_DISTANCE WHERE map_id = @0 AND source = @1 AND target = @2"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 93, 3559, 3778, "data", "sss", 'r', "SELECT target, distance, previous FROM GRAPH_DISTANCE WHERE map_id = @0 AND source = @1 AND distance != @2"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 146, 5243, 5416, "data", "ss", 'r', "SELECT safe_time, danger_time FROM GRAPH_CROSS_MAP_EDGE WHERE from_map = @0 AND to_map = @1"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 195, 6938, 7148, "data", "sss", 'r', "SELECT target, distance FROM GRAPH_DISTANCE WHERE map_id = @0 AND source = @1 AND distance != @2"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 272, 9164, 9333, "data", "ss", 'r', "SELECT from_node FROM GRAPH_EDGE WHERE map_id = @0 AND to_node = @1 AND can_see = 1"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 309, 10281, 10450, "data", "ss", 'r', "SELECT to_node FROM GRAPH_EDGE WHERE map_id = @0 AND from_node = @1 AND can_see = 1"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 336, 11089, 11273, "data", "ss", 'i', "SELECT COUNT(*) FROM GRAPH_EDGE WHERE map_id = @0 AND from_node = @1 AND can_move = 1"),
        new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 351, 11623, 11708, "data", "", 'i', "SELECT COUNT(*) FROM GRAPH_EDGE"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 170, 9440, 9551, "data", "i", 's', "SELECT sales_mode FROM QOL_ITEM_DB WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 211, 10843, 10958, "data", "i", 's', "SELECT sales_cond FROM QOL_ITEM_DB WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 285, 13600, 13714, "data", "i", 's', "SELECT buy_func FROM QOL_ITEM_DB WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 445, 18058, 18172, "data", "i", 's', "SELECT shop_cond FROM QOL_ITEM_DB WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 478, 19285, 19400, "data", "i", 's', "SELECT types_cond FROM QOL_ITEM_DB WHERE item_id = @0"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 524, 20872, 21036, "data", "", 'r', "SELECT item_id, types, shops, sales_mode, sales_cond, buy_func, is_custom, shop_cond FROM QOL_ITEM_DB ORDER BY item_id"),
        new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 302, 15526, 15772, "data", "s", 'r', "SELECT mushi_id, name, rare, tribe, type, field, area, favos, size, hp, atk, spd, skl, has_dynamic, gettable, desc1, desc2, desc3, desc4, desc5 FROM QOL_MUSHI_DB WHERE mushi_id = @0"),
        new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 439, 21618, 21808, "data", "", 'r', "SELECT mushi_id, name, rare, tribe, type, field, area, favos, size, hp, atk, spd, skl, has_dynamic, gettable FROM QOL_MUSHI_DB ORDER BY mushi_id"),
        new("ERB/魔改内容/qol/qol_portrait_map.ERB", "22CFA27CCCA2CFCE51BE3786833A930D41B5DE1A3BF74A6FE6966D86DD7EC4E1", 57, 2849, 3059, "portrait", "ssss", 's', "SELECT SUFFIX FROM PORTRAIT_MAP WHERE CHARA_NO = @0 AND SET_ID = @1 AND VERSION = @2 AND DIFF_TYPE = @3"),
        new("ERB/魔改内容/qol/qol_portrait_map.ERB", "22CFA27CCCA2CFCE51BE3786833A930D41B5DE1A3BF74A6FE6966D86DD7EC4E1", 71, 3501, 3715, "portrait", "ssss", 's', "SELECT ALT_SUFFIX FROM PORTRAIT_MAP WHERE CHARA_NO = @0 AND SET_ID = @1 AND VERSION = @2 AND DIFF_TYPE = @3"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 49, 2205, 2361, "img", "ss", 'i', "SELECT pos FROM chara_img_priority WHERE char_index = @0 AND pack_name = @1"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 62, 2751, 2910, "img", "ss", 's', "SELECT pack_name FROM chara_img_priority WHERE char_index = @0 AND pos = @1"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 76, 3392, 3527, "img", "s", 'r', "SELECT pos, pack_name FROM chara_img_priority WHERE char_index = @0"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 162, 5836, 5989, "img", "s", 'r', "SELECT DISTINCT char_index FROM chara_img_priority WHERE pack_name = @0 ORDER BY char_index"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 182, 6555, 6684, "img", "s", 'r', "SELECT char_index, pos FROM chara_img_priority WHERE pack_name = @0"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 208, 7409, 7570, "img", "", 'r', "SELECT char_index, pack_name, pos FROM chara_img_priority WHERE pack_name != '' ORDER BY pack_name, char_index"),
        new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 238, 8463, 8596, "img", "", 'r', "SELECT char_index, pos, pack_name FROM chara_img_priority ORDER BY char_index, pos"),
        new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 264, 12303, 12475, "data", "s", 'r', "SELECT name, value_log, value_plank, effort, item_id, intro1, intro2, tribe FROM QOL_WOOD_DB WHERE wood_id = @0"),
        new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 292, 13552, 13716, "data", "", 'r', "SELECT wood_id, name, value_log, value_plank, effort, item_id, intro1, intro2, tribe FROM QOL_WOOD_DB ORDER BY wood_id"),
        new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 143, 8160, 8271, "data", "si", 's', "SELECT @0 FROM QOL_ITEM_DB WHERE item_id = @1"),
        new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 283, 14579, 14708, "data", "ss", 's', "SELECT @0 FROM QOL_MUSHI_DB WHERE mushi_id = @0"),
    ];
    private static bool IsBatchLetter(string s) => s.Length == 1 && "ACIKMNPRSTYZ".Contains(s[0]);
    private static bool BatchBank(string s) => IsBatchLetter(s) || s is "ASSI" or "PREVCOM" or "NAME" or "NICKNAME" or "NO";
    private static readonly Dictionary<string, Host.CompatDispatch.QolSite> BatchQueries = BuildQueries();
    private static Dictionary<string, Host.CompatDispatch.QolSite> BuildQueries()
    {
        var sites = new Dictionary<string, Host.CompatDispatch.QolSite>(StringComparer.Ordinal);
        var queries = QueryDefinitions();
        for (int i = 0; i < queries.Length; ++i)
        {
            var q = queries[i];
            string name = "qol.w52.sql" + i;
            string op = q.Result switch { 'i' => "long", 's' => "text", 'r' => "open", _ => throw new InvalidOperationException() };
            sites.Add(name, new(q.Path, q.Digest, q.Line, q.Start, q.Stop, q.Database, q.Args, "", q.Sql, op, op == "open" ? name : ""));
        }
        // Only the opener owns the SQL. Readers share BinaryQol's mounted
        // connection and must present its live handle at each pinned site.
        void Step(int query, uint line, ulong start, ulong stop, string operation, int column = -1)
        {
            var open = sites["qol.w52.sql" + query];
            if (open.Operation != "open") throw new InvalidOperationException();
            sites.Add($"qol.w52.reader{query}.{line}", open with
            {
                Line = line, Start = start, Stop = stop, Types = "i", Sql = "", Operation = operation, Column = column
            });
        }
        Step(0, 299, 6699, 6730, "next");
        Step(0, 300, 6732, 6778, "columnLong", 0);
        Step(0, 301, 6780, 6824, "columnLong", 1);
        Step(0, 309, 7001, 7026, "close");
        Step(2, 32, 904, 934, "next");
        Step(2, 33, 936, 978, "columnLong", 0);
        Step(2, 34, 980, 1028, "columnText", 1);
        Step(2, 51, 1465, 1489, "close");
        Step(12, 840, 35863, 35893, "next");
        Step(12, 846, 36267, 36324, "columnLong", 0);
        Step(12, 849, 36345, 36369, "close");
        Step(14, 94, 3780, 3811, "next");
        Step(14, 95, 3813, 3862, "columnLong", 0);
        Step(14, 96, 3864, 3924, "columnLong", 1);
        Step(14, 97, 3926, 3986, "columnLong", 2);
        Step(14, 99, 3994, 4019, "close");
        Step(15, 147, 5418, 5447, "next");
        Step(15, 148, 5449, 5475, "close");
        Step(15, 153, 5515, 5561, "columnLong", 0);
        Step(15, 154, 5563, 5611, "columnLong", 1);
        Step(15, 155, 5613, 5638, "close");
        Step(16, 196, 7150, 7181, "next");
        Step(16, 197, 7183, 7222, "columnLong", 0);
        Step(16, 199, 7260, 7311, "columnLong", 1);
        Step(16, 201, 7319, 7344, "close");
        Step(17, 273, 9335, 9366, "next");
        Step(17, 274, 9368, 9432, "columnLong", 0);
        Step(17, 277, 9448, 9473, "close");
        Step(18, 310, 10452, 10483, "next");
        Step(18, 311, 10485, 10549, "columnLong", 0);
        Step(18, 314, 10565, 10590, "close");
        Step(27, 303, 15774, 15800, "next");
        Step(27, 304, 15802, 15862, "columnText", 1);
        Step(27, 305, 15864, 15921, "columnLong", 2);
        Step(27, 306, 15923, 15985, "columnText", 3);
        Step(27, 307, 15987, 16047, "columnText", 4);
        Step(27, 308, 16049, 16108, "columnLong", 5);
        Step(27, 309, 16110, 16167, "columnLong", 8);
        Step(27, 310, 16169, 16222, "columnLong", 9);
        Step(27, 311, 16224, 16279, "columnLong", 10);
        Step(27, 312, 16281, 16336, "columnLong", 11);
        Step(27, 313, 16338, 16396, "columnText", 12);
        Step(27, 315, 16405, 16428, "close");
        Step(33, 77, 3529, 3560, "next");
        Step(33, 78, 3562, 3606, "columnLong", 0);
        Step(33, 79, 3608, 3663, "columnText", 1);
        Step(33, 81, 3671, 3696, "close");
        Step(34, 163, 5991, 6022, "next");
        Step(34, 164, 6024, 6077, "columnLong", 0);
        Step(34, 167, 6103, 6128, "close");
        Step(35, 183, 6686, 6717, "next");
        Step(35, 184, 6719, 6765, "columnLong", 0);
        Step(35, 185, 6767, 6811, "columnLong", 1);
        Step(35, 192, 6961, 6986, "close");
        Step(36, 209, 7572, 7603, "next");
        Step(36, 210, 7605, 7651, "columnLong", 0);
        Step(36, 211, 7653, 7701, "columnText", 1);
        Step(36, 212, 7703, 7747, "columnLong", 2);
        Step(36, 215, 7808, 7833, "close");
        Step(37, 239, 8598, 8629, "next");
        Step(37, 240, 8631, 8676, "columnLong", 0);
        Step(37, 253, 9031, 9075, "columnLong", 1);
        Step(37, 254, 9077, 9130, "columnText", 2);
        Step(37, 264, 9326, 9351, "close");
        return sites;
    }
    private static (string Args, char Result, int Mode) BatchMethod(string s) => s switch {
        "W52_SPRITEPOSX" or "W52_SPRITEPOSY" => ("s", 'i', 1),
        "qol.w52.GWIDTH" or "qol.w52.GHEIGHT" => ("i", 'i', 4),
        "qol.w52.GGETCOLOR" => ("iii", 'i', 4),
        "W52_GETSOUNDORBGMINFO" => ("ii", 'i', 1), "W52_GETTEXTBOX" => ("", 's', 1),
        "W52_MOUSEX" or "W52_MOUSEY" => ("", 'i', 1), "W52_HTML_STRINGLINES" => ("si", 'i', 1),
        "W52_XML_GET" => ("ss", 'i', 1), "W52_FINDLAST_CFLAG" => ("iii", 'i', 1),
        "W52_ERD_TALENT" or "W52_ERD_DLC" => ("i", 's', 1),
        "W52_ERD_SPELL" => ("ii", 's', 1), "qol.w52.HTML_POPPRINTINGSTR" => ("", 's', 6),
        "qol.w52.HTML_SUBSTRING" => ("si", 's', 4),
        _ => GfxMethod(s) };
    private static bool W3BatchAllows(Binding b, string name, Signature sig)
    {
        if (b.Owner != 0 || b.Limit != 0 || sig.Role != 8 || sig.Id != b.SignatureId) return false;
        bool write = name.StartsWith("write.w52.", StringComparison.Ordinal);
        if (write || name.StartsWith("w52.", StringComparison.Ordinal)) {
            string bank = name[(write ? 10 : 4)..];
            bool actor = bank is "NAME" or "NICKNAME" or "NO";
            int type = bank is "NAME" or "NICKNAME" ? 2 : 1;
            return BatchBank(bank) && (write ? b.Mode == 3 && b.Permission == 2 && b.Scope == (actor ? 2 : 4)
                && sig.Result == 0 && sig.Parameters.Length == 2 && sig.Parameters[0] == 1 && sig.Parameters[1] == type
                : b is { Mode: 1, Permission: 1, Scope: 1 } && sig.Result == type && sig.Parameters is [1]);
        }
        if (BatchQueries.TryGetValue(name, out var site))
            return b is { Mode: 4, Scope: 1, Permission: 4 } && sig.Result == site.Result && site.Accepts(sig.Parameters.AsSpan());
        var (args, result, mode) = BatchMethod(name);
        if (args == null || b.Mode != mode || b.Scope != 1 || b.Permission != 4 || sig.Result != (result == 'i' ? 1 : 2) ||
            sig.Parameters.Length != args.Length) return false;
        for (int i = 0; i < args.Length; i++) if (sig.Parameters[i] != (args[i] == 'i' ? 1 : 2)) return false;
        return true;
    }
    private static IAtomicHost W3BatchEndpoint(string name)
    {
        if (BatchQueries.TryGetValue(name, out var site)) return new BinaryQol(name, site);
        if (name == "write.w52.NO") return new PinnedNo();
        return name.StartsWith("W52_", StringComparison.Ordinal) || name.StartsWith("w52.", StringComparison.Ordinal)
            || name.StartsWith("write.w52.", StringComparison.Ordinal) || name.StartsWith("qol.w52.", StringComparison.Ordinal)
            ? GfxEndpoint(name) ?? new W3Endpoint(name) : null;
    }
    private sealed class PinnedNo() : W3Endpoint("write.w52.NO"), Host.IPinnedEffect
    {
        public bool Allows(DataRef source) =>
            BinarySource(source, 17, 480, 493, "68BA46083BABC215F410EAD972CA11BB5B19AE7ADE70E38584220DB0AE5ECC05", "ERB/NEWGAME/NEWGAME_MAKE.ERB"u8);
    }
    private class W3Endpoint(string wire) : IAtomicHost {
        private static ServiceResult Denied => new(1, default, "CAPABILITY_DENIED");
        public ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocation)
        {
            try {
                bool write = wire.StartsWith("write.w52.", StringComparison.Ordinal);
                if (write || wire.StartsWith("w52.", StringComparison.Ordinal)) {
                    string bank = wire[(write ? 10 : 4)..];
                    bool actor = bank is "NAME" or "NICKNAME" or "NO", text = bank is "NAME" or "NICKNAME";
                    var token = GlobalStatic.IdentifierDictionary.GetVariableToken(bank, null, false);
                    if (!BatchBank(bank) || token == null || token.Code.ToString() != bank || token.IsLocal || token.IsPrivate ||
                        token.IsReference || token.IsConst || token.IsCalc || token.IsForbid || token.IsCharacterData != actor ||
                        token.Dimension != (actor ? 0 : 1) || (text ? !token.IsString : !token.IsInteger) ||
                        args.Length != (write ? 2 : 1) || args[0].Kind != 1 || write && (args[1].Kind != (text ? 2 : 1) || text && args[1].Text == null)) return Denied;
                    var limit = actor ? GlobalStatic.VEvaluator.CHARANUM : token.GetLength(0);
                    if (!actor && limit != (bank == "PREVCOM" ? 1000 : 200) || args[0].Scalar < 0 || args[0].Scalar >= limit) return Denied;
                    long[] axes = [args[0].Scalar]; token.CheckElement(axes);
                    if (!write) return new(0, text ? Value.String(token.GetStrValue(GlobalStatic.EMediator, axes) ?? "") :
                        Value.I64(token.GetIntValue(GlobalStatic.EMediator, axes)), "OK");
                    if (bank == "NO" && (args[1].Scalar != 0 || axes[0] != GlobalStatic.VEvaluator.MASTER)) return Denied;
                    if (text) token.SetValue(args[1].Text, axes); else token.SetValue(args[1].Scalar, axes);
                    return new(0, default, "OK");
                }
                var (shape, result, _) = BatchMethod(wire);
                if (shape == null || args.Length != shape.Length) return Denied;
                var terms = new IOperandTerm[args.Length];
                for (int i = 0; i < terms.Length; i++) {
                    if (args[i].Kind != (shape[i] == 's' ? 2 : 1) || shape[i] == 's' && args[i].Text == null) return Denied;
                    terms[i] = shape[i] == 's' ? new SingleTerm(args[i].Text) : new SingleTerm(args[i].Scalar);
                }
                string name = wire[(wire.StartsWith("W52_", StringComparison.Ordinal) ? 4 : 8)..];
                if (name == "FINDLAST_CFLAG") {
                    var vars = GlobalStatic.IdentifierDictionary;
                    var cflag = vars.GetVariableToken("CFLAG", null, false); var master = vars.GetVariableToken("MASTER", null, false);
                    if (cflag?.Code != VariableCode.CFLAG || master?.Code != VariableCode.MASTER || cflag.IsForbid || master.IsForbid) return Denied;
                    var zero = new SingleTerm(0L);
                    terms = [new VariableTerm(cflag, [zero, terms[0]]), new VariableTerm(cflag, [new VariableTerm(master, [zero]), terms[0]]), terms[1], terms[2]];
                    name = "FINDLASTCHARA";
                } else if (name == "ERD_DLC") {
                    var dlc = GlobalStatic.IdentifierDictionary.GetVariableToken("DLC_Toggle", null, false);
                    if (binaryDlcTable == null || dlc == null || !BinaryGlobals.TryGetValue("DLC_Toggle", out var installed) ||
                        dlc != installed || dlc.IsLocal || dlc.IsPrivate || dlc.IsReference || dlc.IsForbid || !dlc.IsInteger ||
                        dlc.IsCharacterData || !dlc.IsSavedata || dlc.Dimension != 2 || dlc.GetLength(0) != 200 ||
                        dlc.GetLength(1) != 10) return Denied;
                    // The selector is fixed to the registered first dimension.
                    // ERDNAME consumes the identifier, never the array element.
                    terms = [new VariableTerm(dlc, [new SingleTerm(0L), new SingleTerm(0L)]), terms[0], new SingleTerm(1L)];
                    name = "ERDNAME";
                } else if (name == "ERD_TALENT") {
                    var talent = GlobalStatic.IdentifierDictionary.GetVariableToken("M_TALENT", null, false);
                    if (talent is null || !BinaryGlobals.TryGetValue("M_TALENT", out var installed) || talent != installed ||
                        talent.IsLocal || talent.IsPrivate || talent.IsReference || talent.IsForbid || !talent.IsInteger ||
                        !talent.IsCharacterData || !talent.IsSavedata || talent.Dimension != 1 || talent.GetLength(0) != 22) return Denied;
                    // ERDNAME reads only the identifier, never a character cell.
                    terms = [new VariableTerm(talent, [new SingleTerm(0L), new SingleTerm(0L)]), terms[0]];
                    name = "ERDNAME";
                } else if (name == "ERD_SPELL") {
                    var token = GlobalStatic.IdentifierDictionary.GetVariableToken("M_SPELL", null, false);
                    if (token == null || !BinaryGlobals.TryGetValue("M_SPELL", out var installed) || token != installed ||
                        token.IsLocal || token.IsPrivate || token.IsReference || !token.IsInteger ||
                        token.IsCharacterData || !token.IsSavedata || token.Dimension != 2 || token.GetLength(0) != 100 || token.GetLength(1) != 3) return Denied;
                    terms = [new VariableTerm(token, [new SingleTerm(0L), new SingleTerm(0L)]), terms[0], terms[1]];
                    name = "ERDNAME";
                }
                if (name == "XML_GET" && args[0].Text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)) return Denied;
                if (!FunctionMethodCreator.GetMethodList(Program.Compatibility).TryGetValue(name, out var method) ||
                    method.ReturnType != (result == 's' ? EraType.String : EraType.Integer) || method.CheckArgumentType(name, terms) != null) return Denied;
                return new(0, result == 's' ? Value.String(method.GetStrValue(GlobalStatic.EMediator, terms)) :
                    Value.I64(method.GetIntValue(GlobalStatic.EMediator, terms)), "OK");
            } catch (Exception e) when (e is CodeEE or ArgumentException or IndexOutOfRangeException or ArithmeticException or System.Data.Common.DbException) {
                return new(2, default, "HOST_FAULT");
            }
        }
    }
}
