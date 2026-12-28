# 阶段8 主控直查（非 dot 代理，9ed1917）
R=eraTW4.981-261127-SHISHASOSEI-ref/ERB，E=.local/kojo-4981-delta/bulk/finish/host22/host/Scripts/Emuera。wave41-fresh 报告 + 原件 + W3/stage6/host-demands.json 的既有图线索；不是全量运行时闭包。动态名和未暴露的后续拒绝以实际链接为准。
## EVENT_COUNTER_MESSAGE（852 单跳）
- R/ステータス計算関連/COUNTER/COUNTER_MESSAGE.ERB:1–24：有主语复位、DOUBLE_MESSAGE_BLOCKED:TARGET、两个 SET_KOJO_COLOR、DATUI_MESSAGE、SET_HININ、两次条件 TRYCALLFORM、MASTER_COUNTER_RECORD。动态候选不可借静态回退。
- R/口上・メッセージ関連/COMMON_KOJO.ERB:55→14：颜色与口上选择两种动态键，KOJO_ACTIVE_NAME:ARG 写 RESULTS，声明 str[300] 非存档，核人物数和当前宿主 token；另 :72 QOL_KOJO_COLOR。
- :2858 DATUI_MESSAGE→SHOW_BOTTOM（:3052 等）、SHOW_TOP、SHOW_下半身内衣、SHOW_上半身内衣、PANTSNAME→CLOTHES_PARTS_TO_CATEGORY；R/衣服/CLOTHES.ERB:401,457,502,531,555 仍报 KeywordIndex。补标准关键词索引真值，不伪装数值。
- :3434 SET_HININ→:3438 妊娠可否（R/イベント関連/妊娠関連/HININSHITE.ERB:173）→CHECK_CHARA→GetNum。与 PALAM 共享。旧图 SELF_PREGNANCY、MAGIC_DLC 不再是该处首拒。
## PALAM / MASTER
- R/口上・メッセージ関連/EVENT_MESSAGE_ORGASM.ERB:164 起 PALAM_MESSAGE_A（263）→read nPulledOut，另有 SET_KOJO_COLOR、TINKO→妊娠可否、HIP→RandomRange、SHIBORITORI→TOUCH_SET（后两项旧图，未证明唯一阻塞），QOL_TIMESTOP_IS_FROZEN、POISONBODY_MESSAGE 等分支。
- R/ステータス計算関連/SOURCE/SOURCE_POSE.ERB:162 MASTER_POSE（259）#FUNCTION 首句 RETURNF ADD_MASTER_POSE_TR(PLAYER, ARG, ARG:1, ARG:2)，其后遗留 VARSET 和循环。:4/79/136/151/162 同报 unreachable core records；仅可在证明控制流无入口时去死段，保留标签、恢复边和实际返回调用，不松校验。
## SYSTEM_TITLE
- R/TITLE.ERB:23 天气上波已解。:28 无参 QOL_DB_INIT→魔改内容/qol/qol_db.ERB:50–63，见 07:19–40。:50 MAKE_TALENT_MAP→ステータス表示関連/PRINT_STATE.ERB:410–426 动态表名、MAP_RELEASE/EXIST/CREATE/SET/GET/SIZE，另有 VARSIZE、GETVARS、GETNUM、DEBUGPRINTFORML。不得开任意变量访问。
- E/GameData/Function/Creator.cs:335–352 18 种 MAP，Creator.Method.Map.cs:16–444 真实单一状态；GETKEYS/VALUES 核写目的，MAP_FROMXML 等不开放外部 I/O。见 02 的 MAP 诸行。
- :51–60 原件连接串实际指向文件。前六库共用 QOL_DISH_DB，GRAPH_DB_NAME 同文件别名须核；qol_item:64–69→99 建表、版本查询、参数化注册；qol_graph_init:37–49 建四表及 _meta；qol_tachie:35 仅连接 IMG_INDEX_DB，:49 起依赖已有 chara_img_priority；qol_portrait_map:41–42 建表；qol_card:49–61 版本与效果、DT、定义。仅批准内存映射、静态语句和参数绑定，不许读原 db、伪造预填充内容、跳过注册或执行动态 SQL。:61–63 TR_DB 已做。
- :120 CALL Real_Time_Save(1002,-1) 在选择后。R/魔改内容/qol/隨時操作存檔.ERB:6→:31 INPUT 999999,1，:32 RESULT:1、分页、返回和恢复 REDRAW；E/GameProc/Function/ArgumentBuilder.cs:2229 和 Instraction.Child.cs:764。:26→:76→:119 GETVAR("Real_Time_Save")；:27→:145→:160→:174 CHKDATA 不是纯读；:29→:219→:255 CUSTOMDRAWLINE。
- :68→:261→:270 CHKDATA、ASK_YN、:295 LOADDATA、:311 DELDATA、:285/329→:340→:352→:356→:363 createSaveInfo→ステータス表示関連/INFO.ERB:285 GETTIMES 等格式；:376 SAVEDATA。错误钩子 :384/388 不是自动授权入口。E/GameProc/Process.ScriptProc.cs:378,892、Instraction.Child.cs:1798、Creator.cs:46。宿主既有 N01CoreActions.cs:107,115,128,176，N01Loader.cs:151。必须有真实系统上下文和可信入口，不能把普通调用变成存档权。
- TITLE:113–115 新局，:122 BADAPPLE，:125 运行时函数调用，:128 PLAY_GOMOKU→:18 unknown，亦不可跳过。未以首拒移动认定启动。
