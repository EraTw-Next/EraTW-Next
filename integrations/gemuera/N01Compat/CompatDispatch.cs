#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using EraTW.Next.KojoCore;

namespace EraTW.Next.GEmuera;

// Only the native scheduler installs these already resolved endpoints. No script text,
// reflection or operation name crosses this boundary. Mode 5 is never an atomic call.
internal sealed class CompatDispatch
{
    // Fixed D1 operation ordinals (6f8104ec…); no package-defined endpoints.
    internal static ushort Operation(string name) => name switch
    {
        "current-redraw" => 36, "get-millisecond" => 89, "stop-sound" => 179,
        TimedSites.Integer => 192, TimedSites.Text => 194, _ => 0
    };

    // This guard never resolves names. Only a separate, exact package route
    // registered as a dispatch entry may subsequently supply an executable root.
    internal static bool DispatchAllowed(string name) => PackageSession.ValidDispatchName(name);

    // Independent mount-side 4.981 ERH layouts. Never supplied by a package.
    internal static readonly IReadOnlyDictionary<string, (int Size, bool Text, bool Character, bool Save)> GameState =
        new Dictionary<string, (int, bool, bool, bool)>(StringComparer.Ordinal)
    {
        ["BATTLERNAME"] = (5, true, false, false),
        ["BEFORE_MOUSOU_CFLAG"] = (1000, false, false, true),
        ["BEFORE_MOUSOU_CSTR"] = (100, true, false, true),
        ["BEFORE_MOUSOU_EX"] = (100, false, false, true),
        ["BEFORE_MOUSOU_EXP"] = (200, false, false, true),
        ["BEFORE_MOUSOU_TALENT"] = (10, false, false, true),
        ["BONUS_3_ABLE"] = (15, false, false, false),
        ["BONUS_3_DESCRIPTION"] = (15, true, false, false),
        ["BONUS_4_ABLE"] = (15, false, false, false),
        ["BONUS_4_DESCRIPTION"] = (15, true, false, false),
        ["BONUS_5_ABLE"] = (15, false, false, false),
        ["BONUS_5_DESCRIPTION"] = (15, true, false, false),
        ["BONUS_8_ABLE"] = (15, false, false, false),
        ["BONUS_8_DESCRIPTION"] = (15, true, false, false),
        ["BONUS_9_ABLE"] = (15, false, false, false),
        ["BONUS_9_DESCRIPTION"] = (15, true, false, false),
        ["BUFF"] = (50, false, true, true),
        ["BUFFED_RACE"] = (1, true, false, true),
        ["CARD_DECK"] = (60, false, false, false),
        ["CARD_PL_ID"] = (10, false, false, false),
        ["CHARISMA_RATE"] = (190, false, false, true),
        ["CHARISMA_TENDENCY"] = (190, false, false, true),
        ["CHILD_ACT"] = (101, true, true, true),
        ["CHILD_AREA"] = (101, false, true, true),
        ["CHILD_BIRTHDATE"] = (101, false, true, true),
        ["CHILD_BIRTHDAY"] = (101, false, true, true),
        ["CHILD_INTERACTABLE_HERE"] = (101, false, true, true),
        ["CHILD_LOVE"] = (101, false, true, true),
        ["CHILD_SEX"] = (101, false, true, true),
        ["CHILD_SEX_PREG"] = (101, false, true, true),
        ["CHILD_WEATHER"] = (101, true, true, true),
        ["CM_COMMISSION"] = (1, false, false, true),
        ["CM_INT_RATE"] = (1, false, false, true),
        ["CM_LIMIT"] = (1, false, false, true),
        ["CM_SELL_AMT"] = (1, false, false, true),
        ["CM_SELL_MONTH"] = (1, false, false, true),
        ["CM_SELL_PERIOD"] = (1, false, false, true),
        ["CM_SELL_PRICE"] = (1, false, false, true),
        ["COMMON_EFFECT"] = (1, true, true, true),
        ["COM_STR"] = (1, true, false, false),
        ["COOKING_LCOUNT"] = (1, false, false, true),
        ["COUNTCHARA"] = (2000, false, false, false),
        ["COUNTER_SIKOU"] = (150, false, true, true),
        ["DISHNAME"] = (1, true, false, true),
        ["DISH_ASSI"] = (1, false, false, true),
        ["DISH_BASEPOINT"] = (1, false, false, true),
        ["DISH_COMMENT"] = (1, true, false, true),
        ["DISH_DRG"] = (1, false, false, true),
        ["DISH_DRG_2"] = (1, false, false, true),
        ["DISH_ING"] = (11, false, false, true),
        ["DISH_LIMIT"] = (1, false, false, true),
        ["DISH_MAXLIMIT"] = (1, false, false, true),
        ["DISH_NAME"] = (1, true, false, true),
        ["DISH_RANK"] = (1, false, false, true),
        ["DISH_TASTE"] = (1, true, false, true),
        ["DISH_TIME"] = (1, false, false, true),
        ["DISH_TYPE"] = (1, true, false, true),
        ["DT_UFUFU_LOGID"] = (1, false, false, true),
        ["EFFECTIVE_PATTERN_A"] = (3, false, true, true),
        ["EFFECTIVE_PATTERN_V"] = (3, false, true, true),
        ["ENEMY_ATK"] = (1, false, false, false),
        ["ENEMY_ATK_DIRECTION"] = (1, false, false, false),
        ["ENEMY_HP"] = (1, false, false, false),
        ["ENEMY_MAXHP"] = (1, false, false, false),
        ["ENEMY_NAME"] = (1, true, false, false),
        ["ENEMY_NUM"] = (1, false, false, false),
        ["ENEMY_SKILL_ATK"] = (1, false, false, false),
        ["ENEMY_SKILL_NAME"] = (1, true, false, false),
        ["ENEMY_SKILL_SPD"] = (1, false, false, false),
        ["ENEMY_SKILL_WAIT"] = (1, false, false, false),
        ["ENTRANCE"] = (1, false, false, true),
        ["EX_DISH_NAME"] = (1, true, false, true),
        ["FA16_HOLE"] = (3, false, false, true),
        ["FA17_EXIST"] = (100, false, false, true),
        ["FA17_OBJ"] = (100, false, false, true),
        ["FOUND_PANTS_OWNER"] = (1, false, false, true),
        ["FOUND_PANTS_TYPE"] = (1, false, false, true),
        ["GENSOKYO_RAINBOW_SYSTEM"] = (10, false, false, true),
        ["GENSOKYO_WEATHER_SYSTEM"] = (10, false, false, true),
        ["GENSOKYO_WIND_VE_SYSTEM"] = (10, false, false, true),
        ["GIFT_GAVE"] = (101, false, true, true),
        ["GIFT_GAVE_ORI_ADJECT"] = (101, true, true, true),
        ["GIFT_GAVE_ORI_MAIN"] = (101, true, true, true),
        ["GIFT_GOT"] = (101, false, true, true),
        ["GIFT_GOT_ORI_ADJECT"] = (101, true, true, true),
        ["GIFT_GOT_ORI_MAIN"] = (101, true, true, true),
        ["GT_SET"] = (1, true, false, false),
        ["GT_SET2"] = (1, true, false, false),
        ["GT_SET3"] = (1, true, false, false),
        ["HANDICAP_FIXED"] = (1, false, false, false),
        ["HANDICAP_RAND"] = (1, false, false, false),
        ["IRAI_CLIENT"] = (10, false, false, true),
        ["IRAI_DATA"] = (10, false, false, true),
        ["IRAI_DEADLINE"] = (10, false, false, true),
        ["IRAI_EX"] = (10, false, false, true),
        ["IRAI_SLOT"] = (10, false, false, true),
        ["IRAI_STR"] = (10, true, false, true),
        ["IRAI_SUB"] = (10, false, false, true),
        ["JOB_NAME"] = (120, true, false, true),
        ["KEHAI"] = (1, false, false, true),
        ["KOMAFUDA"] = (250, false, false, true),
        ["LIST_BY_DT_XML"] = (1, true, false, true),
        ["LIST_COLOR"] = (10, false, false, false),
        ["MAPNAME"] = (15, true, false, true),
        ["MAP_PAGES"] = (1, false, false, true),
        ["MASTER_COUNTER_RECORD"] = (2, false, true, true),
        ["MAXROOM"] = (1, false, false, true),
        ["MOBGIRL_PLACE"] = (20, false, false, true),
        ["MORIYA_BOX"] = (300, false, false, true),
        ["NEW_CARD"] = (1, false, false, false),
        ["NPC_KIRIFUDA_G"] = (1, false, false, false),
        ["NPC_KIRIFUDA_ID"] = (1, false, false, false),
        ["NPC_KIRIFUDA_X"] = (1, false, false, false),
        ["NPC_LV"] = (1, false, false, false),
        ["NPC_MBP"] = (1, false, false, false),
        ["NUM_CARD"] = (1, false, false, false),
        ["NUM_CARD_PL"] = (1, false, false, false),
        ["NUM_HAND"] = (10, false, false, false),
        ["NUM_JOKER"] = (1, false, false, false),
        ["NUM_OF_INTERACTABLE_CHILD_HERE"] = (1, false, false, true),
        ["PER_PAGE"] = (1, false, false, false),
        ["PRIVATEROOM"] = (100, false, false, true),
        ["RACEBUFF_DAYS"] = (1, false, false, true),
        ["RANDOM_BASE"] = (2, false, false, true),
        ["RANDOM_CHARANUM"] = (1, false, false, true),
        ["RANDOM_TALENT_RATE"] = (180, false, false, true),
        ["RECORDED_WORD"] = (1, true, false, false),
        ["ROOMDATA"] = (100, false, false, true),
        ["SHAFFLE_ARRAY"] = (1000, false, false, true),
        ["STALKED"] = (1, false, false, true),
        ["SUMIKOMI_ROOM"] = (1, false, false, true),
        ["TEMP_CLOTHES"] = (100, false, true, false),
        ["TEMP_COM_DISPLAY_BEHAVIOR"] = (1, false, false, false),
        ["TEMP_COM_DISPLAY_COLOR"] = (1, false, false, false),
        ["TEMP_COM_DISPLAY_NAME"] = (1, true, false, false),
        ["TEMP_COM_DISPLAY_STYLE"] = (1, false, false, false),
        ["TEMP_LOG_ROWS"] = (10000, false, false, false),
        ["TEMP_MLOG_ROWS"] = (5000, false, false, false),
        ["TGFLAG"] = (10, false, false, true),
        ["TGSTR"] = (10, true, false, true),
        ["UFUFU_START_DAY"] = (1, false, false, false),
        ["UFUFU_START_TIME"] = (1, false, false, false),
        ["UFUFU_START_TYPE"] = (1, false, false, false),
        ["UWAKI_ACCEPTED"] = (1, true, true, true),
        ["UWAKI_KNOWN"] = (1, true, true, true),
        ["VAR_FERMENT"] = (1, true, false, true),
        ["VAR_WATER"] = (1, true, false, true),
        ["WITHDRAWN_LIST"] = (1, true, false, false),
        ["YOGORE"] = (2000, false, false, true),
        ["ADD_SEX_MODULE_DIFFICULTY_TEMP"] = (1, false, false, false),
        ["ADD_SEX_MODULE_COM_ORDER_TEMP"] = (1, false, false, false),
        ["LAST_BGI_GID"] = (1, false, false, false),
        ["默认初期位置"] = (1, false, false, true),
        ["拠点_家主"] = (1, false, false, true),
        ["前回指令"] = (1, true, false, false),
        ["MAX_DIARY_PAGE"] = (1, false, true, true),
        ["有主语"] = (6, false, false, false),
        ["custom_button_name"] = (10, true, true, true),
        ["MUSHI_RANK"] = (100, false, false, false),
        ["Setting_FLAG"] = (100, false, false, true),
        ["DOUBLE_MESSAGE_BLOCKED"] = (300, false, false, false),
    };

