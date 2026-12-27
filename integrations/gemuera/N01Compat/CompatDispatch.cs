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
        PhaseSite.First or PhaseSite.Shop or PhaseSite.Train => 11,
        _ when PhaseSite.IsAfter(name) => 11,
        SharpSite.First or SharpSite.Second => 16,
        _ when RefusalSite.Known(name) => 16,
        TitleLoadSite.Name or TitleLoadSite.Manage or TitleLoadSite.Save => 16, "current-redraw" => 36, "get-millisecond" => 89, "stop-sound" => 179,
        RestoreSite.Character or RestoreSite.Mob => 108, RestoreSite.Live => 110,
        TimedSites.Integer => 192, TimedSites.Text => 194, _ => 0
    };

    // This guard never resolves names. Only a separate, exact package route
    // registered as a dispatch entry may subsequently supply an executable root.
    internal static bool DispatchAllowed(string name) => PackageSession.ValidDispatchName(name) &&
        !string.Equals(name, "Real_Time_Save", StringComparison.OrdinalIgnoreCase);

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

    // Host-owned 4.981 header pins. Path+digest identifies a header, not its
    // incidental ordinal in the package manifest. The offline writer consumes
    // this same table, then compares against the actual linked Shared values.
    private const string ErhRows = """
@a172c88a9549e17383bda82737cd95e317bd4851a0c0c51af0141eab1c1de14e ERB/DIM.ERH
i100 1 - 5:modding_version 251:MAIN_MAP 268:CM_SELL_PERIOD 269:CM_SELL_MONTH 270:CM_SELL_AMT 271:CM_SELL_PRICE 272:CM_COMMISSION 273:CM_LIMIT
i100 1 - 274:CM_INT_RATE 278:MAXROOM 279:避難处 280:默认初期位置 281:引っ越し 282:ENTRANCE 283:拠点_家主 284:拠点_酒虫
i100 1 - 285:KEHAI 287:MAP_PAGES 289:SUMIKOMI_ROOM 295:RANDOM_CHARANUM 299:路人子初期Ｖ性交経験 402:isModifier 415:FOUND_PANTS_TYPE 416:FOUND_PANTS_OWNER
i100 1 - 573:RACEBUFF_DAYS 874:STALKED 875:GatheringSeason 880:顔絵付きメッセージ 957:ShopButtonTargetNum 958:ShopButtonTargetId 959:ShopButtonTarget 971:SaveDataInTrain
i100 1 - 978:储存前TSP 979:储存前BUFF_TSP
s000 15 - 198:BONUS_3_DESCRIPTION 200:BONUS_4_DESCRIPTION 202:BONUS_5_DESCRIPTION 205:BONUS_8_DESCRIPTION 208:BONUS_9_DESCRIPTION
i000 15 - 199:BONUS_3_ABLE 201:BONUS_4_ABLE 203:BONUS_5_ABLE 204:BONUS_8_ABLE 207:BONUS_9_ABLE
i000 70 - 222:ソート項目
i100 2000 - 253:YOGORE 254:LOCK
i000 2000 - 255:COUNTCHARA
i100 190 - 265:CHARISMA_RATE 266:CHARISMA_TENDENCY
s100 1 - 277:EnkaiTitle 293:宴会会場表示 572:BUFFED_RACE 892:VAR_FERMENT 893:VAR_WATER
i100 100 - 286:PRIVATEROOM 303:BEFORE_MOUSOU_EX 427:FA17_OBJ 428:FA17_EXIST 627:ROOMDATA
s100 15 - 288:MAPNAME
i100 180 - 296:RANDOM_TALENT_RATE
i100 2 - 297:RANDOM_BASE
i100 200 - 302:BEFORE_MOUSOU_EXP
i100 1000 - 304:BEFORE_MOUSOU_CFLAG 398:SHAFFLE_ARRAY
s100 100 - 305:BEFORE_MOUSOU_CSTR
i100 10 - 306:BEFORE_MOUSOU_TALENT 434:IRAI_SLOT 435:IRAI_DATA 436:IRAI_SUB 437:IRAI_EX 439:IRAI_DEADLINE 564:IRAI_CLIENT
i100 300 - 400:MORIYA_BOX 422:Activity_Duration 423:Activity_Type 956:ShopButtonTargetList
i110 34 - 414:PANTS_TEMP
s100 120 - 419:JOB_NAME
s100 300 - 424:UNIQUE_FA_NAME
i100 3 - 426:FA16_HOLE
s100 10 - 441:IRAI_STR
i000 200 - 566:IRAI_SETTING_DEADLINE 567:IRAI_SETTING_TARGET 568:IRAI_SETTING_CLIENT
s000 200 - 569:IRAI_SETTING_COMMANDNAME
i110 50 - 575:BUFF
i110 3 - 581:EFFECTIVE_PATTERN_V 582:EFFECTIVE_PATTERN_A
s110 101 - 587:CHILDNAME 599:CHILD_WEATHER 601:CHILD_ACT 622:GIFT_GOT_ORI_ADJECT 623:GIFT_GOT_ORI_MAIN 624:GIFT_GAVE_ORI_ADJECT 625:GIFT_GAVE_ORI_MAIN
i110 101 - 591:CHILD_SEX 593:CHILD_BIRTHDAY 595:CHILD_BIRTHDATE 597:CHILD_LOVE 603:CHILD_AREA 606:CHILD_SEX_PREG 620:GIFT_GOT 621:GIFT_GAVE
i000 1 - 679:ENEMY_NUM 681:ENEMY_HP 682:ENEMY_MAXHP 683:ENEMY_ATK 684:ENEMY_ATK_DIRECTION 687:ENEMY_SKILL_ATK 688:ENEMY_SKILL_SPD 689:ENEMY_SKILL_WAIT
i000 1 - 782:NPC_LV 783:NPC_MBP 784:NPC_KIRIFUDA_ID 785:NPC_KIRIFUDA_X 786:NPC_KIRIFUDA_G 811:NUM_JOKER 813:NUM_CARD 814:NUM_CARD_PL
i000 1 - 818:NEW_CARD 877:HANDICAP_FIXED 878:HANDICAP_RAND 910:TEMP_COM_DISPLAY_COLOR 911:TEMP_COM_DISPLAY_BEHAVIOR 912:TEMP_COM_DISPLAY_STYLE 960:OriginTarget 977:Real_Time_Updating
i000 1 - 990:DOUBLE_MESSAGE_BLOCKED_GLOBAL
s000 1 - 680:ENEMY_NAME 686:ENEMY_SKILL_NAME 896:COM_STR 913:TEMP_COM_DISPLAY_NAME 950:RECORDED_WORD
s000 5 - 781:BATTLERNAME
i000 10 - 816:CARD_PL_ID 820:NUM_HAND
i000 60 - 817:CARD_DECK
i000 10,60 - 819:CARD_HAND
i100 250 - 840:KOMAFUDA
i000 8 WzE0MDE2MjIzLDEzMTAzMjg5LDEwNTQzMTAzLDg2ODkzMTcsMTQwMTYyMjMsMTQwMTYyMjMsMTQwMTYyMjMsMTM4NjAwNDhd 841:BAKUTO_WORDCOLOR
i000 5,4 - 842:TOBA_ROTATE
s000 8 WyLkvaAiLCLlsbHnq6UiLCLmsrPnq6UiLCLpuKblpKnni5ciLCLon5Lom4ciLCLot6/kuroxIiwi6Lev5Lq6MiIsIuWjuuaMr+OCiiJd 843:BAKUTO_NAME
s000 7,7 - 844:CH_PRIZE
s110 1 - 869:UWAKI_KNOWN 870:UWAKI_ACCEPTED 897:COMMON_EFFECT
i100 20 - 872:MOBGIRL_PLACE
i100 301 - 885:LEARNED_MENU
i100 301,4 - 888:LEARNED_MENU_EX
i101 16 - 890:GLOBAL_BONUS
i110 15 - 902:custom_talent 904:custom_talent_color 905:CUSTOM_TALENT_TYPE
s110 15 - 903:custom_talent_name
s110 10 - 954:custom_button_name
i000 1000 - 972:STflag
i010 500 - 973:STcvar
i010 250 - 974:STequip
i010 200 - 975:SPalam
i010 100 - 976:SaveEX
i000 300 - 986:DOUBLE_MESSAGE_BLOCKED
i101 1 - 992:EXTRA_TSP_EXPANDING
@bb5db6b16fe2d89dc27425f1fadac05b87c37af5a000ee7feb14d04d98fdb6ee ERB/天候システム.ERH
i100 1 - 7:YEAR_WEATHER_CONTROL 14:NOW_TERM 17:POWER_COLD_AIR 20:POWER_WARM_AIR 27:IS_RAINY_SEASON2 30:IS_COLD_LOW 74:IS_SoJ_LOW 93:IS_SOUTHERN_LOW
i100 1 - 136:CAN_STRATUS 145:TIME_ENTER_TERRITORY_CUMULUS 148:TIME_CLOSEST_CUMULUS 151:TIME_PASSAGE_CUMULUS 154:FORBIDDEN_CHANGE_WEATHER 158:ATMOSPHERIC_INSTABILITY 165:AMOUNT_COLD_CROP_DAMAGE 168:IS_COLD_CROP_DAMAGE
i100 1 - 171:IS_STORM_CROP_DAMAGE 174:IS_FLOOD_CROP_DAMAGE 182:WIND_VELOCITY 185:NOW_WEATHER_CONTROL 188:CONTINUOUS_RAINFALL 191:CONTINUOUS_SNOWFALL 194:SNOW_COVERAGE 198:POSSIBLITY_AVALANCHE
i100 1 - 201:WEATHER_TIMEZOME
i100 2 - 24:IS_RAINY_SEASON1 121:IS_LINER_RAINBAND
i100 3 - 34:TIME_ENTER_TERRITORY_COLD_LOW 38:TIME_PASSAGE_TERRITORY_COLD_LOW 46:TIME_ENTER_TERRITORY_TYPHOON 50:TIME_ENTER_WIND_ZONE_TYPHOON 54:TIME_ENTER_STORM_AREA_TYPHOON 58:TIME_CLOSEST_TYPHOON 62:TIME_PASSAGE_EYE_TYPHOON 66:TIME_PASSAGE_STORM_AREA_TYPHOON
i100 3 - 70:TIME_PASSAGE_WIND_ZONE_TYPHOON 78:TIME_ENTER_TERRITORY_SoJ_LOW 82:TIME_CLOSEST_SoJ_LOW 86:TIME_PASSAGE_FAKE_FINE 90:TIME_PASSAGE_SoJ_LOW 97:TIME_ENTER_TERRITORY_SOUTHERN_LOW 101:TIME_PASSAGE_SOUTHERN_LOW 105:TIME_ENTER_TERRITORY_EXTRATROPICAL_LOW
i100 3 - 109:TIME_PASSAGE_WARM_FRONT 113:TIME_PASSAGE_COLD_FRONT 117:TIME_PASSAGE_EXTRATROPICAL_LOW 125:TIME_ENTER_TERRITORY_LINER_RAINBAND 129:TIME_PASSAGE_LINER_RAINBAND 142:CAN_CUMULUS
i100 4 - 42:IS_TYPHOON
@901d6e5e17b23117b6406a526361c046eb17f3c2d3a778d97f44b719045e2eef ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT.ERH
s000 10 - 9:COLUMN_GROUP_NAME 20:FILTER_TARGET 21:FILTER_OPR 22:FILTER_NUMBER
i000 10 - 10:COLUMN_GROUP_NAME_FIX 23:LIST_COLOR
s000 10,12 - 12:COLUMN_GROUP_PRESET 13:COLUMN_VAR 14:COLUMN_NAME
i000 10,12 - 15:COLUMN_LEN 16:COLUMN_TYPE 17:COLUMN_IS_FIX
s000 1 - 18:SORT_TARGET
i000 1 - 19:SORT_IS_ASC 29:PER_PAGE 105:隐藏筛选器
i000 310 - 25:CHRLIST
s100 1 - 82:LIST_BY_DT_XML
@9002fbfc3c4030dc386c8fd29641e95a38a6b5138b91894df1f5e6b61b59bb67 ERB/COLOREDMAPS/COLOREDOPTION.ERH
i100 1 - 1:RECOLOREDMAPS 2:ANIMATERECOLOREDMAPS 3:AllowMove
i000 5 - 4:LINESTART
i000 1 - 5:ORIREDRAW
@fbf5c5b32df8519d2af952fa9b36fa489c9eccfa1c23d127bdc6db93c155f9b3 ERB/DLC/DLC.ERH
i100 1 - 1:MORELOVEER 2:WASH 3:DEBUGGER 4:ENCOUNTDLC 5:WEATHERDLC 6:OUJINJIN 7:BONUSX 8:APLOGIZEDLC
i100 1 - 9:HOMEWEL 10:JOBFUCKING 11:DRUG 12:ABLDLC 13:BATTLEDLC 14:NEWWIFE 15:PANGCI 16:EATDLC
i100 1 - 18:MEETCHECKDLC 21:COUNT_FOR_FAVOR_AND_TRUST 22:COUNT_FOR_STAUS 25:HOUGONG 26:HANDBOOK 27:AUTOWATER 28:SUMIPROTECT 29:BABYDLC
i100 1 - 31:EAGLOHENTAI 34:SHOOTINGSTAR 35:SHOOTINGSTAR_NUM 36:SWEEPGOD 37:SWEEPEXP_OLD 38:SWEEPEXP_NEW 39:HYGOD 40:JYCL
i100 1 - 41:SELF_PREGNANCY 42:TATTO_SYSTEM 43:CRAZY_THURSDAY 46:ACCELERATE_PREGANCY_AND_RAISING_CHILD 47:RATE_OF_PREGNANCY_ACCELERATION 48:RATE_OF_CHILD_RAISING_ACCELERATION 51:Xray_display_mode 53:LOCKPICK_SYSTEM
i100 1 - 56:MORE_RANDOM_CHARACTER 59:ASFCConfig 72:Real_Time_Save 75:FamilyHotel 78:AUTO_SWEEP_BEFORE_SLEEP_DIM 82:Five_Orgasm_Magic 85:One_Minute_Man 88:Eye_mask_Blessing
i100 1 - 91:Automatic_umbrella_repair 94:Double_Play 97:NO_ONANISM 100:Always_Following 106:superYuyukoSamaMode 107:superYuyukoSamaIsHungry 112:诱导逆推_开关 116:zzz1min
i100 1 - 119:自机立绘开关 120:自机立绘显示 123:IFPf 130:POLYAMOUR_CHEAT 133:BATHROBE_SWITCH 135:高级列表功能 136:UPDATE_EXPANDED_AFFINITIES 139:GENSOKYO_MAP_FIX
i100 1 - 142:EXHIBITIONIST_DIARY 143:更丰富的神签效果 145:WEIGHTED_SELECTION_OF_PANTS 148:妄想自慰补丁 150:背景图补丁开关 163:MovingHomeWish
i100 2,300 - 17:PANGCISTAUS
i100 3,300 - 19:MEETTIME
i100 10 - 33:BUp
i110 1 - 49:DEBUG_INGNOREANCE_CHARACTER_VALUE_SAVE 113:诱导逆推_进程
i100 2 - 54:CHEST_LOOT 55:AMOUNT_OF_CHEST_LOOT
i100 200,10 - 60:DLC_Toggle
i110 101 - 103:CHILD_DADDY
i100 1 WzFd 110:催眠系统开关
s100 3 - 124:WPf
i100 1 WzBd 127:新生育系统全局开关 155:增强的伐木系统开关 158:成人再教育插件开关 159:悟性系统开关 160:悟性开局事件
i000 6 - 152:有主语
@c09f025347190ee2f5f49e90801465e83160f8b6a3a0704cfc4c8c6439203420 ERB/DLC/AI对话补丁/AI返回参数.ERH
i000 1 - 1:上次的SELECTCOM 11:AI对话开关
s000 1 - 2:AI对话返回信息 3:生成信息 4:图片提示词 5:上次行动名称 9:COUNTER输出信息 10:口上输出信息
i100 1 - 12:AI对话补丁
@70a7800379d5baae78ec57ad771a60a78a078a3e637b6f02e045a2774a071ec1 ERB/DLC/CHILD_ACTOR/CHILD_ACTOR.ERH
i100 1 - 6:CA_ENABLED 7:CA_COUNT 8:CA_SCHEMA 9:CA_CAPACITY_WARNING 10:CA_ENTITY_WARNING 11:CA_WORLD_TOKEN 65:CA_LAST_ARCHIVE_DAY 66:CA_PENDING
i100 20001,18 - 12:CA_RECORD
s100 20001 - 13:CA_NAME 14:CA_APPEARANCE
s100 20001,2 - 15:CA_PARENT_NAME
i100 20001,2,24 - 16:CA_PARENT
i100 20001,10 - 17:CA_EDUCATION
i110 101 - 18:CA_CHILD_UID 20:CA_CHILD_TOKEN
i110 1 - 19:CA_LINK_WORLD 21:CA_ENTITY_UID 22:CA_ENTITY_WORLD 23:CA_ENTITY_TOKEN 28:CA_MOTHER_GROUP
i100 20001,4 - 25:CA_CLOCK
i100 20001 - 27:CA_FAMILY_GROUP
i100 300 - 58:CA_PROFILE_UID 64:CA_PROFILE_NO
i100 300,6 - 63:CA_PROFILE_STATE
s110 1 - 68:CA_ACTOR_APPEARANCE
s000 300 - 69:MOB_APPEARANCE_CACHE
i000 300,6 - 70:MOB_APPEARANCE_GID
@65d557402b12da32f552286ea509192046c3e46a87d413296d03c3f7b9728a16 ERB/DLC/CHILD_GROWTH_ACCELERATION/CHILD_GROWTH_ACCELERATION.ERH
i110 101 - 2:CHILD_GROWTH_BONUS 3:CHILD_GROWTH_ACCEL_DAY 4:CHILD_GROWTH_BIRTH_STAMP
@03db83c4dafc610ee78943799273373056162bb9c8d0c1f74d3b101221d8af4e ERB/DLC/GENSOKYO_MAP_FIX/GENSOKYO_MAP_FIX.ERH
i100 1 - 2:GMF_HOME_MAP 17:GMF_MAP_MODE 18:GMF_MAP_FORCE_MODE
i100 20 - 3:GMF_MAXROOM 4:GMF_ENTRANCE 5:GMF_避難处 6:GMF_MAP_PAGES 10:GMF_默认初期位置 11:GMF_拠点_家主 12:GMF_拠点_酒虫 13:GMF_SUMIKOMI_ROOM
i100 20 - 14:GMF_MAP_SWEEP_VALUE
s100 20,15 - 7:GMF_MAPNAME
i100 20,100 - 8:GMF_ROOMDATA 9:GMF_PRIVATEROOM
s100 8 - 20:GMF_METHOD_STACK
i000 1 - 23:GMF_DEBUG 24:GMF_临时更新地图 26:GMF_酒虫记录
@2da1e20d954997f40c1e0f30d85706e0839b9ac5e7b1f48687f348baa4de912f ERB/DLC/MEDICINE/EIRIN.ERH
i000 200 - 4:EI_FLAG
i110 100 - 5:EI_BASE
i100 2 - 8:IFDr
i100 3 - 10:EP
i100 2 WzEsMF0= 12:MeDf
s000 7 WyJFQVNZIiwiTk9STUFMIiwiSEFSRCIsIkxVTkFUSUMiLCJQSEFOVEFTTSIsIlVMVFJBIiwiT1ZFUkRSSVZFIl0= 13:DfSt
i000 7 WzY1MjgwLDY3NTAyMDcsMTAwMjcwMDgsNjY4OTE5NCwxNjcxMTY4MCwxNjcxMTY4MCwxNjcxMTY4MF0= 14:C_Df
i000 2 - 16:mCID
i000 807 - 18:Drus
i100 6 - 20:AutoDr
i000 300 - 22:FailCnt
s000 5 WyIgIOi2heaJp+WIgCIsIuKWoOe7gOePoOS5i+iNryIsIuKWoOidtOidtuaipuS4uOWZqeaipiIsIuKWoOeUn+WRveeIhueCuOS5i+iNryIsIuKWoOWbveWjq+aXoOWPjOS5i+iNryJd 24:SpecName
@01b77cf2bca83ed36d437d3eedc1883a26c90b42910431ed2d7470aac9ed2a21 ERB/DLC/MOVINGHOME_WISH/MHW_VARS.ERH
i100 1 - 2:MHW_WishExists 8:MHW_EmplyPlace
i100 300 - 4:MHW_WishList 6:MHW_HomeList
s100 1200 - 10:MHW_CustomRoomName
@cf5c7d95e6506d4bb97031d5ad2846ccf9393da9f7c362cd631bc65a5ee1d84d ERB/DLC/SEX_TATTOO/SEX_TATTOO.ERH
s110 1 - 2:st_name 11:st_introduce
i110 1 - 4:exist_st 7:st_m_id
i110 999 - 9:st_a_lv
i100 1 - 13:config_st
@19b138d098faaa8e8f2edf45916a8b835837e8b2dbe4a7a1e164cfa96e13198c ERB/DLC/完全新增的DLC模板/Addition_DLC_X.ERH
i100 1 - 1:测试补丁 2:测试补丁_附加1 3:测试补丁_附加2
@97dec80f55380884f33f663ae69fc98fb74976d7b53910f1fd324e2be040966a ERB/DLC/实用设置补丁/实用设置.ERH
i100 1 - 1:Setting_五重绝顶 2:Setting_满足终了 3:Setting_主动权转移禁止 4:Setting_外出时可以带出去 5:Setting_单独一人吃饭 6:Setting_即时重载 7:Setting_逆推口上找补 8:Setting_跟随型后宫
i100 1 - 9:Setting_背景图片 10:Setting_逆推反感禁止 11:Setting_高亮背景图 12:Setting_测试妄想自慰 17:妄想产物编号 18:差分临时储存 28:MACRO_INDEX
i110 100 - 13:Setting_CFLAG 14:Setting_TCVAR
i100 100 - 15:Setting_FLAG 16:Setting_TFLAG
i000 1 - 19:自动喘息阻碍
s100 6 - 27:MACRO_PRESET
i101 300,20 - 30:KOJO_PRESET
s101 20 - 31:KOJO_PRESET_NAME
@ffed2d8d2be20d66fa360f66fac886449455ba459f42bc667b415118c83b8219 ERB/DLC/小游戏/恶魔轮盘变量.ERH
i000 1 - 62:局_阶段 63:局_玩家HP 64:局_庄家HP 67:局_持枪者 68:局_上一持枪者 69:局_手锯状态 70:局_手铐绑定的持枪者 71:局_副作用结束回合
i000 1 - 73:局_子弹数 74:局_当前下标 77:局_剩余空弹 78:局_剩余实弹 79:局_剩余治疗弹 80:局_剩余独头弹 81:局_庄家未揭示空弹 82:局_庄家未揭示实弹
i000 1 - 83:局_庄家未揭示治疗弹 84:局_庄家未揭示独头弹 85:局_胜负 86:局_总胜场 87:局_难度
i000 8 - 65:局_玩家道具 66:局_庄家道具
i000 16 - 72:局_子弹队列 75:局_玩家已揭示 76:局_庄家已揭示
@6eca3ff460853ab21dbfd1d230cd0bc4eda6d88bd117f44f00262103ffc87a71 ERB/DLC/小游戏/游戏变量.ERH
i000 1 - 25:硬币_正面概率 26:硬币_连击倍率 27:硬币_连击计数 28:硬币_总收益 29:硬币_总投掷数 30:硬币_通关次数 31:硬币_最佳连击 32:硬币_概率升级次数
i000 1 - 33:硬币_收益升级次数 34:硬币_倍率升级次数 35:硬币_抛掷手法_次数 36:硬币_翻面延迟 37:硬币_抛掷数量
@49dbfd1bdee7b66adf16bbe88afb70fcbe34f4c753bac999768e405feb3070a1 ERB/DLC/小游戏/锻税变量.ERH
i000 1 - 27:锻税_帧基 29:锻税_页 54:锻税_值_系数 55:锻税_值_指数 56:锻税_值_大数 57:锻税_值_整数 58:锻税_值_临时C 59:锻税_值_临时E
i000 1 - 60:锻税_值_丢 210:锻税_阶段 211:锻税_运行中 212:锻税_之前REDRAW 213:锻税_选择 214:锻税_临时A 215:锻税_临时B 226:锻税_结算类型
i000 1 - 227:锻税_奖励档 228:锻税_本局碎剑 229:锻税_本局入神 230:锻税_本局超额 233:锻税_当前_索引 234:锻税_当前_锤数 235:锻税_当前_等级 236:锻税_当前_线
i000 1 - 237:锻税_当前_倍率万分 238:锻税_当前_基础加 239:锻税_当前_固定值 240:锻税_当前_率指 241:锻税_当前_固指 242:锻税_当前_破累积万分 243:锻税_当前_下一破万分 244:锻税_当前_充能
i000 1 - 245:锻税_当前_入神余锤 246:锻税_当前_连续成功 247:锻税_当前_连续维持 248:锻税_当前_连相同 249:锻税_当前_上次结果 250:锻税_当前_峰值得 251:锻税_当前_下次成功加 252:锻税_当前_下次大成功加
i000 1 - 253:锻税_当前_损伤后待加 254:锻税_当前_免破坏余 255:锻税_当前_展示破坏 256:锻税_当前_首锤已过 257:锻税_当前_达阶计数 258:锻税_当前_成功票加 259:锻税_当前_损伤计数 260:锻税_当前_破保护
i000 1 - 261:锻税_当前_已碎 262:锻税_当前_产保 263:锻税_当前_前果 264:锻税_红粉笔待 265:锻税_当前_下锤减破 266:锻税_龙鳞待 267:锻税_当前_掷维 270:锻税_前锤_有效
i000 1 - 271:锻税_前锤_锤数 272:锻税_前锤_等级 273:锻税_前锤_线 274:锻税_前锤_倍率万分 275:锻税_前锤_固定值 276:锻税_前锤_率指 277:锻税_前锤_固指 278:锻税_前锤_破累积万分
i000 1 - 279:锻税_前锤_充能 280:锻税_前锤_入神余锤 281:锻税_前锤_连续成功 282:锻税_前锤_连续维持 283:锻税_前锤_连相同 284:锻税_前锤_上次结果 285:锻税_前锤_峰值得 286:锻税_前锤_下次成功加
i000 1 - 287:锻税_前锤_下次大成功加 288:锻税_前锤_损伤后待加 289:锻税_前锤_免破坏余 290:锻税_前锤_展示破坏 291:锻税_前锤_首锤已过 292:锻税_前锤_达阶计数 293:锻税_前锤_损伤计数 294:锻税_前锤_破保护
i000 1 - 295:锻税_前锤_基础加 296:锻税_前锤_下一破万分 297:锻税_前锤_前果 298:锻税_前锤_成功票加 299:锻税_前锤_本局入神 300:锻税_前锤_库存数 309:锻税_前锤_金钱 310:锻税_前锤_本局碎剑
i000 1 - 311:锻税_前锤_下轮加剑 312:锻税_前锤_今日已缴 313:锻税_前锤_待续级 314:锻税_前锤_待续充能 315:锻税_前锤_待续强化万分 317:锻税_前锤_下锤减破 318:锻税_前锤_龙鳞待 321:锻税_累_成功签
i000 1 - 322:锻税_累_大成功签 323:锻税_累_维持签 324:锻税_累_损伤签 325:锻税_累_破坏签 326:锻税_累_破率乘 327:锻税_累_价值乘 328:锻税_累_基础加 329:锻税_累_成功基础加
i000 1 - 330:锻税_累_维持基础加 331:锻税_累_成功固定加 332:锻税_累_维持固定加 333:锻税_累_损伤固定加 334:锻税_累_成功额外级 335:锻税_累_大成功额外级 336:锻税_累_维持乘 337:锻税_累_大成功乘
i000 1 - 338:锻税_累_入神时长加 339:锻税_累_入神大成功签 340:锻税_累_签均等 341:锻税_累_破率累积降乘 342:锻税_累_破率累积降限 343:锻税_累_首破转伤 344:锻税_累_免破坏 345:锻税_累_碎剑得金
i000 1 - 346:锻税_累_碎剑保废贡 347:锻税_累_损伤转成功 348:锻税_累_维持转成功 349:锻税_累_高等级变签 350:锻税_累_高等级变签级 351:锻税_累_首锤成功加级 352:锻税_累_损伤后成功加级 353:锻税_累_连相同固定加
i000 1 - 354:锻税_累_连续成功乘 355:锻税_累_损伤保值 356:锻税_累_入神期维持乘 357:锻税_累_充能损伤 358:锻税_累_充能维持概率 359:锻税_累_充能首锤 360:锻税_累_维持给成功级 361:锻税_累_维持给成功限
i000 1 - 362:锻税_累_维持给大成功级 363:锻税_累_维持给大成功限 364:锻税_累_概率升级 365:锻税_累_概率升级率 366:锻税_累_高等级乘级 367:锻税_累_高等级乘值 368:锻税_累_高等级成功乘级 369:锻税_累_高等级成功乘值
i000 1 - 370:锻税_累_碎剑存签 371:锻税_累_高剑碎加剑 372:锻税_累_碎剑传强化率 373:锻税_累_碎剑传充能 374:锻税_累_贡需降 375:锻税_累_每轮加剑 376:锻税_累_交贡信用点 377:锻税_累_超额结转
i000 1 - 378:锻税_累_存活复制 379:锻税_累_高剑交贡续级 380:锻税_累_高剑交贡续率 381:锻税_累_免费重抽 382:锻税_累_下次商人加货 383:锻税_累_下次商人加剑 384:锻税_累_失败加剑 385:锻税_累_连维持加级
i000 1 - 386:锻税_累_连维持加限 387:锻税_累_损伤攒护 388:锻税_累_损伤攒护存 389:锻税_累_破前签永增 390:锻税_累_破前签永增级 391:锻税_累_开放强化 392:锻税_累_维持转损伤 393:锻税_累_损伤加值
i000 1 - 394:锻税_累_首破转维持 395:锻税_累_入神大成功加级 396:锻税_累_大成功价值加 397:锻税_累_锻造复制 398:锻税_累_大成功后续减破 399:锻税_累_高强剑减破 400:锻税_累_高强剑减破级 401:锻税_累_初始签均等
i000 1 - 402:锻税_累_基础价乘 403:锻税_累_抽转_损成功 404:锻税_累_抽转_维大成 405:锻税_累_抽转_损维 406:锻税_累_抽转_破损 407:锻税_累_抽转_成损 408:锻税_累_抽转_维损 409:锻税_累_抽转_大成损
i000 1 - 410:锻税_累_抽转_成大成 411:锻税_累_维三分损 412:锻税_累_维三分成 413:锻税_累_成就减破 414:锻税_累_成就减破限 415:锻税_累_前维持破转维 418:锻税_永久签 421:锻税_今日已缴
i000 1 - 422:锻税_今日得金 423:锻税_今日发剑 424:锻税_今日失败 425:锻税_今日破坏 426:锻税_今日买剑 427:锻税_首日已选 428:锻税_商店数 430:锻税_已重抽
i000 1 - 431:锻税_商人今日在 436:锻税_下轮加剑 437:锻税_下商人加货 438:锻税_下商人加剑 439:锻税_结转额 440:锻税_待续级 441:锻税_待续充能 442:锻税_待续强化万分
i000 1 - 443:锻税_待续签 444:锻税_上一结果缓存 450:锻税_检查点_天数 451:锻税_检查点_完成 455:锻税_检查点_金钱 456:锻税_检查点_信用点 457:锻税_检查点_怒气 458:锻税_检查点_永久签
i000 1 - 459:锻税_检查点_库存数 470:锻税_检查点_今日已缴 471:锻税_检查点_今日发剑 472:锻税_检查点_结转额 478:锻税_遗物表_已初始化 488:锻税_当前_生效数 490:锻税_前锤_生效数
i000 5 - 225:锻税_概率
i000 24 - 301:锻税_前锤_库存_等级 302:锻税_前锤_库存_线 303:锻税_前锤_库存_倍率万分 304:锻税_前锤_库存_基础加 305:锻税_前锤_库存_固定值 306:锻税_前锤_库存_率指 307:锻税_前锤_库存_固指 308:锻税_前锤_库存_锤数
i000 24 - 432:锻税_商人_货 433:锻税_商人_已买 460:锻税_检查点_库存_等级 461:锻税_检查点_库存_线 462:锻税_检查点_库存_倍率万分 463:锻税_检查点_库存_基础加 464:锻税_检查点_库存_固定值 465:锻税_检查点_库存_率指
i000 24 - 466:锻税_检查点_库存_固指 467:锻税_检查点_库存_锤数
i000 4 - 316:锻税_前锤_永签 473:锻税_检查点_永签 474:锻税_检查点_道具
i000 3 - 429:锻税_商店 434:锻税_首日候选
i000 8 - 435:锻税_首日池
i000 100 - 468:锻税_检查点_遗物 469:锻税_检查点_遗物展示 479:锻税_遗物_成本 480:锻税_遗物_日 481:锻税_遗物_效1 482:锻税_遗物_效1A 483:锻税_遗物_效1B 484:锻税_遗物_效2
i000 100 - 485:锻税_遗物_效2A 486:锻税_遗物_效2B 489:锻税_当前_生效遗物 491:锻税_前锤_生效遗物
i100 1 - 494:锻税_有存档 495:锻税_怒气 496:锻税_库存数 504:锻税_天数 505:锻税_完成天数 506:锻税_金钱 507:锻税_信用点 508:锻税_历史最佳天
i100 1 - 512:锻税_槽位数 513:锻税_剑库 514:锻税_每日剑数 518:锻税_商人备货 519:锻税_本轮攒怒 520:锻税_历最_大数 521:锻税_历最_整数 522:锻税_历最_系数
i100 1 - 523:锻税_历最_指数 525:锻税_遗物机日志数 527:锻税_本局得金 528:锻税_连续无败
i100 24 - 497:锻税_库存_等级 498:锻税_库存_线 499:锻税_库存_倍率万分 500:锻税_库存_基础加 501:锻税_库存_固定值 502:锻税_库存_率指 503:锻税_库存_固指 529:锻税_库存_锤数
i100 100 - 509:锻税_遗物 510:锻税_遗物展示 511:锻税_遗物解锁
i100 20 - 515:锻税_成就
i100 4 - 516:锻税_永签 517:锻税_道具
i100 16 - 524:锻税_遗物机日志
@73e2f6e9a5e0ce985f33c781379218f0df716dc3c9b313d06c8dbb1eed78f499 ERB/DLC/生活系统大修/0_生活系统_变量.ERH
i100 1 - 16:生活系统_存档版本 17:生活系统_养鸡 18:生活系统_种地 19:生活系统_酿酒 20:生活系统_钓鱼 21:生活系统_钓鱼_难度 22:生活系统_读书 23:生活系统_魔法联动
i100 1 - 24:生活系统_天堂制造加速 25:生活系统_指令开始时刻 26:生活系统_武道大会 27:生活系统_音乐 31:生活系统_料理委托改善 34:生活系统_巧克力转换 35:生活系统_活跃妖精 36:生活系统_水龙头
i100 1 - 37:生活系统_倒掉饭菜 38:生活系统_伐木增强 39:生活系统_学习教育 40:生活系统_悟性 41:生活系统_教育_同伴经验 42:生活系统_教育_价格档 47:生活系统_养蜂 51:生活系统_蜂王保底
i100 1 - 52:生活系统_熊好感 53:生活系统_熊赶跑剩 54:生活系统_熊敲门剩 55:生活系统_妖精好感 56:生活系统_花田妖精 62:生活系统_鱼塘 63:生活系统_鱼塘数量 64:生活系统_鱼塘建造剩余
i100 1 - 65:生活系统_鱼塘建造中 83:生活系统_武道大会_胜利数 84:生活系统_武道大会_奖励领取日 104:生活系统_开荒数 105:生活系统_上次基础畝数 106:生活系统_开荒日期 124:孵化槽_生物ID 125:孵化槽_剩余天数
i100 1 - 129:饲料存量 143:生活系统_隙间扩容次数
s000 1 - 32:生活系统_委托17_味要求 72:生活系统_UI进度条
i000 1 - 33:生活系统_委托17_最高匹配 71:生活系统_鱼塘页码 82:生活系统_武道大会_压制强度 85:生活系统_武道大会_上次战果 102:生活系统_QOL已注册
i100 8 - 48:生活系统_蜂箱蜜 49:生活系统_蜂箱进度 50:生活系统_蜂箱有蜂 127:抚摸済み
i100 241 - 57:生活系统_授粉标记
s100 6 - 66:生活系统_鱼塘鱼种 135:酒桶_内容物
i100 6,10 - 67:生活系统_鱼塘鱼种ID 69:生活系统_鱼塘长度 70:生活系统_鱼塘性别
i100 6 - 68:生活系统_鱼塘鱼数 73:生活系统_鱼塘产卵剩 74:生活系统_鱼塘孵化剩 75:生活系统_鱼塘繁殖剩 76:生活系统_鱼塘产卵季 77:生活系统_鱼塘成长剩 78:生活系统_鱼塘请求 79:生活系统_鱼塘请求剩
i100 6 - 80:生活系统_鱼塘请求物 81:生活系统_鱼塘请求量 136:酒桶_天数
i100 240 - 90:PLANT_TYPE 91:PLANT_DAYS 92:PLANT_GROW 93:PLANT_DRY 95:PLANT_FOOD 97:PLANT_HARVESTED
s100 240 - 94:HATAKE_NAME
i100 220 - 107:花屋苗解锁 108:花屋苗今日获得
i100 3,4 - 114:育苗槽
s100 1 - 123:孵化槽_蛋种
@78b3765ae060d45319f8af91351ba154ec06c6a0c346d576635d36a870d5fe6e ERB/DLC/神签/神签.ERH
i101 130 - 2:神签_FILTER
i000 1 - 3:今日的神签
@c113bf87d619c062866bb984c8b77550b5c72463e6a7e1d81f6b4461ecc5fb6f ERB/DLC/背景图补丁/背景图参量.ERH
i100 1 - 2:背景展示开关 4:衬底透明度 5:高亮背景图开关
s000 1 - 7:地点暂存
i000 1 - 8:差分类型暂存
@060aaf5b05c0a3a26d80e955bd55d4df80070f5ddaca8dddf2218a3d06e4f7b8 ERB/DLC/音乐补丁/补丁参数.erh
i000 1 - 1:现在BGM参数1 2:现在BGM参数2 3:现在BGM参数3 4:现在BGM参数4 5:战斗BGM中 6:BGM_NOWTIME 7:BGM_LASTTIME
i100 1 - 8:BGMVOLUME 9:NO_BGM 10:音乐补丁开关 11:实用设置开关 12:循环模式 13:新版音乐文件夹模式
@a22bc8794b2e20866ad726588d1b7b1c1c49ef3dcb1718270e6aef11856b999f ERB/DLC/魔法DLC/存档转换参数.ERH
i100 1 - 1:MAGIC_DLC_UPDATED
@f628b6cdbad81e987ff9be4d9c95f88300c74e6943639114bad5f99e24685875 ERB/DLC/魔法DLC/魔法相关参数.ERH
i100 1 - 2:魔法DLC版本标识记录 3:MAGIC_DLC 4:MAGIC_DLC_START 5:MAGIC_DLC_空想记录 6:MAGIC_DLC_料理相关 7:MAGIC_DLC_时间因子 8:MAGIC_DLC_大成功相关 9:MAGIC_DLC_弹幕战相关
i100 1 - 10:MAGIC_DLC_魔法成就 11:MAGIC_DLC_好感亲密重做 12:MAGIC_DLC_等级重置 13:MAGIC_DLC_宝藏袋 22:MP_RESETED 23:LEVEL_RESETED 79:DEBUG_HISTORY 80:催眠_HISTORY
i100 100 - 16:M_FLAG 17:M_TFLAG
i100 100,3 - 18:M_SPELL
i110 22 - 19:M_TALENT
i110 100 - 20:M_CFLAG
i110 1 - 25:MP_GRADE
i100 10,4 - 73:符咒铭刻位
s100 1 - 81:半神取得履历 82:旧日取得履历
i000 1 - 84:KOJO_PREPROCESS_STACK 85:积攒度超限暂存器
s000 1 - 86:提示内容
@e9d7d76269833c283b4a92fa2202330e95fb6c7c8443ef7786f8540f2d7f283a ERB/fromEN/DAYEVENTS.ERH
i000 1 - 17:DAYEVENT_TARGET 18:DAYEVENT_SCENARIO 30:MORNING_SEX_CHARA
i110 2 - 21:LastHomeVisit
i010 1 - 22:cMorningGreeting
i100 1 WzFd 25:ENABLE_DAYEVENTS
@ac804d858e2812fd751041a0addf1c0055278d2bf816d6bc12e685127b95958a ERB/fromEN/LIST.ERH
i000 1 - 1:SortListSize 2:ResetList
i100 1 - 3:StartingValue
@0656026f081f6c3aaf1b23ad5f6bb8c592e775437b6cf548d28129c4226668f1 ERB/fromEN/ModularCharacterUpdate.ERH
i101 300,5,20 - 9:nCharaUpdate
i110 5,22 - 19:nCharaSaveUp
@eaee7c861bacb6bf8ed8cf4e369b0c8239435014d19ced0ad2c5ab06fe365d4d ERB/fromEN/TR_VARS.ERH
i000 1 WzE2MV0= 1:gChara_Count
i000 5 - 3:nTempScoreInfo
i110 3 - 5:DIALOGSTATUS
i000 1 - 7:PREVPREVCOM 14:USED_WORDS_I 21:IMG_DEBUG 22:UNDRESS_DEBUG 23:MEASURE_DEBUG 48:nPulledOut 79:BONUS_DANMAKU_LIVES 80:ACTIVE_DANMAKU_ITEM
i000 1 - 88:TEMP_DISH_TIME 89:TEMP_DISH_MAXLIMIT
i101 1 - 10:THIRD_PERSON
s000 99 - 12:USED_WORDS
i101 3,50,3 - 16:RANDOM_MENU_PERC
i101 3 - 17:RANDOM_MENU_CHOOSE_BY_GENDER
i101 6,300 - 18:RANDOM_MENU_EXCLUDE
s101 6 - 19:RANDOM_SAVE_MENU_NAMES
i000 1 Wy0xXQ== 24:GOOUT_DEBUG
i110 101 - 26:CHILD_INDEPENDENT
i010 101 - 27:CHILD_TIMESTAMP 28:CHILD_PRINT_DESCRIPTION 29:CHILD_HUNGER
s110 1 - 31:cEvent 101:Mob_MasterName
s000 300,7 - 33:nameArray
i000 1 WzBd 34:na_OGName
i000 1 WzFd 35:na_OGCallname 95:MobP_Default
i000 1 WzJd 36:na_Name 96:MobP_Girly
i000 1 WzNd 37:na_Callname 97:MobP_Child
i000 1 WzRd 38:na_WorkPlace 98:MobP_Tomboy
i000 1 WzVd 39:na_WorkInfo 99:MobP_Boyish
i000 1 WzZd 40:na_Title 100:MobP_ThirdPerson
i100 1 - 42:nVigIncrease
s010 2 - 44:CUSTOM_TITLE
s010 15 - 51:CUSTOM_TALENT_HTML_DESC
s010 5 - 55:CUSTOM_JOB_DESC 62:CUSTOM_PANTY_NAME 63:CUSTOM_PANTY_DESCRIPTION 71:CUSTOM_PANTY_COLLECTION_UNLOCK_TEXT 75:CUSTOM_BRA_NAME
s110 10 - 57:CUSTOM_CSTR
i010 5 - 61:CUSTOM_PANTY_EXISTS 65:CUSTOM_PANTY_DESCRIPTION_ORDER 67:CUSTOM_PANTY_OPTIONS 68:CUSTOM_PANTY_DAILY_JUDGMENT 69:CUSTOM_PANTY_MATCHING_BRA 70:CUSTOM_PANTY_COLLECTION_DISPLAY 74:CUSTOM_BRA_EXISTS 76:CUSTOM_BRA_DAILY_JUDGMENT
i010 5 - 77:CUSTOM_BRA_FABRIC_THICKNESS
s000 1 - 83:TEMP_DISH_NAME 84:TEMP_DISH_TYPE 85:TEMP_DISH_TASTE 86:TEMP_DISH_COMMENT
i000 11 - 87:TEMP_DISH_ING
i110 1 - 94:Mob_Personality
@3ae4985e8388ae335d24acbaf7db484f6148ebcec1273b93f569742f39bb5e2e ERB/fromEN/VARSET.ERH
i010 1 - 3:CATCHER_ORIFICE
i000 1 - 7:gDialogueUpdateInit 10:SEX_DISENGAGE
i000 10 - 9:gLineCount
@e16acf7f57eba0d2e1c2122e5fb1c117e6ff14bb2ee6295584d398001810a09d ERB/fromEN/Addition/ADD_ACTIVE_TOUCH.ERH
i100 50 - 2:ADD_TOUCH_ACTIVE 3:ADD_TOUCH_HISTORY 4:ADD_TOUCH_ACTOR 5:ADD_TOUCH_TARGET 6:ADD_TOUCH_ACTOR_PART 7:ADD_TOUCH_TARGET_PART 8:ADD_TOUCH_POSE 10:ADD_TOUCH_MARK_REMOVE
i100 1 - 13:ADD_TEMPTOUCHMODE
i100 10 - 15:ADD_TEMPTOUCH_ACTIVE 16:ADD_TEMPTOUCH_RESET 17:ADD_TEMPTOUCH_ACTOR 18:ADD_TEMPTOUCH_TARGET 19:ADD_TEMPTOUCH_ACTOR_PART 20:ADD_TEMPTOUCH_TARGET_PART 21:ADD_TEMPTOUCH_POSE
@ef949267563d50878976afc620aa83a812ebc2ec70d4946c87cda7f15c9d008d ERB/fromEN/Addition/Add_HateMarkForgiveness.ERH
i110 1 - 1:addDateForgivenessProgress
i010 1 - 3:addDateGemsRecorded
i010 6 - 5:addDateActionsDone
i000 1 WzBd 6:date_Gift
i000 1 WzFd 7:date_Sex
i000 1 WzJd 8:date_Kiss
i000 1 WzNd 9:date_EatOut
i000 1 WzRd 10:date_Lunch
i000 1 WzVd 11:date_ChristianImageboard
i000 1 - 13:hmf_HeartFeltApologyUsed
@569cce8bf13346f9ba780fb7e79da8c963abc25dcd09f50bf738f46881832e84 ERB/fromEN/Addition/Add_ItemMod.ERH
i100 1 - 1:nThermalJarMods 8:nUmbrellaMods 18:nChainSawMods 26:nFishingRodMods 33:J飞机杯Mods
i000 1 WzBd 2:ThermalJar_FreshDisplay 9:Umbrella_MoreHealth 19:ChainSaw_MiniFanDispenser 27:FishingRod_Vibration
i000 1 WzFd 3:ThermalJar_FreshUpgrade 10:Umbrella_EvenMoreHealth 20:ChainSaw_DualSaw 28:FishingRod_Multihook
i000 1 WzJd 4:ThermalJar_MoreFreshUpgrade 11:Umbrella_Resistance 21:ChainSaw_KickBack 29:FishingRod_Sonar
i000 1 WzNd 5:ThermalJar_StealProtectionUpgrade 12:Umbrella_Regen 22:ChainSaw_TreeSeeker 30:FishingRod_Harness
i000 4 WzUwMDAsMjAwMDAsNTAwMDAsMTAwMDAwXQ== 6:nThermalJarModsCost
i000 1 WzRd 13:Umbrella_HPDisplay 23:ChainSaw_Flashlight
i000 1 WzVd 14:Umbrella_Reconstruction
i000 1 - 15:Umbrella_Broke
i000 6 WzMwMDAwLDUwMDAwLDcwMDAwLDEwMDAwMCw1MDAwLDEwMDAwMDBd 16:nUmbrellaModsCost
i000 5 WzE1MDAwLDgwMDAwLDYwMDAwLDEwMDAwMCwxMDAwMDBd 24:nChainSawModsCost
i000 4 WzUwMDAsMjAwMDAsMzAwMDAsNTAwMDBd 31:nFishingRodModsCost
@81afcc9ac1c324db2f411257f0e3436e1511f050d4cf3673bf83c319b51df071 ERB/fromEN/Addition/Add_Milk.ERH
i100 1 - 1:nMilkCount 2:nMilkHint
@d0ef5554acfb52248a61976c5e99392e8c468f8b92355689c71d8c76f0620b21 ERB/fromEN/Addition/Add_Misc.ERH
i100 1 - 1:nCloseAndPersonal 15:nGardenPlots 28:Add_Fairy_Prank_Success 29:Add_Fairy_Prank_Betrayal
i000 1 - 2:nSexDone 3:nVigCheck 4:nMoveAsked 13:nDontUseUmbrella 18:RandomFreeActOptionCount 24:TSP_RESTORATION_TIME 25:TSP_RESTORATION_REMAINING 43:Add_Temp_Fairy_Prank_Resolution
i000 1 - 45:Add_CULPRIT 46:Add_VICTIM 48:Add_ACCOMPLICECOUNT
i110 1 - 5:cBannedDialogue
i100 4 - 7:nRequestDisable
i000 1 WzBd 8:req_Logging
i000 1 WzFd 9:req_Fishing 22:Content_MaleNipple
i000 1 WzJd 10:req_Pranks
i000 1 WzNd 11:req_FoodTaste
i100 2 - 20:nContentSwitch
i100 1 Wy0xXQ== 30:Add_Fairy_Prank_Evil_Shenanigans
i000 3 - 47:Add_ACCOMPLICES
s000 1 - 49:Add_SCENARIO 50:Add_Fairy_Prank_Debug_Scenario
@f7969b4ca8065c4e0045ebf16a82792799a4b9ddde6c178917c23227fdd09145 ERB/fromEN/Addition/Add_Mob.ERH
s110 3 - 1:Str_Mob_Description
i000 1 WzBd 2:Mob_Desc_Dick
i000 1 WzFd 3:Mob_Desc_DTLoss
i000 1 WzJd 4:Mob_Desc_VLoss
i100 1 - 6:Add_Mob_Futa_Enable
s110 1 - 8:strMobOGRaceName
@2fc9739813ba8faeb9cd899966f98d6ad4e8c5a61afdfabac55e8c522fc10e7b ERB/fromEN/Addition/Banquets/Add_Banquet.ERH
i100 1 - 3:ADD_BANQUETS_LAST_DAY_CHECKED 4:ADD_BANQUETS_LIQUOR_STOCK_REDUCTION
i100 10 - 6:ADD_BANQUETS_UPCOMING 7:ADD_BANQUETS_STATUS 8:ADD_BANQUETS_LOCATION 9:ADD_BANQUETS_START_TIME 10:ADD_BANQUETS_START_DAY 11:ADD_BANQUETS_DURATION 12:ADD_BANQUETS_SCALE 13:ADD_BANQUETS_VISITED
i100 10 - 14:ADD_BANQUETS_INVITED
i100 1 WzBd 30:ADD_BANQUET12_KASEN_HOST 31:ADD_BANQUET12_BAD_EXPERIENCE 32:ADD_BANQUET12_QUALITY 33:ADD_BANQUET12_POPULARITY 34:ADD_BANQUET12_DISASTER 35:ADD_BANQUET12_TOOLS 36:ADD_BANQUET12_PARTICIPATION_TIME 37:ADD_BANQUET12_PREPARATION_STAGE
i100 1 WzBd 39:ADD_BANQUET21_INVITE 42:ADD_BANQUET43_LIQUOR_ITEM
@2e98e11a4dd81eb6901894399bad6f21d0e84a5628cb8e063b7e82427b2291ec ERB/fromEN/Addition/Group Dates/MOREDATES.ERH
i100 1 - 1:MOREDATE
i100 300 - 4:Datees 5:DatesPrevLike
i100 1 WzBd 6:NumberOfDates 7:HouseInvitationStatus 8:特殊同行者
@b536e18ee1182df1e155119fdcefe23bda9bd2c4b3c135066a6abd76bfccc8c6 ERB/fromEN/Addition/Marriage/Add_Marriage.ERH
i000 1 - 1:MARRIAGE_DEBUG
i100 1 - 2:LEGAL_SPOUSE 7:MARRIAGE_STATE 10:WEDDING_SIZE 12:WEDDING_DATE 13:WEDDING_TIME 14:WEDDING_CUSTOM_COST 15:WEDDING_LOCATION 16:WEDDING_VENUE_AGREED
i100 1 - 17:WEDDING_PLANNING_COMPLETE 18:WEDDING_OFFICIANT_ID 30:CONCUBINAGE_LEGALIZED 31:CONCUBINAGE_PROGRESS 32:CONCUBINAGE_SUB_PROGRESS 34:CONCUBINAGE_CONVINCED_AKYUU 35:CONCUBINAGE_CONVINCED_VILLAGERS 36:CONCUBINAGE_CONVINCED_EIKI
i100 1 - 37:CONCUBINAGE_CONVINCED_TENGU 38:CONCUBINAGE_CONVINCED_KANAKO 39:CONCUBINAGE_CONVINCED_BYAKUREN 40:CONCUBINAGE_CONVINCED_MIKO 41:CONCUBINAGE_CONVINCED_OKINA 42:CONCUBINAGE_CONVINCED_KASEN 43:CONCUBINAGE_CONVINCED_REMILIA 44:CONCUBINAGE_CONVINCED_MAMIZOU
i100 1 - 45:CONCUBINAGE_CONVINCED_REIMU 47:CONCUBINAGE_BYAKUREN_LABOR_REMAINING 48:CONCUBINAGE_BYAKUREN_LAST_WORK_DAY 49:CONCUBINAGE_TENGU_PAYMENT_DONE 50:CONCUBINAGE_TENGU_ETIQUETTE_LESSONS_REMAINING 51:CONCUBINAGE_TENGU_LAST_TRAINING_DAY 52:CONCUBINAGE_TENGU_DATE 53:CONCUBINAGE_TENGU_TIME
i100 1 - 54:CONCUBINAGE_VILLAGERS_FOOD_REMAINING 55:CONCUBINAGE_REIMU_TRAINING_REMAINING 56:CONCUBINAGE_REIMU_LAST_TRAINING_DAY 57:CONCUBINAGE_MORIYA_BRIBE 58:CONCUBINAGE_MAMIZOU_EXPERIENCE 59:CONCUBINAGE_MAMIZOU_VIRGIN_CHECK 60:CONCUBINAGE_MAMIZOU_LAST_TRAINING_DAY 61:CONCUBINAGE_OKINA_PERFORMANCE_STATE
i100 1 - 62:CONCUBINAGE_OKINA_PERFORMANCE_PREPARATIONS_REMAINING 63:CONCUBINAGE_OKINA_PERFORMANCE_REHEARSING_REQUIRED
s100 1 - 9:WEDDING_TYPE 20:WEDDING_OFFICIANT_NAME 64:CONCUBINAGE_OKINA_PERFORMANCE_MUSICIANS 65:CONCUBINAGE_OKINA_PERFORMANCE_DANCERS 66:CONCUBINAGE_OKINA_PERFORMANCE_FAIRIES_RECRUITED
i100 300 - 11:WEDDING_GUESTS 88:MARRIAGE_WIFE_THE_DUST_CODES
@edb61fd841da5f679b8b19187b1d13a2c3c38cc948736a1a6819352f1280bb8a ERB/fromEN/Custom_Commands/Add_CUSTOM_COM0 Play Game.ERH
i000 1 WzBd 2:ADD_GAME_PARTICIPANT_COUNT 4:ADD_GAME_WINNER_COUNT 6:ADD_GAME_LOSER_COUNT
i000 10 - 3:ADD_GAME_PARTICIPANTS 5:ADD_GAME_WINNERS 7:ADD_GAME_LOSERS 15:ADD_GAME_SCORES
i000 1 - 9:ADD_GAME_SELECTED_GAME
s000 1 - 10:ADD_GAME_SELECTED_BET
@155ccb62848e2394d6d0b978a7ecfe42cfaa819eef680dbb2c7710c20e9c0ee7 ERB/fromEN/Custom_Commands/ADD_CUSTOM_COM100~102.ERH
i100 1 - 3:PHOTO_NUM 5:ALBUM_NUM 9:CURRENT_FILM_NUM 11:CURRENT_ROLLFILM_NUM
s100 5000 - 15:PHOTOINFO
s000 7 - 17:CHECK_PHOTO
s100 500 - 32:ALBUMINFO
@571b6390876f023e2eda07ea1e33fbe13875dc6cfcc86eddc9f50f3354584798 ERB/fromEN/Custom_Commands/Add_CUSTOM_COM18 Commission.ERH
i100 30 - 5:COMMISSION_PROGRESS 7:COMMISSION_EXPECTED_PROGRESS 9:COMMISSION_CHARACTER
@dd031836dea45892b245c651ce5d3b8b64b5900b741a48cb6f125605d73669f1 ERB/fromEN/Custom_Commands/ADD_CUSTOM_COM500 宠物饲养.ERH
i100 1 - 2:petkind 4:宠物健康值 5:宠物状态 6:宠物形态 7:宠物好感度 8:宠物吃醋 9:宠物日过去 10:宠物日当前
i100 1 - 17:Degree_of_petgrowth 29:Degree_of_kid4 30:petdos 33:Degree_of_kid5
s100 1 - 3:petname
i100 1 WzBd 16:petstart
@b7cb92484c9747c3896427e3d3b3b81714f8dfe6da40302b9cafd0a023eecc65 ERB/fromEN/Custom_Commands/Add_Custom_Commands.ERH
i100 1 - 3:ADD_CUSTOM_COM_SWITCH
i000 1 Wy0xXQ== 7:ADD_SELECTCUSTOMCOM 8:ADD_PREVCUSTOMCOM 9:ADD_PREVPREVCUSTOMCOM 11:ADD_SELECTED_SCOM 12:ADD_PREV_SELECTED_SCOM
@8758e9c968b050b6ff2a9c4e4f861a4f50146449a750ea3f932f5ed7a1122c71 ERB/fromEN/Custom_Commands/Sex Modules/ADD_SEX_MODULES.ERH
s000 5 - 4:ADD_SEX_MODULE_ACTION
i000 5 - 5:ADD_SEX_MODULE_ACTOR_NUMBER 6:ADD_SEX_MODULE_CHARA_NUMBER 7:ADD_SEX_MODULE_PLAYER_PART 8:ADD_SEX_MODULE_TARGET_PART 9:ADD_SEX_MODULE_POSE 10:ADD_SEX_MODULE_PERCENTAGE 11:ADD_SEX_MODULE_PRIORITY
i000 1 - 12:ADD_SEX_MODULE_EFFICIENCY 13:ADD_SEX_MODULE_VALID 14:ADD_SEX_MODULE_ACTION_COUNT 17:ADD_SEX_MODULE_SCOM 20:ADD_SEX_MODULE_DIFFICULTY_TEMP 21:ADD_SEX_MODULE_COM_ORDER_TEMP
@2875ca6ba0c7e0f7b923f52064eecc0cb727cc4ddd14a3f4452ec131f911a6b8 ERB/fromEN/DEBUG/DEBUG.ERH
i100 1 - 1:DEBUG_TARGET
i000 1 - 2:LOOP_BREAK 6:MIH_SUBSCRIPTION_MODE 8:MIH_TRAVELING
i001 1 Wy0xXQ== 4:DEBUG_DAILY_EVENT_PENDING
@1b9ca43191937fbfd62c36a6d5883cd7f8fbcf8f1ba19b0fb25599d788278ade ERB/fromEN/IMG/Add_Image.ERH
i000 300 - 1:IMG_ALTERNATE_SETS
i100 1 - 2:IMG_CFLAG_JOINED
i100 1 WzFd 3:所在地察觉_其他区域立绘显示
@43af97659a2108a3fa96c1df0ccf7c384dc8def6980baaf0784deb83ab454dd8 ERB/fromEN/NEW_UPDATE/Update.ERH
i000 1 - 3:UpdateMaxPages 8:HL_CHARA 10:UPDATE_KOJO_CUSTOMIZE 11:Ask_SwitchDialogue 12:ResetToggle 16:UPDATE_BEHAVIOR_SHOW_RESET_PAGE
i101 1 - 6:UpdateViewMode 18:Reset_NeverAskAgain
i000 300 - 14:UPDATE_CHARA_NEW_DIALOGUE_RESET 15:剧本错误警告
i000 50 - 19:KojoUpdateFlags
@d452848c94df8545fee159e01e7fc97364a284b65ae0257dab3053b17232a517 ERB/fromEN/NEW_UPDATE/MISC/●KOJO_COLOR.ERH
i010 1 - 1:k_DialogueColor 2:k_DialogueColorSet
@ec182ac7b07d9d993ffe6ef431869656247f4fc4ee28bf8e0cd97b0e2b4e0b8e ERB/fromEN/NEW_UPDATE/PatchNotes/PatchNotes.ERH
s101 1 - 2:patchNotesRead
i000 1 - 3:News_Amount
s000 5 - 6:PNGameVariants
i000 1 WzBd 10:PNIndex 11:PNGameIndex
s000 100 - 16:PNDefName 17:PNLabel 18:PNBranch 20:PNAuthor 21:PNSubPages
i000 100 - 19:PNDate
@cb88c2022d7f810990ef6b9bd3c172fc7af0ddc2d7e1d90ca8c2cd16b33fb27f ERB/fromEN/OMOGATARI/Omogatari.ERH
i101 1 - 165:nGlobalStableBypass
i110 4 - 278:ExtraFilters
i110 3 - 291:HoleStretch
i100 1 - 682:inTrain
@67250fb3bf0747c1969e2dff6b6129846ab537d6700d381c91f83b5d983af0d0 ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERH
i100 300,100 - 1:PregnancyProgress 3:PREGNANCY_FATHER
@13ebe18469badf1f1bf9346d0f695b3267fb7cba79b4ca9b17fda1acf1b62c5f ERB/fromEN/QOL/ANON.ERH
i101 1 - 11:nGlobalDrunk 13:HaremUnkiller 16:HardcoreContentPrompt 18:nSpoilerMode 19:nSpoilerModePrompt
i101 2 WzEsMV0= 15:HardcoreContentOff
s000 1 - 28:SFSR_TYPE 34:SFSR_NAME 36:SFSR_STRING
i000 1 - 30:SFSR_PAGE 32:SFSR_CANDO
@3e263bbd2f160deefa74a71d128a62d439c18c835fadb4ab3b89207dd8e5b4cb ERB/fromEN/QOL/Com_Stuff.ERH
i100 1 - 1:Com_Food_Quality_Check
i000 1 - 2:nSkipKojo 3:nBorrowedVig 4:nTrainMessageCalled
@03ed7e7fd5978b2c86796001bf7d0e795b932b5d2f1f3981f919376d3acb8e16 ERB/fromEN/QOL/QoL_DateEvent.ERH
i000 5 - 1:nDateDebug
i100 1 - 2:nDateScoreDisplay
@0e7f6737b2e61f4f62756d990da2e1051c07f61f868329a5a3e7a25be9783144 ERB/fromEN/QOL/QoL_DetailedInfo.ERH
i110 34 - 9:Qol_Info_Dates_Array 10:Qol_Info_World_Array
i110 65 - 50:Qol_Info_Count_Array
s110 5 - 114:Qol_Info_Dates_Str
i100 1 - 116:Qol_Info_Dates_Init
@da612603b7e83948c6aba4adbd69e9446f9a48a18ffb9cea0cee0cb3079343fc ERB/fromEN/QOL/QoL_Misc.ERH
i100 1 - 1:nShowFavorTrustGain 5:nStoreImageCount 6:nGamblingDenProfit 18:nBaseValuesDisplayMethod 20:nAutomaticUndress 21:useFahrenheit 94:MASTER_PREV_LOCATION
i000 1 - 2:nRemberTsp 9:nChildrenPresentCount 10:nChildrenAwake 12:nHideGiftScores 14:nClockCharacterLength 16:nPalamDisplayMethod 65:nGoOutEventLimit
i000 100 - 8:nChildrenPresent
i000 3 WzUwMCw3MDAsMTAwMF0= 61:hmf_ThresholdLv1
i000 3 WzEyMDEsMTYwMCwyNTAwXQ== 62:hmf_ThresholdLv2
i000 3 WzMwMDEsMzUwMCw0MDAwXQ== 63:hmf_ThresholdLv3
i000 1 WzBd 67:MAP_ANIMATION_PAUSE
i110 10 - 75:EVENT_CLOTHING_SET_STACK 76:EVENT_CLOTHING_SET_SOURCE 77:EVENT_CLOTHING_SET_PARAM
i110 23 - 90:CUSTOM_DAILY_OUTFIT
@8bf33cddd0aea69f21f2ab9f1cd0bf8db5dd85be382efb254435fd003a540eff ERB/fromEN/QOL/QoL_ShowRelation.ERH
i100 1 - 1:qol_Relation_AscendingOrder
@57c0801ed25245f9c844ff0497b07890f0041e41ee75f18de846e85bca4f4618 ERB/fromEN/QOL/QOL_VISITORS.ERH
i000 15 - 2:QOL_VISITORS_POSSIBLE_LOCATIONS 3:QOL_VISITORS_LOCATION_WEIGHTS
i000 1 - 4:QOL_VISITORS_INDEX
@36d3ec021353dc6f5565a791986d96ed6e98a04a65af451e913b14b10ff7c094 ERB/MOVEMENTS/MOVEMENT.ERH
i000 1 - 1:MOVEMENT_ANNOUNCE_PRINTED
@92fcd74a87354b83d0578764d7d9e726e4b69bfc2262b91c256a437513036321 ERB/MOVEMENTS/湿身.ERH
i000 300 - 1:湿身度
@bb958aaa036b65591d761f901905736afe966f4eefa540d1c2ae35486766e547 ERB/MOVEMENTS/物件関連/MAP_NODE_TO_XML.ERH
i000 1 - 27:SETTING_MAP
@eef45f831be2c2b36277ba7f53e7078c6db59c505e973821cdbafc85a4722622 ERB/NEWGAME/NEWGAME.ERH
i000 1 - 3:ゲーム開始処理中 4:ゲーム继承処理中 5:DevTest
i010 1 - 6:初期貞操
i100 1 - 7:全員の貞操 8:全員ロリ化 9:全員小人化 10:全員動物耳化 11:全員扶她化 12:全員母乳體質化 13:全員妊娠願望
i100 300 - 14:SuccSetting
i100 300,2 - 15:SuccBASE
i100 300,100 - 16:SuccABL 17:SuccEXP
i100 300,160 - 18:TalentSet
s000 1 - 20:新游戏特典
@eb8de70fa8d54cd62e216b033ab543632e9c8a9ae9f34de855c294a5ff489964 ERB/イベント関連/UFUFU_START_TIME.ERH
i000 1 - 1:UFUFU_START_TIME 2:UFUFU_START_DAY 3:UFUFU_START_TYPE
i100 1 - 4:DT_UFUFU_LOGID
i000 10000 - 18:TEMP_LOG_ROWS
i000 5000 - 19:TEMP_MLOG_ROWS
s000 1 - 20:WITHDRAWN_LIST
i100 1 Wy0xXQ== 22:UFUFU_LOG_FILTER_CHARA 23:UFUFU_LOG_FILTER_PLACE 24:UFUFU_LOG_FILTER_TYPE
i100 1 WzBd 25:UFUFU_LOG_SORT_KEY
i100 1 WzFd 26:UFUFU_LOG_SORT_ORDER
@7c029bd8e20194644456d6752483ea5bcaf422260d44dd93c2ec48cb8f08ec45 ERB/イベント関連/お出かけイベント/イベント増やす時は.ERH
i100 1 - 8:GO_OUT_FLAG_06 9:GO_OUT_FLAG_09
@f7c645347bce6666e9b8dabe3ed5687e69d3313adbec4c2bf424ef4f28bb8304 ERB/イベント関連/デイリーイベント/DAILY_VARS.ERH
i100 1 - 10:FLAG_DAILY_EV23 17:FLAG_DAILY_EV23_販売員 26:FLAG_DAILY_EV28 30:DAILY_EV28_壁ドン 35:FLAG_DAILY_EV29 38:DAILY_EV29_NIKOMI 39:FLAG_DAILY_EV29_PAID 40:FLAG_DAILY_EV29_DEBT
i100 1 - 41:FLAG_DAILY_EV29_LASTTIME
@3624fe58ac214f782e31c357461099b4b179562f76a07b7f5bbdb07674d302ee ERB/イベント関連/宴会/ENKAI.ERH
i100 1 - 7:ENKAI_ENTRY_DONE 16:ENKAI_終了日 17:ENKAI_終了時刻
i100 100 - 11:宴会開催回数
@8e8d3c6b70d2f38280aa61f3a14fb866f0cf4fb7c1faca588bafaceff850cfe8 ERB/イベント関連/日記関連/DIARY.ERH
i110 1 - 1:MAX_DIARY_PAGE
i110 101 - 2:DIARY 3:PAGESET
@97e3265561012977a4f747c573eb55f406e8ecda0ed30c08b3a7cc590391ad2d ERB/グラフィック表示ライブラリ/グラフィック表示.ERH
s000 100 - 1:TEMP_HTML
i000 1 - 2:TEMP_HTML_MAX_HEIGHT 3:MAX_LAYER_NUM 4:描画開始行数 6:カラーマトリクス初期化フラグ
i000 22,5,5 - 5:カラーマトリクスベース
i000 1 WzFd 7:NEXT_GID
@b7cbdb46dbc5d24e7e2b537fb0e66cfe881b51db3680ea4cf24ef37514f4b3cc ERB/コマンド関連/COMF/COMF26 抜く.ERH
s000 1 - 4:COM26_MESSAGE_FLAG
i000 1 - 5:COM26_体位_RECORD 6:COM26_反応の分岐
@e1cf959c1c28826c6ae147cc0bb906214804766aabb503f6a313a3b12f65dfc7 ERB/コマンド関連/COMF/依頼/一般依頼18_おなかすいた.ERH
s110 1 - 1:REQUEST_DISHNAME
@eb001b74abc5d64ee95c49874585e644725df1d3dbbfd49eef4c368b351614ab ERB/コマンド関連/COMF/外出系/FISH.ERH
i100 60 - 3:FISHSIZE_RECORD 6:FISH_EXP
i100 50 - 9:LOG_SALES 28:WOODYARD_V 31:WOODYARD_M
i100 1 - 34:AMOUNTPAID_V 35:AMOUNTPAID_M
i000 1 - 37:WoodValue_Log 38:WoodValue_Plank 39:WoodEffort 44:WoodItem
s000 1 - 40:WoodName 41:WoodIntro1 42:WoodIntro2 43:WoodTribe
@31a716c4dcd935e6f90ddcf87c70b9649f75256baf37872fa4843973ec5e9c97 ERB/コマンド関連/COMF/外出系/STONE_ERH.ERH
i100 5 - 1:STONE_PLAYCOUNT
i100 53 - 2:STONE_TUTORIAL
i100 4 - 3:STONE_BATTLECOUNT 13:STONE_FIRSTSEX
i100 1 - 4:STONE_UKETSUKEDAY 12:STONE_BITE_A_DUST
i100 2 - 5:STONE_ITEM
i100 32 - 6:STONE_COMBI_WIN 7:STONE_COMBI_COMBI 9:STONE_COMBI_TROPHY
i100 300,32 - 8:STONE_COMBI_CHARA
s100 1 - 10:STONE_UKETSUKENAME
i000 1 - 11:STONE_WASUREMONO
@43a62cedbc2d307cfb4e1d8fef3500146e097e46f02edfcc6162617f63cc3a73 ERB/コマンド関連/COMF/外出系/COMF640-641_月虹市場&アビリティカード/COMF640-641 月虹市場&アビリティカード.ERH
i100 1 - 3:COM640_LRM_MAPID 4:COM640_LRM_MAIN_MAP 5:COM640_LRM_ODEKAKE_MAP 6:COM641_AC_初期化チェック 31:COM641_AC_セーブデータのバージョン
i100 2000 - 12:COM641_AC_カード所有数 21:COM641_AC_記録配列_実装状態
i100 3 - 16:COM641_AC_記録配列_ステータス補助 17:COM641_AC_記録配列_戦闘補助
i100 6 - 18:COM641_AC_記録配列_技能補助
i100 2 - 19:COM641_AC_記録配列_うふふ補助
i100 20 - 20:COM641_AC_記録配列_特殊効果
i000 10,2 - 24:COM641_AC_記録配列_シングルカード販売
i000 1 - 28:COM640_LLM_ショップ配列初期化済み 52:COM641_AC_食事品質補正保存
@ddb09e1ec4371acc4a34401fd65d48f58f067d5acbf32f8c102b261168897c0c ERB/コマンド関連/COMF/外出系/COMF640-641_月虹市場&アビリティカード/COMF641 アビリティカード_カードパラメータ.ERH
s100 2000 - 15:COM641_AC_文字データ_カード名 16:COM641_AC_文字データ_カード詳細 18:COM641_AC_文字データ_カードレアリティ
i100 2000,20 - 25:COM641_AC_カード数値_ステータス補助 26:COM641_AC_カード数値_戦闘補助
i100 2000,50 - 27:COM641_AC_カード数値_技能補助 28:COM641_AC_カード数値_うふふ補助
i100 2000 - 30:COM641_AC_カード効果ID_特殊効果 35:COM641_AC_カードデータ_編集ロック 36:COM641_AC_カードデータ_売却ロック 39:COM641_AC_カードデータ_追加タイプBIT
i100 2000,5 - 32:COM641_AC_カード数値_価格
@4739ef8df8497d33150a6da77e03752d22c6c3b5c6f27895b6594870f9ce6f07 ERB/コマンド関連/COMF/日常系/COMF432 銭湯.ERH
i100 12 - 5:SENTO_CONSUMPTION 7:SENTO_FLAG
i100 1 - 14:旧地獄温泉_ニュープラン_完成日
@156cefd307eb357a580ff01295a30ff5ae90766562f1f533e3e6c15b6af96d5a ERB/コマンド関連/COMF/日常系/EGGFARM.ERH
i100 1 - 5:BIRD_FEED 6:BIRD_DUNG
i100 8 - 7:BIRD_CAGE 9:EGG_SPAWN 11:EGG_STOCK 12:BIRD_COND 14:BIRD_ID
s100 8 - 8:BIRD_NAME 10:EGG_KIND 13:BIRD_FAVORITE
s000 1 - 17:Eggname 18:Eggkind 20:Eggfavorite
i000 1 - 19:Eggspawn
@0730e1b98fbc32ee27812f6017afc529b253b827922e5ada437e16ef986a9b4e ERB/コマンド関連/COMF/日常系/FOOD.ERH
s100 1 - 1:DISH_NAME 2:DISH_TASTE 3:DISH_TYPE 4:DISH_COMMENT 10:EX_DISH_NAME 16:DISHNAME
i100 11 - 5:DISH_ING
i100 1 - 6:DISH_TIME 7:DISH_DRG 8:DISH_DRG_2 9:DISH_ASSI 11:DISH_RANK 12:DISH_BASEPOINT 13:DISH_LIMIT 14:DISH_MAXLIMIT
i100 1 - 18:COOKING_LCOUNT
@9a1b67734601c06aacba1e04fab31885d7410160a7fdb20280c6f6b58d89068c ERB/コマンド関連/COMF/日常系/HUNTING.ERH
i100 4 - 3:TRAP_SETUPDATA 6:TRAP_POINT 9:TRAP_TYPE 12:TRAP_ALERTNESS 15:TRAP_DURABILITY 18:TRAP_DENSITY 21:TRAP_CAPTURE 24:TRAP_CAPTUREDATA
i100 61 - 27:CAPTURE_RECORD
s000 1 - 30:CritterName 34:CritterIntro 35:CritterHint 36:CritterTribe
i000 1 - 31:CritterMeat 32:CritterMeat_Value 33:CritterEffort
@f258ed2143ab872843ac5b5088f26c499ac32974ae2fff34671ed1d02281e539 ERB/コマンド関連/COMF/日常系/MUSHI_ERH.ERH
i100 1000 - 7:MUSHI_COLLECT
i100 1 - 8:MUSHI_CAPTURE 9:MUSHI_TRAP
i100 100 - 10:MUSHI_CAGE
s000 100 - 12:MUSHI_NAME 15:MUSHI_TYPE 16:MUSHI_TRIBE 24:MUSHI_SKL
i000 100 - 13:MUSHI_RARE 14:MUSHI_RANK 17:MUSHI_FIELD 18:MUSHI_SIZE 19:MUSHI_SELECT 20:MUSHI_MAXHP 21:MUSHI_HP 22:MUSHI_ATK
i000 100 - 23:MUSHI_SPD
s000 1 - 25:MUSHI_GETABLE
i000 10 - 27:MUSHI_BATTLER 28:MUSHI_STAND 29:MUSHI_STANDNUM 30:MUSHI_ORDER 32:MUSHI_REST 33:MUSHI_MENTAL 34:MUSHI_POWER 41:MUSHI_FINISH
i000 10 - 42:MUSHI_COLOR
s000 10 - 31:MUSHI_STATUS
i000 1 - 35:MUSHI_CHARANUM 36:MUSHI_ROUND 39:MUSHI_LINE 40:MUSHI_TEAM
s000 14 - 37:MUSHI_MSG
i000 14 - 38:MUSHI_MSGCL
@25f6620d6ba43de50bd24b71fb541a3eabbd021c728a4f18d096d3a97a81c97d ERB/コマンド関連/COMF/日常系/SAKE_BREWING_GUIDE.ERH
i000 1 - 41:BREWING_LIST_CHECKED
i100 1 - 44:BREWING_KNOWN_DRINKS_CHECKED
@7b5aa76f87c1f5a1b9634fd44a483648e0695516bd0bdb7a5936f1d18e87032d ERB/コマンド関連/COMF/日常系/SUIKA_ERH.ERH
i000 1 - 2:SUIKA_PLAYERNUM 5:SUIKA_SUIKA_P 6:SUIKA_MASTER_P 7:SUIKA_DIRECTION 9:SUIKA_OTETSUKI 10:SUIKA_SCORE
i000 10 - 3:SUIKA_PLAYER 4:SUIKA_LIAR
s000 1 - 8:SUIKA_WEAPON
i100 1 - 11:SUIKA_CHALLENGE 12:SUIKA_SUCCESS 13:SUIKA_GREAT
@a52b558357365ace895bd926580cd898e9a0417e78035b59a0701d6b8dd70ba6 ERB/ステータス表示関連/TALENT_MAP.ERH
s000 16 WyIiLCLkurrplpMiLCLlppbmgKoiLCLlppbnsr4iLCLnpZ7pnIoiLCLlub3pnIoiLCLku5jllqrnpZ4iLCLkurrlvaIiLCLni5AiLCLlppbni5AiLCLmsLfnsr4iLCLljYrnmb3mvqQiLCLov73liqDnqK7ml48iLCLprZTnlYzkuroiLCLlpoTmg7Pjga7nlKPniakiLCLnpZ7mgKciXQ== 17:TALENT_RACE
s000 16 WyIiLCLlh6blpbMiLCLpnZ7nq6Xosp4iLCLjgq3jgrnmnKrntYzpqJMiLCLkurrlprsiLCLpoqjkv5flrKIiLCLoh6rmhbDjgZfjgoTjgZnjgYQiLCLoh6rmhbDni4LjgYQiLCLmt6vlo7oiLCLlsLvnqbTni4LjgYQiLCLmt6vkubMiLCLjgq3jgrnprZQiLCLjg53jg6vjg4HjgqrmgKfmhJ8iLCLnsr7mhJvlkbPoppoiLCLntbblgKsiLCLmv4Pljprnsr7mtrIiXQ== 21:TALENT_SEXUAL
s000 40 WyIiLCLmgKfliKUiLCLlubTpvaIiLCLkvZPlnosiLCLlrrnlp78iLCLli5XnianogLMiLCLjg5Djgrnjg4jjgrXjgqTjgroiLCLjg5Ljg4Pjg5fjgrXjgqTjgroiLCLvvKPmhJ/luqYiLCLvvLbmhJ/luqYiLCLvvKHmhJ/luqYiLCLvvKLmhJ/luqYiLCLvvK3mhJ/luqYiLCJQUkVHTkFOQ1lfVFlQRSIsIk5FU1RJTkciLCJIWVBFUkZFUlRJTEUiLCLlporlqKAiLCLogrLlhZDkuK0iLCLmr43kubPkvZPos6oiLCLliJ3mva4iLCLlvaLnirYiLCLlj4zmp40iLCLkuI3mgJ3orbDjgarmoLkiLCLlmajnlKjjgarmjIciLCLoiIzkvb/jgYQiLCLnvo7ohJoiLCLphZLogJDmgKciLCLolqzmr5LogJDmgKciLCLlm57lvqnpgJ/luqYiLCLml6XlhYnmtbQiLCLmnIjlhYnmtbQiLCLmsLTmo7IiLCLnjKvoiIwiLCLlgaXllZYiLCLnl5voppoiLCLmv6HjgozjgoTjgZnjgZUiLCLjgYrjgoLjgonjgZfnmZYiLCLprYXlipsiLCLlhbfnj74iLCLlpInljJYiXQ== 25:TALENT_PHYSICAL
s000 46 WyIiLCLmgJ3mhZUiLCLmgYvmhZUiLCLmgYvkuroiLCLjgrvjg5Xjg6wiLCLmhJvmrLIiLCLmnI3lvpMiLCLmgKfliKXll5zlpb0iLCLlv6vmhJ/lv5znrZQiLCLjgrXjg4kiLCLjg57jgr4iLCLjg6Tjg6rjg57jg7MiLCLmt6vkubEiLCLljbPokL3jgaEiLCLlporlqKDpoZjmnJsiLCLluqbog7giLCLmhYvluqYiLCLlv5znrZQiLCLjg5fjg6njgqTjg4kiLCLjg4Tjg7Pjg4fjg6wiLCLjgrrjg5zjg6kiLCLmsJfliIblsYsiLCLlq4nlpqwiLCLlpoTkv6EiLCLni4LmsJciLCLoh6rliLblv4MiLCLnhKHplqLlv4MiLCLmhJ/mg4XkuY/jgZfjgYQiLCLmgKfnmoToiIjlkbMiLCLpmb3msJfvvI/pmbDmsJciLCLkuIDnt5rotorjgYjjgarjgYQiLCLnm67nq4vjgaHjgZ/jgYzjgooiLCLosp7mk40iLCLoh6rlt7HmhJsiLCLmirXmipciLCLnvp7mgaXlv4MiLCLmsZroh63ogJDmgKciLCLnjK7ouqvnmoQiLCLkuK3mr5LjgZfjgoTjgZnjgYQiLCLlgJLpjK/nmoQiLCLlsI/mgqrprZQiLCLorI7jga7prYXlipsiLCLlubznqJoiLCLnhKHnn6UiLCLlubzlhZDvvI/lubzlhZDpgIDooYwiLCLmr43mgKciXQ== 32:TALENT_MENTAL
s000 28 WyIiLCLkvJDmjqFMdiIsIumHo+OCikx2Iiwi5o6h6ZuGTHYiLCLoqr/lkIhMdiIsIue/kuW+l+mAn+W6piIsIuiqv+WQiOefpeitmCIsIuemgeaWreOBruefpeitmCIsIumfs+alveefpeitmCIsIumfs+aEnyIsIuWKm+aMgeOBoSIsIumFkumAoOWutiIsIuOCsOODrOOCpOOCuuS4iuaJiyIsIuOCqOOCr+OCueODhuODs+ODiSIsIumciuWKm+WFheWhqyIsIuODq+ODiuOCt+ODpeODvOOCv+ODvCIsIuepjeOBv+efs+ODqeODs+OCq+ODvCIsIuaOg+mZpOS/giIsIumHneOBleOBsOOBjSIsIuayu+eZgiIsIum8k+iIniIsIuS6uuawlyIsIumtheaDkSIsIuiAleenjUx2Iiwi5YKs54afIiwi5Liw5pS2Iiwi5rKD5ZyfIiwi5Y+M5pS2Il0= 40:TALENT_PRACTICAL
@79be5248d29fc569b159ce25d6355dfd1b7989364f6c9e2d3d8821354309261e ERB/ステータス表示関連/キャラ描画共通.ERH
i000 1 WzEwMF0= 1:角色画像表示尺寸比
i100 1 WzE4MF0= 2:默认角色画像横幅
i010 1 - 3:各角色画像尺寸
@7af5ee2e7dcc48a0ae1277b227c1f8cf19245c245c8370aa8fe4f34ae82db910 ERB/ステータス表示関連/グラフィック特殊効果.ERH
s000 1 - 5:XML_GLIST
i100 1 - 22:画像特殊効果_縁取り 23:画像特殊効果_夜間効果
@b44fe0deedfa0bfb79f0eca4bd499dc58807917f3269026e5d5259219995b750 ERB/ステータス表示関連/モブ子用.ERH
s000 18 WyLliY3pq6oiLCLlvozpq6oiLCLpoK3pg6giLCLooajmg4UiLCLnm67nnrMiLCLouqvkvZMiLCLpoK3pg6giLCLoo4Xpo74iLCLoo4Xpo74xIiwi6KOF6aO+MiIsIuijhemjvjMiLCLoo4Xpo740Iiwi6KOF6aO+NSIsIuijhemjvjYiLCLoo4Xpo743Iiwi6KOF6aO+OCIsIuijhemjvjkiLCLoo4Xpo74xMCJd 15:路人子素材種別
s000 9 WyLnhKEiLCLku5YiLCLogowiLCLogLMiLCLlsL4iLCLpq6oiLCLnnrMiLCLmnI0iLCLkuZciXQ== 17:路人子素材カテゴリ
s000 7 WyLnnrMiLCLmnI0iLCLogowiLCLpq6oiLCLogLMiLCLlsL4iLCLkuZciXQ== 19:路人子素材色種別
s000 40,6 - 23:路人子店員画像文字列
i000 40 - 24:路人子店員口上色
i000 40,6 - 25:路人子店員GID
i000 1 - 28:FORGET_MOBGIRL
s100 1 - 31:路人子一人称 32:路人子二人称
s100 20 - 33:MOBGIRL_FP 34:MOBGIRL_SP
s100 6 - 37:受付水子画像文字列
@42edd6a4ba685990bf919137fa97696543b5fe14e8273516d6aa8661eaab0843 ERB/ステータス表示関連/CN_GRAPHIC/_Dictionary.ERH
s000 1 - 5:_DICTIONARY_LEFT 6:_DICTIONARY_RIGHT
i000 1 - 7:_DIC_INDEX_OPEN 8:_DIC_INDEX_CLOSE
@5952269b9c85619cd064e20d4acd3d3188926ed08548c1719e28513074f2d13b ERB/ステータス表示関連/CN_GRAPHIC/_List.ERH
s000 1 - 4:_LIST_LEFT 5:_LIST_RIGHT
i000 1 - 6:_LIST_INDEX_COMMA 7:_LIST_INDEX_LEFT 8:_LIST_INDEX_RIGHT 9:_LIST_LENGTH
s000 100 - 11:_LIST_ELEMENT
@d565c1360e9bc29fbd11fc75f69a07e49f08b0aab6bb1c0e3c91f70a3a99ea03 ERB/ステータス表示関連/CN_GRAPHIC/Main.ERH
i000 40,5,5 - 5:CN_DEFAULT_CM
s000 1 - 13:CN_CHARAIMG_HTMLSTR 16:CN_CHARAPATTERN_HTMLBUTTONSTR 17:CN_CHARAPATTERNSUB_HTMLBUTTONSTR 20:FOREACH_ARGS
i000 1 - 14:CN_CHARAIMG_HTMLPOSX 19:FOREACH_ARG 22:_CN_DRAW_CHARASPRITE_COUNT
i000 200 - 23:_CN_DRAW_CHARASPRITE_DEPTH
s000 200 - 24:_CN_DRAW_CHARASPRITE_NAME
@4cb60ece2cf24855c4e4c05c6392aded08faa0bf6fdef2d36b84ff6f00416dc8 ERB/ステータス計算関連/ABL/ABL_UP_DATA.ERH
i101 100 - 1:ABL_UP_RAIT
@b18a900a012d90ba24280467b5de14604f632828e756a8030593e0405208525a ERB/ステータス計算関連/COUNTER/COUNTER_DIM.ERH
i101 150 - 6:CCOM_FILTER
i000 10,2 - 11:SELECTCCOM 12:PREVCCOM
i110 150 - 15:COUNTER_SIKOU
i110 1 - 17:COUNTER_派生时记录
@052a147f2bf095f21b698ef0afb516fd8bd750d0bdd537de96ec1f2b97c30118 ERB/口上・メッセージ関連/KOJO_MESSAGE.ERH
s000 300 - 3:KOJO_ACTIVE_NAME
i000 10 - 7:KOJO_FUNCCHECK_OP
@d1ed843e101d152552bb85dcec7c998894ac632e59ca372ec8475945817a7d8a ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_THREE_FAIRIES_FAMILY.ERH
i100 1 - 3:TFF_FAMILY_SEEN_DAY
@5d6a2ddf4db8db1a523d7c270ae24e2cd3b322f112387bee6065e1ad73561f86 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/SUNNY_DUEL.ERH
i100 1 - 2:SFD_STATE 4:SFD_DATE 5:SFD_ASK_DAY 6:SFD_REMIND_DAY 7:SFD_PROMPTED 8:SFD_REPORTED 9:SFD_ROSTER_DAY 10:SFD_SETTLED
i100 1 - 13:SFD_LEVEL_GAIN 14:SFD_RESOLVED 17:SFD_WINNER 18:SFD_SPOWER 19:SFD_CPOWER 20:SFD_CHEERED 21:SFD_COMPANION
i100 3 - 11:SFD_QUALITY 12:SFD_CHOICE 15:SFD_ROUNDS
i100 2 - 16:SFD_WINS
i000 1 - 22:SFD_CHEER_TARGET 23:SFD_BUSY
i100 300 - 26:SFD_CROWD
@0eaeed23195959a7f1fb545b44ab285d57745bfcfebfae1f6ae808e42e14aa38 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_ACTIVITY.ERH
i100 3 - 2:TFA_LAST
i000 1 - 5:TFA_LOOT_ID 6:TFA_LOOT_NUM 7:TFA_DISCOVERY 8:TFA_SPELL
@731da560e74b278beb9a5ff2949a4688909caaaf6675bbd58cd1406bfa3af241 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_CONTEST.ERH
i100 1 - 2:TFC_STATE 4:TFC_DATE 5:TFC_PLACE 6:TFC_INVITER 7:TFC_CHALLENGER 8:TFC_REMIND_DAY 9:TFC_PROMPTED 10:TFC_REPORTED
i100 1 - 11:TFC_FAIRY_SCORE 12:TFC_BAND_SCORE 13:TFC_WINNER 14:TFC_COMPANION 15:TFC_SIDE 18:TFC_ROSTER_DAY
i100 3 - 16:TFC_PRACTICE 17:TFC_PRACTICE_COUNT
i000 1 - 19:TFC_BUSY
i100 300 - 22:TFC_CROWD
@fa6cac090a299557f84a14214cf6f5a21fbf22a8ce73e3c4e9697ae97ae331a0 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_DAILY_FILL.ERH
i000 600 - 2:TFDF_LAST_PICK
@e1573150d97b151dae2d570dc79cd70e6f08bf97aac477896bff4f2ce559e452 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_GARDEN.ERH
i100 3 - 2:TFG_START 3:TFG_END 4:TFG_AUTO 5:TFG_PAID
i100 1 - 6:TFG_PRE_DAY 7:TFG_DONE_DAY 9:TFG_TEAM_SEEN
i000 1 - 8:TFG_COLLECTED 12:TFG_MUSHROOMS
@de0781c75a56a508276a2ad60e1309cd90390cae944066711d4895a5f68b56b5 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_IDOL.ERH
i100 3 - 2:TFI_COUNT 3:TFI_LAST_DAY 4:TFI_SCORE 5:TFI_GRAD_DAY 6:TFI_FLOOR 7:TFI_JOB_DAY
i100 1 - 8:TFI_PLAN_DAY 9:TFI_PLAN_PLACE 10:TFI_DEBUT
i000 3 - 12:TFI_PLAYERS
i000 1 - 13:TFI_PAID
@de864377cbbd43381d8a4a48cc39d4eb77a7dcc454e2e33b88a53f47f8fec608 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_NATIVE.ERH
i100 1 - 2:TF_NATIVE_SCHEMA
i100 3 - 3:TF_NATIVE_UPDATED 4:TF_NATIVE_KOJOCOM_INIT 5:TF_NATIVE_CHILD_COUNT 6:TF_NATIVE_CHILD_READY 7:TF_NATIVE_PROGRESS_DAY
i000 300 - 8:TF_NATIVE_AFF 9:TF_NATIVE_TRUST
i000 3 - 10:TF_NATIVE_READY
i000 240 - 11:TF_NATIVE_CROP_ITEM 12:TF_NATIVE_CROP_OLD 13:TF_NATIVE_CROP_USED
i000 1 - 14:TF_NATIVE_COM
@4e0d8533ef87e810d72d6aa877b744b070cdfb3304782c7c1f08e3bb98dd3586 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE.ERH
i000 64 - 1:TFPT_POOL
i100 300 - 2:TFPT_LAST
i000 1 - 3:TFPT_FROM 4:TFPT_ARMED 5:TFPT_PENDING 6:TFPT_DEPARTED 7:TFPT_EXPECTED 11:TFPT_STAY_DAY 12:TFPT_STAY_TIME
i100 1200,8 - 8:TFPT_VISITS
i100 12 - 9:TFPT_RAIN_AT 10:TFPT_STORM_AT
i000 1500 - 13:TFPT_LAST_PICK
i000 3 - 14:TFPT_MET_DAY 15:TFPT_MET_TIME
@d9c00e266ce0e3bb9186c60820f3558246d840bceb0b748872ddf6b61e27fd87 ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_THEME.ERH
i100 3,11 - 1:TFT_UP
i100 3 - 2:TFT_READ_DAY 3:TFT_READ_TIME 4:TFT_BOOK 5:TFT_TEA_DAY 6:TFT_TEA_ROOM 7:TFT_GATHER_DAY 8:TFT_ITEM 9:TFT_ACT_DAY
i100 3 - 10:TFT_ACT_ROOM 11:TFT_WORK_DAY 12:TFT_ACT_MASK
i100 1 - 13:TFT_TREE_READ_DAY 14:TFT_TREE_READ_ROOM 15:TFT_ROUTE 16:TFT_RAIN_DAY 17:TFT_RAIN_ROOM 18:TFT_TIRED_DAY 19:TFT_MASTER_SPENT
i000 1 - 20:TFT_MASTER_STA 21:TFT_MASTER_ENE 26:TFT_SEEN_MASK 27:TFT_CMD 28:TFT_ITEM_SUM
i000 3,16 - 22:TFT_LAST_PICK
i000 13 - 23:TFT_POOL
i000 3,11 - 24:TFT_BEFORE_SKILL
i000 100 - 25:TFT_GATHER_BEFORE
@a28c19e9c60a594fabe6628e06059ad47f589c1889fb980e00de74f285959253 ERB/口上・メッセージ関連/個人口上/006 Luna [ルナ]/幻想乡最完美的三妖精/LUNA_MOON.ERH
i100 1 - 2:LMT_TALKED 3:LMT_ARRIVED 4:LMT_ACTIVE 5:LMT_PAID
i100 200 - 6:LMT_SEEN
i000 1 - 7:LMT_BUSY
@c8fd1b4ef882ed7f875bf7f1edac3ee02053f1447cde9d192a719a4c168b35f9 ERB/口上・メッセージ関連/個人口上/007 Star [スター]/幻想乡最完美的三妖精/STAR_MISTAKE.ERH
i100 1 - 2:SKM_STATE 3:SKM_FIRST_DAY 4:SKM_FIRST_TIME 5:SKM_REPLY 6:SKM_KAGUYA_HEARD 7:SKM_GIFT_REPLY 9:SKM_GIFT_PLAN
i000 1 - 10:SKM_BUSY
@bdf149c9d37b489c95b61f757b1f557b87e1accbe09140b07885249c7adaa3f5 ERB/口上・メッセージ関連/個人口上/010 Suika [萃香]/萃香 自制别人/MARKS_OF_SUIKA.ERH
i100 1 - 1:MOMO_UPDATE_MARK_OF_SUIKA 2:MOMO_LOOPS_MARK_OF_SUIKA
@9e94a7582135169f5447d21efa9445a2813ee9ba569a05fc99f571847093564c ERB/口上・メッセージ関連/個人口上/014 Cirno [チルノ]/AA琪露诺/一些变量.ERH
i001 1 - 1:ERZHOUMU_KEY
@b6ec1eb495d1781ebc81578b2712c08da48d23684910f83e177f00ed8d191844 ERB/口上・メッセージ関連/個人口上/015 Sakuya [咲夜]/TW咲夜逆輸入版/K15C_SAKUYADIM.ERH
i100 1 WzEwMDNd 12:K15C_TIMESTOPCONSENT
@3819df28d0129acc9806689eda9a1278024841333295ae3c693efa08fa820c64 ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/爱丽丝百合测试版01/M_KOJO_K17_1_DIM变量.ERH
i100 2 - 3:MAS_ALICE_ASSUME
@8c8599f06cb9213b8f86a352941f801557ad888c3f89be064d7ffc9f7a1a7dbf ERB/口上・メッセージ関連/個人口上/023 Youmu [妖夢]/妖梦口上0.004α/妖梦，保守，但是不保守/追加/M_KOJO_K23_1_预定义.ERH
i000 1 WzEwMDVd 2:K23_记忆
i000 1 WzEwMTBd 3:K23_阶段
i000 1 WzM1MV0= 5:K23_选择分支
i000 1 WzM1Ml0= 6:K23_会话记录
@ba91d8e3ce2e98bab96da4b103e3753c26e02108ae16b328025c225901c82769 ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/【36】阿燐-吧友自制/K36.ERH
i000 1 - 2:给阿燐初次泡茶 3:给阿燐帮忙工作
s000 1 - 4:前回指令 5:膣内物品名 6:肛内物品名 7:携带物品名 8:尿道内物品名 9:准备送的礼物名 10:鞋内物品名
@094532139299f8924d744dfbcf532c2edf925e4dc055544d1b77b71bbf99cf04 ERB/口上・メッセージ関連/個人口上/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_DEF.ERH
i000 1 WzBd 1:ISAITAG_KOJO
@8b324af746a9b7df7de578c610ccbd9ae11cb9f87869c26924e19aec1256da16 ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/BUTTON_49.ERH
s000 25 WyJCVVRUT05fNDlfMSIsIkJVVFRPTl80OV8yIiwiQlVUVE9OXzQ5XzMiLCJCVVRUT05fNDlfNCIsIkJVVFRPTl80OV81IiwiQlVUVE9OXzQ5XzYiLCJCVVRUT05fNDlfNyIsIkJVVFRPTl80OV84IiwiQlVUVE9OXzQ5XzkiLCJCVVRUT05fNDlfMTAiLCJCVVRUT05fNDlfMTEiLCJCVVRUT05fNDlfMTIiLCJCVVRUT05fNDlfMTMiLCJCVVRUT05fNDlfMTQiLCJCVVRUT05fNDlfMTUiLCJCVVRUT05fNDlfMTYiLCJCVVRUT05fNDlfMTciLCJCVVRUT05fNDlfMTgiLCJCVVRUT05fNDlfMTkiLCJCVVRUT05fNDlfMjAiLCJCVVRUT05fNDlfMjEiLCJCVVRUT05fNDlfMjIiLCJCVVRUT05fNDlfMjMiLCJCVVRUT05fNDlfMjQiLCJCVVRUT05fNDlfMjUiXQ== 27:BUTTON_49_NAME
i000 25 WzBd 56:BUTTON_49
@13c7d02d81c54cc2233a8710ba64daa4d041a55c0e3327f36986a2fb97b2b0e2 ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ/追加ファイル/自動喘ぎ/K53_自動喘ぎ用DIM.ERH
s000 1 - 14:K53_接触部位 15:K53_部位台詞 16:K53_指令台詞 17:K53_MESSAGE
i000 1 - 18:K53_総PALAMLV 19:K53_快感 20:K53_合計絶頂数 21:K53_台詞使用可 22:K53_台詞発生確率
i000 3 - 23:K53_NUM
i000 1 WzEwXQ== 37:K53_PLIST_NUM
i000 10 - 38:K53_PVOICE_FRAG
@9350d8402520c4fcf5f76ff44e9150a3ff35a125d780a02a5499e1a7167ba04f ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/K60_2C_PARSEEDIM.ERH
i100 5 - 11:ParseeRants
i100 1 - 12:nParseeLoversBrokenUpWith
@bf2e224bffc576f80abcb95d5938bb66c825275ffb69830a8da9ec66aa670e49 ERB/口上・メッセージ関連/個人口上/063 Kagerou [影狼]/影狼/K63_VAR.ERH
i100 1 - 1:K63_KENGAKU 2:K63_EYEBROW 5:K63_KNACKER
s100 2 - 3:K63_WADAI
s100 1 - 4:K63_CHICKENNAME 7:K63_SAILOR_CALLNAME
@e20134001536569533ad464b85d39d634e34728300b2932b663d9ba1e7619aa2 ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1.ERH
s000 1 - 1:K69_1_TNAME
@20ef5aeb353c0d7972c0c94fce46769b8a1bf18d9cc89d476443aa057f1ca093 ERB/口上・メッセージ関連/個人口上/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_CUSTOMVARS.ERH
i110 1 - 5:K77L_MAKELOVE_JOIN
@e77178997bab4ee938f512fcff7af6e3ba8ac153a2a381d5562056f8437ddba4 ERB/口上・メッセージ関連/個人口上/132 Keiki [袿姫]/【132】eraTW_K132_袿姬个人KOJO/SHIROTREE_K132.ERH
i100 1 - 1:SHOOT_WISH_COUNT
@e454eb2972665970097fa8bfd9fb70cdead6980206a9a3a0618dbc7d71224dc9 ERB/口上・メッセージ関連/個人口上/142 Momoyo [百々世]/Momoyo/K142C_MOMOYODIM.ERH
i101 100 - 26:K142_UPDATE
@1f1f89d088e2e64d90c4dc435ac1d4197ca7b1f061c54c37f5495880fa6c22a9 ERB/魔改内容/MODDING_VALUE.ERH
i010 1 - 2:QOL_KOJO_COLOR
i110 2 - 4:MASTER_COUNTER_RECORD
i101 1002 - 5:NEW_SAVE_MARK
i110 101 - 6:CHILD_INTERACTABLE_HERE
i100 1 - 7:NUM_OF_INTERACTABLE_CHILD_HERE 9:告白之神帮助次数 10:在家召唤告白女神 11:今日请教次数 13:摄影系统开关 14:射影机 23:ALTER_statusDisplay
s100 100 - 15:相册照片 16:照片信息
i010 100 - 19:TEMP_CLOTHES
i100 101,23 - 20:自设套装
s100 101 - 21:自设套装名称
i100 10 - 25:TGFLAG 33:GENSOKYO_WEATHER_SYSTEM 34:GENSOKYO_RAINBOW_SYSTEM 35:GENSOKYO_WIND_VE_SYSTEM
s100 10 - 26:TGSTR
s000 1 - 28:GT_SET 29:GT_SET2 30:GT_SET3
i000 1 - 43:服装系统DEBUG
i010 5 - 46:絶頂余韻_前回強度
@9269bb7cdfbd8194773f16ae4f9e7085f673857bc13a7b1bd6aa9a48f18b2f0c ERB/魔改内容/QOL_IMAGE.ERH
s000 1 - 1:EFFECT_BUILDER_STRING
i000 1 - 7:LAST_BGI_GID
@3c234b1315b62987b368e4895c4bd80cbb42fe4f1e28131ff15c5af81e2848ae ERB/魔改内容/RelationSystem.ERH
i100 200,200 - 60:RELATION_PP_SEX 61:RELATION_PP_SOCIAL
i100 1 Wy0xXQ== 64:RELATION_LAST_SETTLE
i000 200 - 67:RELATION_EVT_CHARA 68:RELATION_EVT_RESULT 72:RELATION_SEX_CHARA 138:RELATION_BANQUET_DRUNK 146:RELATION_BANQUET_CHARA
i000 1 - 69:RELATION_EVT_N 73:RELATION_SEX_N 86:RELATION_GAIN_N 87:RELATION_GAIN_SUPPRESS 90:RELATION_GRID_NAME_W 91:RELATION_GRID_CELL_W 92:RELATION_GRID_COLS 93:RELATION_GRID_N
i000 1 - 107:RELATION_SETTLE_N 108:RELATION_SETTLE_TOTAL 139:RELATION_BANQUET_DRUNK_N 147:RELATION_BANQUET_N 149:RELATION_BANQUET_GROUP_N 153:RELATION_BANQUET_HIT_N
i000 128 - 81:RELATION_GAIN_A 82:RELATION_GAIN_B 83:RELATION_GAIN_POOL 84:RELATION_GAIN_AMT 85:RELATION_GAIN_BOTH
s000 1 - 94:RELATION_GRID_HTML
i000 64 - 102:RELATION_SETTLE_LOG_A 103:RELATION_SETTLE_LOG_B 104:RELATION_SETTLE_LOG_V0 105:RELATION_SETTLE_LOG_V1 106:RELATION_SETTLE_LOG_V2
i100 10 - 141:RELATION_BANQUET_TIMER 142:RELATION_BANQUET_EVENTS 143:RELATION_BANQUET_LAST_TIME 144:RELATION_BANQUET_SLOT_KEY
i000 6 - 148:RELATION_BANQUET_GROUP
i000 15 - 150:RELATION_BANQUET_HIT_A 151:RELATION_BANQUET_HIT_B 152:RELATION_BANQUET_HIT_PP
@bbc7be2020646860b20556359e68b4d9a6af13567689f04fddfb1da0aa5ac8b3 ERB/魔改内容/qol/qol_card.ERH
s000 2000 - 95:CARD_NAME 96:CARD_NAME_JP 97:CARD_DETAIL 98:CARD_DETAIL_JP 99:CARD_RARITY 108:CARD_KEY_TABLE
i000 2000 - 100:CARD_TYPE_BITS 105:CARD_SPECIAL_ID 107:CARD_IMPLEMENTED 111:CARD_EXISTS 117:CARD_OWNED_CACHE 126:CARD_EQUIPPED_NOW 139:CARD_NAME_RANK
i000 2000,3 - 101:CARD_STAT_VAL 102:CARD_BATTLE_VAL
i000 2000,6 - 103:CARD_SKILL_VAL
i000 2000,2 - 104:CARD_UUFUU_VAL 106:CARD_PRICE
i000 1 - 109:CARD_ROW_MAX 110:CARD_DEF_COUNT 112:CARD_DEFS_READY 133:CARD_OVERFLOW_CNT 212:CARD_TRIGGER_DUMMY
i000 3 - 120:CARD_RECORD_STAT 121:CARD_RECORD_BATTLE 124:CARD_APPLIED_STAT 200:CARD_OLD_RECORD_STAT 201:CARD_OLD_RECORD_BATTLE
i000 6 - 122:CARD_RECORD_SKILL 202:CARD_OLD_RECORD_SKILL
i000 2 - 123:CARD_RECORD_UUFUU 203:CARD_OLD_RECORD_UUFUU
i000 20 - 125:CARD_EFFECT_IDS
i000 64 - 132:CARD_OVERFLOW_LIST 209:CARD_EFFECT_MASK 210:CARD_EFFECT_PRIORITY 211:CARD_EFFECT_STATE
i000 10 - 144:CARD_TABLE_KEEP 145:CARD_TABLE_W 247:CARD_MARKET_CART
s000 64 - 208:CARD_EFFECT_FUNCS
i100 1 - 250:CARD_DT_SCHEMA_VER
@7bf4ba18031ae45ed2f965b46ee7ccf117f06546b37ee3be5ff831b711c13b43 ERB/魔改内容/qol/qol_db.ERH
s000 1 - 75:ITEMDATA_ORIG_TYPES 76:ITEMDATA_ORIG_SHOPS 77:ITEMDATA_ORIG_SALES_MODE 78:ITEMDATA_ORIG_SALES_COND 79:ITEMDATA_ORIG_BUY_FUNC 81:ITEMDATA_ORIG_SHOP_COND 82:ITEMDATA_ORIG_TYPES_COND
i000 1 - 80:ITEMDATA_ORIG_IS_CUSTOM 90:RECIPE_ORIG_AMT 91:RECIPE_ORIG_WATER 92:RECIPE_ORIG_LOT
i000 24 - 89:RECIPE_ORIG_ING
@06f3380974d24c60c2f6b5100d2752592c190ed770d511d4b8cfba4c42ec0650 ERB/魔改内容/qol/qol_dish.ERH
i000 1 - 9:DISH_SKILL_LV
i000 1 Wy0xXQ== 14:QOL_DISH_SNAP_N 20:QOL_DISH_POOL_N
@f944efbd16185b0b803451cc391b97e3605b901908587d97f74905bd121d1a75 ERB/魔改内容/qol/qol_fish.ERH
i000 1 - 32:QOL_FISH_CATCH_SIZE
@8338f0df6387a4783cb0665515a96f1274e3be6051afb1f68e11d2d796d94225 ERB/魔改内容/qol/qol_MAP.ERH
s000 1 - 1:AWAIT_TOOLTIP 2:AWAIT_HOVER_VALUE 3:AWAIT_PRE_HOVER_VALUE
@6db7de74ed8788a321d667bb8ddcebf8c79db3af95e9bb783f7ff8bd0cbaff6d ERB/魔改内容/qol/QOL_USERCOM.ERH
i100 1 - 1:COM_ALTER_26 2:COM_ALTER_301 3:COM_ALTER_416 4:COM_ALTER_317 5:COM_ALTER_318 6:COM_ALTER_436
i000 1 - 7:UI_STARTLINE 8:FIGURE_STARTLINE 9:FIGURE_ENDLINE
@70a7800379d5baae78ec57ad771a60a78a078a3e637b6f02e045a2774a071ec1 ERB/DLC/CHILD_ACTOR/CHILD_ACTOR.ERH
i100 300,2,100 - 59:CA_PROFILE_VITALS
@70a7800379d5baae78ec57ad771a60a78a078a3e637b6f02e045a2774a071ec1 ERB/DLC/CHILD_ACTOR/CHILD_ACTOR.ERH
i100 300,100 - 60:CA_PROFILE_ABL
@70a7800379d5baae78ec57ad771a60a78a078a3e637b6f02e045a2774a071ec1 ERB/DLC/CHILD_ACTOR/CHILD_ACTOR.ERH
i100 300,200 - 61:CA_PROFILE_EXP
@70a7800379d5baae78ec57ad771a60a78a078a3e637b6f02e045a2774a071ec1 ERB/DLC/CHILD_ACTOR/CHILD_ACTOR.ERH
i100 300,1000 - 62:CA_PROFILE_TALENT
@ef949267563d50878976afc620aa83a812ebc2ec70d4946c87cda7f15c9d008d ERB/fromEN/Addition/Add_HateMarkForgiveness.ERH
i010 200 - 2:addGemDateRecord
@d0ef5554acfb52248a61976c5e99392e8c468f8b92355689c71d8c76f0620b21 ERB/fromEN/Addition/Add_Misc.ERH
i000 300 - 17:RandomFreeActOptions
@8758e9c968b050b6ff2a9c4e4f861a4f50146449a750ea3f932f5ed7a1122c71 ERB/fromEN/Custom_Commands/Sex Modules/ADD_SEX_MODULES.ERH
i000 5 - 15:ADD_SEX_MODULE_CHARA
@8758e9c968b050b6ff2a9c4e4f861a4f50146449a750ea3f932f5ed7a1122c71 ERB/fromEN/Custom_Commands/Sex Modules/ADD_SEX_MODULES.ERH
i000 5 - 16:ADD_SEX_MODULE_ACTOR
@43a62cedbc2d307cfb4e1d8fef3500146e097e46f02edfcc6162617f63cc3a73 ERB/コマンド関連/COMF/外出系/COMF640-641_月虹市場&アビリティカード/COMF640-641 月虹市場&アビリティカード.ERH
i100 300 - 8:COM641_AC_カード装備スロット数
@43a62cedbc2d307cfb4e1d8fef3500146e097e46f02edfcc6162617f63cc3a73 ERB/コマンド関連/COMF/外出系/COMF640-641_月虹市場&アビリティカード/COMF640-641 月虹市場&アビリティカード.ERH
i100 300 - 9:COM641_AC_キャラカード登録枚数
@43a62cedbc2d307cfb4e1d8fef3500146e097e46f02edfcc6162617f63cc3a73 ERB/コマンド関連/COMF/外出系/COMF640-641_月虹市場&アビリティカード/COMF640-641 月虹市場&アビリティカード.ERH
i100 300,20 - 10:COM641_AC_セット中
@25f6620d6ba43de50bd24b71fb541a3eabbd021c728a4f18d096d3a97a81c97d ERB/コマンド関連/COMF/日常系/SAKE_BREWING_GUIDE.ERH
i100 300 - 48:BREWING_KNOWN_DRINKS
@25f6620d6ba43de50bd24b71fb541a3eabbd021c728a4f18d096d3a97a81c97d ERB/コマンド関連/COMF/日常系/SAKE_BREWING_GUIDE.ERH
i100 300 - 52:BREWING_CONSUMED_DRINKS
@662d5bfd624bd6a2363ca091ac9f12c7077dc1c7983d5ad2bc6dddae4f89d9ad ERB/魔改内容/SEMEN_MATRIX.ERH
i110 300,4 - 7:SEMEN_MATRIX
@bbc7be2020646860b20556359e68b4d9a6af13567689f04fddfb1da0aa5ac8b3 ERB/魔改内容/qol/qol_card.ERH
i000 300,20 - 118:CARD_EQUIP_CACHE
@bbc7be2020646860b20556359e68b4d9a6af13567689f04fddfb1da0aa5ac8b3 ERB/魔改内容/qol/qol_card.ERH
i000 300 - 119:CARD_SLOT_CACHE
@06f3380974d24c60c2f6b5100d2752592c190ed770d511d4b8cfba4c42ec0650 ERB/魔改内容/qol/qol_dish.ERH
i000 1200 - 13:QOL_DISH_SNAP_ID
@06f3380974d24c60c2f6b5100d2752592c190ed770d511d4b8cfba4c42ec0650 ERB/魔改内容/qol/qol_dish.ERH
i000 1460 - 18:QOL_DISH_POOL_ID
@06f3380974d24c60c2f6b5100d2752592c190ed770d511d4b8cfba4c42ec0650 ERB/魔改内容/qol/qol_dish.ERH
i000 1460 - 19:QOL_DISH_POOL_SEQ
""";
    internal sealed record ErhField(bool Text, bool Save, bool Character, bool Global, int[] Lengths,
        long[]? Numbers, string[]? Strings, string Source, int Line)
    {
        internal int Axes => Lengths.Length + (Character ? 1 : 0);
        internal bool Matches(int count, bool write) => count == Axes + (write ? 1 : 0);
    }

    internal static readonly IReadOnlyDictionary<string, ErhField> Erh = DecodeErh();
    private static Dictionary<string, ErhField> DecodeErh()
    {
        var result = new Dictionary<string, ErhField>(StringComparer.Ordinal);
        string source = "";
        foreach (string row in ErhRows.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (row[0] == '@') { source = row[66..]; continue; }
            string[] cells = row.Split(' ');
            string flags = cells[0];
            int[] lengths = Array.ConvertAll(cells[1].Split(','), int.Parse);
            bool text = flags[0] == 's';
            long[]? numbers = null;
            string[]? strings = null;
            if (cells[2] != "-")
            {
                using var seed = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(cells[2]));
                var values = seed.RootElement;
                if (text) strings = new string[values.GetArrayLength()];
                else numbers = new long[values.GetArrayLength()];
                for (int n = 0; n < values.GetArrayLength(); ++n)
                    if (text) strings![n] = values[n].GetString()!;
                    else numbers![n] = values[n].GetInt64();
            }
            for (int i = 3; i < cells.Length; i++)
            {
                string[] location = cells[i].Split(':', 2);
                result.Add(location[1], new(text, flags[1] == '1', flags[2] == '1', flags[3] == '1', lengths,
                    numbers, strings, source, int.Parse(location[0])));
            }
        }
        return result;
    }

    internal static IEnumerable<KeyValuePair<string, (int Size, bool Text, bool Character, bool Save)>> Layouts =>
        System.Linq.Enumerable.Concat(GameState, System.Linq.Enumerable.Where(ReadOnlyState, item => !GameState.ContainsKey(item.Key)));
    internal static bool Layout(string name, out (int Size, bool Text, bool Character, bool Save) field) =>
        GameState.TryGetValue(name, out field) || ReadOnlyState.TryGetValue(name, out field);
    private static bool GameBaseText(string name) => name is "GAMEBASE_TITLE" or "GAMEBASE_YEAR" or "GAMEBASE_INFO";
    internal static bool GameBaseScalar(string name) => name == "GAMEBASE_VERSION" || GameBaseText(name);
    internal static int ReadArity(string name) => name switch
    {
        "CHARANUM" or "LINECOUNT" or "DRAWLINESTR" => 0,
        _ when GameBaseScalar(name) => 0,
        "DOWNBASE" or "CUP" or "CDOWN" or "GOTJUEL" or "JUEL" or "RELATION" => 2,
        _ when Layout(name, out var field) => field.Character ? 2 : 1,
        "CHILDNAME" or "ABL" or "BASE" or "CFLAG" or "CSTR" or "EQUIP" or "EX" or "EXP" or "MARK" or "MAXBASE" or "PALAM"
            or "NOWEX" or "SOURCE" or "STAIN" or "TALENT" or "TCVAR" or "TEQUIP" => 2,
        _ => 1
    };
    internal const string PhotoCapture = "add_custom_message_com101::TEMP_INFO";
    internal static bool CsvNameBank(string name) =>
        name is "ABLNAME" or "TALENTNAME" or "TRAINNAME" or "ITEMNAME" or "FLAGNAME" or "TFLAGNAME" or "CFLAGNAME" or "EQUIPNAME" or "BASENAME" or "PALAMNAME" or "MARKNAME" or "EXPNAME" or "EXNAME" or "STAINNAME"
        or "SOURCENAME" or "TEQUIPNAME" or "TCVARNAME" or "CSTRNAME" or "CDFLAGNAME1" or "CDFLAGNAME2"
        or "STRNAME" or "TSTRNAME" or "SAVESTRNAME" or "GLOBALNAME" or "GLOBALSNAME" or "DAYNAME" or "TIMENAME" or "MONEYNAME";
    internal static bool TextBank(string name) => Layout(name, out var field) ? field.Text :
        GameBaseText(name) || CsvNameBank(name) || name is "DRAWLINESTR" or PhotoCapture or "CHECK_PHOTO" or "CHILDNAME" or "CALLNAME" or "MASTERNAME" or "NAME" or "NICKNAME"
        or "TSTR" or "CSTR" or "RESULTS" or "STR" or "SAVESTR";
    internal static bool CellWritable(string name) => name is "A" or "I" or "J" or "V" || Writable(name);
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

    // Only fixed statements and private in-memory connection keys. GRAPH and
    // the six data modules address the same source, not separate empty stores.
    internal sealed record QolSite(string Path, string Digest, uint Line, ulong Start, ulong Stop,
        string Database, string Types, string Key, string Sql, string Operation = "write", string Cursor = "", int Column = -1)
    {
        internal byte Result => (byte)(Key.Length != 0 || Operation is "text" or "columnText" ? 2 : 1);

        internal bool Accepts(ReadOnlySpan<byte> args)
        {
            if (Types.Length != args.Length) return false;
            for (int i = 0; i < Types.Length; ++i) if (args[i] != (Types[i] == 'i' ? 1 : 2)) return false;
            return true;
        }
    }
    internal static readonly IReadOnlyDictionary<string, QolSite> Qol = new Dictionary<string, QolSite>(StringComparer.Ordinal)
    {
        ["qol.pharma.385"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 385, 18819, 18976, "data", "ii", "", "SELECT ingredients FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1", "text"),
        ["qol.pharma.462"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 462, 21637, 21744, "data", "i", "", "SELECT rank FROM QOL_ITEM_META WHERE item_id = @0", "long"),
        ["qol.pharma.492"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 492, 22855, 22968, "data", "i", "", "SELECT cond_type FROM QOL_ITEM_META WHERE item_id = @0", "text"),
        ["qol.pharma.495"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 495, 23006, 23133, "data", "i", "", "SELECT cond_chara_id FROM QOL_ITEM_META WHERE item_id = @0", "text"),
        ["qol.pharma.497"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 497, 23169, 23293, "data", "i", "", "SELECT cond_req_val FROM QOL_ITEM_META WHERE item_id = @0", "text"),
        ["qol.pharma.433"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 433, 20425, 20583, "data", "ii", "", "SELECT ingredients FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1", "text"),
        ["qol.pharma.443"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 443, 20784, 20935, "data", "ii", "", "SELECT amount FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1", "long"),
        ["qol.pharma.445"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 445, 20945, 21095, "data", "ii", "", "SELECT water FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1", "long"),
        ["qol.pharma.447"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 447, 21105, 21253, "data", "ii", "", "SELECT lot FROM QOL_CRAFT_RECIPE WHERE product_id = @0 AND recipe_num = @1", "long"),
        ["qol.graphquery.42"] = new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 42, 1791, 2001, "data", "sss", "", "SELECT distance FROM GRAPH_DISTANCE WHERE map_id = @0 AND source = @1 AND target = @2", "long"),
        ["qol.graphquery.336"] = new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 336, 11089, 11273, "data", "ss", "", "SELECT COUNT(*) FROM GRAPH_EDGE WHERE map_id = @0 AND from_node = @1 AND can_move = 1", "long"),
        ["qol.graphquery.351"] = new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 351, 11623, 11708, "data", "", "", "SELECT COUNT(*) FROM GRAPH_EDGE", "long"),
        ["qol.graphquery.354"] = new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 354, 11751, 11887, "data", "s", "", "SELECT COUNT(*) FROM GRAPH_DISTANCE WHERE distance != @0", "long"),
        ["qol.graphquery.357"] = new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 357, 11946, 12041, "data", "", "", "SELECT COUNT(*) FROM GRAPH_CROSS_MAP_EDGE", "long"),
        ["qol.graphquery.360"] = new("ERB/魔改内容/qol/qol_graph_query.ERB", "FEE3A3E34B3494C4F51BAC47568EB86935C4EF319AD9E79425807E721DEA2D1A", 360, 12094, 12184, "data", "", "", "SELECT COUNT(*) FROM GRAPH_NODE_ATTR", "long"),
        ["qol.item.64"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 64, 3875, 3935, "data", "", "", ""),
        ["qol.item.65"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 65, 3937, 4179, "data", "", "", "CREATE TABLE IF NOT EXISTS QOL_ITEM_DB (item_id INTEGER PRIMARY KEY, types TEXT, shops TEXT, sales_mode TEXT, sales_cond TEXT, buy_func TEXT, is_custom INTEGER DEFAULT 0, shop_cond TEXT, types_cond TEXT)"),
        ["qol.item.66"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 66, 4181, 4287, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.item.67"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 67, 4289, 4402, "data", "", "item_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.item.99"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 99, 5554, 5852, "data", "isssssiss", "", "INSERT OR REPLACE INTO QOL_ITEM_DB (item_id, types, shops, sales_mode, sales_cond, buy_func, is_custom, shop_cond, types_cond) VALUES (@0, @1, @2, @3, @4, @5, @6, @7, @8)"),
        ["qol.pharma.89"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 89, 5485, 5545, "data", "", "", ""),
        ["qol.pharma.90"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 90, 5547, 5847, "data", "", "", "CREATE TABLE IF NOT EXISTS QOL_CRAFT_RECIPE (product_id INTEGER NOT NULL, recipe_num INTEGER NOT NULL, ingredients TEXT, amount INTEGER DEFAULT 0, water INTEGER DEFAULT 0, lot INTEGER DEFAULT 0, is_custom INTEGER DEFAULT 0, PRIMARY KEY (product_id, recipe_num))"),
        ["qol.pharma.91"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 91, 5849, 6075, "data", "", "", "CREATE TABLE IF NOT EXISTS QOL_ITEM_META (item_id INTEGER PRIMARY KEY, rank INTEGER DEFAULT 0, cond_type TEXT DEFAULT '', cond_chara_id INTEGER DEFAULT -1, cond_req_val INTEGER DEFAULT 0)"),
        ["qol.pharma.92"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 92, 6077, 6183, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.pharma.93"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 93, 6185, 6300, "data", "", "pharma_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.dish.112"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 112, 6547, 6607, "data", "", "", ""),
        ["qol.dish.113"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 113, 6609, 6920, "data", "", "", "CREATE TABLE IF NOT EXISTS QOL_DISH_DB (dish_id INTEGER PRIMARY KEY, dish_name TEXT, dish_taste TEXT, dish_comment TEXT, dish_ing TEXT, dish_time INTEGER DEFAULT 0, dish_maxlimit INTEGER DEFAULT 0, typecheck TEXT, skill_lv INTEGER DEFAULT 0, has_dynamic INTEGER DEFAULT 0)"),
        ["qol.dish.114"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 114, 6922, 7028, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.dish.116"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 116, 7067, 7180, "data", "", "dish_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.dish.147"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 147, 8305, 8803, "data", "sssssssssssss", "", "INSERT OR REPLACE INTO QOL_DISH_DB (dish_id, dish_name, dish_taste, dish_comment, dish_ing, dish_time, dish_maxlimit, typecheck, skill_lv, owner_no, slot, supply_cond, teach_difficulty) VALUES (@0, @1, @2, @3, @4, @5, @6, @7, @8, @9, @10, @11, @12)"),
        ["qol.mushi.76"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 76, 4233, 4293, "data", "", "", ""),
        ["qol.mushi.77"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 77, 4295, 4742, "data", "", "", "CREATE TABLE IF NOT EXISTS QOL_MUSHI_DB (mushi_id INTEGER PRIMARY KEY, name TEXT, rare INTEGER DEFAULT 0, tribe TEXT, type TEXT, field INTEGER DEFAULT 0, area INTEGER DEFAULT 0, favos TEXT, size INTEGER DEFAULT 0, hp INTEGER DEFAULT 0, atk INTEGER DEFAULT 0, spd INTEGER DEFAULT 0, skl TEXT, has_dynamic INTEGER DEFAULT 0, gettable TEXT DEFAULT '', desc1 TEXT, desc2 TEXT, desc3 TEXT, desc4 TEXT, desc5 TEXT)"),
        ["qol.mushi.78"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 78, 4744, 4850, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.mushi.79"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 79, 4852, 4966, "data", "", "mushi_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.mushi.114"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 114, 6525, 7227, "data", "ssssssssssssssssssss", "", "INSERT OR REPLACE INTO QOL_MUSHI_DB (mushi_id, name, rare, tribe, type, field, area, favos, size, hp, atk, spd, skl, has_dynamic, gettable, desc1, desc2, desc3, desc4, desc5) VALUES (@0, @1, @2, @3, @4, @5, @6, @7, @8, @9, @10, @11, @12, @13, @14, @15, @16, @17, @18, @19)"),
        ["qol.wood.72"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 72, 3839, 3899, "data", "", "", ""),
        ["qol.wood.73"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 73, 3901, 4170, "data", "", "", "CREATE TABLE IF NOT EXISTS QOL_WOOD_DB (wood_id INTEGER PRIMARY KEY, name TEXT, value_log INTEGER DEFAULT 0, value_plank INTEGER DEFAULT 0, effort INTEGER DEFAULT 0, item_id INTEGER DEFAULT 0, intro1 TEXT, intro2 TEXT, tribe TEXT)"),
        ["qol.wood.74"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 74, 4172, 4278, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.wood.75"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 75, 4280, 4393, "data", "", "wood_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.wood.106"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 106, 5735, 6113, "data", "sssssssss", "", "INSERT OR REPLACE INTO QOL_WOOD_DB (wood_id, name, value_log, value_plank, effort, item_id, intro1, intro2, tribe) VALUES (@0, @1, @2, @3, @4, @5, @6, @7, @8)"),
        ["qol.fish.96"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 96, 6383, 6443, "data", "", "", ""),
        ["qol.fish.97"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 97, 6445, 6551, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.fish.98"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 98, 6553, 6668, "data", "", "fish_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.fish.106"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 106, 7119, 7513, "data", "", "", "CREATE TABLE QOL_FISH_DB (fish_id INTEGER PRIMARY KEY, name TEXT, size_mode INTEGER DEFAULT 0, size_a INTEGER DEFAULT 0, size_b INTEGER DEFAULT 0, tier INTEGER DEFAULT 1, spots TEXT, season_mode INTEGER DEFAULT 0, season_a INTEGER DEFAULT 0, season_b INTEGER DEFAULT 0, item_id INTEGER DEFAULT 707, desc TEXT, desc_mode INTEGER DEFAULT 0, desc_diff TEXT)"),
        ["qol.fish.111"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 111, 7778, 7890, "data", "", "fish_data_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.fish.140"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 140, 8938, 9424, "data", "ssssssssssssss", "", "INSERT OR REPLACE INTO QOL_FISH_DB (fish_id, name, size_mode, size_a, size_b, tier, spots, season_mode, season_a, season_b, item_id, desc, desc_mode, desc_diff) VALUES (@0, @1, @2, @3, @4, @5, @6, @7, @8, @9, @10, @11, @12, @13)"),
        ["qol.graph.37"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 37, 1661, 1721, "data", "", "", ""),
        ["qol.graph.39"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 39, 1725, 1996, "data", "", "", "CREATE TABLE IF NOT EXISTS GRAPH_EDGE (map_id INTEGER NOT NULL, from_node INTEGER NOT NULL, to_node INTEGER NOT NULL, can_move INTEGER NOT NULL DEFAULT 0, can_see INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (map_id, from_node, to_node))"),
        ["qol.graph.41"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 41, 2000, 2259, "data", "", "", "CREATE TABLE IF NOT EXISTS GRAPH_DISTANCE (map_id INTEGER NOT NULL, source INTEGER NOT NULL, target INTEGER NOT NULL, distance INTEGER NOT NULL, previous INTEGER NOT NULL DEFAULT -1, PRIMARY KEY (map_id, source, target))"),
        ["qol.graph.43"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 43, 2263, 2575, "data", "", "", "CREATE TABLE IF NOT EXISTS GRAPH_CROSS_MAP_EDGE (from_map INTEGER NOT NULL, from_entrance INTEGER NOT NULL, to_map INTEGER NOT NULL, to_entrance INTEGER NOT NULL, safe_time INTEGER NOT NULL DEFAULT 0, danger_time INTEGER NOT NULL DEFAULT -1, PRIMARY KEY (from_map, to_map))"),
        ["qol.graph.45"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 45, 2579, 3014, "data", "", "", "CREATE TABLE IF NOT EXISTS GRAPH_NODE_ATTR (place_id INTEGER PRIMARY KEY, map_id INTEGER NOT NULL, node_id INTEGER NOT NULL, name TEXT, coord_x INTEGER DEFAULT -1, coord_y INTEGER DEFAULT -1, is_indoor INTEGER DEFAULT 0, has_bath INTEGER DEFAULT 0, has_kitchen INTEGER DEFAULT 0, can_rest INTEGER DEFAULT 0, can_train INTEGER DEFAULT 0, can_study INTEGER DEFAULT 0, is_entrance INTEGER DEFAULT 0)"),
        ["qol.graph.47"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 47, 3018, 3124, "data", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.graph.49"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 49, 3128, 3242, "data", "", "graph_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.portrait.41"] = new("ERB/魔改内容/qol/qol_portrait_map.ERB", "22CFA27CCCA2CFCE51BE3786833A930D41B5DE1A3BF74A6FE6966D86DD7EC4E1", 41, 2047, 2115, "portrait", "s", "", ""),
        ["qol.portrait.42"] = new("ERB/魔改内容/qol/qol_portrait_map.ERB", "22CFA27CCCA2CFCE51BE3786833A930D41B5DE1A3BF74A6FE6966D86DD7EC4E1", 42, 2117, 2345, "portrait", "", "", "CREATE TABLE IF NOT EXISTS PORTRAIT_MAP (CHARA_NO INTEGER, SET_ID INTEGER, VERSION TEXT, DIFF_TYPE TEXT, SUFFIX TEXT, ALT_SUFFIX TEXT, PRIMARY KEY (CHARA_NO, SET_ID, VERSION, DIFF_TYPE))"),
        ["qol.card.49"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 49, 2691, 2748, "card", "s", "", ""),
        ["qol.card.53"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 53, 3090, 3192, "card", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)"),
        ["qol.card.54"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 54, 3194, 3303, "card", "", "card_schema_version", "SELECT value FROM _meta WHERE key = @0"),
        ["qol.fish.105"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 105, 7046, 7117, "data", "", "", "DROP TABLE IF EXISTS QOL_FISH_DB"),
        ["qol.fish.107"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 107, 7515, 7658, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('fish_schema_version', @0)"),
        ["qol.fish.152"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 152, 9830, 9885, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.fish.430"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 430, 34965, 35093, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('fish_data_version', @0)"),
        ["qol.fish.431"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 431, 35095, 35139, "data", "", "", "COMMIT"),
        ["qol.fish.432"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 432, 35141, 35185, "data", "", "", "VACUUM"),
        ["qol.fish.445"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 445, 35504, 35624, "data", "s", "", "SELECT COUNT(*) FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.458"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 458, 35926, 36042, "data", "s", "", "SELECT name FROM QOL_FISH_DB WHERE fish_id = @0", "text"),
        ["qol.fish.477"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 477, 36642, 36760, "data", "s", "", "SELECT size_mode FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.478"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 478, 36762, 36874, "data", "s", "", "SELECT size_a FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.479"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 479, 36876, 36988, "data", "s", "", "SELECT size_b FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.499"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 499, 37429, 37541, "data", "s", "", "SELECT tier FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.512"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 512, 37906, 38023, "data", "s", "", "SELECT spots FROM QOL_FISH_DB WHERE fish_id = @0", "text"),
        ["qol.fish.529"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 529, 38481, 38599, "data", "s", "", "SELECT spots FROM QOL_FISH_DB WHERE fish_id = @0", "text"),
        ["qol.fish.552"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 552, 39221, 39341, "data", "s", "", "SELECT season_mode FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.553"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 553, 39343, 39457, "data", "s", "", "SELECT season_a FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.554"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 554, 39459, 39573, "data", "s", "", "SELECT season_b FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.600"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 600, 40543, 40658, "data", "s", "", "SELECT item_id FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.615"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 615, 41153, 41269, "data", "s", "", "SELECT desc FROM QOL_FISH_DB WHERE fish_id = @0", "text"),
        ["qol.fish.629"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 629, 41626, 41743, "data", "s", "", "SELECT desc_mode FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.642"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 642, 42141, 42262, "data", "s", "", "SELECT desc_diff FROM QOL_FISH_DB WHERE fish_id = @0", "text"),
        ["qol.fish.787"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 787, 46824, 46944, "data", "s", "", "SELECT season_mode FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.788"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 788, 46946, 47060, "data", "s", "", "SELECT season_a FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.fish.789"] = new("ERB/魔改内容/qol/qol_fish.ERB", "5D383C341FE96F5447D750B3CB213B681D513C1F4964011462F66C7CF3704634", 789, 47062, 47176, "data", "s", "", "SELECT season_b FROM QOL_FISH_DB WHERE fish_id = @0", "long"),
        ["qol.item.112"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 112, 6562, 6617, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.item.119"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 119, 7125, 7255, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('item_schema_version', @0)"),
        ["qol.item.120"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 120, 7257, 7301, "data", "", "", "COMMIT"),
        ["qol.item.121"] = new("ERB/魔改内容/qol/qol_item.ERB", "168F72077251531F332B3A46A6157092BC8AD260F4579A0D0B2CB5595835F6B8", 121, 7303, 7347, "data", "", "", "VACUUM"),
        ["qol.wood.120"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 120, 6641, 6696, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.wood.130"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 130, 6990, 7120, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('wood_schema_version', @0)"),
        ["qol.wood.131"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 131, 7122, 7166, "data", "", "", "COMMIT"),
        ["qol.wood.132"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 132, 7168, 7212, "data", "", "", "VACUUM"),
        ["qol.wood.145"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 145, 7630, 7750, "data", "s", "", "SELECT COUNT(*) FROM QOL_WOOD_DB WHERE wood_id = @0", "long"),
        ["qol.wood.157"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 157, 8089, 8205, "data", "s", "", "SELECT name FROM QOL_WOOD_DB WHERE wood_id = @0", "text"),
        ["qol.wood.170"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 170, 8575, 8692, "data", "s", "", "SELECT value_log FROM QOL_WOOD_DB WHERE wood_id = @0", "long"),
        ["qol.wood.182"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 182, 9052, 9171, "data", "s", "", "SELECT value_plank FROM QOL_WOOD_DB WHERE wood_id = @0", "long"),
        ["qol.wood.194"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 194, 9516, 9630, "data", "s", "", "SELECT effort FROM QOL_WOOD_DB WHERE wood_id = @0", "long"),
        ["qol.wood.206"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 206, 9976, 10091, "data", "s", "", "SELECT item_id FROM QOL_WOOD_DB WHERE wood_id = @0", "long"),
        ["qol.wood.218"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 218, 10438, 10556, "data", "s", "", "SELECT intro1 FROM QOL_WOOD_DB WHERE wood_id = @0", "text"),
        ["qol.wood.231"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 231, 10919, 11037, "data", "s", "", "SELECT intro2 FROM QOL_WOOD_DB WHERE wood_id = @0", "text"),
        ["qol.wood.244"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 244, 11395, 11512, "data", "s", "", "SELECT tribe FROM QOL_WOOD_DB WHERE wood_id = @0", "text"),
        ["qol.wood.264"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 264, 12303, 12475, "data", "s", "", "SELECT name, value_log, value_plank, effort, item_id, intro1, intro2, tribe FROM QOL_WOOD_DB WHERE wood_id = @0", "open", "wood264", -1),
        ["qol.wood.265"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 265, 12477, 12503, "data", "i", "", "", "next", "wood264", -1),
        ["qol.wood.266"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 266, 12505, 12562, "data", "i", "", "", "columnText", "wood264", 1),
        ["qol.wood.267"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 267, 12564, 12628, "data", "i", "", "", "columnLong", "wood264", 2),
        ["qol.wood.268"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 268, 12630, 12698, "data", "i", "", "", "columnLong", "wood264", 3),
        ["qol.wood.269"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 269, 12700, 12758, "data", "i", "", "", "columnLong", "wood264", 4),
        ["qol.wood.270"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 270, 12760, 12817, "data", "i", "", "", "columnLong", "wood264", 5),
        ["qol.wood.271"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 271, 12819, 12880, "data", "i", "", "", "columnText", "wood264", 6),
        ["qol.wood.272"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 272, 12882, 12943, "data", "i", "", "", "columnText", "wood264", 7),
        ["qol.wood.273"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 273, 12945, 13004, "data", "i", "", "", "columnText", "wood264", 8),
        ["qol.wood.275"] = new("ERB/魔改内容/qol/qol_wood.ERB", "0F5F267C10C48648CD3F44C9A1D7A9F5B4F7B18DA598E6324B89689C7D80282C", 275, 13013, 13036, "data", "i", "", "", "close", "wood264", -1),
        ["qol.mushi.134"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 134, 8071, 8126, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.mushi.146"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 146, 8586, 8690, "data", "", "", "UPDATE QOL_MUSHI_DB SET has_dynamic = 1 WHERE mushi_id IN (3, 71)"),
        ["qol.mushi.147"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 147, 8692, 8823, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('mushi_schema_version', @0)"),
        ["qol.mushi.148"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 148, 8825, 8869, "data", "", "", "COMMIT"),
        ["qol.mushi.149"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 149, 8871, 8915, "data", "", "", "VACUUM"),
        ["qol.mushi.162"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 162, 9370, 9496, "data", "s", "", "SELECT COUNT(*) FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.176"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 176, 10000, 10122, "data", "s", "", "SELECT name FROM QOL_MUSHI_DB WHERE mushi_id = @0", "text"),
        ["qol.mushi.184"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 184, 10320, 10438, "data", "s", "", "SELECT rare FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.191"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 191, 10621, 10744, "data", "s", "", "SELECT tribe FROM QOL_MUSHI_DB WHERE mushi_id = @0", "text"),
        ["qol.mushi.199"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 199, 10946, 11068, "data", "s", "", "SELECT type FROM QOL_MUSHI_DB WHERE mushi_id = @0", "text"),
        ["qol.mushi.207"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 207, 11287, 11406, "data", "s", "", "SELECT field FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.214"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 214, 11606, 11724, "data", "s", "", "SELECT area FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.221"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 221, 11913, 12036, "data", "s", "", "SELECT favos FROM QOL_MUSHI_DB WHERE mushi_id = @0", "text"),
        ["qol.mushi.229"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 229, 12237, 12355, "data", "s", "", "SELECT size FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.236"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 236, 12530, 12646, "data", "s", "", "SELECT hp FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.243"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 243, 12831, 12948, "data", "s", "", "SELECT atk FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.250"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 250, 13130, 13247, "data", "s", "", "SELECT spd FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.257"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 257, 13424, 13545, "data", "s", "", "SELECT skl FROM QOL_MUSHI_DB WHERE mushi_id = @0", "text"),
        ["qol.mushi.265"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 265, 13768, 13898, "data", "s", "", "SELECT has_dynamic FROM QOL_MUSHI_DB WHERE mushi_id = @0", "long"),
        ["qol.mushi.394"] = new("ERB/魔改内容/qol/qol_mushi.ERB", "4943DF21C2EFB36C8C54F6B962C04EAA67AE113E59F3ED5984475DE323FECAF2", 394, 20270, 20398, "data", "s", "", "SELECT gettable FROM QOL_MUSHI_DB WHERE mushi_id = @0", "text"),
        ["qol.pharma.113"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 113, 7119, 7298, "data", "ii", "", "INSERT INTO QOL_ITEM_META (item_id, rank) VALUES (@0, @1) ON CONFLICT(item_id) DO UPDATE SET rank = excluded.rank"),
        ["qol.pharma.169"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 169, 10183, 10503, "data", "isii", "", "INSERT INTO QOL_ITEM_META (item_id, cond_type, cond_chara_id, cond_req_val) VALUES (@0, @1, @2, @3) ON CONFLICT(item_id) DO UPDATE SET cond_type = excluded.cond_type, cond_chara_id = excluded.cond_chara_id, cond_req_val = excluded.cond_req_val"),
        ["qol.pharma.196"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 196, 11573, 11814, "data", "iisiiii", "", "INSERT OR REPLACE INTO QOL_CRAFT_RECIPE (product_id, recipe_num, ingredients, amount, water, lot, is_custom) VALUES (@0, @1, @2, @3, @4, @5, @6)"),
        ["qol.pharma.208"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 208, 12328, 12383, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.pharma.212"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 212, 12477, 12609, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('pharma_schema_version', @0)"),
        ["qol.pharma.213"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 213, 12611, 12655, "data", "", "", "COMMIT"),
        ["qol.pharma.214"] = new("ERB/魔改内容/qol/qol_PHARMACY.ERB", "BFDB0A05F66EDE5D2D10B75A5E0667BEB194CD63AC6A3FB4DA24AE2A9382DDEE", 214, 12657, 12701, "data", "", "", "VACUUM"),
        ["qol.dish.160"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 160, 9283, 9338, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.dish.161"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 161, 9340, 9401, "data", "", "", "DELETE FROM QOL_DISH_DB"),
        ["qol.dish.181"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 181, 9905, 10240, "data", "iiiiiiiiiiii", "", "UPDATE QOL_DISH_DB SET has_dynamic = 1 WHERE dish_id IN (@0, @1, @2, @3, @4, @5, @6, @7, @8, @9, @10, @11)"),
        ["qol.dish.182"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 182, 10242, 10353, "data", "i", "", "UPDATE QOL_DISH_DB SET has_dynamic = 1 WHERE dish_id = @0"),
        ["qol.dish.183"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 183, 10355, 10690, "data", "iiiiii", "", "UPDATE QOL_DISH_DB SET has_dynamic = 1 WHERE (owner_no = @0 AND slot = 1) OR (owner_no = @1 AND slot = 1) OR (owner_no = @2 AND slot = 1) OR (owner_no = @3 AND slot = 1) OR (owner_no = @4 AND slot = 1) OR (owner_no = @5 AND slot = 1)"),
        ["qol.dish.184"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 184, 10692, 10819, "data", "i", "", "UPDATE QOL_DISH_DB SET supply_cond = '恋慕' WHERE owner_no = @0 AND slot = 2"),
        ["qol.dish.185"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 185, 10821, 10972, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('dish_schema_version', @0)"),
        ["qol.dish.186"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 186, 10974, 11018, "data", "", "", "COMMIT"),
        ["qol.dish.187"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 187, 11020, 11064, "data", "", "", "VACUUM"),
        ["qol.dish.260"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 260, 13955, 14078, "data", "s", "", "SELECT COUNT(*) FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.272"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 272, 14442, 14566, "data", "s", "", "SELECT dish_name FROM QOL_DISH_DB WHERE dish_id = @0", "text"),
        ["qol.dish.285"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 285, 14964, 15089, "data", "s", "", "SELECT dish_taste FROM QOL_DISH_DB WHERE dish_id = @0", "text"),
        ["qol.dish.298"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 298, 15472, 15599, "data", "s", "", "SELECT dish_comment FROM QOL_DISH_DB WHERE dish_id = @0", "text"),
        ["qol.dish.311"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 311, 15979, 16103, "data", "s", "", "SELECT typecheck FROM QOL_DISH_DB WHERE dish_id = @0", "text"),
        ["qol.dish.324"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 324, 16474, 16594, "data", "s", "", "SELECT dish_time FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.336"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 336, 16955, 17079, "data", "s", "", "SELECT dish_maxlimit FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.348"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 348, 17447, 17566, "data", "s", "", "SELECT skill_lv FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.360"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 360, 17960, 18087, "data", "s", "", "SELECT has_dynamic FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.375"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 375, 18666, 18790, "data", "s", "", "SELECT dish_ing FROM QOL_DISH_DB WHERE dish_id = @0", "text"),
        ["qol.dish.548"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 548, 25265, 25377, "data", "", "", "SELECT value FROM _meta WHERE key = 'dish_semantic_cols'", "text"),
        ["qol.dish.551"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 551, 25407, 25506, "data", "", "", "ALTER TABLE QOL_DISH_DB ADD COLUMN owner_no INTEGER DEFAULT 0"),
        ["qol.dish.552"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 552, 25508, 25603, "data", "", "", "ALTER TABLE QOL_DISH_DB ADD COLUMN slot INTEGER DEFAULT 0"),
        ["qol.dish.553"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 553, 25605, 25705, "data", "", "", "ALTER TABLE QOL_DISH_DB ADD COLUMN supply_cond TEXT DEFAULT ''"),
        ["qol.dish.554"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 554, 25707, 25814, "data", "", "", "ALTER TABLE QOL_DISH_DB ADD COLUMN teach_difficulty INTEGER DEFAULT 0"),
        ["qol.dish.555"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 555, 25816, 25964, "data", "", "", "UPDATE QOL_DISH_DB SET owner_no = dish_id - 400, slot = 1 WHERE dish_id >= 401 AND owner_no = 0"),
        ["qol.dish.556"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 556, 25966, 26108, "data", "", "", "CREATE UNIQUE INDEX IF NOT EXISTS idx_dish_owner_slot ON QOL_DISH_DB (owner_no, slot) WHERE owner_no > 0"),
        ["qol.dish.557"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 557, 26110, 26224, "data", "", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('dish_semantic_cols', '1')"),
        ["qol.dish.569"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 569, 26712, 26835, "data", "s", "", "SELECT owner_no FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.576"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 576, 26930, 27049, "data", "s", "", "SELECT owner_no FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.583"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 583, 27143, 27258, "data", "s", "", "SELECT slot FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.dish.709"] = new("ERB/魔改内容/qol/qol_dish.ERB", "E02AC34241C629FEA0EE6FB788CAB900E68346D1602B5BAEEDA667317DE0F00D", 709, 31438, 31565, "data", "s", "", "SELECT teach_difficulty FROM QOL_DISH_DB WHERE dish_id = @0", "long"),
        ["qol.graph.68"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 68, 3817, 3872, "data", "", "", "BEGIN TRANSACTION"),
        ["qol.graph.70"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 70, 3876, 3936, "data", "", "", "DELETE FROM GRAPH_EDGE"),
        ["qol.graph.71"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 71, 3938, 4002, "data", "", "", "DELETE FROM GRAPH_DISTANCE"),
        ["qol.graph.72"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 72, 4004, 4074, "data", "", "", "DELETE FROM GRAPH_CROSS_MAP_EDGE"),
        ["qol.graph.73"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 73, 4076, 4141, "data", "", "", "DELETE FROM GRAPH_NODE_ATTR"),
        ["qol.graph.85"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 85, 4354, 4398, "data", "", "", "COMMIT"),
        ["qol.graph.87"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 87, 4402, 4541, "data", "s", "", "INSERT OR REPLACE INTO _meta (key, value) VALUES ('graph_schema_version', @0)"),
        ["qol.graph.89"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 89, 4545, 4589, "data", "", "", "VACUUM"),
        ["qol.graph.129"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 129, 6134, 6399, "data", "sssss", "", "INSERT OR REPLACE INTO GRAPH_EDGE (map_id, from_node, to_node, can_move, can_see) VALUES (@0, @1, @2, @3, @4)"),
        ["qol.graph.181"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 181, 8126, 8266, "data", "s", "", "SELECT from_node, to_node FROM GRAPH_EDGE WHERE map_id = @0 AND can_move = 1", "open", "graph181", -1),
        ["qol.graph.182"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 182, 8268, 8299, "data", "i", "", "", "next", "graph181", -1),
        ["qol.graph.183"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 183, 8301, 8350, "data", "i", "", "", "columnLong", "graph181", 0),
        ["qol.graph.184"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 184, 8352, 8398, "data", "i", "", "", "columnLong", "graph181", 1),
        ["qol.graph.193"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 193, 8618, 8643, "data", "i", "", "", "close", "graph181", -1),
        ["qol.graph.229"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 229, 9584, 9843, "data", "sssss", "", "INSERT OR REPLACE INTO GRAPH_DISTANCE (map_id, source, target, distance, previous) VALUES (@0, @1, @2, @3, @4)"),
        ["qol.graph.276"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 276, 11275, 11609, "data", "ssssss", "", "INSERT OR REPLACE INTO GRAPH_CROSS_MAP_EDGE (from_map, from_entrance, to_map, to_entrance, safe_time, danger_time) VALUES (@0, @1, @2, @3, @4, @5)"),
        ["qol.graph.320"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 320, 13096, 13915, "data", "sssssssssssss", "", "INSERT OR REPLACE INTO GRAPH_NODE_ATTR (place_id, map_id, node_id, name, coord_x, coord_y, is_indoor, has_bath, has_kitchen, can_rest, can_train, can_study, is_entrance) VALUES (@0, @1, @2, @3, @4, @5, @6, @7, @8, @9, @10, @11, @12)"),
        ["qol.graph.417"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 417, 17459, 17584, "data", "s", "", "SELECT COUNT(*) FROM GRAPH_EDGE WHERE map_id = @0", "long"),
        ["qol.graph.421"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 421, 17631, 17761, "data", "s", "", "SELECT COUNT(*) FROM GRAPH_NODE_ATTR WHERE map_id = @0", "long"),
        ["qol.graph.430"] = new("ERB/魔改内容/qol/qol_graph_init.ERB", "D4596A29A017F9B68AB4CEFA6EE6A4E53782683CADEAE351070C52F239130426", 430, 17927, 18099, "data", "ss", "", "SELECT COUNT(*) FROM GRAPH_CROSS_MAP_EDGE WHERE from_map = @0 AND to_map = @1", "long"),
        ["qol.card.80"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 80, 4054, 4193, "card", "", "", "SELECT effect_id, func_name, trigger_mask, priority FROM QOL_CARD_EFFECT_DB ORDER BY effect_id", "open", "card80", -1),
        ["qol.card.81"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 81, 4195, 4226, "card", "i", "", "", "next", "card80", -1),
        ["qol.card.82"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 82, 4228, 4268, "card", "i", "", "", "columnLong", "card80", 0),
        ["qol.card.84"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 84, 4314, 4376, "card", "i", "", "", "columnText", "card80", 1),
        ["qol.card.85"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 85, 4378, 4436, "card", "i", "", "", "columnLong", "card80", 2),
        ["qol.card.86"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 86, 4438, 4500, "card", "i", "", "", "columnLong", "card80", 3),
        ["qol.card.89"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 89, 4516, 4541, "card", "i", "", "", "close", "card80", -1),
        ["qol.card.105"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 105, 5077, 5167, "card", "", "", "SELECT card_no FROM QOL_CARD_DB ORDER BY name", "open", "card105", -1),
        ["qol.card.107"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 107, 5181, 5212, "card", "i", "", "", "next", "card105", -1),
        ["qol.card.108"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 108, 5214, 5254, "card", "i", "", "", "columnLong", "card105", 0),
        ["qol.card.114"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 114, 5355, 5380, "card", "i", "", "", "close", "card105", -1),
        ["qol.csv.247"] = new("ERB/魔改内容/TRANSLATION/CSV.ERB", "8C237EA07DBC8AA82EBF787C0409288B79DA1FDD214D1ED3F41CA5CBFCE9AB7A", 247, 6905, 7009, "TR_DB", "s", "", "SELECT v FROM CSV_MAP WHERE k = @0", "text"),
        ["qol.img.35"] = new("ERB/魔改内容/qol/qol_tachie.ERB", "02D22B158F1891F00292226A292BBD2B02C8F3A358AD1339ABB4ADEDA6D2CD10", 35, 1660, 1722, "img", "s", "", ""),
        ["qol.card.159"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 159, 6847, 6904, "card", "s", "", "", "write", "", -1),
        ["qol.card.163"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 163, 7205, 7307, "card", "", "", "CREATE TABLE IF NOT EXISTS _meta (key TEXT PRIMARY KEY, value TEXT)", "write", "", -1),
        ["qol.card.164"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 164, 7309, 7418, "card", "", "", "SELECT value FROM _meta WHERE key = 'card_schema_version'", "text", "", -1),
        ["qol.card.188"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 188, 7919, 8179, "card", "", "", "SELECT card_no, card_key, name_jp, name, detail_jp, detail, rarity, type_bits, stat_bonus, battle_bonus, skill_bonus, uufuu_bonus, special_effect, price_yen, price_char, implemented FROM QOL_CARD_DB ORDER BY card_no", "open", "card188", -1),
        ["qol.card.189"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 189, 8181, 8212, "card", "i", "", "", "next", "card188", -1),
        ["qol.card.190"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 190, 8214, 8254, "card", "i", "", "", "columnLong", "card188", 0),
        ["qol.card.194"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 194, 8317, 8375, "card", "i", "", "", "columnText", "card188", 1),
        ["qol.card.195"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 195, 8377, 8433, "card", "i", "", "", "columnText", "card188", 2),
        ["qol.card.196"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 196, 8435, 8488, "card", "i", "", "", "columnText", "card188", 3),
        ["qol.card.197"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 197, 8490, 8548, "card", "i", "", "", "columnText", "card188", 4),
        ["qol.card.198"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 198, 8550, 8605, "card", "i", "", "", "columnText", "card188", 5),
        ["qol.card.199"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 199, 8607, 8662, "card", "i", "", "", "columnText", "card188", 6),
        ["qol.card.200"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 200, 8664, 8719, "card", "i", "", "", "columnLong", "card188", 7),
        ["qol.card.201"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 201, 8721, 8801, "card", "i", "", "", "columnText", "card188", 8),
        ["qol.card.202"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 202, 8803, 8885, "card", "i", "", "", "columnText", "card188", 9),
        ["qol.card.203"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 203, 8887, 8969, "card", "i", "", "", "columnText", "card188", 10),
        ["qol.card.204"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 204, 8971, 9053, "card", "i", "", "", "columnText", "card188", 11),
        ["qol.card.205"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 205, 9055, 9112, "card", "i", "", "", "columnLong", "card188", 12),
        ["qol.card.206"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 206, 9114, 9168, "card", "i", "", "", "columnLong", "card188", 13),
        ["qol.card.207"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 207, 9170, 9224, "card", "i", "", "", "columnLong", "card188", 14),
        ["qol.card.208"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 208, 9226, 9284, "card", "i", "", "", "columnLong", "card188", 15),
        ["qol.card.219"] = new("ERB/魔改内容/qol/qol_card.ERB", "7376060DB4F4306EEDCB4D83B2E3EA8EC0A4BB26650C17DD09D99A09C03917A8", 219, 9532, 9557, "card", "i", "", "", "close", "card188", -1),
    };

    internal static byte MapResult(string wire, ReadOnlySpan<byte> args)
    {
        string[] parts = wire.Split('.');
        if (parts.Length is not (3 or 4) || parts[0] != "map" || parts[2].Length != args.Length) return 0;
        for (int i = 0; i < args.Length; ++i)
            if (args[i] != (parts[2][i] == 'i' ? 1 : 2)) return 0;
        if (parts.Length == 4 && (parts[1] is not ("MAP_GETKEYS" or "MAP_VALUES") || parts[2] != "si" ||
            parts[3] is not ("RESULTS" or "TSTR" or "STR" or "SAVESTR"))) return 0;
        return (parts[1], parts[2]) switch {
            ("MAP_CREATE" or "MAP_EXIST" or "MAP_RELEASE" or "MAP_CLEAR" or "MAP_SIZE", "s") => 1,
            ("MAP_HAS" or "MAP_REMOVE" or "MAP_MERGE" or "MAP_FROMXML", "ss") => 1,
            ("MAP_SET" or "MAP_REMOVEIF", "sss") or ("MAP_FROMSTRING", "ss" or "sss" or "ssss") => 1,
            ("MAP_GET", "ss") or ("MAP_TOXML", "s") or ("MAP_FINDKEY", "sss") => 2,
            ("MAP_TOSTRING", "s" or "ss" or "sss") or ("MAP_GETKEYS" or "MAP_VALUES", "s" or "si") => 2,
            _ => 0
        };
    }

    internal static bool NativeTableSignature(string wire, ReadOnlySpan<byte> parameters, byte result)
    {
        if (wire == "host.dt_ids") return parameters is [2, 2, 2] && result == 2;
        string[] parts = wire.Split('.');
        if (parts.Length != 3 || parts[0] != "dt" || result == 0 || parts[2].Length != parameters.Length ||
            NativeTableShape(parts[1], parts[2]) != result) return false;
        for (int i = 0; i < parameters.Length; i++)
            if (parameters[i] != (parts[2][i] == 'i' ? 1 : 2)) return false;
        return true;
    }

    internal const string ErhColumnSum = "query.SUMCARRAY.初期貞操.0";

    // Closed scalar surface. Only non-primary overloads carry a type suffix;
    // the suffix must agree with the independently decoded argument vector.
    internal static byte PureResult(string wire, ReadOnlySpan<byte> args)
    {
        if (args is [2] && wire.StartsWith("keyword.", StringComparison.Ordinal))
            return wire[8..] is "ITEM" or "FLAG" or "EQUIP" or "TALENT" or "CFLAG" or "BASE" or "MAXBASE" or "TCVAR" or "ABL" ? (byte)1 : (byte)0;
        if (args is [2] && wire.StartsWith("getnum.", StringComparison.Ordinal))
            return wire[7..] is "TALENT" or "ABL" or "EXP" or "PALAM" or "MARK" or "BASE" or "EQUIP" or "TEQUIP"
                or "FLAG" or "TFLAG" or "CFLAG" or "TCVAR" or "SOURCE" or "EX" or "STAIN" or "CSTR" or "ITEM" or "TRAINNAME"
                or "DAY" or "JUEL" ? (byte)1 : (byte)0;
        if (wire.StartsWith("fp.", StringComparison.Ordinal) || wire.StartsWith("ft.", StringComparison.Ordinal))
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
            if (wire == ErhColumnSum) return args is [1, 1] ? (byte)1 : (byte)0;
            string[] p = wire.Split('.');
            if (p.Length != 4 || p[3] is not ("0" or "1" or "2" or "3")) return 0;
            string bank = p[2];
            bool textVector = CsvNameBank(bank) || bank == "RESULTS";
            if (p[3] == "3" && (!textVector || p[1] is not ("FINDELEMENT" or "FINDLASTELEMENT"))) return 0;
            bool vector = bank is "ITEM" or "TARGET" or "FLAG" or "TFLAG" or "GLOBAL" or "RESULT" or "UP" or "DOWN";
            bool column = ReadArity(bank) == 2 && !Layout(bank, out _) && !TextBank(bank);
            if (p[1] == "VARSIZE" && p[3] == "0" && args.IsEmpty &&
                (vector || column || textVector || bank is "STR" or "TSTR" or "SAVESTR")) return 1;
            bool text = bank is "NAME" or "CALLNAME" or "NICKNAME" or "MASTERNAME" or "CSTR";
            bool valid = p[1] switch {
                "CMATCH" or "FINDCHARA" => column || text || bank == "NO",
                "SUMCARRAY" or "MAXCARRAY" or "INRANGEARRAY" or "INRANGECARRAY" => column,
                "SUMARRAY" => vector || column,
                "MATCH" or "FINDELEMENT" => vector || column || textVector,
                "FINDLASTELEMENT" => textVector,
                _ => false
            };
            int values = p[1] switch
            {
                "SUMARRAY" or "SUMCARRAY" or "MAXCARRAY" => 0,
                "INRANGEARRAY" or "INRANGECARRAY" => 2,
                _ => 1
            };
            int size = p[3][0] - '0' + ReadArity(bank) + values;
            if (!valid || args.Length != size) return 0;
            for (int i = 0; i < size; i++)
                if (args[i] != ((text || textVector) && i == size - 1 ? 2 : 1)) return 0;
            return 1;
        }
        if (wire == "format.integer" && args is [1, 1, 1]) return 2;
        if (wire == "format.text" && args is [2, 1, 1]) return 2;
        if (wire == "VARSIZE" && args is [2] || wire == "VARSIZE.si" && args is [2, 1]) return 1;
        if (wire == "debug.enabled" && args.IsEmpty) return 1;
        if (wire is ("tr.csv" or "tr.taste") && args is [2]) return 2;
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
                "ENCODETOUNI" or "HTML_STRINGLEN" or "EXISTFUNCTION" when args is [2, 1] => 1,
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
            "GETCONFIG" or "EXISTSOUND" or "EXISTFUNCTION" or "EXISTVAR" or "GETVAR" when args is [2] => 1,
            "GETCONFIGS" or "GETVARS" when args is [2] => 2,
            "GETFONT" or "CURRENTALIGN" or "MOUSEB" when args.IsEmpty => 2,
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

    internal static bool BulkBank(string bank, out bool row, out bool text, string action = "")
    {
        if (Writable(bank))
        {
            row = ReadArity(bank) == 2;
            text = TextBank(bank);
            return bank != "MASTERNAME";
        }
        row = text = false;
        if (bank == "NEW_SAVE_MARK" || bank == "CHILDNAME" && action != "set0" ||
            ReadOnlyState.ContainsKey(bank) && !(bank == "M_CFLAG" && action == "column0") ||
            !Erh.TryGetValue(bank, out var field) || field.Lengths.Length != 1) return false;
        row = field.Character;
        text = field.Text;
        return true;
    }

    internal static bool BulkShape(string[] parts, ReadOnlySpan<byte> args, out int result, out int scope)
    {
        result = 0;
        scope = 4;
        if (parts.Length is not (3 or 4) || parts[0] != "bulk" ||
            !BulkBank(parts[2], out bool row, out bool text, parts[1])) return false;
        string action = parts[1];
        if (parts.Length == 4)
            return !row && args.IsEmpty && BulkBank(parts[3], out bool otherRow, out bool otherText) && !otherRow &&
                (action == "copy" && text == otherText || action == "msort" && !text);
        if (row) scope = 2;
        int count = row ? 2 : 0;
        bool value = false;
        switch (action)
        {
            case "remove": count += 2; break;
            case "column0" or "column1" or "column2" when row:
                count = 1 + action[^1] - '0'; value = true; break;
            case "set0" or "set1" or "set2" or "shift0" or "shift1" or "shift2":
                count += action[^1] - '0' + (action.StartsWith("shift", StringComparison.Ordinal) ? 1 : 0);
                value = true; break;
            case "asc1" or "asc2" or "desc1" or "desc2": count += action[^1] - '0'; break;
            default:
                if (action.Length < 2 || action[^1] is < '0' or > '2') return false;
                value = action[..^1] is "MATCH" or "FINDELEMENT" or "FINDLASTELEMENT";
                if (!value && (text || action[..^1] is not ("SUMARRAY" or "MINARRAY" or "MAXARRAY"))) return false;
                count += action[^1] - '0';
                result = scope = 1;
                break;
        }
        if (args.Length != count + (value ? 1 : 0)) return false;
        for (int i = 0; i < count; ++i) if (args[i] != 1) return false;
        return !value || args[^1] == (text ? 2 : 1);
    }

    // RandMethod reads both bounds before checking them. Neither an invalid
    // interval nor a difference wider than Int64 may advance the game RNG.
    internal static ServiceResult RandomRange(ReadOnlySpan<Value> bounds, Func<long, long> draw)
    {
        if (bounds is not [{ Kind: 1 }, { Kind: 1 }]) return new(1, default, "CAPABILITY_DENIED");
        long low = bounds[0].Scalar, high = bounds[1].Scalar;
        long width = unchecked(high - low);
        if (high <= low || width <= 0) return new(2, default, "HOST_FAULT");
        return new(0, Value.I64(low + draw(width)), "OK");
    }

    internal static bool Authorize(Binding b, string name, Signature sig)
    {
        if (b.Owner != 0 || sig.Id != b.SignatureId || sig.Role != 8) return false;
        if (name.StartsWith("bulk.", StringComparison.Ordinal))
            return b.Limit == 0 && BulkShape(name.Split('.'), sig.Parameters.AsSpan(), out int result, out int scope)
                && b.Scope == scope && sig.Result == result && (result == 0
                    ? b is { Mode: 3, Permission: 2 } : b is { Mode: 4, Permission: 4 });
        bool wide = name.StartsWith("wide.", StringComparison.Ordinal);
        if (wide || name.StartsWith("frame.", StringComparison.Ordinal))
        {
            // The endpoint never accepts a function name, address or owner.
            var parts = name.Split('.');
            if (parts.Length != 4 || parts[1] is not ("s" or "d") || parts[2] is not ("s" or "i") ||
                b.Mode != (parts[1] == "s" ? 3 : 2) || b.Scope != 1 ||
                (wide ? parts[1] != "d" || parts[2] != "i" || b.Limit != 2048 || b.Permission != 2 ||
                        parts[3] is "lend" or "bind" or "preinc" or "predec" or "postinc" or "postdec"
                      : b.Limit is not (512 or 1000))) return false;
            bool read = wide || b.Permission == 1;
            int kind = parts[2] == "s" ? 2 : 1;
            if (parts[3] == "get") return read && sig.Result == kind && sig.Parameters is [1, 1, 1];
            if (parts[3] is "qolexists" or "qolvalue")
                return !wide && b.Limit == 1000 && read && kind == 2 && sig.Result == 1 && sig.Parameters is [1, 1, 1];
            if (parts[3] == "msort")
                return !wide && b is { Permission: 2, Limit: 1000 } && sig.Result == 1 && sig.Parameters is [1, 1, 1];
            if (parts[3] == "qolsort")
                return !wide && b is { Mode: 2, Permission: 2, Limit: 1000 } && kind == 1 &&
                    sig.Result == 1 && sig.Parameters is [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
            if (parts[3] == "offset") return b.Limit is 1000 or 2048 && kind == 1 && read &&
                sig.Result == 1 && sig.Parameters is [1, 1, 1, 1, 1];
            if (parts[3] == "range")
                return read && sig.Result == 1 && sig.Parameters is [1, 1, 1, 1, 1, 1];
            if (parts[3] is "join" or "joinrest")
                return !wide && read && sig.Result == 2 && (parts[3] == "join"
                    ? sig.Parameters is [1, 1, 2, 1, 1] : sig.Parameters is [1, 1, 2, 1]);
            if (parts[3] is "match" or "find" or "last")
                return read && sig.Result == 1 && sig.Parameters is [1, 1, 1, var needle] && needle == kind;
            if (parts[3] is "preinc" or "predec")
                return b.Mode == 3 && kind == 1 && b.Permission == 2 && sig.Result == 1 && sig.Parameters is [1, 1, 1];
            if (parts[3] is "postinc" or "postdec")
                return kind == 1 && b.Permission == 2 && sig.Result == 1 && sig.Parameters is [1, 1, 1];
            if (parts[3] == "html") return kind == 2 && b.Permission == 2 && sig.Result == 1 && sig.Parameters is [1, 1, 2];
            if (parts[3] == "captures")
                return kind == 2 && b is { Mode: 3, Permission: 2, Limit: 1000 } && sig.Result == 1 &&
                    sig.Parameters is [1, 1, 1, 2, 2];
            if (b.Permission != 2 || sig.Result != 0) return false;
            return parts[3] switch
            {
                "set" or "seed" => sig.Parameters is [1, 1, 1, var element] && element == kind,
                "lend" => b.Limit == 1000 && sig.Parameters is [1, 1, 1, 1],
                "bind" => b.Mode == 2 && b.Limit == 1000 && sig.Parameters is [1, 1, 1, 1],
                "remove" => sig.Parameters is [1, 1, 1, 1],
                "sort" => b.Limit == 1000 && sig.Parameters is [1, 1, 1, 1, 1],
                "sortrest" => b.Limit == 1000 && sig.Parameters is [1, 1, 1, 1],
                "fill" => sig.Parameters is [1, 1, 1, 1, var fill] && fill == kind,
                "split" => kind == 2 && sig.Parameters is [1, 1, 2, 2],
                _ => false
            };
        }
        if (b.Limit != 0) return false;
        if (name is "write.erh.NEW_SAVE_MARK" or "write.NO") return false;
        if (name.StartsWith("system.", StringComparison.Ordinal))
            return b is { Mode: 4, Scope: 1, Permission: 4 } && (name switch
            {
                "system.chkdata" => sig.Result == 1 && sig.Parameters is [1],
                "system.check-save" or "system.add-character" or "system.delete-character" =>
                    sig.Result == 0 && sig.Parameters is [1],
                "system.save-live" => sig.Result == 0 && sig.Parameters is [1, 2],
                "system.save-global" or "system.title-globals" or "system.add-void-character" or "system.disable-input-macro" or
                    "system.enable-input-macro" => sig.Result == 0 && sig.Parameters.IsEmpty,
                "system.copy-character" or "system.save-mark" or "system.character-no" =>
                    sig.Result == 0 && sig.Parameters is [1, 1],
                _ => false
            });
        if (name.StartsWith("host.ifrand.", StringComparison.Ordinal))
        {
            int count = sig.Parameters.Length - 1;
            // Wire capacity is 30. The mounted 4.981 implementation rejects
            // more than the 20 declared CONDITION slots before drawing.
            return b is { Mode: 4, Scope: 1, Permission: 4 } && count is >= 1 and <= 30 &&
                name == "host.ifrand." + count.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                sig.Result == 1 && sig.Parameters[0] == 2 && !sig.Parameters.AsSpan()[1..].ContainsAnyExcept((byte)1);
        }
        bool erhWrite = name.StartsWith("write.erh.", StringComparison.Ordinal);
        if (erhWrite || name.StartsWith("erh.", StringComparison.Ordinal))
        {
            if (!Erh.TryGetValue(name[(erhWrite ? 10 : 4)..], out var field) ||
                !field.Matches(sig.Parameters.Length, erhWrite)) return false;
            for (int i = 0; i < field.Axes; ++i) if (sig.Parameters[i] != 1) return false;
            int type = field.Text ? 2 : 1;
            return erhWrite
                ? b is { Mode: 3, Permission: 2 } && b.Scope == (field.Character ? 2 : 4) &&
                    sig.Result == 0 && sig.Parameters[^1] == type
                : b is { Mode: 1, Permission: 1, Scope: 1 } && sig.Result == type;
        }
        if (name == "host.split_count")
            return b is { Mode: 4, Scope: 1, Permission: 4 } && sig.Parameters is [2, 2, 1] && sig.Result == 1;
        if (name.StartsWith("fill.", StringComparison.Ordinal))
        {
            if (b is not { Mode: 3, Permission: 2, Scope: 4 } || sig.Result != 0 || name.Length < 8 ||
                name[5] is < '0' or > '2' || name[6] != '.') return false;
            string bank = name[7..];
            int bounds = name[5] - '0';
            if (bank.StartsWith("erh.", StringComparison.Ordinal))
                return bounds == 0 && Erh.TryGetValue(bank[4..], out var matrix) && !matrix.Character &&
                    matrix.Lengths.Length is 2 or 3 && sig.Parameters.Length == 1 &&
                    sig.Parameters[0] == (matrix.Text ? 2 : 1);
            return Writable(bank) && ReadArity(bank) == 1 && bank != "MASTERNAME" &&
                sig.Parameters.Length == bounds + 1 && sig.Parameters[^1] == (TextBank(bank) ? 2 : 1) &&
                (bounds == 0 || sig.Parameters[0] == 1) && (bounds < 2 || sig.Parameters[1] == 1);
        }
        if (b is { Mode: 3, Permission: 2 } && name.StartsWith("write.", StringComparison.Ordinal))
        {
            string bank = name[6..];
            if (bank == "WINDOW_TITLE")
                return b.Scope == 4 && sig.Result == 0 && sig.Parameters is [2];
            int axes = ReadArity(bank);
            return CellWritable(bank) && b.Scope == (axes == 2 || bank == "MASTERNAME" ? 2 : 4) && sig.Result == 0 &&
                sig.Parameters.Length == axes + 1 && sig.Parameters[0] == 1 && (axes == 1 || sig.Parameters[1] == 1) &&
                sig.Parameters[axes] == (TextBank(bank) ? 2 : 1);
        }
        if (b.Scope != 1) return false;
        if (name == "host.key_triggered")
            return b is { Mode: 4, Permission: 4 } && sig.Parameters is [1] && sig.Result == 0;
        if (b is { Mode: 5, Permission: 4 })
            return PackageSession.IsDispatch(name) ? CoreProgram.DispatchSignature(name, sig)
                : name is TimedSites.Integer or TimedSites.Text ? TimedSites.Matches(name, sig)
                : Operation(name) != 0 && sig.Parameters.IsEmpty && sig.Result == 0;
        if (b is { Mode: 3, Permission: 2 })
            return name == "kojo.com-result" && sig.Parameters is [1] && sig.Result == 0;
        if (name.StartsWith("gfx.", StringComparison.Ordinal))
            return b is { Mode: 6, Permission: 4 } && sig.Result == 0 && GraphicsMethod(name, sig.Parameters.AsSpan()) != null;
        if (name is "aa.show" or "aa.play" or "aa.close")
            return b is { Mode: 6, Permission: 4 } && sig.Result == 0 &&
                (name == "aa.close" ? sig.Parameters.IsEmpty : sig.Parameters is [2]);
        if (name.StartsWith("audio.", StringComparison.Ordinal))
            return b is { Mode: 6, Permission: 4 } && sig.Result == 0 && (name switch
            {
                "audio.playsound" or "audio.playbgm" => sig.Parameters is [2],
                "audio.stopsound" or "audio.stopbgm" => sig.Parameters.IsEmpty,
                "audio.setsoundvolume" or "audio.setbgmvolume" => sig.Parameters is [1],
                _ => false
            });
        if (name == "literal-bar") return b is { Mode: 6, Permission: 4 } && sig.Parameters is [2] && sig.Result == 0;
        if (b is { Mode: 4, Permission: 4 } && Qol.TryGetValue(name, out var site))
            return sig.Result == site.Result && site.Accepts(sig.Parameters.AsSpan());
        if (b is { Mode: 4, Permission: 4 } && sig.Result == 0 && name.StartsWith("host.tr_", StringComparison.Ordinal))
            return name switch
            {
                "host.tr_connect" => sig.Parameters.IsEmpty,
                "host.tr_csv.xml" => sig.Parameters is [2, 2],
                "host.tr_taste.xml" => sig.Parameters is [2],
                _ => false
            };
        if (b.Permission == 4 && sig.Parameters.IsEmpty && sig.Result == 0)
            return (b.Mode, name) is (4, "get-time" or "host.clear_memory" or "host.stop_bgm" or "host.stop_sound" or "host.call_missing")
                or (6, "text-bgc-off" or "style.default" or "reset-foreground" or "separator-line" or "host.wait_no_focus"
                    or "host.wait_expiry_only" or "host.wait_one_text"
                    or "animation-await" or "add-bold" or "add-italic" or "force-wait" or "wait-any-key" or "debug-clear");
        if (b is { Mode: 4, Permission: 4 } && name.StartsWith("map.", StringComparison.Ordinal))
            return sig.Result != 0 && MapResult(name, sig.Parameters.AsSpan()) == sig.Result;
        if (b is { Mode: 4, Permission: 4 } && (name == "host.dt_ids" || name.StartsWith("dt.", StringComparison.Ordinal)))
            return NativeTableSignature(name, sig.Parameters.AsSpan(), sig.Result);
        if (b is { Mode: 4, Permission: 4 } && sig.Parameters.Length is >= 2 and <= 256 &&
            name == "host.return." + sig.Parameters.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            foreach (var type in sig.Parameters) if (type != 1) return false;
            return sig.Result == 1;
        }
        if (b is { Mode: 4, Permission: 4 })
            return name switch {
                "skip-display" => sig.Parameters is [1] && sig.Result == 0,
                "host.pattern" => sig.Parameters is [2] && sig.Result == 0,
                "host.gcreated" or "host.bitmap_cache" => sig.Parameters is [1] && sig.Result == 1,
                "host.bgi" => sig.Parameters is [1, 2] && sig.Result == 1,
                "host.xml.9" or "host.xml.10" or "host.xml.15" or "host.xml.16" => sig.Parameters is [2] && sig.Result == 2,
                "host.clock.text" or "host.menu.pop" => sig.Parameters.IsEmpty && sig.Result == 2,
                "host.menu.sequence" => sig.Parameters is [2] && sig.Result == 1,
                "host.clock" or "host.clock.ms" => sig.Parameters.IsEmpty && sig.Result == 1,
                "host.times" => sig.Parameters is [1, 2] && sig.Result == 1,
                "host.firsttime" or "host.once" => sig.Parameters is [2, 1, 1] && sig.Result == 1,
                "host.throw" or "host.play_sound" => sig.Parameters is [2] && sig.Result == 0,
                "host.sound_volume" => sig.Parameters is [1] && sig.Result == 0,
                "host.regex" => sig.Parameters is [2, 2, 1] && sig.Result == 0,
                "host.regex_results" or "host.regex_photo" => sig.Parameters is [2, 2] && sig.Result == 0,
                _ => false
            };
        if (b is { Mode: 7, Permission: 4 })
            return sig.Result == 1 && (name == "host.random" && sig.Parameters is [1] ||
                name == "host.random_range" && sig.Parameters is [1, 1]);
        if (b is { Mode: 6, Permission: 4 } && sig.Result == 0)
            return name switch {
                "text-bgc-on" or "tooltip-setcolor" => sig.Parameters is [1, 1],
                "set-font" or "tooltip-setfont" => sig.Parameters is [2],
                "tooltip-delay" or "tooltip-setduration" or "tooltip-setfontsize" or "tooltip-custom"
                    or "tooltip-format" or "tooltip-img" => sig.Parameters is [1],
                "format-c" or "format-lc" or "format-ck" or "format-lck" or "format-cd" or "format-lcd"
                    or "reuse-line" or "custom-bar" or "single-format" => sig.Parameters is [2],
                "animation-await.i" or "print-rect.i" => sig.Parameters is [1],
                "print-rect.iiii" => sig.Parameters is [1, 1, 1, 1],
                "sprite-create.si" => sig.Parameters is [2, 1],
                "sprite-create.siiiii" => sig.Parameters is [2, 1, 1, 1, 1, 1],
                "redraw" or "clear-lines" or "font-style" or "foreground" or "background" or "host.wait_display" => sig.Parameters is [1],
                "host.wait_options" => sig.Parameters is [1, 2],
                "host.wait_mouse_options" => sig.Parameters is [1, 2, 1],
                "button.i" or "button-c.i" or "button-lc.i" => sig.Parameters is [2, 1],
                "button.s" or "button-c.s" or "button-lc.s" => sig.Parameters is [2, 2],
                "host.debug_line" or "plain-text" or "plain-format" or "html-buffer" or "html-print" or "html-printc" or "html-printlc" => sig.Parameters is [2],
                _ => false
            };
        if (b is { Mode: 1, Permission: 4 })
            return sig.Result != 0 && sig.Result == PureResult(name, sig.Parameters.AsSpan());
        if (b is not { Mode: 1, Permission: 1 } || !Readable(name)) return false;
        return sig.Result == (TextBank(name) ? 2 : 1) && (ReadArity(name) switch
        { 0 => sig.Parameters.IsEmpty, 1 => sig.Parameters is [1], _ => sig.Parameters is [1, 1] });
    }

    internal static bool Readable(string name) => CellWritable(name) || ReadOnlyState.ContainsKey(name) || TextBank(name)
        || name is "MAIN_MAP" or "Activity_Duration" or "Activity_Type" or "CHARANUM" or "ITEM" or "MONEY" or "EX" or "DAY"
            or "PALAMLV" or "SELECTCOM" or "TIME" or "ASSI" or "NO" or "PLAYER" or "GLOBAL" or "MASTER"
            or "PREVCOM" or "TARGET" or "NOWEX" or "LINECOUNT" or "ITEMPRICE" or "GAMEBASE_VERSION";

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
        yield return new(TitleLoadSite.Pin, 16);
        for (uint id = 1; id <= 8; ++id) yield return new(TitleLoadSite.Shop(id), 16);
        for (uint id = 1; id <= 9; ++id) yield return new(TitleLoadSite.SaveShop(id), 16);
        foreach (string name in PhaseSite.AfterSites)
            for (uint id = 1; id <= 13; ++id) yield return new(PhaseSite.Pin(name, id), 11);
        for (uint id = 1; id <= 7; ++id)
        {
            if (id <= 5) yield return new(PhaseSite.Pin(PhaseSite.First, id), 11);
            if (id <= 6) yield return new(PhaseSite.Pin(PhaseSite.Shop, id), 11);
            yield return new(PhaseSite.Pin(PhaseSite.Train, id), 11);
        }
        for (uint id = 1; id <= 2; ++id)
            yield return Pin(id, "current-redraw", "QOL_KOJO_SELECTION:20", "ERB/魔改内容/qol/qol_update.ERB",
            "1f42e2289abc9258ed11aba9babe016a5bffe0be9b8ebebbec60f2e6a225bacd", 20, 784, 797);
        for (uint id = 1; id <= 3; ++id)
            yield return Pin(id, "get-millisecond", "BATTLE_ATK:86", "ERB/BATTLE.ERB",
                "b167899aafca64cd823d6708d44263d3456f8ea3ec7f98a7187908cbe648fa2c", 86, 2439, 2453);
        for (uint id = 1; id <= 4; ++id)
            yield return Pin(id, "stop-sound", "EVENTLOAD:42", "ERB/SYSTEM.ERB",
                "406566e961eabf2ec4cb566457b97cf44e52068ee43b59029756a35871183825", 42, 920, 929);
        for (uint id = 1; id <= 16; ++id)
        {
            if (id <= 14) yield return new(RestoreSite.Pin(RestoreSite.Character, id), 108);
            if (id <= 15) yield return new(RestoreSite.Pin(RestoreSite.Mob, id), 108);
            yield return new(RestoreSite.Pin(RestoreSite.Live, id), 110);
        }
        for (uint id = 1; id <= 19; ++id)
        {
            yield return new(SharpSite.Pin(SharpSite.First, id), 16);
            yield return new(SharpSite.Pin(SharpSite.Second, id + 1), 16);
        }
        foreach (var pin in RefusalSite.Permits()) yield return new(pin, 16);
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
            op != 0 && op == Operation(name) && item.Site.Route.EventKey == name &&
            (op is 192 or 194 ? TimedSites.Valid(name, item) : item.Payload == new LegacyValue(0));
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
            bool frame = name.StartsWith("frame.", StringComparison.Ordinal) || name.StartsWith("wide.", StringComparison.Ordinal);
            bool bulk = name.StartsWith("bulk.", StringComparison.Ordinal);
            bool fill = name.StartsWith("fill.", StringComparison.Ordinal);
            // native_policy appends the entire W3 batch in one sorted tail.
            bool batch = name.StartsWith("W52_", StringComparison.Ordinal) || name.StartsWith("w52.", StringComparison.Ordinal) ||
                name.StartsWith("write.w52.", StringComparison.Ordinal) || name.StartsWith("qol.w52.", StringComparison.Ordinal);
            int rank = batch ? 219 : frame ? 218 : bulk ? 217 : fill ? 216 : name.StartsWith("map.", StringComparison.Ordinal) ||
                name.StartsWith("qol.", StringComparison.Ordinal) || name.StartsWith("dt.", StringComparison.Ordinal) ||
                name.StartsWith("tr.", StringComparison.Ordinal) || name.StartsWith("aa.", StringComparison.Ordinal) ? 215 :
                b.Mode switch { 5 when PackageSession.IsDispatch(name) => 210,
                    // BEGIN was appended after the four original sites. Keep title binding 1.
                    5 when name is SharpSite.First or SharpSite.Second => 195,
                    5 when RefusalSite.Known(name) => 196,
                    5 when name is RestoreSite.Character or RestoreSite.Mob or RestoreSite.Live => 184,
                    5 when PhaseSite.IsAfter(name) => 183,
                    5 when Operation(name) == 11 => 180,
                    5 when name == TitleLoadSite.Manage => 181,
                    5 when name == TitleLoadSite.Save => 182,
                    5 => Operation(name), 1 => b.Permission == 1 ? 211 : 212, 3 => 213, _ => 214 };
            if (b.Id != next++ || rank == 0 || rank < previous ||
                (rank == previous && string.CompareOrdinal(lastName, name) >= 0))
                throw new PackageException("PACK_CAPABILITY", $"noncanonical grant={name}");
            previous = rank;
            lastName = name;
            Part(name);
            Part(frame || bulk || fill ? "effect" : b.Mode switch { 5 => "compat", 3 => "write", 1 => b.Permission == 1 ? "read" : "pure", _ => "effect" });
            // Signature was matched against the independent host allow-list above.
            Part(session.VerifiedSignature(b));
            writer.Write(b.Id); writer.Write(b.Mode); writer.Write(b.Scope); writer.Write(b.Permission);
            if (frame && b.Limit == 2048) writer.Write((uint)b.Limit);
        }
        return System.Security.Cryptography.SHA256.HashData(data.GetBuffer().AsSpan(0, (int)data.Length));
    }

    private readonly Dictionary<LegacySite, (PackageKey Key, Binding Grant, Permit Permit, Action? Execute)> native = new();
    private Action<Permit, LegacyValue>? beginTimed, beginTitleLoad;

    internal static CompatDispatch BindNative(PackageSession package, Func<Permit, Action> bind,
        Action<Permit, LegacyValue>? beginTimed = null, Action<Permit, LegacyValue>? beginTitleLoad = null)
    {
        var dispatch = new CompatDispatch([]) { beginTimed = beginTimed, beginTitleLoad = beginTitleLoad };
        foreach (var grant in package.Grants)
        {
            if (grant.Mode != 5 || PackageSession.IsDispatch(package.Name(grant))) continue;
            ushort operation = Operation(package.Name(grant));
            bool found = false;
            bool timed = operation is 192 or 194;
            if (timed && beginTimed == null || operation == 16 && beginTitleLoad == null &&
                !RefusalSite.Known(package.Name(grant)) &&
                package.Name(grant) is not (SharpSite.First or SharpSite.Second)) throw new CoreException("CAPABILITY_DENIED");
            foreach (var permit in timed ? TimedPermits() : NativeSites())
            {
                if (permit.Site.Binding != grant.Id || permit.Operation != operation ||
                    permit.Site.Route.EventKey != package.Name(grant)) continue;
                var key = package.BindSite(permit.Site.Route);
                Action? execute = timed || operation is 11 or 16 or 108 or 110 ? null : bind(permit) ?? throw new CoreException("CAPABILITY_DENIED");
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
        if (item.Operation is 108 or 110)
        {
            if (caller != item.Site || item.Payload != new LegacyValue(0) ||
                item.Site != RestoreSite.Pin(item.Site.Route.EventKey, body.Binding.Id))
                throw new CoreException("CAPABILITY_DENIED");
            owner.AcceptRestore(item.Site);
            return false;
        }
        if (item.Operation == 11)
        {
            if (caller != item.Site || item.Payload.Tag != 0 || !owner.AtPhase(item.Site))
                throw new CoreException("CAPABILITY_DENIED");
            owner.RetirePhase(item.Site);
            return false;
        }
        if (RefusalSite.Known(item.Site.Route.EventKey)) throw new CoreException("CAPABILITY_DENIED");
        if (item.Site.Route.EventKey is SharpSite.First or SharpSite.Second)
        {
            if (item.Operation != 16 || caller != item.Site || item.Payload != new LegacyValue(0))
                throw new CoreException("CAPABILITY_DENIED");
            throw new CoreException("CALLSHARP_OFFLINE");
        }
        if (item.Operation == 16)
        {
            if (item.Site != caller || item.Payload.Tag != 0 || beginTitleLoad == null ||
                !(item.Site == TitleLoadSite.Pin ? owner.AtTitleCall : owner.AtManagement(item.Site, false)))
                throw new CoreException("CAPABILITY_DENIED");
            owner.BeginNativeWait(target.Permit, item.Payload, beginTitleLoad);
            return true;
        }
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
