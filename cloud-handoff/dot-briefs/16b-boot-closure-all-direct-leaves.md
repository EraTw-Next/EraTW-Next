| 16b · SYSTEM_TITLE / Wave58 | 结果与可复算边界 | 证据（R 为单行 JSON；下标均从 0 起） |
| --- | --- | --- |
| 原生闭包总量 | **完整数未证实**。标题自身实际披露 1 条首拒链，终点为 COM464:124；全库 10590 个拒绝单元不是启动叶子。 | R=`W3/wave58-fresh/native.etw.report.json:1`，`diagnostics/527`；`s13-w3-leaves.log:1,7,13` |
| 物理单元 | 以排除条目 (path,声明行) 去重；仅取 reason 属于 unitFailures 的 10,590 条，排掉 11,088 条路由备注。同名不同文件不合；已有编译体不反向推成标题阻塞。 | `W3/wave58-fresh/native.etw.report.json:1#/exclusions`、`ERB/TITLE.ERB:3`；`s13-w3-leaves.log:1` |
| 有限原件图 A | 从标题只沿未编通的源单元：报告 via、唯一字面 CALL/JUMP、同文件唯一绑定、可识别的已声明函数方法；不把未定作者、反射或同名候选连成实边。605 个阻塞单元，其中 231 个有本地首拒。 | `ERB/TITLE.ERB:28,115,120`；`ERB/SYSTEM.ERB:12,27,30`；`W3/wave58-fresh/native.etw.report.json:1#/diagnostics/527` |
| 有限原件图 B | 在 A 上补报告列明的 7 个 BEGIN 站点，按 E/ 阶段动作枚举候选；TRAIN 只从 Train.csv 的 229 个编号取有声明的 COM_ABLEn/COMn，SHOP 含可选购买/自动存档。同一目标只计一次；这是条件可能图，不是每条边都执行或都是原生硬依赖。 | `W3/wave58-fresh/native.etw.report.json:1#/authorizedCompatSites`；`CSV/Train.csv:193,231,243`；`E/GameProc/Process.SystemProc.cs:275,288,372,483,567,657,678,715,737,767` |
| B 当前可枚举 | **449** 个独立本地首拒 / 1373 个阻塞单元，另 924 个传播壳不计。直接=exclusions 的首因非 blocked dependency、非传播型 callee/format-method/ref-argument 等；同单元多个诊断不重复计。 | `W3/wave58-fresh/native.etw.report.json:1#/exclusions`；`W3/wave58-fresh/native.etw.report.json:1#/diagnostics/932`；`s13-w3-leaves.log:15-20` |
| 未闭边界 | B 另见 332 个未求全的 FORM 站点、2 个 STR 站点、2 个普通调用无唯一目标、3 个未列入站点表的 BEGIN。动态边可能与既知 via 重合，不能逐边加到 449；也不能把整库作者塞进启动图。 | `ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB:1179`；`ERB/イベント関連/AFTERTRA.ERB:728`；`E/GameProc/Function/Instraction.Child.cs:3837-3856`；`E/GameProc/Process.State.cs:337-346` |
| 授权口径 | R 给 16 个已审核站点，不是能力通配清单。下表“同义”指在现有类型/权限内的语义修复，不代表该类全部获授权；需扩权时须独立裁定。E/支撑旧机语义，不授予原生权限。 | `W3/wave58-fresh/native.etw.report.json:1#/authorizedCompatSites/0` 至 `/15`；`ERB/TITLE.ERB:88,98,115,120` |
| 路径根 | W3/ 与日志相对 phase-a；ERB/、CSV/ 相对 PA_SOURCE；E/ 指上游 ff3ce7e 的 Scripts/Emuera/。下表 * 是报告只给声明行，非推测的语句位置。 | `W3/wave58-fresh/native.etw.report.json:1`；`ERB/TITLE.ERB:3`；`E/GameProc/Process.SystemProc.cs:198` |

