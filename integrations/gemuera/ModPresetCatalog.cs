#nullable enable
using System.Collections.Immutable;
using static EraTW.Next.GEmuera.ModPresetCatalog.Control;

namespace EraTW.Next.GEmuera;

internal static class ModPresetCatalog
{
    // Absent is a version barrier. Native permits navigation, never inputs inside the handler.
    internal enum Control { Absent, Native, Confirm, IfOn, Weather, Modes, Map, ToggleZero, Education }
    internal sealed record Row(string Id, int Number, string Name, int Group, string Variable,
        string[] Labels, Control Legacy, Control Modern, string[]? Choices = null)
    {
        internal Control At(bool modern) => modern ? Modern : Legacy;
    }

    internal static readonly ImmutableArray<Row> All = [
        new("snake.sky-sound", 1, "天声提示", 1, "SKYSOUND", ["IS_SKYSOUND", "COM422"], Confirm, Absent),
        new("snake.encounter", 2, "特殊遭遇", 0, "ENCOUNTDLC", ["CHANGE_MONTH", "SP_ENCOUNT", "GO_OUT_CONDITION_EV1"], Confirm, IfOn),
        new("snake.weather", 3, "扩展天气", 0, "WEATHERDLC", ["GET_WEATHER", "WEATHERCONTROL", "INFO_SHOW_WEATHER", "CHECKWEATHERLISTINFO"], Weather, Weather),
        new("snake.shape", 5, "形状调整", 2, "OUJINJIN", ["REBUILTOUJINJIN"], Native, Native),
        new("snake.achievement", 6, "实绩门槛", 1, "BONUSX", ["CONDITION_面識BOUNS"], Native, Native),
        new("snake.apology", 7, "道歉扩展", 0, "APLOGIZEDLC", ["COM303"], Confirm, IfOn),
        new("snake.home-visit", 8, "访问条件", 1, "HOMEWEL", ["COM_ABLE698"], Confirm, IfOn),
        new("snake.work-event", 9, "工作中推倒", 0, "JOBFUCKING", ["COM_ABLE350"], Confirm, IfOn),
        new("snake.drugs", 10, "用药扩展", 0, "DRUG", ["COM_ABLE181", "COM_ABLE182", "COM_ABLE192"], Confirm, IfOn),
        new("snake.ability-cost", 11, "能力提升消耗", 1, "ABLDLC", ["JUEL_DEMAND_0"], Native, Native),
        new("snake.danmaku", 12, "弹幕强化", 0, "BATTLEDLC", ["COM480"], Confirm, IfOn),
        new("snake.marriage", 13, "妻子扩展", 0, "NEWWIFE", ["COM_ABLE187", "COM_ABLE189"], Confirm, IfOn),
        new("snake.danmaku-pants", 14, "弹幕胖次战", 0, "PANGCI", ["DANMAKU_BATTLE", "DLCEVENT"], Confirm, IfOn),
        new("snake.meet-memory", 15, "记忆与关系", 0, "MEETCHECKDLC", ["DLCEVENT", "ADDFRINEDSLOVE", "USERCOM"], Confirm, IfOn),
        new("snake.banquet", 16, "宅邸宴会", 0, "EATDLC", ["INFO_GO_NEXTDAY", "MY_ENKAI_ENTRY"], Confirm, IfOn),
        new("snake.sleep-together", 17, "同寝", 0, "SLEEPTOGETHER", ["CHARA_AWAKE", "COM_ABLE354"], Confirm, Absent),
        new("snake.household", 18, "后宫同住", 0, "HOUGONG", ["NEWMEMBER_ADD", "SYS_EVENT"], Confirm, IfOn),
        new("snake.handbook", 19, "收藏手册", 1, "HANDBOOK", ["EXTRA_HANDBOOK"], Confirm, IfOn),
        new("snake.auto-water", 20, "自动浇水", 1, "AUTOWATER", ["DLCEVENT"], Confirm, IfOn),
        new("snake.pregnancy", 21, "怀孕扩展", 0, "BABYDLC", ["COM421", "GET_CHILD_SUB"], Confirm, IfOn),
        new("snake.recolored-maps", 22, "彩色地图", 1, "RECOLOREDMAPS", ["DRAW_MAP"], Map, Absent),
        new("snake.development", 23, "身体成长", 2, "DEVELOPMENT", ["EJAC_CHECK_AFTER"], Native, Native),
        new("snake.shooting-star", 24, "射精倍率", 2, "SHOOTINGSTAR", ["EJAC_CHECK_AFTER"], Native, Native),
        new("snake.sweep-god", 25, "扫除强化", 1, "SWEEPGOD", ["AUTO_SWEEP", "SKIP_MOVE"], Confirm, IfOn),
        new("snake.hypnosis-boost", 26, "催眠强化", 2, "HYGOD", ["催眠発動"], Confirm, IfOn),
        new("snake.residue", 27, "精液残留", 0, "JYCL", ["INITIALIZEBEFORETRAIN"], Confirm, IfOn),
        new("snake.tattoo", 29, "刻印系统", 0, "TATTO_SYSTEM", ["INFO_TIMESTOP"], Confirm, IfOn),
        new("snake.food-guard", 30, "防抢饭", 1, "ASFCConfig", ["ATTACKSNATCHFOODCHARA", "ATTACKSNATCHFOODCHARAFIGHT"], Modes, Modes, ["关闭", "按战斗能力判定", "禁止抢饭"]),
        new("snake.family-hotel", 31, "旅店系统", 0, "FamilyHotel", ["来訪フラグ", "INFO_GPS"], Modes, Modes, ["关闭", "邀请模式", "旅店模式"]),
        new("snake.one-minute", 35, "一分钟模式", 1, "One_Minute_Man", ["TRACHECK_TIME"], Modes, IfOn, ["关闭", "开启"]),
        new("snake.eye-mask", 36, "眼罩强化", 1, "Eye_mask_Blessing", ["诶嘿嘿中特殊事件"], Modes, IfOn, ["关闭", "开启"]),
        new("snake.umbrella-repair", 38, "自动修伞", 1, "Automatic_umbrella_repair", ["WEATHERCHECK", "BASE自然変動"], Modes, Modes, ["关闭", "购买模式", "TSP 模式", "作弊模式"]),

        new("snake.fortune-slip", 1, "神签增强", 0, "更丰富的神签效果", ["FORTUNE"], Absent, ToggleZero),
        new("snake.outfit-boost", 22, "特殊服装增强", 2, "EAGLOHENTAI", ["CHARA_TEXT", "ADD_CUSTOM_COM_ABLE19", "ADD_CUSTOM_COM19"], Absent, IfOn),
        new("snake.double-play", 40, "双重玩法", 0, "Double_Play", ["USERCOM", "SHOW_USERCOM"], Absent, IfOn),
        new("snake.no-onanism", 41, "禁止自慰", 0, "NO_ONANISM", ["ONANISM"], Absent, IfOn),
        new("snake.crazy-thursday", 42, "疯狂星期四", 0, "CRAZY_THURSDAY", ["ENKAI_12_ABLE", "FADD_BANQUET42"], Absent, IfOn),
        new("snake.always-follow", 43, "持续同行", 1, "Always_Following", ["同行処理", "休日移動処理"], Absent, IfOn),
        new("snake.growth-speed", 44, "妊娠育儿加速", 2, "ACCELERATE_PREGANCY_AND_RAISING_CHILD", ["ASK_YN", "ACCELERATE_PREGANCY_AND_RAISING_CHILD_FUNCTION_SETTING", "ACCELERATE_PREGANCY_AND_RAISING_CHILD_FUNCTION", "DLC_CHILD_GROWTH_TICK"], Absent, Native),
        new("snake.xray", 45, "透视显示", 1, "Xray_display_mode", ["XRAY_MODDING_SETTING", "PRINT_TARGET_IMAGE", "CHECK_XRAY_BLOCKED"], Absent, Native),
        new("snake.lockpick", 46, "开锁系统", 0, "LOCKPICK_SYSTEM", ["LOCKPICK", "COM400_BODY", "UI_EXECUTE_MOVE"], Absent, Modes, ["关闭", "开锁模式一", "开锁模式二"]),
        new("snake.random-characters", 47, "路人扩展", 0, "MORE_RANDOM_CHARACTER", ["随机素質付与", "CAN_NANPA"], Absent, IfOn),
        new("snake.photography", 48, "摄影系统", 0, "摄影系统开关", ["USERCOM", "SHOW_USERCOM", "LOOK_AT"], Absent, IfOn),
        new("snake.hypnosis", 49, "催眠系统", 0, "催眠系统开关", ["INFO_TIMESTOP", "HAVE_PERMS"], Absent, IfOn),
        new("snake.induce-reversal", 50, "诱导逆推", 0, "诱导逆推_开关", ["诱导逆推_询问", "诱导逆推_执行"], Absent, IfOn),
        new("snake.short-sleep", 51, "一分钟睡眠", 1, "zzz1min", ["起床時間設定", "最低睡眠時間設定"], Absent, IfOn),
        new("snake.player-portrait", 52, "自机立绘", 1, "自机立绘开关", ["PRINT_TARGET_IMAGE", "LOOK_AT"], Absent, IfOn),
        new("snake.preferences", 53, "自机喜好", 0, "IFPf", ["SETPFCHOICE", "RESETPF", "PRINT_STATE_PREFERENCE"], Absent, Native),
        new("snake.birth-options", 54, "生育类型设置", 2, "TALENT", ["PREGNANCY_TYPE_OPTIONS", "CONCEPTION_COUNT"], Absent, Native),
        new("snake.polyamour", 55, "多恋人作弊", 2, "POLYAMOUR_CHEAT", ["ボーナス素質判定", "CAN_MAKE_恋人"], Absent, IfOn),
        new("snake.bathrobe", 56, "浴袍立绘", 1, "BATHROBE_SWITCH", ["HIGHRES_服装判定_3"], Absent, IfOn),
        new("snake.map-fix", 57, "地图重修", 2, "GENSOKYO_MAP_FIX", ["GMF_GETBIT", "GMF_SETTING_MENU", "GMF_INVERTBIT", "GMF_ALL_MAP_ROOMSETTING", "VISIT"], Absent, Native),
        new("snake.expanded-affinities", 58, "关系性扩展", 2, "UPDATE_EXPANDED_AFFINITIES", ["ASK_M", "ADD_SET_RELATION_PROC", "UPDATE_MAIN_CHARA"], Absent, Native),
        new("snake.exhibition-diary", 59, "露出日记", 0, "EXHIBITIONIST_DIARY", ["COM451", "COM_ABLE451"], Absent, IfOn),
        new("snake.weighted-pants", 60, "内裤选择权重", 0, "WEIGHTED_SELECTION_OF_PANTS", ["SET_PANTS"], Absent, IfOn),
        new("snake.lumbering", 62, "伐木增强", 0, "增强的伐木系统开关", ["LOG_LUMBERING", "COM442"], Absent, ToggleZero),
        new("snake.education", 63, "再教育与悟性", 0, "成人再教育插件开关", ["CA_EDUCATE", "SOURCE_ABLUP"], Absent, Education),
        new("snake.music", 64, "音乐扩展", 1, "音乐补丁开关", ["DANMAKU_BATTLE", "時間停止解除"], Absent, IfOn),
        new("snake.moving-home", 65, "搬家意愿", 0, "MovingHomeWish", ["QOL_SET_MAINHOME", "COM421"], Absent, IfOn),
        new("snake.practical-settings", 66, "实用设置", 1, "实用设置开关", ["SHUTDOWN_SETTING", "SHOW_SHOP_BODY", "USERCOM"], Absent, IfOn),
        new("snake.fantasy", 67, "妄想自慰", 0, "妄想自慰补丁", ["COM_ABLE460"], Absent, IfOn),
        new("snake.backgrounds", 68, "背景图设置", 1, "背景图补丁开关", ["BACKGROUND_SETTING", "USERCOM", "INFO_TIMESTOP"], Absent, Native),
        new("snake.life", 69, "生活系统", 0, "生活系统_养鸡", ["生活系统_主菜单", "DLCEVENT", "EGG_PROGRESS", "YASAI", "COM450", "COM621", "ADD_CUSTOM_COM_ABLE514", "ADD_CUSTOM_COM_ABLE515"], Absent, Native),
        new("snake.ai-dialogue", 70, "原生 AI 对话", 2, "AI对话补丁", ["IFONDLCNO", "EXIST_DLC", "DLC_NAME_70", "OTHER_DLC_TOGGLE_70", "USERCOM", "过滤器表示"], Absent, Native),
        new("snake.child-actors", 71, "子女角色系统", 2, "CA_ENABLED", ["CA_TOGGLE", "CA_SCAN_CHILDREN", "CA_ENSURE_WORLD", "CA_RELEASE_ENTITIES", "CA_ADVANCE_ARCHIVES", "CAN_MEET"], Absent, Native)
    ];