    private static readonly IReadOnlyDictionary<string, (int Size, bool Text, bool Character, bool Save)> ReadOnlyState =
        new Dictionary<string, (int, bool, bool, bool)>(StringComparer.Ordinal)
    {
        ["BATHROBE_SWITCH"] = (1, false, false, true),
        ["MAGIC_DLC"] = (1, false, false, true),
        ["DEBUG_TARGET"] = (1, false, false, true),
        ["SELF_PREGNANCY"] = (1, false, false, true),
        ["MARRIAGE_STATE"] = (1, false, false, true),
        ["MAGIC_DLC_魔法成就"] = (1, false, false, true),
        ["生活系统_钓鱼"] = (1, false, false, true),
        ["MAGIC_DLC_好感亲密重做"] = (1, false, false, true),
        ["CRAZY_THURSDAY"] = (1, false, false, true),
        ["自机立绘开关"] = (1, false, false, true),
        ["高亮背景图开关"] = (1, false, false, true),
        ["衬底透明度"] = (1, false, false, true),
        ["MAGIC_DLC_START"] = (1, false, false, true),
        ["MAGIC_DLC_空想记录"] = (1, false, false, true),
        ["MAGIC_DLC_料理相关"] = (1, false, false, true),
        ["MAGIC_DLC_时间因子"] = (1, false, false, true),
        ["MAGIC_DLC_大成功相关"] = (1, false, false, true),
        ["MAGIC_DLC_弹幕战相关"] = (1, false, false, true),
        ["MAGIC_DLC_等级重置"] = (1, false, false, true),
        ["MAGIC_DLC_宝藏袋"] = (1, false, false, true),
        ["MOREDATE"] = (1, false, false, true),
        ["GENSOKYO_MAP_FIX"] = (1, false, false, true),
        ["GMF_HOME_MAP"] = (1, false, false, true),
        ["GMF_MAP_MODE"] = (1, false, false, true),
        ["GMF_MAP_FORCE_MODE"] = (1, false, false, true),
        ["IS_COLD_LOW"] = (1, false, false, true),
        ["IS_SoJ_LOW"] = (1, false, false, true),
        ["IS_SOUTHERN_LOW"] = (1, false, false, true),
        ["TIME_ENTER_TERRITORY_CUMULUS"] = (1, false, false, true),
        ["TIME_CLOSEST_CUMULUS"] = (1, false, false, true),
        ["TIME_PASSAGE_CUMULUS"] = (1, false, false, true),
        ["WIND_VELOCITY"] = (1, false, false, true),
        ["CAN_STRATUS"] = (1, false, false, true),
        ["NOW_TERM"] = (1, false, false, true),
        ["NOW_WEATHER_CONTROL"] = (1, false, false, true),
        ["FORBIDDEN_CHANGE_WEATHER"] = (1, false, false, true),
        ["ATMOSPHERIC_INSTABILITY"] = (1, false, false, true),
        ["IS_LINER_RAINBAND"] = (2, false, false, true),
        ["IS_RAINY_SEASON1"] = (2, false, false, true),
        ["IS_RAINY_SEASON2"] = (1, false, false, true),
        ["MASTER_COUNTER_RECORD"] = (2, false, true, true),
        ["TIME_ENTER_TERRITORY_COLD_LOW"] = (3, false, false, true),
        ["TIME_PASSAGE_TERRITORY_COLD_LOW"] = (3, false, false, true),
        ["TIME_ENTER_TERRITORY_TYPHOON"] = (3, false, false, true),
        ["TIME_ENTER_WIND_ZONE_TYPHOON"] = (3, false, false, true),
        ["TIME_ENTER_STORM_AREA_TYPHOON"] = (3, false, false, true),
        ["TIME_CLOSEST_TYPHOON"] = (3, false, false, true),
        ["TIME_PASSAGE_EYE_TYPHOON"] = (3, false, false, true),
        ["TIME_PASSAGE_STORM_AREA_TYPHOON"] = (3, false, false, true),
        ["TIME_PASSAGE_WIND_ZONE_TYPHOON"] = (3, false, false, true),
        ["TIME_ENTER_TERRITORY_SoJ_LOW"] = (3, false, false, true),
        ["TIME_CLOSEST_SoJ_LOW"] = (3, false, false, true),
        ["TIME_PASSAGE_FAKE_FINE"] = (3, false, false, true),
        ["TIME_PASSAGE_SoJ_LOW"] = (3, false, false, true),
        ["TIME_ENTER_TERRITORY_SOUTHERN_LOW"] = (3, false, false, true),
        ["TIME_PASSAGE_SOUTHERN_LOW"] = (3, false, false, true),
        ["TIME_ENTER_TERRITORY_EXTRATROPICAL_LOW"] = (3, false, false, true),
        ["TIME_PASSAGE_WARM_FRONT"] = (3, false, false, true),
        ["TIME_PASSAGE_COLD_FRONT"] = (3, false, false, true),
        ["TIME_PASSAGE_EXTRATROPICAL_LOW"] = (3, false, false, true),
        ["TIME_ENTER_TERRITORY_LINER_RAINBAND"] = (3, false, false, true),
        ["TIME_PASSAGE_LINER_RAINBAND"] = (3, false, false, true),
        ["CAN_CUMULUS"] = (3, false, false, true),
        ["IS_TYPHOON"] = (4, false, false, true),
        ["Add_VICTIM"] = (1, false, false, false),
        ["Add_CULPRIT"] = (1, false, false, false),
        ["锻税_累_初始签均等"] = (1, false, false, false),
        ["GMF_DEBUG"] = (1, false, false, false),
        ["COUNTER_派生时记录"] = (1, false, true, true),
        ["CHILD_INDEPENDENT"] = (101, false, true, true),
        ["CHILD_DADDY"] = (101, false, true, true),
        ["PANTS_TEMP"] = (34, false, true, true),
        ["M_CFLAG"] = (100, false, true, true),
        ["M_FLAG"] = (100, false, false, true),
        ["M_TFLAG"] = (100, false, false, true),
        ["宴会開催回数"] = (100, false, false, true),
        ["锻税_遗物"] = (100, false, false, true),
        ["锻税_遗物展示"] = (100, false, false, true),
        ["锻税_遗物_效1"] = (100, false, false, false),
        ["锻税_遗物_效1A"] = (100, false, false, false),
        ["锻税_遗物_效2"] = (100, false, false, false),
        ["锻税_遗物_效2A"] = (100, false, false, false),
        ["锻税_成就"] = (20, false, false, true),
        ["GMF_MAXROOM"] = (20, false, false, true),
        ["GMF_ENTRANCE"] = (20, false, false, true),
        ["GMF_避難处"] = (20, false, false, true),
        ["GMF_MAP_PAGES"] = (20, false, false, true),
        ["GMF_默认初期位置"] = (20, false, false, true),
        ["GMF_拠点_家主"] = (20, false, false, true),
        ["GMF_拠点_酒虫"] = (20, false, false, true),
        ["GMF_SUMIKOMI_ROOM"] = (20, false, false, true),
        ["GMF_MAP_SWEEP_VALUE"] = (20, false, false, true),
        ["LEARNED_MENU"] = (301, false, false, true),
        ["MUSHI_NAME"] = (100, true, false, false),
        ["MUSHI_TYPE"] = (100, true, false, false),
        ["MUSHI_TRIBE"] = (100, true, false, false),
        ["MUSHI_SKL"] = (100, true, false, false),
        ["MUSHI_REST"] = (10, false, false, false),
        ["提示内容"] = (1, true, false, false),
    };