| 共因（互斥；按 B 排） | B 独立叶 / A 子集 | 三个代表原件位置 | 授权或必须保留的边界 |
| --- | --- | --- | --- |
| 1. 调用签名、私有槽与 REF 绑定 | 108 / 59 | `ERB/COMMON.ERB:593`*；`ERB/魔改内容/qol/qol_item.ERB:288`；`ERB/魔改内容/PRINT系/UI_Components_&_Tables.ERB:470`* | 仅静态可证类型、生命周期、值/引用；借槽或跨调用写回不能靠通配。 |
| 2. 写轴、嵌套索引与计算次序 | 65 / 18 | `ERB/COMMON_HTML.ERB:109`；`ERB/DLC/AUTO_SWEEP_BEFORE_SLEEP.ERB:41`；`ERB/COMMON.ERB:3212`* | 纯解析可整类；隐式别名/共享写仍需布局及次序证明。 |
| 3. 数组布局、秩与整列操作 | 53 / 33 | `ERB/fromEN/lib/IFRAND.ERB:35`*；`ERB/ステータス表示関連/PRINT_TALENTNAME.ERB:18`*；`ERB/ステータス表示関連/能力表示.ERB:1252` | 已声明类型/维度可静态降级；整行写、无可信布局不放行。 |
| 4. 声明、常量初始化与 VARSIZE | 32 / 20 | `ERB/DLC/DLCCHIOSEMENU.ERB:4`；`ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB:900`；`ERB/イベント関連/妊娠関連/出産経過.ERB:44` | 只核实已声明命名空间；未知/越维仍拒，不能默认大小。 |
| 5. 输出/格式、字符串与图音显示 | 27 / 13 | `ERB/MOVEMENTS/物件関連/FIELD.ERB:72`*；`ERB/BODY_INFO/GET_BODY_SETS.ERB:113`；`ERB/CASINO/CASINO.ERB:14` | 纯格式可实现；图音、时钟、纯方法中带副作用的渲染须受控。 |
| 6. 调试指令或条件编译 | 26 / 11 | `ERB/魔改内容/qol/qol_graph_init.ERB:52`；`ERB/MOVEMENTS/WetBody.ERB:24`；`ERB/COMMON.ERB:3994`* | 调试分支不同于作者运行路径；不可统一吞错。 |
| 7. 普通表达式、内建参数与命令操作数 | 25 / 8 | `ERB/コマンド関連/COMF/日常系/COMF464 特殊地域間移動.ERB:124`；`ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB:1277`；`ERB/DLC/开锁系统.ERB:503` | 匹配 E/ 求值语义；无新增宿主操作不需扩大能力。 |
| 8. DT / SQL / XML 查询和变更 | 23 / 18 | `ERB/魔改内容/qol/qol_graph_query.ERB:310`；`ERB/魔改内容/qol/qol_card.ERB:334`；`ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB:863` | 静态有类型参数和结果；SQL 拼接、写入或任意路径无现成通配证据。 |
| 9. 共享变量/角色字段读写能力 | 22 / 13 | `ERB/NEWGAME/NEWGAME_CUSTOM.ERB:240`*；`ERB/魔改内容/TRANSLATION/CSV.ERB:73`*；`ERB/魔改内容/qol/qol_card_shop.ERB:385`* | 只读枚举、角色写分开；已有站点≠全局通配。 |
| 10. 动态目标、反射、缺原件/能力边界 | 17 / 9 | `ERB/魔改内容/PRINT系/UI_Container_Framework.ERB:676`；`ERB/DLC/AI对话补丁/对话调用.erb:35`；`ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB:1217`* | 作者/目标未定、运行时串调及插件无通配；拒绝或另裁定。 |
| 11. 输入/等待与键盘状态 | 14 / 5 | `ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB:53`；`ERB/DLC/实用设置补丁/实用设置.ERB:823`；`ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB:1855` | 不把普通键盘/等待提升为系统或设备通配。 |
| 12. 循环、阶段/流程所有权 | 12 / 5 | `ERB/イベント関連/お出かけイベント/GO_OUT_EV01_モブ子エンカウント.ERB:469`；`ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB:592`；`ERB/ステータス計算関連/TRACHECK.ERB:493` | 普通循环可静态；BEGIN/DOTRAIN/QUIT 只限证明过的系统阶段。 |
| 13. 系统存档、全局存取与角色档 | 11 / 8 | `ERB/魔改内容/qol/隨時操作存檔.ERB:174`；`ERB/魔改内容/qol/隨時操作存檔.ERB:270`；`ERB/魔改内容/qol/隨時操作存檔.ERB:376` | 限定系统入口、合法逻辑槽；任意文件和作者路径不得默许。 |
| 14. CSV/ERD 名称与变量元数据 | 7 / 7 | `ERB/COMMON.ERB:4525`；`ERB/ステータス表示関連/PRINT_STATE2.ERB:174`；`ERB/DLC/DEBUG.ERB:801` | 静态资源表可映射；动态名不能代替已授权字段。 |
| 15. 角色实体/人员槽生命周期 | 7 / 4 | `ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_RUNTIME.ERB:53`；`ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB:12`；`ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB:1637` | 仅系统侧；需保证身份、索引、删除和引用一致。 |

