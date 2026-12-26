| 18a · Wave 61 口径 | 独立单元／解释 | 证据（J 为单行 JSON；斜杠后为零基 JSON Pointer） |
| --- | --- | --- |
| 输入 | `J = W3/wave61-fresh/native.etw.report.json`；源路径均保留报告中的 ERB 相对路径。 | `W3/wave61-fresh/native.etw.report.json:1`；`s14-final-direct.log:1` |
| 物理首拒 | 以（源路径，函数头行）去重，一单元只算首拒。排除 11,110 条仅路由记录（`ambiguous author/event or parameterized route`）；剩余原因直方图与 `unitFailures` 完全相同。 | `J:1#/exclusions`；`J:1#/unitFailures`；`J:1#/blockedUnits` |
| 独立首拒 | **1,120** = 10,104 − 5,835（`callee at`）− 3,149（`blocked dependency`）；其中冻结 119，其余 **1,001**。调用点自己的参数/格式拒绝仍是首拒，不按 diagnostic.stage 盲删。 | `J:1#/unitFailures`；`J:1#/excludedIntervals`；`J:1#/exclusions/7`；`s14-final-direct.log:13` |
| 分桶规则 | 先去上述两类传播；CAP 按操作读/写/pure 聚合目标名，SPEC 按拒绝原因聚合形参名、定时选项和行号，语法诊断按原 code；不把不同能力笼统合成 CAP/SPEC。 | `J:1#/exclusions/6431`；`J:1#/exclusions/6331`；`J:1#/exclusions/6324`；`J:1#/diagnostics/1` |

| 含冻结／非冻结顺位 | 独立首拒（语法／能力） | 物理单元 | 首拒证据：具体命令或报告单元头 |
| --- | --- | --- | --- |
| 1／冻结 | unresolved source/event：原件／事件未解析，冻结 | 119 | `ERB/口上・メッセージ関連/個人口上/001 Reimu [霊夢]/灵梦-少女之梦/M_KOJO_K1_2_MARRIAGE.ERB:75`（单元头）；`J:1#/exclusions/1202` |
| 2／1 | CAP write：目标写权限（V、A、I、CALLNAME 等） | 79 | `ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_ENTITY.ERB:19`（单元头）；`J:1#/exclusions/6431` |
| 3／2 | unproven compound write axes：复合写入索引轴 | 65 | `ERB/DLC/MEDICINE/Drug_Calculation.ERB:125`（单元头）；`J:1#/exclusions/6478`；`s14-final-direct.log:1` |
| 4／3 | ref-argument：调用点实参未满足引用约束 | 60 | `ERB/BBAS_MOB/MOB_SET_COMBINATION.ERB:13`（命令）；`J:1#/exclusions/7` |
| 5／4 | unproved frame formal：私有调用帧形参未证明 | 49 | `ERB/BBAS_MOB/MOB_SET_COMBINATION.ERB:74`（单元头）；`J:1#/exclusions/6331`；`s14-final-direct.log:1` |
| 6／5 | CAP read：目标读取未获能力授权 | 37 | `ERB/CHARALIST_DT/TEMP_CHARA_LIST_BY_DT_FUNC.ERB:336`（单元头）；`J:1#/exclusions/6383` |
| 7／6 | unknown：原语句未被解析器识别 | 32 | `ERB/BODY_INFO/GET_BODY_SETS.ERB:113`（命令）；`J:1#/exclusions/76` |
| 8／7 | unsupported timed options：定时输入/等待选项 | 28 | `ERB/BATTLE.ERB:221`（单元头）；`J:1#/exclusions/6324` |
| 8／7 | unbound private borrow：未绑定的私有借用 | 28 | `ERB/BBAS_MOB/MOB_SYSTEM.ERB:528`（单元头）；`J:1#/exclusions/6335` |
| 10／9 | CAP pure：纯方法调用能力（如 SUMCARRAY） | 27 | `ERB/BODY_INFO/BODY_INFO.ERB:771`（单元头）；`J:1#/exclusions/6345` |
| 11／10 | function：表达式／函数调用拒绝 | 22 | `ERB/BODY_INFO/PRINT_STATE_BODYGRAPH.ERB:67`（命令）；`J:1#/exclusions/84` |

| 反向追踪口径 | 可证明的范围 | 证据 |
| --- | --- | --- |
| 显式终点 | 每个 callee 首拒按源路径＋命令行＋code 唯一对应一条诊断；以 via 最末项（源路径/行/事件）＋cause 聚类，逆计不同调用者单元；中继不重复计。5,835 单元落在 152 个终点。 | `J:1#/diagnostics`；`J:1#/exclusions/1`；`J:1#/diagnostics/1`；`s14-final-direct.log:4-5` |
| 具名补边 | 3,149 个依赖壳、1,221 个不同目标名。仅当给定名称在明确带事件名的首拒中只对应一个终点时补计；192 个壳匹配，另 2,957 个保留未知。名称比较忽略大小写，不按同名文件推断函数身份。 | `J:1#/exclusions`；`J:1#/exclusions/7971`；`s14-final-direct.log:16-19`；`s14-final-direct.log:27-28` |
| 排序解释 | 下表是**证据可归属的下游单元数**，不含叶子本身。无全量全边调用图；名边列单列，未归属者不能当已解锁或全图精确排名。并列第 15 名全部列出。 | `J:1#/diagnostics`；`J:1#/exclusions`；`s14-final-direct.log:16-19` |