    internal static IEnumerable<KeyValuePair<string, (int Size, bool Text, bool Character, bool Save)>> Layouts =>
        System.Linq.Enumerable.Concat(GameState, ReadOnlyState);
    internal static bool Layout(string name, out (int Size, bool Text, bool Character, bool Save) field) =>
        GameState.TryGetValue(name, out field) || ReadOnlyState.TryGetValue(name, out field);
    internal static int ReadArity(string name) => name switch
    {
        "CHARANUM" or "LINECOUNT" or "DRAWLINESTR" => 0,
        "DOWNBASE" or "CUP" or "CDOWN" or "GOTJUEL" or "JUEL" or "RELATION" => 2,
        _ when Layout(name, out var field) => field.Character ? 2 : 1,
        "CHILDNAME" or "ABL" or "BASE" or "CFLAG" or "CSTR" or "EQUIP" or "EX" or "EXP" or "MARK" or "MAXBASE" or "PALAM"
            or "NOWEX" or "SOURCE" or "STAIN" or "TALENT" or "TCVAR" or "TEQUIP" => 2,
        _ => 1
    };
    internal const string PhotoCapture = "add_custom_message_com101::TEMP_INFO";
    internal static bool TextBank(string name) => Layout(name, out var field) ? field.Text :
        name is "ABLNAME" or "TALENTNAME" or "TRAINNAME" or "ITEMNAME" or "FLAGNAME" or "TFLAGNAME" or "CFLAGNAME" or "EQUIPNAME" or "BASENAME"
        or "DRAWLINESTR" or PhotoCapture or "CHECK_PHOTO" or "CHILDNAME" or "CALLNAME" or "MASTERNAME" or "NAME" or "NICKNAME"
        or "TSTR" or "CSTR" or "RESULTS" or "STR" or "SAVESTR";
    internal static bool Writable(string name) => GameState.ContainsKey(name) || name is
        "TIME" or "DAY" or "MONEY" or "ITEM" or "TARGET" or "NOITEM" or "LOSEBASE" or "ITEMSALES" or "BOUGHT" or "PBAND" or "EJAC" or "EXPLV"
        or "MASTERNAME" or "SELECTCOM" or "COUNT" or "ASSIPLAY" or "NEXTCOM" or "DOWNBASE" or "CUP" or "CDOWN" or "GOTJUEL" or "JUEL" or "RELATION" or "NOWEX" or "EX"
        or "CFLAG" or "TCVAR" or "TFLAG" or "FLAG" or "BASE"
        or "MAXBASE" or "PALAM" or "EXP" or "ABL" or "MARK" or "TALENT" or "SOURCE" or "UP" or "DOWN"
        or "EQUIP" or "TEQUIP" or "STAIN" or "CSTR" or "TSTR" or "STR" or "RESULT" or "RESULTS" or "SAVESTR";

