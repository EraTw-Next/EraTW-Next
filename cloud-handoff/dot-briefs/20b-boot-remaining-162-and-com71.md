|20b · wave61-fresh|审计结论|精确坐标|
|---|---|---|
|坐标|`J[i]`＝`W3/wave61-fresh/native.etw.report.json:1` 的 `/exclusions/i`（从 0 起：路径、声明行、报告首拒）；P＝`PA_SOURCE`，F＝`P/ERB/コマンド関連/COMF`；N＝`tools/n01` 固定至 `6fb5929702e8a5988076997aca675872e1daf5df`；E＝上游 `ff3ce7e090f33c8f935878765e345e9cf1b8904c:Scripts/Emuera`。|`dot-briefs/18b-wave61-boot-leaves.md:7,35–36`；`W3/wave61-fresh/native.etw.report.json:1`|
|分母 / 去重|取 18b A＋B（静名＋引擎有限条件边）的 344 个物理声明，去掉 19b 的 83＋50＋49＝182，余 **162＝83 A＋79 B新增**。不同声明逐一列 J；不加词干 C、不加传播壳或二次诊断。|`dot-briefs/18b-wave61-boot-leaves.md:4,7–12,17–27,35–79`；`dot-briefs/19b-boot-finite-182-anchors.md:3–5`|
|余量排序|**变量/表名 40、输出/等待 36、表达式/方法 34**；另系统权限 22、流程/归属 13、未知指令 10、动态/歧义目标 5、冻结原件/归属 2。合计 162；扣 2 个冻结归属有 160 个非冻结首拒，非承诺可批修数。|`dot-briefs/18b-wave61-boot-leaves.md:17–27,44,50–51,62–63,66,72–73,75–79`；`W3/wave61-fresh/native.etw.report.json:1`|
|硬拒 / 启动边界|19b 的超 1,000 格私帧与 #DIMF 已在扣除的 182 中，本表不重复扣、不计修复收益。标题仅报一个已被 Wave 1 点名的见证；以下是有限候选，非每次启动必经，不能由静态首拒推断 titleBound 已真。|`dot-briefs/19b-boot-finite-182-anchors.md:20,43–45`；`dot-briefs/18b-wave61-boot-leaves.md:3–5,11–13`；`N/binary_pack.py:1034–1038`|
|授权边界|COM71 的闭合整型返回不需新契约。余项有边界：任意名称执行、CALLSHARP、无归属跨作者分派、通用文件/全局存取、非位点 SQL 或新 RNG 控制均不因 E 支持而获准；不能证明等价/权限的项保拒。|`dot-briefs/18b-wave61-boot-leaves.md:5,13`；`N/binary_pack.py:3331–3359,3472–3482,3520–3536`；`N/w3_batch_caps_funcs.py:23–36,158–171`|