| S13 点名核对（10 个不同物理单元，已计上表） | 从原件/本机报告定位，不把父函数再计一次 | 证据 |
| --- | --- | --- |
| SETCOLOR 三元 · 1 | TITLE→EVENTFIRST→USERSHOP→COM464；当前题根唯一 via，color-value 在条件颜色实参，不在三层父函数。 | `ERB/TITLE.ERB:115`；`ERB/SYSTEM.ERB:30`；`ERB/SHOP関連/SHOP.ERB:325`；`ERB/コマンド関連/COMF/日常系/COMF464 特殊地域間移動.ERB:124` |
| IFRAND · 1 | VERSION_UP→KOJO_MESSAGE_SEND→M_KOJO_MESSAGE_COM_K11_65_1；首拒 complexity，实际 K11 这份作者体，不是从编号猜 K116。IFRAND 函数本体另有自己的 frame extent/rank 首拒。 | `ERB/VERSION_UP.ERB:20`；`ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB:1179`；`ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB:1277`；`ERB/fromEN/lib/IFRAND.ERB:35`；`s13-w3-leaves.log:4` |
| VARSIZE · 3 | GETINFO_DLC、UPDATE_MAIN_COMPLETE、出産経過分别读 DLC_Toggle、UPDATE_CHARA_NEW_DIALOGUE_RESET、CHILDNAME。EVENTEND:584 是到第三项的传播边，不是第四项。 | `ERB/DLC/DLCCHIOSEMENU.ERB:4`；`ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB:900`；`ERB/イベント関連/AFTERTRA.ERB:584`；`ERB/イベント関連/妊娠関連/出産経過.ERB:44`；`s13-w3-leaves.log:5-6` |
| 角色槽 · 2 | CA_CREATE_ENTITY:53=ADDVOIDCHARA；CA_RESET_CSV_SLOT:12=COPYCHARA，下一行 DELCHARA；前者经 UPDATE_MAIN/CA_RECONCILE，后者经训练命令 COM444。 | `ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB:44`；`ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_RUNTIME.ERB:23,53`；`ERB/コマンド関連/COMF/日常系/COMF444 女の子を物色.ERB:103`；`ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB:12-13`；`s13-w3-leaves.log:3,8` |
| 系统存档 · 3 | 预览方法读 CHKDATA、操作命令 check-save、写入 save-live；标题 120 的系统兼容入口有站点记录，不能据源调用就认定这三个原件体必须全部内联。 | `ERB/TITLE.ERB:120`；`ERB/魔改内容/qol/隨時操作存檔.ERB:174,270,376`；`s13-w3-leaves.log:15-20`；`W3/wave58-fresh/native.etw.report.json:1#/authorizedCompatSites/0` |