    // Shared DT wire and signature contract; production invocation remains in NativeTables.
    internal static byte NativeTableShape(string name, string types)
    {
        if (types.Length is 0 or > 256) return 0;
        foreach (char c in types) if (c is not ('i' or 's')) return 0;
        bool valid = name switch
        {
            "DT_CREATE" or "DT_EXIST" or "DT_RELEASE" or "DT_CLEAR" or "DT_COLUMN_LENGTH"
                or "DT_COLUMN_NAMES" or "DT_ROW_LENGTH" or "DT_TOXML" => types == "s",
            "DT_NOCASE" or "DT_ROW_REMOVE" => types == "si",
            "DT_COLUMN_ADD" => types is "ss" or "ssi" or "sss" or "ssii" or "sssi",
            "DT_COLUMN_EXIST" or "DT_COLUMN_REMOVE" => types == "ss",
            "DT_ROW_ADD" or "DT_ROW_SET" => RowPairs(types, name == "DT_ROW_SET"),
            "DT_CELL_GET" or "DT_CELL_GETS" or "DT_CELL_ISNULL" => types is "sis" or "sisi",
            "DT_CELL_SET" => types is "sis" or "sisi" or "siss" or "sisii" or "sissi",
            "DT_SELECT" => types is "s" or "ss" or "sss",
            "DT_FROMXML" => types == "sss",
            // DT_CELL_GETF/SETF need a real float. No v1 float or writable array references.
            _ => false
        };
        return !valid ? (byte)0 : name is "DT_CELL_GETS" or "DT_TOXML" ? (byte)2 : (byte)1;

        static bool RowPairs(string types, bool update)
        {
            int start = update ? 2 : 1;
            if (!types.StartsWith(update ? "si" : "s", StringComparison.Ordinal) || (types.Length - start) % 2 != 0)
                return false;
            for (int i = start; i < types.Length; i += 2) if (types[i] != 's') return false;
            return true;
        }
    }

    internal static bool NativeTableSignature(string wire, ReadOnlySpan<byte> parameters, byte result)
    {
        string[] parts = wire.Split('.');
        if (parts.Length != 3 || parts[0] != "dt" || result == 0 || parts[2].Length != parameters.Length ||
            NativeTableShape(parts[1], parts[2]) != result) return false;
        for (int i = 0; i < parameters.Length; i++)
            if (parameters[i] != (parts[2][i] == 'i' ? 1 : 2)) return false;
        return true;
    }