|18b 分类 / 本组共因|叶数；J 下标（全量）|原件证据（示例）|最小改动 / 保拒条件|N 改动落点 / E 语义|
|---|---|---|---|---|
|03 名称表只读|17；6448,6449,6450,6453,6455,6456,6462,7362,21136,21165,21166,6822,6913,7355,7377,7378,21167|`P/ERB/DLC/DEBUG.ERB:351`|按具体 CSV 表、单轴、索引和空名读取；EXNAME 3、PALAMNAME 7、EXPNAME 3、MARKNAME 2、TCVARNAME/STAINNAME 各 1。不发对应变量的写许可。|`N/binary_pack.py:348–353,507–528`；`N/kojo_core.py:419–428`|
|03 CSV 角色字段|4；585,626,1139,1141|`P/ERB/fromEN/MISC.ERB:923`|`CSVCSTR(NO:actor,column)` 的首参不是常数；先取该角色的 NO，再查模板字段，不用槽号替代角色编号，也不读当前 CSTR 镜像。|`N/terms.py:2385–2418`；`E/GameData/Function/Creator.Method.cs:136–191`|
|03 ERD/文字 CONST|3；6457,6458,6551|`P/ERB/DLC/魔法DLC/魔法相关函数.ERB:2843`|前两项是 M_CFLAG/M_FLAG 的 ERD 元数据；后一项用活索引选择文字常量。分别证实安装表、秩和范围，不能把 ERD 变量值当表名。|`N/terms.py:1011–1026`；`N/w3_batch_caps_funcs.py:139–157`；`N/binary_pack.py:1563–1575`|
|03 角色名写／全局字母|9；6431,6581,6591,6629,6838,7107,7108,7109,7385|`P/ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_ENTITY.ERB:31`|5 个 CALLNAME 写、3 个 V 写、1 个 B 读分别绑定目标角色/系统单元；V 是真实赋值，不能因方法中另有 PRINTV 而误修输出。无写所有权不放。|`N/binary_pack.py:349–353,620–629,3331–3339`；`N/kojo_core.py:419–428`|
|03 ERH/配置名|5；674,7368,6533,21194,21195|`P/ERB/ステータス表示関連/QOL_能力表示.ERB:56`|画像横幅读后写回；MEMO_ID、神签TOID、牌池是实际取值。按声明、元素型、实际下标、来源证明逐项接，不能用默认为零替代。|`N/binary_pack.py:307–348,3338–3358`；`N/kojo_core.py:419–428`|
|03 间接变量名／人物档目录|2；21133,7246|`P/ERB/コマンド関連/COMF/日常系/COMF444 女の子を物色.ERB:224`|GETVAR 计算名称只能改为闭集选择；FIND_CHARADATA 要保逻辑存档键与失败语义，不赋任意变量解析或文件枚举。|`N/w3_batch_caps_funcs.py:113–130`；`N/compiler.py:5883–5895`；`N/kojo_core.py:419–428`|
|05 格式和文本方法|10；115,86,192,197,278,290,6244,790,6236,6239|`P/ERB/魔改内容/qol/qol_MAP.ERB:1002`|宽度 1、通用 format 5、嵌套 format-method 4。保宽度表达式/数值/ERD 三参、左右对齐与调用先后；其中 192/197 是整数 e 记数，不是浮点帧。|`N/terms.py:53–61,3506–3512,3706–3724`；`N/batch.py:2351–2375`|
|05 定时交互|9；6626,6627,6377,6481,6493,7232,7251,7261,7309|`P/ERB/SHOP関連/TUTORIAL.ERB:964`|TWAIT 7（flag 非零为不能按键提前结束）、TINPUT 2（含默认值/显示选项）。只在既有等待态能区分接受/超时及各选项时接；不降为普通 WAIT。|`N/kojo_core.py:1490–1506`；`E/GameProc/Function/Instraction.Child.cs:734–753,757–824`|
|05 调试格式|5；6340,7128,21187,6419,7395|`P/ERB/BBAS_MOB/MOB_SYSTEM_HELPERS.ERB:527`|5 个是方法内 debug-format-line。按实际配置和指令的跳过语义选原分支；不能为普通纯方法开启显示副作用。|`N/compiler.py:5053–5058,7538–7544`；`N/kojo_core.py:1182–1187`|
|05 图形矩阵／守卫|8；1146,1147,1150,6343,6429,7371,21100,7373|`P/ERB/ステータス表示関連/グラフィック特殊効果.ERB:233`|2 个 `#DIM REF …,0,0` 是借用二维矩阵，不是已超限私帧；1 个 GCREATED 动态 ID、5 个图形操作数须保守卫/求值时机。只接实参已证的矩阵或受信图像 ID。|`N/compiler.py:4737–4757`；`N/terms.py:1499–1505`；`N/kojo_core.py:1623–1642`|
|05 显示状态／动画时钟|4；6369,6625,6491,21148|`P/ERB/BODY_INFO/SHOW_PANTIES.ERB:114`|RGB 三参、RESETBGCOLOR、ALIGNMENT、GETANIMETIMER 各 1。区分显示状态写与时间样本，时钟不可常量折叠。|`N/compiler.py:5741–5762,6031–6033,6578–6582`；`N/kojo_core.py:1703–1714`；`E/GameData/Function/Creator.Method.cs:5081–5097`|
|08 两界 RAND|9；254,575,6402,21086,6372,6380,6405,6518,7134|`P/ERB/DLC/开锁系统.ERB:503`|2 个前端 random-bound、7 个后端 RandomRange。低、高各按原序求值一次；high≤low 报错，否则只取一次 [low,high)，负下界不等于负宽。|`N/terms.py:2312–2366`；`N/binary_pack.py:1418–1425`；`E/GameData/Function/Creator.Method.cs:975–994`|
|08 SQL 游标推进|6；678,6308,6315,6293,6297,6302|`P/ERB/fromEN/QOL/Qol_DishTaste.ERB:32`|READ 会推进 reader；与来源受信的固定查询、当前句柄和关闭配对，不能改为纯布尔或开放任意 SQL。|`N/w3_batch_caps_funcs.py:25–36,158–171`；`N/kojo_core.py:419–428`；`E/GameData/Function/Creator.Method.Sql.cs:141–163`|
|08 声明/方法名求值|7；1144,116,6172,6174,6175,6176,6233|`P/ERB/COMMON.ERB:4381`|EXISTVAR 4、GETVARS 2、EXISTMETH 1；区分模式 0 声明标志与模式 1 解析，名称可闭举才降为表查；未知不视作不存在。|`N/terms.py:998–1010,1045–1063`；`N/binary_pack.py:1442–1464`；`E/GameData/Function/Creator.Method.cs:6868–6898,7585–7636`|
|08 整数 e 记数|5；187,190,196,198,204|`P/ERB/DLC/MEDICINE/DRUG_MENU.ERB:17`|2e3/8e3/1e3 是 E 整数记法。词法先处理数量级和越界，再构造 I64；不开放 DIMF 或有损浮点帧。|`N/terms.py:53–61,1569–1572`；`E/Sub/LexicalAnalyzer.cs:136–189`|
|08 DT_SELECT 空实参与写回|3；6223,6225,6228|`P/ERB/魔改内容/UFUFU_LOG.ERB:135`|第三参空表示省略排序；第四参仅能是可写的一维整数变量，写入匹配行的 id，调用返回匹配数；缺表返回 -1 且不读后续参数。|`N/terms.py:553–563,1078–1094`；`E/GameData/Function/Creator.Method.DT.cs:576–618,908–925`|
|08 自增/序列/限幅|4；5,1140,6395,6482|`P/ERB/COMMON.ERB:453`|预增用于条件；PostGuard 比较旧值并只增一次；十六进制序列按原顺序写；LIMIT 读改写同一 cell。4 种不能混成纯算术。|`N/terms.py:53–61`；`N/compiler.py:2463–2503,5635–5642,6509–6521`；`N/kojo_core.py:1198–1216`|
|09 受控 SQL 标量|5；6532,21199,21202,21203,21205|`P/ERB/DLC/生活系统大修/生活系统_隙间渔获.ERB:308`|1 整数、4 文本；复用已登记路径+行+摘要+参数模板的受控查询。首拒通过不代表函数内其余查询已获批。|`N/w3_batch_caps_funcs.py:23–36,158–171`；`E/GameData/Function/Creator.Method.Sql.cs:374–402`|
|09 角色快照/全局载入/档描述|7；447,448,7247,6615,6616,6617,7354|`P/ERB/SHOP関連/OPTION_COM_FILTER.ERB:245`|2 个动态文件名、1 个非适配 owner、3 个 LOADGLOBAL、1 个 PUTFORM。只认稳定逻辑槽、归属与系统存档回调；不能把这 7 个变成通用文件或全局读写。|`N/compiler.py:5883–5895`；`N/binary_pack.py:492–504,3414–3424`；`E/GameProc/Process.ScriptProc.cs:337–355`|
|09 重置/导出随机状态；时钟|4；7250,7253,6375,6530|`P/ERB/コマンド関連/COMF/日常系/COMF447 露店を開く.ERB:917`|2 个 RANDOMIZE、1 个 DUMPRAND、1 个毫秒时钟；都不等于纯 RAND。保持共享 RNG 状态/观察时机；未获准重置/导出不得放行。|`N/compiler.py:6408–6416,6584–6587`；`N/binary_pack.py:408–410,2621–2629`；`E/GameProc/Function/Instraction.Child.cs:1615–1633`|
|09 系统训练／角色变化／退出|6；6494,6495,6496,7058,7229,7392|`P/ERB/DLC/双重函数.ERB:51`|DOTRAIN 999×3 是训练调度，不是普通 CALL；ADDCOPYCHARA、RESET_STAIN、QUIT 各 1，只能经真实 owner、原角色/退出条件；未授权不发端口。|`N/binary_pack.py:492–504,3331–3339`；`N/kojo_core.py:1311–1320,1713–1714`；`E/GameProc/Process.ScriptProc.cs:356–359,591–597,971–981`|
|06 循环上界/步长|6；75,615,6201,6214,6194,7248|`P/ERB/コマンド関連/COMF/日常系/COMF445 採集する.ERB:1050`|5 个 REPEAT 动态界；另 1 个 FOR 的 difference 按分支赋 ±1。保存入环的界/步长，比较方向随符号；未知步长不能臆定 +1。|`N/compiler.py:1119–1155`；`N/kojo_core.py:1133–1136,1239–1254`；`E/GameProc/Function/Instraction.Child.cs:3173–3238`|
|06 BEGIN 归属|4；704,383,968,1160|`P/ERB/SYSTEM.ERB:69`|TRAIN / AFTERTRAIN / TURNEND 不能翻成顺序下一句。仅受调度器证明的公开入口及位点可切换阶段。|`N/compiler.py:6040–6048`；`N/kojo_core.py:1378–1383`|
|06 可达裁剪／任意文本调用|3；6558,6536,6188|`P/ERB/魔改内容/PRINT系/UI_Container_Framework.ERB:676`|2 个裸 RETURN/分派后仍有记录：按边修剪，外来标签、等待、catch 不可丢；1 个 TRYCALLSTR 运行时文本不可当静态跳转。|`N/kojo_core.py:1020–1037`；`N/compiler.py:1314–1323`；`N/binary_pack.py:3472–3482`|
|10 指令位置的查询/输出|4；76,85,272,6189|`P/ERB/DLC/音乐补丁/音乐播放.ERB:469`|SPRITECREATED、HTML_POPPRINTINGSTR、双参 GETSOUNDORBGMINFO、GETKEYTRIGGERED。命令调用须写回原结果槽；HTML 消费显示缓冲，按键读边沿；不能用单参音频五槽接口。|`N/compiler.py:4883–4892,5800–5815`；`N/w3_batch_caps_funcs.py:8–14,113–119`；`E/GameProc/Function/Instraction.Child.cs:495–531`|
|10 XML 文档|2；91,95|`P/ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT.ERB:195`|XML_GET 三参含 RESULTS 目的；现有二参纯读不足。XML_ADDNODE 修改已拥有的文档。只证明受控内存文档、路径和值类型，不开任意文件。|`N/w3_batch_caps_funcs.py:8–14`；`N/compiler.py:1329–1331`；`E/GameData/Function/Creator.Method.Xml.cs:105–169,196–239`|
|10 输入/宏及外部桥|4；232,253,572,124|`P/ERB/DLC/AI对话补丁/对话调用.erb:35`|DISABLE_INPUT_MACRO、CLEARTEXTBOX、INPUT -1 各需保宏状态、编辑框及默认输入；CALLSHARP ModelSet 是外部桥，不得将 unknown 改成通用调用或空操作。|`N/compiler.py:1329–1331,5933–5957`；`E/GameProc/Function/FunctionIdentifier.cs:196,415`；`E/GameData/Function/Creator.Method.cs:5507–5523`|
|11 有限 FORM 与缺失/歧义目标|5；107,6248,7396,6408,7406|`P/ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB:1244`|3 个带词干的 FORM（含 TRYJUMP），只发同属且枚举完整的真实目标/签名并保 TRY 缺失分支；TRYCALL CustomTraits 无静名、K49 有外属/歧义，不能补空主体或任选作者。|`N/binary_pack.py:2108–2148,3472–3482,3520–3536`；`E/GameProc/Function/Instraction.Child.cs:3890–3918`|
|02 原件/事件归属冻结|2；1709,3528|`P/ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB:914`|两项都因原件区间与未决事件重叠；计入余数，不计可修语法。K59 后继 BINPUT 不能顶替该声明的独立首拒。|`N/kojo_candidate.py:1890–1898`；`dot-briefs/18b-wave61-boot-leaves.md:18,33,44`|