    internal static readonly string[] Life = ["养鸡", "种地", "酿酒", "钓鱼", "养蜂", "鱼塘"];

    // Only the main switch (or the named sub-options) is observed, not asset availability or effects.
    internal static (string Status, string Detail)? State(Row row, long value, bool modern)
    {
        if (value < 0 || row.At(modern) == Absent) return null;
        static string Flag(long v) => v == 0 ? "关闭" : "开启";
        static (string, string) Show(long v, string detail) => (v == 0 ? "未启用" : "已启用", detail);
        if (row.Choices is { } modes)
            return value < modes.Length ? Show(value, modes[value]) : null;
        switch (row.Number)
        {
            case 6:
                if (value is 0 or 100) return Show(0, "默认门槛");
                return value is >= 50 and < 100 ? Show(value, $"门槛 {value}%") : null;
            case 11:
                return value <= 90 ? Show(value, value == 0 ? "关闭" : $"调整值 {value}%") : null;
            case 23 when modern:
                return value <= 2 ? Show(value, value switch { 1 => "全员", 2 => "仅自机", _ => "关闭" }) : null;
            case 44:
                return (value & ~0x41FL) == 0 ? Show(value & 1, "总开关" + Flag(value & 1) + "，倍率见绘卷中的游戏选项") : null;
            case 45:
                return value <= 31 ? Show(value & 1, "总开关" + Flag(value & 1) + "，显示细项见绘卷中的游戏选项") : null;
            case 54:
                return value <= 3 ? ("分项设置", "当前目标生育类型：" + (value switch
                    { 0 => "普通", 1 => "多胎", 2 => "卵生", _ => "多卵" })) : null;
            case 57:
                return value <= 7 ? Show(value, $"大地图{Flag(value & 1)}、菜园{Flag(value & 2)}、人里优化{Flag(value & 4)}") : null;
            case 58:
                return value <= 1 ? Show(value, Flag(value) + "，全员关系更新须原生确认，不提供关闭操作") : null;
            case 63:
                return value <= 3 ? Show(value, $"再教育{Flag(value & 1)}、悟性{Flag(value & 2)}") : null;
            case 69:
                if (value >= 1L << Life.Length) return null;
                var items = new string[Life.Length];
                for (int i = 0; i < items.Length; i++) items[i] = Life[i] + Flag(value & (1L << i));
                return ("分项设置", string.Join("、", items) + "，其余见绘卷中的游戏选项");
            default:
                return value <= 1 ? Show(value, Flag(value)) : null;
        }
    }
}