    // Closed scalar surface. Only non-primary overloads carry a type suffix;
    // the suffix must agree with the independently decoded argument vector.
    internal static byte PureResult(string wire, ReadOnlySpan<byte> args)
    {
        if (wire.StartsWith("fp.", StringComparison.Ordinal))
        {
            if (wire.Length > 67 || !wire.AsSpan(3).Contains('d')) return 0;
            int depth = 0, leaf = 0;
            foreach (char op in wire.AsSpan(3))
            {
                if (op is 'i' or 'd')
                {
                    if (leaf >= args.Length || args[leaf++] != (op == 'i' ? 1 : 2)) return 0;
                    ++depth;
                }
                else if (op is 'a' or 's' or 'm' or 'q' or 'p')
                {
                    if (depth < 2) return 0;
                    --depth;
                }
                else if (depth == 0 || op is not ('r' or 'c' or 'f' or 'n')) return 0;
            }
            return depth == 1 && leaf == args.Length ? (byte)1 : (byte)0;
        }
        if (wire.StartsWith("query.", StringComparison.Ordinal))
        {
            string[] p = wire.Split('.');
            if (p.Length != 4 || p[3] is not ("0" or "1" or "2")) return 0;
            string bank = p[2];
            bool vector = bank is "ITEM" or "TARGET" or "FLAG" or "TFLAG" or "GLOBAL" or "RESULT" or "UP" or "DOWN";
            bool column = ReadArity(bank) == 2 && !Layout(bank, out _) && !TextBank(bank);
            if (p[1] == "VARSIZE" && p[3] == "0" && args.IsEmpty && (vector || column || bank is
                "STR" or "TSTR" or "SAVESTR" or "ABLNAME" or "BASENAME" or "TALENTNAME" or "TRAINNAME" or "ITEMNAME"
                or "EXPNAME" or "EXNAME" or "FLAGNAME" or "TFLAGNAME" or "CFLAGNAME" or "EQUIPNAME")) return 1;
            bool text = bank is "NAME" or "CALLNAME" or "NICKNAME" or "MASTERNAME" or "CSTR";
            bool valid = p[1] switch {
                "CMATCH" or "FINDCHARA" => column || text || bank == "NO",
                "SUMARRAY" or "MATCH" or "FINDELEMENT" => vector || column,
                _ => false
            };
            int size = p[3][0] - '0' + ReadArity(bank) + (p[1] == "SUMARRAY" ? 0 : 1);
            if (!valid || args.Length != size) return 0;
            for (int i = 0; i < size; i++)
                if (args[i] != (text && i == size - 1 ? 2 : 1)) return 0;
            return 1;
        }
        if (wire == "debug.enabled" && args.IsEmpty) return 1;
        if (wire == "text.mult.si" && args is [2, 1] || wire == "text.mult.is" && args is [1, 2]) return 2;
        int dot = wire.IndexOf('.');
        if (dot >= 0)
        {
            var tail = wire.AsSpan(dot + 1);
            if (tail.Length != args.Length || tail.Length is 0 or > 256) return 0;
            for (int i = 0; i < args.Length; i++)
                if (args[i] is not (1 or 2) || tail[i] != (args[i] == 1 ? 'i' : 's')) return 0;
            return wire[..dot] switch
            {
                "MIN" or "MAX" when args.Length != 2 && !args.Contains((byte)2) => 1,
                "GROUPMATCH" or "NOSAMES" or "ALLSAMES" when args.Length >= 2 &&
                    (!args.Contains((byte)1) || !args.Contains((byte)2)) => 1,
                "SUBSTRING" or "SUBSTRINGU" when args is [2, 1] or [2, 1, 1] => 2,
                "TOSTR" or "MONEYSTR" when args is [1, 2] => 2,
                "STRFIND" or "STRFINDU" when args is [2, 2, 1] => 1,
                "ENCODETOUNI" or "HTML_STRINGLEN" when args is [2, 1] => 1,
                "EXISTCSV" or "GETCHARA" when args is [1, 1] => 1,
                "CSVNAME" or "CSVNICKNAME" or "CSVCALLNAME" or "CSVMASTERNAME" when args is [1, 1] => 2,
                "CSVCSTR" when args is [1, 1, 1] => 2,
                "CSVABL" or "CSVBASE" or "CSVCFLAG" or "CSVEXP" or "CSVMARK" or "CSVRELATION" or
                    "CSVEQUIP" or "CSVJUEL" or "CSVTALENT" when args is [1, 1, 1] => 1,
                _ => 0
            };
        }
        return wire switch
        {
            "GETCONFIG" when args is [2] => 1,
            "GETCONFIGS" when args is [2] => 2,
            "GETFONT" or "CURRENTALIGN" when args.IsEmpty => 2,
            "GETSTYLE" or "GETCOLOR" or "GETBGCOLOR" or "GETDEFBGCOLOR" or "GETFOCUSCOLOR" or "GETDEFCOLOR" or
                "LINEISEMPTY" or "ISSKIP" or "MESSKIP" or "CURRENTREDRAW" or "PRINTCPERLINE" or
                "PRINTCLENGTH" or "CLIENTWIDTH" or "CLIENTHEIGHT" or "GETPLATFORM" when args.IsEmpty => 1,
            "SUBSTRING" or "SUBSTRINGU" or "ESCAPE" or "HTML_ESCAPE" or "HTML_TOPLAINTEXT" or "GETLINESTR" or
                "TOLOWER" or "TOUPPER" or "TOFULL" or "TOHALF" when args is [2] => 2,
            "STRLENS" or "STRLENSU" or "TOINT" or "ISNUMERIC" or "ENCODETOUNI" or "UNICODEBYTE" or "COLOR_FROMNAME" or
                "HTML_STRINGLEN" or "CHKFONT" or "SPRITEWIDTH" or "SPRITEHEIGHT" or "SPRITECREATED" when args is [2] => 1,
            "GETDISPLAYLINE" or "HTML_GETPRINTEDSTR" or "UNICODE" or "TOSTR" or "MONEYSTR" or "CSVNAME" or
                "CSVNICKNAME" or "CSVCALLNAME" or "CSVMASTERNAME" when args is [1] => 2,
            "ABS" or "SIGN" or "SQRT" or "CBRT" or "LOG" or "LOG10" or "EXPONENT" or "SIN" or "COS" or "TAN" or
                "ASIN" or "ACOS" or "ATAN" or "FLOOR" or "CEIL" or "ROUND" or "UNCHECKED_NEG" or "GETCHARA" or
                "GETSPCHARA" or "EXISTCSV" when args is [1] => 1,
            "GETBIT" or "MIN" or "MAX" or "POWER" or "GETPALAMLV" or "GETEXPLV" or "UNCHECKED_ADD" or
                "UNCHECKED_SUB" or "UNCHECKED_MUL" or "CSVABL" or "CSVBASE" or "CSVCFLAG" or "CSVEXP" or "CSVMARK" or
                "CSVRELATION" or "CSVEQUIP" or "CSVJUEL" or "CSVTALENT" when args is [1, 1] => 1,
            "CONVERT" or "CSVCSTR" when args is [1, 1] => 2,
            "CHARATU" when args is [2, 1] => 2,
            "STRCOUNT" or "STRFIND" or "STRFINDU" when args is [2, 2] => 1,
            "REPLACE" when args is [2, 2, 2] => 2,
            "LIMIT" or "INRANGE" or "COLOR_FROMRGB" when args is [1, 1, 1] => 1,
            "BARSTR" when args is [1, 1, 1] => 2,
            "SPLIT_ITEM" when args is [2, 2, 1, 1] => 2,
            _ => 0
        };
    }