| B 全部独立首拒索引（对应上表编号） | R:1 → exclusions[零基下标] = [原件路径, 声明行, 首拒理由]；短横线两端均含 |
| --- | --- |
| 1. 调用签名、私有槽与 REF 绑定 | `7,83,214,233,280,293,879-881,1153,1216,6446,6538,6554,6562,6570-6571,6575,6577,6582-6585,6613,6615-6616,6628,6637-6638,6706-6709,6711,6719-6721,6750,6753-6756,6758,6779-6780,6783,6790-6791,6797,6825-6826,6829-6830,6833,6839,6975,6979,6981,7002,7004,7110,7112,7215,7273,7280,7348,7477-7479,7481,7483-7484,7486-7488,7490,7535-7536,7539,7576,7619,7621,7678,7762-7763,7767,7781,7783,21507,21519,21585,21590,21609-21610,21614-21615,21630,21634-21636,21640-21641,21643-21645,21647-21648,21657` |
| 2. 写轴、嵌套索引与计算次序 | `82,123,128,247,302,304,307-309,313,381,577,749,754,758,764,777,785,836-838,840,1026,1064,1092,1121,1177-1178,1202,6611,6722,6743,6777,6816-6817,6834,6840,6863,7011,7277,7304,7328,7331,7356,7442,7537-7538,7606,7620,7651,7672,7707,7709,7776,7779,7786,7790,7793-7797,21607,21626,21633` |
| 3. 数组布局、秩与整列操作 | `94,97,99,303,306,768,1096,1244-1245,1251,6563,6573,6581,6605,6626,6632,6725,6729,6746,6824,6976-6977,7001,7113,7156,7160-7162,7180,7199,7283,7289,7300,7332,7342,7440,7664,7668-7669,7671,7705,7755,7760,7769,7772,7774-7775,21511,21570,21642,21655,21661,21669` |
| 4. 声明、常量初始化与 VARSIZE | `92,98,134,144,149,155,212,231-232,245,270,282,322,347,370,710,741-744,765,769,834,847,1180-1181,1235,1243,1247,1259,6480,6860` |
| 5. 输出/格式、字符串与图音显示 | `76,85-86,116,213,218,300,319,1248,6579,6621,6744,6792,6841,6943,7006,7494-7496,7622,7683,7777,7780,21530,21583,21623,21625` |
| 6. 调试指令或条件编译 | `329,348,387,432,6576,6715,6730,6734,6766,6793,6804,7018,7210,7353,7509,7515,7591,7611,7628,7665,7758,7802,21616,21639,21653,21667` |
| 7. 普通表达式、内建参数与命令操作数 | `5,106,208,211,217,219,221,225,278,608,763,1129,1238,1268,1774,6608,6624,6710,6717,6782,6828,7521,7652,7655,21510` |
| 8. DT / SQL / XML 查询和变更 | `91,95,292,767,883,6453,6455,6458,6488,6490,6494-6495,6526,6529-6530,6535,6541,6548,6843,21659,21662-21663,21665` |
| 9. 共享变量/角色字段读写能力 | `6752,6757,6759-6760,6763,6844,6959,6970,7010,7202,7221,7299,7757,7773,7784,7792,21571,21618-21620,21651-21652` |
| 10. 动态目标、反射、缺原件/能力边界 | `107,117,125,673,1242,1819,6402,6404-6406,6418,6463,6481,6723,7803,7813,21568` |
| 11. 输入/等待与键盘状态 | `256,277,605,1298,6419,6618,6781,6794,7007-7008,7633,7653,7663,7710` |
| 12. 循环、阶段/流程所有权 | `75,704,793,1062,6424,6431,6444,6798-6800,6846,7799` |
| 13. 系统存档、全局存取与角色档 | `147,480-481,6806,6997-6998,7648,7756,21672-21673,21675` |
| 14. CSV/ERD 名称与变量元数据 | `119,152-153,674,715,1237,1239` |
| 15. 角色实体/人员槽生命周期 | `143,146,7209,7220,7443,7445,7630` |

| 建议顺序 | 可交付清单；成功判据不是再跑一次原命令 | 证据 |
| --- | --- | --- |
| 第一波 · 整类语义 | 主攻签名/REF、写轴、数组布局、声明/VARSIZE、表达式（含三元及 IFRAND）；与调试、呈现、CSV、普通循环按纯语义和既有能力修。先区分声明位置、读写副作用与调用域。 | `ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_性交系コマンド.ERB:1277`；`ERB/イベント関連/妊娠関連/出産経過.ERB:44`；`ERB/コマンド関連/COMF/日常系/COMF464 特殊地域間移動.ERB:124` |
| 第二波 · 定域适配及裁定 | 系统存档/角色槽分开；持久化、共享写、DT/SQL/XML、等待、阶段路由逐项对照站点和能力。CALLSHARP、运行时目标、身份不明或未授权文件访问保留拒绝，不能为启动放宽全局策略。 | `ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_SLOT.ERB:12-13`；`ERB/魔改内容/qol/隨時操作存檔.ERB:270,376`；`ERB/SHOP関連/TEST.ERB:10-13`；`W3/wave58-fresh/native.etw.report.json:1#/authorizedCompatSites` |
| titleBound=true 的判定 | 两波是排程，不是充分性证明。现有输入缺 lowering 后每个启动单元的完整必需目标集、FORM/作者的实际绑定和可替代 compat 边。只有逐边区分“必须编体 / 合法宿主终点 / 不可达”，并在既定集成批次看到 titleBound=true，才可报清空；本次实际仍 false。 | `W3/wave58-fresh/native.etw.report.json:1#/titleFailure`；`W3/wave58-fresh/native.etw.report.json:1#/diagnostics/527`；`s13-w3-leaves.log:1`；`E/GameProc/Function/Instraction.Child.cs:3837-3856` |