| 扇出排名 | 叶子函数／直接拒因 | 源路径:命令行 | 显式 via | 具名匹配 | 合计 | 证据（首拒＋终点） |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | `M_KOJO_魅影之花_EVENT_K59_1`／`unknown` | `ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB:974` | 3,927 | 0 | **3,927** | `J:1#/exclusions/1`；`J:1#/diagnostics/1/via` |
| 2 | `K69_CALLKOJO`／`ref-argument` | `ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB:515` | 429 | 0 | **429** | `J:1#/exclusions/4032`；`J:1#/diagnostics/4194/via` |
| 3 | `GET_BASE_RESOURCE`／`missing-argument` | `ERB/ステータス表示関連/IMAGE.ERB:683` | 289 | 0 | **289** | `J:1#/exclusions/77`；`J:1#/diagnostics/79/via` |
| 4 | `FIND_LOVER`／`parameter-default` | `ERB/COMMON.ERB:3714` | 206 | 0 | **206** | `J:1#/exclusions/935`；`J:1#/diagnostics/1074/via` |
| 5 | `KEYTYPING`／`unknown` | `ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB:53` | 120 | 0 | **120** | `J:1#/exclusions/486`；`J:1#/diagnostics/580/via` |
| 6 | `tfdf_route`／`call-form-args` | `ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_DAILY_FILL.ERB:672` | 0 | 70 | **70** | `J:1#/exclusions/7834`；`J:1#/exclusions/7971` |
| 7 | `MOB_SET_MAP_DATA`／`dt-lazy-argument` | `ERB/BBAS_MOB/MOB_HASHMAP_HELPERS.ERB:140` | 67 | 0 | **67** | `J:1#/exclusions/8`；`J:1#/diagnostics/8/via` |
| 8 | `QOL_SORT_LIST`／`expression-function` | `ERB/ステータス表示関連/QOL_能力表示.ERB:300` | 47 | 0 | **47** | `J:1#/exclusions/108`；`J:1#/diagnostics/151/via` |
| 8 | `K69_CALLKOJO_EV`／`ref-argument` | `ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB:586` | 47 | 0 | **47** | `J:1#/exclusions/3998`；`J:1#/diagnostics/4160/via` |
| 10 | `tfdc_route`／`call-form-args` | `ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_DAILY_CARE.ERB:99` | 0 | 39 | **39** | `J:1#/exclusions/7892`；`J:1#/exclusions/7970` |
| 11 | `TNUM`／`expression-getnum-bank` | `ERB/COMMON.ERB:4525` | 31 | 0 | **31** | `J:1#/exclusions/119`；`J:1#/diagnostics/168/via` |
| 12 | `K69_AEGI_PATTERN_INS`／`unsupported-store` | `ERB/口上・メッセージ関連/個人口上/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_オート喘ぎ.ERB:81` | 25 | 0 | **25** | `J:1#/exclusions/4035`；`J:1#/diagnostics/4197/via` |
| 13 | `add_banquet_fill_participants`／`debug-if` | `ERB/fromEN/Addition/Banquets/Add_Banquet.ERB:464` | 0 | 23 | **23** | `J:1#/exclusions/6485`；`J:1#/exclusions/6638` |
| 13 | `FADE`／`repeat-bound` | `ERB/魔改内容/PRINT系/Visual_Effects_&_Animations.ERB:592` | 23 | 0 | **23** | `J:1#/exclusions/681`；`J:1#/diagnostics/810/via` |
| 15 | `SET_UPDATECHECK`／`function` | `ERB/魔改内容/Misc.ERB:225` | 21 | 0 | **21** | `J:1#/exclusions/111`；`J:1#/diagnostics/154/via` |
| 15 | `QOL_GETVAR`／`expression-function` | `ERB/魔改内容/Misc.ERB:673` | 21 | 0 | **21** | `J:1#/exclusions/113`；`J:1#/diagnostics/156/via` |

| S15 取舍 | 可操作结论 | 证据 |
| --- | --- | --- |
| K59 是首查点，不是 3,927 个独立修复 | 传播链在 `KOJO_MESSAGE_SEND:194` 汇到 K59 `:974 unknown`；同文件 `:914` 单元物理首拒是冻结 unresolved，`:121` 又是另一条具名依赖。不能把 :194 当叶子，或把 K59 本体登记为直接 unknown。 | `J:1#/diagnostics/1`；`J:1#/exclusions/3528`；`s14-final-direct.log:15`；`s14-final-direct.log:26` |
| 大具名壳不是已证叶子 | `recover` 128、`fsyn_cn` 113、`kojo_option_item` 103、`睡眠時間` 102、`k17_rs` 101 是具名入边数；指定输入未给足唯一拒绝终点，不混入叶子榜。 | `J:1#/exclusions/6397`；`J:1#/exclusions/6761`；`J:1#/exclusions/7408`；`J:1#/exclusions/6352`；`J:1#/exclusions/9370` |
| 95% 门槛 | 当前 110,554/120,658 = 91.63%；达到 95% 至少需再编通 4,072 单元。前三终点覆盖 4,645 个**不同首拒链**，不代表能新增 4,645 个已编单元：后续拒因未曝光。 | `J:1#/compiledUnits`；`J:1#/units`；`J:1#/diagnostics/1`；`J:1#/diagnostics/4194`；`J:1#/diagnostics/79` |