    // Independent, exact method and overload admission. The last matrix
    // parameter is always a copy of 25 integers, never a VM address.
    internal static string? GraphicsMethod(string wire, ReadOnlySpan<byte> args)
    {
        var parts = wire.Split('.');
        if (parts.Length != 3 || parts[0] != "gfx") return null;
        string shape = parts[2];
        string? method = (parts[1], shape) switch
        {
            ("cbgclear", "0") => "CBGCLEAR",
            ("cbgclearbutton", "0") => "CBGCLEARBUTTON",
            ("cbgremovebmap", "0") => "CBGREMOVEBMAP",
            ("cbgremoverange", "ii") => "CBGREMOVERANGE",
            ("cbgsetbmapg", "i") => "CBGSETBMAPG",
            ("cbgsetg", "iiii") => "CBGSETG",
            ("cbgsetbuttonsprite", "issiii" or "issiiis") => "CBGSETBUTTONSPRITE",
            ("cbgsetsprite" or "cbgsetcimg", "s" or "si" or "sii" or "siii" or "siiii" or "siiiii" or "siiiiii" or "siiiiiim")
                => parts[1] == "cbgsetsprite" ? "CBGSETSPRITE" : "CBGSETCIMG",
            ("gcreate", "iii") => "GCREATE",
            ("gdispose", "i") => "GDISPOSE",
            ("gclear", "ii") => "GCLEAR",
            ("gclearlowalpha", "ii") => "GCLEARLOWALPHA",
            ("gsetbrush", "ii") => "GSETBRUSH",
            ("gsetpen", "iii") => "GSETPEN",
            ("gsetcolor", "iiii") => "GSETCOLOR",
            ("gsetfont", "isi" or "isii") => "GSETFONT",
            ("gdashstyle", "iii") => "GDASHSTYLE",
            ("grotate", "iiii") => "GROTATE",
            ("gfillrectangle", "iiiii") => "GFILLRECTANGLE",
            ("gdrawline", "iiiii") => "GDRAWLINE",
            ("gdrawstring", "is" or "isii") => "GDRAWSTRING",
            ("gdrawtext", "is" or "isii") => "GDRAWTEXT",
            ("gdrawgwithmask", "iiiii") => "GDRAWGWITHMASK",
            ("gdrawg", "iiiiiiiiii" or "iiiiiiiiiim") => "GDRAWG",
            ("sprite-dispose", "s") => "SPRITEDISPOSE",
            ("gdraw-sprite", "is" or "isii" or "isiiii" or "isiiiim") => "GDRAWSPRITE",
            _ => null
        };
        if (method == null) return null;
        int size = shape == "0" ? 0 : shape.Length + (shape.EndsWith('m') ? 24 : 0);
        if (args.Length != size) return null;
        for (int i = 0; i < size; i++)
            if (args[i] != (i < shape.Length && shape[i] == 's' ? 2 : 1)) return null;
        return method;
    }