|COM71 尾跳调用者|原件：PREVCOM／CALL／SIF／JUMP|SIF 谓词|wave61 首拒|
|---|---|---|---|
|COM60|`F/COMF60 正常位.ERB:35–38`|RESULT == 1|`J[7090]`；jump signature|
|COM61|`F/COMF61 後背位.ERB:35–38`|RESULT == 1|`J[7091]`；jump signature|
|COM62|`F/COMF62 正常位アナル.ERB:21–24`|RESULT|`J[7092]`；jump signature|
|COM63|`F/COMF63 後背位アナル.ERB:21–24`|RESULT|`J[7094]`；jump signature|
|COM65|`F/COMF65 騎乗位.ERB:11–14`|RESULT|`J[7096]`；jump signature|
|COM66|`F/COMF66 騎乗位アナル.ERB:11–14`|RESULT|`J[7097]`；jump signature|
|COM67|`F/COMF67 対面座位.ERB:18–21`|RESULT == 1|`J[7099]`；jump signature|
|COM68|`F/COMF68 背面座位.ERB:21–24`|RESULT == 1|`J[7100]`；jump signature|
|COM69|`F/COMF69 対面座位アナル.ERB:18–21`|RESULT|`J[7101]`；jump signature|
|COM70|`F/COMF70 背面座位アナル.ERB:18–21`|RESULT|`J[7103]`；jump signature|