    internal static bool Authorize(Binding b, string name, Signature sig)
    {
        if (b.Owner != 0 || sig.Id != b.SignatureId || sig.Role != 8) return false;
        if (name.StartsWith("frame.", StringComparison.Ordinal))
        {
            // The endpoint never accepts a function name, address or owner.
            var parts = name.Split('.');
            if (parts.Length != 4 || parts[1] is not ("s" or "d") || parts[2] is not ("s" or "i") ||
                b.Mode != (parts[1] == "s" ? 3 : 2) || b.Scope != 1 || b.Limit != 512) return false;
            int kind = parts[2] == "s" ? 2 : 1;
            if (parts[3] == "get") return b.Permission == 1 && sig.Result == kind && sig.Parameters is [1, 1, 1];
            if (parts[3] == "range")
                return b.Permission == 1 && sig.Result == 1 && sig.Parameters is [1, 1, 1, 1, 1, 1];
            if (parts[3] is "match" or "find" or "last")
                return b.Permission == 1 && sig.Result == 1 && sig.Parameters is [1, 1, 1, var needle] && needle == kind;
            if (parts[3] is "postinc" or "postdec")
                return kind == 1 && b.Permission == 2 && sig.Result == 1 && sig.Parameters is [1, 1, 1];
            if (parts[3] == "html") return kind == 2 && b.Permission == 2 && sig.Result == 1 && sig.Parameters is [1, 1, 2];
            if (b.Permission != 2 || sig.Result != 0) return false;
            return parts[3] switch
            {
                "set" or "seed" => sig.Parameters is [1, 1, 1, var element] && element == kind,
                "remove" => sig.Parameters is [1, 1, 1, 1],
                "fill" => sig.Parameters is [1, 1, 1, 1, var fill] && fill == kind,
                "split" => kind == 2 && sig.Parameters is [1, 1, 2, 2],
                _ => false
            };
        }
        if (b.Limit != 0) return false;
        if (name == "host.split_count")
            return b is { Mode: 4, Scope: 1, Permission: 4 } && sig.Parameters is [2, 2, 1] && sig.Result == 1;
        if (name.StartsWith("fill.", StringComparison.Ordinal))
        {
            if (b is not { Mode: 3, Permission: 2, Scope: 4 } || sig.Result != 0 || name.Length < 8 ||
                name[5] is < '0' or > '2' || name[6] != '.') return false;
            string bank = name[7..];
            int bounds = name[5] - '0';
            return Writable(bank) && ReadArity(bank) == 1 && bank != "MASTERNAME" &&
                sig.Parameters.Length == bounds + 1 && sig.Parameters[^1] == (TextBank(bank) ? 2 : 1) &&
                (bounds == 0 || sig.Parameters[0] == 1) && (bounds < 2 || sig.Parameters[1] == 1);
        }
        if (b is { Mode: 3, Permission: 2 } && name.StartsWith("write.", StringComparison.Ordinal))
        {
            string bank = name[6..];
            int axes = ReadArity(bank);
            return Writable(bank) && b.Scope == (axes == 2 || bank == "MASTERNAME" ? 2 : 4) && sig.Result == 0 &&
                sig.Parameters.Length == axes + 1 && sig.Parameters[0] == 1 && (axes == 1 || sig.Parameters[1] == 1) &&
                sig.Parameters[axes] == (TextBank(bank) ? 2 : 1);
        }
        if (b.Scope != 1) return false;
        if (b is { Mode: 5, Permission: 4 })
            return PackageSession.IsDispatch(name) ? CoreProgram.DispatchSignature(name, sig)
                : name is TimedSites.Integer or TimedSites.Text ? TimedSites.Matches(name, sig)
                : Operation(name) != 0 && sig.Parameters.IsEmpty && sig.Result == 0;
        if (b is { Mode: 3, Permission: 2 })
            return name == "kojo.com-result" && sig.Parameters is [1] && sig.Result == 0;
        if (name.StartsWith("gfx.", StringComparison.Ordinal))
            return b is { Mode: 6, Permission: 4 } && sig.Result == 0 && GraphicsMethod(name, sig.Parameters.AsSpan()) != null;
        if (b.Permission == 4 && sig.Parameters.IsEmpty && sig.Result == 0)
            return (b.Mode, name) is (4, "host.tr_connect" or "host.tr_csv" or "host.tr_taste")
                or (4, "get-time" or "host.clear_memory" or "host.stop_bgm" or "host.stop_sound" or "host.call_missing")
                or (6, "text-bgc-off" or "style.default" or "reset-foreground" or "separator-line" or "host.wait_no_focus"
                    or "add-bold" or "add-italic" or "force-wait" or "wait-any-key");
        if (b is { Mode: 4, Permission: 4 } && name.StartsWith("dt.", StringComparison.Ordinal))
            return NativeTableSignature(name, sig.Parameters.AsSpan(), sig.Result);
        if (b is { Mode: 4, Permission: 4 })
            return name switch {
                "host.gcreated" => sig.Parameters is [1] && sig.Result == 1,
                "host.clock" => sig.Parameters.IsEmpty && sig.Result == 1,
                "host.firsttime" or "host.once" => sig.Parameters is [2, 1, 1] && sig.Result == 1,
                "host.throw" or "host.play_sound" => sig.Parameters is [2] && sig.Result == 0,
                "host.sound_volume" => sig.Parameters is [1] && sig.Result == 0,
                "host.regex" => sig.Parameters is [2, 2, 1] && sig.Result == 0,
                "host.regex_results" or "host.regex_photo" => sig.Parameters is [2, 2] && sig.Result == 0,
                _ => false
            };
        if (b is { Mode: 7, Permission: 4 })
            return name == "host.random" && sig.Parameters is [1] && sig.Result == 1;
        if (b is { Mode: 6, Permission: 4 } && sig.Result == 0)
            return name switch {
                "text-bgc-on" => sig.Parameters is [1, 1],
                "print-rect.i" => sig.Parameters is [1],
                "print-rect.iiii" => sig.Parameters is [1, 1, 1, 1],
                "sprite-create.si" => sig.Parameters is [2, 1],
                "sprite-create.siiiii" => sig.Parameters is [2, 1, 1, 1, 1, 1],
                "redraw" or "clear-lines" or "font-style" or "foreground" or "host.wait_display" => sig.Parameters is [1],
                "host.wait_options" => sig.Parameters is [1, 2],
                "button.i" or "button-c.i" or "button-lc.i" => sig.Parameters is [2, 1],
                "button.s" or "button-c.s" or "button-lc.s" => sig.Parameters is [2, 2],
                "host.debug_line" or "plain-text" or "plain-format" or "html-buffer" or "html-print" => sig.Parameters is [2],
                _ => false
            };
        if (b is { Mode: 1, Permission: 4 })
            return sig.Result != 0 && sig.Result == PureResult(name, sig.Parameters.AsSpan());
        if (b is not { Mode: 1, Permission: 1 }) return false;
        if (!Writable(name) && !ReadOnlyState.ContainsKey(name) && !TextBank(name) && name is not ("MAIN_MAP" or "Activity_Duration" or "Activity_Type" or "CHARANUM" or "ITEM" or "MONEY" or "EX" or "DAY"
            or "PALAMLV" or "SELECTCOM" or "TIME" or "ASSI" or "NO" or "PLAYER" or "GLOBAL" or "MASTER"
            or "PREVCOM" or "TARGET" or "NOWEX" or "LINECOUNT" or "ITEMPRICE")) return false;
        return sig.Result == (TextBank(name) ? 2 : 1) && (ReadArity(name) switch
        { 0 => sig.Parameters.IsEmpty, 1 => sig.Parameters is [1], _ => sig.Parameters is [1, 1] });
    }

    // Supplied only by the trusted mount, never from the package, its receipt
    // or the environment. A binding grant alone does not grant any call site.
    internal readonly record struct Permit(LegacySite Site, ushort Operation);
    // Trusted 4.981 source pins. These are single instruction endpoints, not
    // grants for the containing procedure. IDs are dense in the selected D1
    // subset; GrantDigest checks that exact order before any dispatch.
    internal static IEnumerable<Permit> NativeSites()
    {
        static Permit Pin(uint id, string name, string variant, string path, string digest,
                          uint line, ulong start, ulong stop) =>
            new(new(new("system", uint.MaxValue, "", "compat", name, variant),
                    id, 0, 1, path, digest, line, start, stop), Operation(name));
        yield return Pin(1, "current-redraw", "QOL_KOJO_SELECTION:20", "ERB/魔改内容/qol/qol_update.ERB",
            "1f42e2289abc9258ed11aba9babe016a5bffe0be9b8ebebbec60f2e6a225bacd", 20, 784, 797);
        for (uint id = 1; id <= 2; ++id)
            yield return Pin(id, "get-millisecond", "BATTLE_ATK:86", "ERB/BATTLE.ERB",
                "b167899aafca64cd823d6708d44263d3456f8ea3ec7f98a7187908cbe648fa2c", 86, 2439, 2453);
        for (uint id = 1; id <= 3; ++id)
            yield return Pin(id, "stop-sound", "EVENTLOAD:42", "ERB/SYSTEM.ERB",
                "406566e961eabf2ec4cb566457b97cf44e52068ee43b59029756a35871183825", 42, 920, 929);
    }

    // Timed endpoints require explicit opt-in from the native input owner.
    internal static IEnumerable<Permit> TimedPermits()
    {
        foreach (var (site, op) in TimedSites.All()) yield return new(site, op);
    }

    internal static Func<Binding, string, LegacyItem, bool> Policy(IEnumerable<Permit> permits)
    {
        var sites = new Dictionary<LegacySite, ushort>();
        foreach (var permit in permits)
            if (!sites.TryAdd(permit.Site, permit.Operation)) throw new PackageException("PACK_CAPABILITY", "duplicate permit");
        return (b, name, item) => b is { Mode: 5, Scope: 1, Permission: 4, Owner: 0, Limit: 0 } &&
            item.Site.Binding == b.Id && sites.TryGetValue(item.Site, out var op) && op == item.Operation &&
            op != 0 && op == Operation(name) &&
            (op is 192 or 194 ? TimedSites.Valid(name, item) : item.Payload.Tag == 0);
    }

    // Reconstruct only descriptors already admitted by the trusted schema.
    internal static byte[] GrantDigest(PackageSession session)
    {
        using var data = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(data);
        int previous = 0;
        string lastName = "";
        uint next = 1;
        void Part(string text)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
            writer.Write(bytes.Length); writer.Write(bytes);
        }
        foreach (var b in session.Grants)
        {
            string name = session.Name(b);
            // The writer orders compatibility pins by D1 ordinal, then
            // reads, the fixed write, and effects by ordinal ASCII name.
            bool frame = name.StartsWith("frame.", StringComparison.Ordinal);
            int rank = frame ? 216 : name.StartsWith("dt.", StringComparison.Ordinal) ||
                name.StartsWith("tr.", StringComparison.Ordinal) || name.StartsWith("aa.", StringComparison.Ordinal) ? 215 :
                b.Mode switch { 5 when PackageSession.IsDispatch(name) => 210, 5 => Operation(name), 1 => b.Permission == 1 ? 211 : 212, 3 => 213, _ => 214 };
            if (b.Id != next++ || rank == 0 || rank < previous ||
                (rank == previous && string.CompareOrdinal(lastName, name) >= 0))
                throw new PackageException("PACK_CAPABILITY", $"noncanonical grant={name}");
            previous = rank;
            lastName = name;
            Part(name);
            Part(frame ? "effect" : b.Mode switch { 5 => "compat", 3 => "write", 1 => b.Permission == 1 ? "read" : "pure", _ => "effect" });
            // Signature was matched against the independent host allow-list above.
            Part(session.VerifiedSignature(b));
            writer.Write(b.Id); writer.Write(b.Mode); writer.Write(b.Scope); writer.Write(b.Permission);
        }
        return System.Security.Cryptography.SHA256.HashData(data.GetBuffer().AsSpan(0, (int)data.Length));
    }

    private readonly Dictionary<LegacySite, (PackageKey Key, Binding Grant, Permit Permit, Action? Execute)> native = new();
    private Action<Permit, LegacyValue>? beginTimed;

    internal static CompatDispatch BindNative(PackageSession package, Func<Permit, Action> bind,
        Action<Permit, LegacyValue>? beginTimed = null)
    {
        var dispatch = new CompatDispatch([]) { beginTimed = beginTimed };
        foreach (var grant in package.Grants)
        {
            if (grant.Mode != 5 || PackageSession.IsDispatch(package.Name(grant))) continue;
            ushort operation = Operation(package.Name(grant));
            bool found = false;
            bool timed = operation is 192 or 194;
            if (timed && beginTimed == null) throw new CoreException("CAPABILITY_DENIED");
            foreach (var permit in timed ? TimedPermits() : NativeSites())
            {
                if (permit.Site.Binding != grant.Id || permit.Operation != operation) continue;
                var key = package.BindSite(permit.Site.Route);
                Action? execute = timed ? null : bind(permit) ?? throw new CoreException("CAPABILITY_DENIED");
                dispatch.native.Add(permit.Site, (key, grant, permit, execute));
                found = true;
            }
            if (!found) throw new PackageException("PACK_CAPABILITY", $"binding={grant.Id}");
        }
        return dispatch;
    }

    internal KojoRoute NativeRoute(in LegacySite site)
    {
        if (!native.TryGetValue(site, out var target)) throw new CoreException("CAPABILITY_DENIED");
        var k = target.Key;
        return new(k.Domain, k.ActorNo, k.Author, k.EventClass, k.EventKey, k.Variant);
    }

    internal bool DispatchNative(KojoSession owner, PackageKey route, LegacyEntry body, LegacySite? caller)
    {
        if (body.Items.Length != 1) throw new CoreException("CAPABILITY_DENIED");
        var item = body.Items[0];
        if (item.Site.Binding != body.Binding.Id || !native.TryGetValue(item.Site, out var target) ||
            target.Key != route || target.Grant != body.Binding || target.Permit.Operation != item.Operation)
            throw new CoreException("CAPABILITY_DENIED");
        if (item.Operation is 192 or 194)
        {
            if (caller != item.Site || beginTimed == null || !TimedSites.Valid(item.Site.Route.EventKey, item))
                throw new CoreException("CAPABILITY_DENIED");
            owner.BeginNativeWait(target.Permit, item.Payload, beginTimed);
            return true;
        }
        if (item.Payload.Tag != 0 || target.Execute == null) throw new CoreException("CAPABILITY_DENIED");
        using var parent = owner.EnterCompat();
        target.Execute();
        return false;
    }

    internal delegate void Schedule(ReadOnlySpan<Value> arguments, Continuation parent);
    private readonly Dictionary<uint, Schedule> targets = new();

    internal CompatDispatch(IEnumerable<KeyValuePair<Binding, Schedule>> allowed)
    {
        foreach (var (binding, target) in allowed)
            if (binding.Id == 0 || binding is not { Mode: 5, Scope: 1, Permission: 4, Owner: 0, Limit: 0 } ||
                target is null || !targets.TryAdd(binding.Id, target))
                throw new CoreException("CAPABILITY_DENIED");
    }

    // A successful dispatch transfers the lease to the old scheduler. Public ERB may
    // wait or callback before completing, even on another thread. Never pop on yield.
    internal void Dispatch(KojoSession owner, uint target, ReadOnlySpan<Value> arguments)
    {
        if (!targets.TryGetValue(target, out var schedule)) throw new CoreException("CAPABILITY_DENIED");
        RouteCounters.RecordParameterPreparation();
        var parent = owner.EnterCompat();
        try { schedule(arguments, parent); }
        catch { parent.Dispose(); throw; }
    }

    internal sealed class Continuation(KojoSession owner, WaitKey request, long nativeRequest) : IDisposable
    {
        private KojoSession? active = owner;
        internal WaitKey ParentRequest { get; } = request;
        internal long NativeParentRequest { get; } = nativeRequest;
        public void Dispose() => Interlocked.Exchange(ref active, null)?.LeaveCompat();
    }
}