|COM71 阻断链 / 施工约束|结论|证据|
|---|---|---|
|引擎入口|训练按 Train.csv 查可用 COM；选择后走 EVENTCOM→COM{SELECTCOM}。wrapper 经 PREVCOM==71 与 COM_ABLE71 两重条件才尾跳，条件未满足仍走原 wrapper。非 SYSTEM_TITLE 无条件直调。|`E/GameProc/Process.SystemProc.cs:367–378,446–451,471–485`；`F/COMF60 正常位.ERB:26–40`；`F/COMF71 二穴挿し.ERB:237–254,338–351`|
|callee 身份 / 返回|10 个 JUMP **均无实参**；COM_ABLE71 是普通前置调用、可返回 0/1/RESULT，不是最终结果。目标 @COM71 也无形参；TFLAG:192==-1 分支返回 -1，正常末尾返回 1；两个声明不混用。|`F/COMF71 二穴挿し.ERB:5–17,232,237–254,350–351`；`J[7090,7091,7092,7094,7096,7097,7099,7100,7101,7103]`|
|首拒位置|每个 wrapper 与 COM71 都有整型 RETURN，签名为 ()→I64；已解析的普通 `jump` 却要求父子 **都 VOID**。10 条分别是 wrapper 的 `SPEC_CONFLICT: jump signature`，不是 10 个 COM71 自身错误。COM71 源文件在本快照 exclusions 无条目；不据此宣称端到端已运行。|`N/binary_pack.py:3306–3310`；`N/kojo_core.py:478–504,1419–1424,1752–1756`；`W3/wave61-fresh/native.etw.report.json:1`|
|最小改动|保留静名、exact_target、非 method、参数类型/所有权校验。只在这类已证 I64→I64 普通过程尾跳，仿 form-jump 分配 1 个 I64 局部返回槽：Call(7) 将子值送入槽，唯一后继 Return(6) 原样返回该槽；VOID→VOID 保持现状，绝不补 0 或再写 RESULT(S)。原占位已是两节点。|`N/kojo_core.py:478–504,1120–1123,1339–1351,1390–1402,1419–1426`；`E/GameProc/Function/Instraction.Child.cs:3485–3511,3876–3918`|
|不可替换为普通 CALL|命中时不走 wrapper 的下一语句；子返回时 E 清子 DYNAMIC/执行上下文，再以同一 ret 向外退；子 RETURN 已写 RESULT。训练调度随后读取 RESULT==0 决定是否进入 SOURCE_CHECK。不能覆写子结果，也不能把入口守卫用过的 RESULT 当作子结果。|`E/GameProc/Process.State.cs:512–519,536–552,1122–1130`；`E/GameProc/Process.SystemProc.cs:488–500`；`F/COMF60 正常位.ERB:35–40,150`|
|不外推|10 是 19b 的 17 个尾跳中的子集，**不再加进 162**。这十个不需要新节点、v1 布局、宿主权限或新公开签名；不推广至 method、未闭合/异型/跨作者、递归尾跳或 TRY 缺失路径。不改变等待/混合帧拒存；若取消个别栈帧会改变生命周期/等待恢复，则保拒而非优化为 GOTO。|`dot-briefs/19b-boot-finite-182-anchors.md:24–26`；`N/kojo_core.py:478–504,1390–1402,1419–1426`；`E/GameProc/Process.State.cs:536–552,1099–1130`|
