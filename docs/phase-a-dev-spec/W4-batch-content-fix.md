# W4 · 按共因补齐共享行为、真丢编与主线内容

## 1. 目标与依赖

输入是 [00 的生效分层](00-CONTRACTS-AND-RULES.md)、W1 的 sources.csv 与 missing.csv、W2 的执行和等待服务、W3 的全量编包与统一读取入口。先解共享根因再重编受影响集合，一次扫描所有可选作者，交 W5 同一套可玩的候选、宿主、表、资源与配置。

## 2. 源码锚点与文件写白名单

|定位|文件与行号（只读定位，写权另列）|
|---|---|
|阿吽|`B/rev23-跳过.csv:120–121`|
|阿吽|`K/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_日常系コマンド.ERB:17–32,24–7795,584,584–626,636–686,675–683,1302,1335–1338,1529,2287,5660`|
|阿吽|`K/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB:24–34,78–84`、`P/COMMON_KOJO.ERB:14–29,14–68,55–68`、`P/KOJO_MESSAGE.ERB:238–277`|
|阿吽|`T/kojo22_g.py:38–39,63–101,250–269,250–289`、`T/kojo_candidate.py:635–659,1036–1059,1112–1119,1353–1436`|
|计数|`R/CSV/CFLAG.als:301–302`、`R/ERB/イベント関連/妊娠関連/BIRTH.ERB:15–29`、`R/ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB:359,407,564–565,584–598`|
|计数|`T/kojo_finish_b.py:48–57,91–93,340–343`、`T/kojo_finish_a.py:435–437,466,1149–1150`|
|表达式|`T/terms.py:870–872,1063–1184,1063–1123,1102–1123,1427–1461`、`T/compiler.py:1186–1265,4023–4055,4579–4608,4893–4916,4945–4952,6596–6621`|
|表达式|`R/CSV/_Rename.csv:76`、`K/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB:6088–6092`、`G/N01Terms.cs:121–128,204–222,305,360`|
|表达式|`E/GameData/Variable/VariableToken.cs:1275,1310–1319`、`G/N01Loader.cs:1385–1422`|
|表达式|`E/GameData/Expression/OperatorMethod.cs:301,368–384,464`、`E/GameProc/Process.cs:520–575`|
|表达式|`K/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB:3888,3960,4026,4099`|
|输入|`G/NextBridge.cs:48–75,117–180,191–236`、`G/NativeInputAuthority.cs:33–82`、`G/NativeDecision.cs:16–64`|
|输入|`G/EmueraConsole.Next.cs:120–155,364–417`、`G/NextWorkbench.ScrollReading.cs:133–159,321–375`|
|输入|`packages/runtime/RuntimeSession.cs:40–77,154–211`|
|存读|`G/N01CoreActions.cs:49–50`、`E/GameProc/Process.SystemProc.cs:838–855,932–947,995–1062`|
|存读|`G/EmueraThread.NextCheckpoint.cs:186–249,275–304`、`G/WaitCheckpointStore.cs:25–32,54–70`|
|存读|`G/NextWorkbench.Checkpoints.cs:361–389,452–486`、`T/launch.py:180–235,436–496`、`K/017 Alice [アリス]/アリス/M_KOJO_K17_イベント.ERB:619–620,800`|
|作者|`T/kojo_slots.py:220–273,416–427`、`T/kojo_dispatch.py:237–263`、`P/EVENT_MESSAGE_COM.ERB:16–25`、`T/kojo_public_events.py:12–39,60–87`|
|作者|`T/kojo_state.py:39–63,112–126`、`R/ERB/ステータス計算関連/COUNTER/COUNTER_脱衣.ERB:67,67–79`|
|Mod|`G/ModManifest.cs:34–85`、`G/ModRegistry.cs:23–103`、`G/ModMount.cs:24–58,139–166`、`G/ModHookPipeline.cs:98–130,147–180`|
|Mod|`G/ModStateStore.cs:44–108`、`G/ModVmHooks.cs:505–523`|
|行动|`R/ERB/イベント関連/BEFORETRAIN.ERB:12–50`、`R/ERB/イベント関連/EVENTCOMEND.ERB:8–48`、`R/ERB/イベント関連/AFTERTRA.ERB:4–60,1183–1210`|
|行动|`R/ERB/イベント関連/EVENTTURNEND.ERB:1–42`、`T/kojo22_f.py:302–385`、`T/kojo22_w.py:23–65,280–314`|
|呈现|`T/kojo22_s.py:78–108,127–145`、`T/kojo22_h.py:153–160,267–279`、`G/NextWorkbench.MediaRuntime.cs:210–273,288–344,418–505,613–639,691–734`|
|呈现|`G/NextWorkbench.ScrollStage.cs:78–108,166–242`、`G/N01Sound.cs:14–46`、`G/NextWorkbench.GameAudio.cs:16–69,98–134`|
|写手|`tools/content/source.py:19–34,88–117`、`A/fragment_anchor.py:40–62,108–126`、`integrations/kojo/pro03/editor.py:18–45,557–577,807–814`|
|写手|`A/document.py:49–118`、`A/workspace.py:112–221`、`A/publication.py:28–67`|
|补链|`T/kojo_delta.py:55–79,189–243`、`T/kojo_fairies.py:60–66,279–291`、`T/kojo_candidate.py:1499–1534`|
|续读|`G/Process.NextCheckpoint.cs:39–44,52–100`、`G/VariableData.Next.cs:10–37`、`G/NativeRandomCheckpoint.cs:8–24`|
|写入|`A/editor_service.py:246–275`、`A/editor_translation.py:76–127,170–192`、`A/editor_mcp.py:166–223`|

**修改白名单**。每行首列为目录，后列为该目录中的准确文件名。仅在对应根因成立时改动。

|目录|允许修改|
|---|---|
|T/|compiler.py、terms.py、kojo_candidate.py、kojo_slots.py、kojo_dispatch.py、kojo_public_events.py、kojo_state.py、launch.py|
|T/|kojo22_f.py、kojo22_g.py、kojo22_h.py、kojo22_s.py、kojo22_w.py、kojo_finish_a.py、kojo_finish_b.py。仅确证丢编才改 kojo_delta.py、kojo_fairies.py|
|G/|N01Terms.cs、N01Loader.cs、NextBridge.cs、NativeInputAuthority.cs、NativeDecision.cs、EmueraConsole.Next.cs、NextWorkbench.ScrollReading.cs|
|G/|N01CoreActions.cs、EmueraThread.NextCheckpoint.cs、Process.NextCheckpoint.cs、WaitCheckpointStore.cs、NextWorkbench.Checkpoints.cs、VariableData.Next.cs|
|G/|ModManifest.cs、ModRegistry.cs、ModMount.cs、ModHookPipeline.cs、ModStateStore.cs、ModVmHooks.cs|
|G/|NextWorkbench.MediaRuntime.cs、NextWorkbench.ScrollStage.cs、N01Sound.cs、NextWorkbench.GameAudio.cs|
|A/|fragment_anchor.py、document.py、workspace.py、publication.py、editor_service.py、editor_translation.py|
|仓库根|`packages/runtime/RuntimeSession.cs`、`tools/content/source.py`、`integrations/kojo/pro03/editor.py`|
|tests/|test_n01_kojo_candidate.py、test_n01_runtime.py、test_n01_tail_media.py、test_editor_translation.py|

- **允许新增** `T/kojo_scope.py`、`T/kojo_action_hooks.py`、`G/KojoHost/ActorBinding.cs`、`T/scan_routes.py`。只增加一个批量验收脚本 scan_routes。诊断来源取 D2–D6 的具体路径与行段。
- R/P/K、B/V/E、W1 两表、所有输入 CSV、既有规则与真实存档只读。禁改核心 ABI、包格式和性能阈值。Phase B 含 Tier 2 专属玩法禁止开工。

## 3. 工业化批处理与实施要点

### 共享根因先修一次

1. **人物解析**。50,967 个 CFLAG 槽表达式中有 6,571 个数字目的项。ActorBinding 区分 NO、字面槽、ARG、遍历变量与别名，按本次操作和当前身份表解引用，缺席走原未命中。禁止统一替成 TARGET。U70268 的 [[小铃]] 对照 70，换位后查 1080 本次热潮、1081=40+RAND:41、1082 清零，核旁观者和下一抽。
2. **表达式和所有权**。161 个隔行 SIF，旧可对读 113。跳过空行或注释后控制一条完整语句。限定 LOCAL 按声明所有者解析，区分入参、动态帧、静态私有与持久 #DIM。四处阿燐表达式中 K36_MASTER_LOVER_NUMBER(2,1) 各求两次，按序核 RESULT、减法、比较、RESULTS 及下句。短路未选支不读不写。
3. **输入与地文**。按 WaitKey 和 optionId 查当前请求。优先 PRI_GENERAL，未激活才查分项。位 0 屏蔽地文、位 1 屏蔽口上。其他开关允许时 0 两者、1 仅口上、2 仅地文、3 均静默。先图，再地文，再作者色与正文。正文返值单独写 KOJO_RESULT，不能复用屏蔽位。非法值回本轮，历史与设置不能消费输入。原件 ONEINPUT 命中 0，不能宣称覆盖或改为整数输入。
4. **双槽和等待**。普通档遵守 SAVE/LOAD 时机，等待点沿用整链守卫。116 个动态量与等待共存候选逐类核寿命。隔离校验包、表、帧、作者、Mod、屏幕、游标与 RNG 后再换世界，重建缓存与 WaitKey。混合帧 CHECKPOINT_MIXED_STACK，动态引用 CHECKPOINT_DYNAMIC_REF。坏档、中断或缺依赖不得污染旧槽、previous 或当前会话。
5. **作者与公共调用**。从原 205 条声明双向对照实际选择器，137 角色、204 个不同角色槽、52 多槽，97/1 保留两出处。按实际作者、事件和变体查六元键。仅在原生会回退且存在同前缀 00 时调用。保留首次与重复、醒睡、关闭、颜色和返回。DATUI_BOTTOM_LATE(ARG,1) 清实际参数人物的装备，另一人不变，公共写后即读。
6. **Mod 隔离**。仅接既有清单和钩。以 owner、私有 ID、版本和许可定位状态，作者不能充当 owner。依赖顺序确定后才挂载，重复或冲突显式拒绝。两个已准 Mod 交换枚举顺序、启停、换作者和冷读后核各自值，取消或异常不重复提交。
7. **日程和行动**。BEFORETRAIN 分新入和读档。EVENTCOMEND 等途中交互结束再确认到达与复位。AFTERTRA 按实际参与者、支付者、受益者、PAID 与完成时点处理成长和后续事件。EVENTTURNEND 分开日清与持久字段。保留资格、时段、天气、在场、主动事件与合法静默。取消不结算，昨日档改选不继承另一分支。
8. **共享图文**。组 12/15 及 45 走同一呈现服务，按事件代次管理背景、双层人物、表情、字色、音轨、等待与复原。过期回调无效。回顾不重播声音，静音不改状态，缺资源显示明确定位并按原生规则处理。快进不替用户选择。
9. **写手**。从回顾反查来源，按工程、作者、事件、段与字节范围唯一定位。重名列出候选。纯文本 .story 与 ERB 分开保留编码、BOM、换行、注释和未知结构。保留 W1 的共同校验与本地 diff 确认。外改先重定位再确认，冲突不覆盖。隔离构建、挂载、回顾再恢复，用户无需写机器字段。

### 阿吽海外版 COM300 · 组 01 与 50

D6 行 120、121 是一个父子链。17–23 行父入口 `M_KOJO_EGG_MESSAGE_COM_K120_300` 第 21 行调同名后缀 _1 的 24–7795 行，正文 4,898 条、74,354 字符。另一作者 10 条、133 字符。U81114/U81115 只有标识和颜色，U6000 op 162/166 虽有 33,814/69 目标，均不能证明海外版正文已接通。

|先后|直接阻断与最小修复|独立判据|
|---|---|---|
|a　状态|`R/CSV/CFLAG.als:301–302`，`R/ERB/イベント関連/妊娠関連/BIRTH.ERB:15–29`，`R/ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB:359,407,564–565,584–598`。核对真实计数的写入、清除和加载恢复，按 CFLAG 9171（BirthEventsCount）和 9170（WithChildCount）分别绑定事件次数和当前数量，解决正文 1302、1335、1336、1338。`T/kojo_finish_b.py:48–57,91–93,340–343` 已有 KFB_BIRTHS 线索，`T/kojo_finish_a.py:435–437,466,1149–1150` 有另一角色的适配。先确认实际入包与读写者，禁止把两者混用或另建平行计数。|实际经历前后、数量 1 与多于 1、读档后，选中的句子与数词一致。对话只读不递增，聚合旧档缺值时不以 0 猜测。|
|b　名称与地点|正文 1529 核实衣物名称及嵌套格式调用，2287 核实地点常量，5660 核实范围表达式与边界。查 `T/terms.py:1063–1184,1427–1461` 和 `T/compiler.py:4023–4055,4579–4608`。按合法符号域修复，先判断是名称、方言还是原稿异常。|两套装备得到各自名称。地点范围两端及范围外各进正确分支。不能识别的原稿保留阻塞与定位，不截断输出。|
|c　选择回跳|正文 584、675、683 与 `T/compiler.py:1186–1265,4893–4916`。将选择明确编为本地重选与等待续点，保持跳回前的效果，阻止跨作用域乱跳。|无效输入、重新选择和有效提交分别到正确等待点，已执行的扣除或赋值不重复。|
|d　交付|a–c 闭合后在 `T/kojo_slots.py:220–273,416–427`、`T/kojo_dispatch.py:237–263` 沿用原作者选择和地文判断，编为显式事件键。由完整正文接通父事件，缺失必需依赖时不发布半个入口。|用正常选项选择海外版并执行 COM300。达到 `TFLAG:193 = -3` 或原件相同愤怒条件时出现 30–32 行指定反馈并返回。另走普通分支、默认作者、关闭口上三种对照，核对颜色、等待、地文、返回、下一动作。|

- a 与组 50 复用计数生产和恢复。魔理沙事件 15、25 分查妊娠类型、最近一胎数量与累计值，不能把类型、数量、事件次数互代。
- b 核 `PANTSNAME(EQUIP:TARGET:下半身下着２,120)` 两次及外层 IT_THEM_PANTIES，另核地狱和桃林～沙滩。c 在 584–626 选表情 0…5，636–677 选姿态 0…5，99 退上层。679–686 的 ASK_YN 在 RESULT 非零时重选，0 时拍照一次。
- d 必须从正常菜单选择 _EGG，不给原作不存在的 00 造入口。四步各有独立观察，缺任一步都不能用父页可达销账。

### 来源补链与事件批处理

- 只取 W1/missing.csv 已确证的 MISSING 源区间。按直接根因分组修导入、路径拆分、作者绑定、依赖或发送者，反向找受影响消费者，重新编译并核去向为 PACKED 或 MAPPED。空表打印缺失行数 0 和来源分母，跳过补链。
- 读 W1/sources.csv 打印三妖精 30 文件、224 段与觉 42 文件、920 段的实查分类。特别核 F001/003/004/005 共享输出、F002 字符画和 F007 异名来源。只修清单命中的区间。三妖精游泳等独立剧情不因恢复来源自动解冻。
- 事件账 D6 原 81 unmapped、42 base-only。下表直接由生效投影生成。先跑共用实现，再按原表每行的作者、入口、依赖、原阻因和独立对照查剩余差异。每组只维护一个根因实现，禁止逐事件填假返回。零字符事件仍须查后果。

|组|D6 跳过CSV行|事件|源字符|共因|批处理动作|
|---|---|---:|---:|---|---|
|01|120、121|2|74,354|阿吽海外版 COM300|按本页的 a–d 一起交付父、子与同作者路由|
|02|10、11、12、13、14、15|6|4,124|命令表未启用|查原登记、注释与其他真实发送者，保留原本不可达行为|
|03|16、17、18、19、20、21、26、27、28、29、30、31、32、97|14|12,289|父页未转发或另选|不直挂子页，97 单查 88→81_1|
|04|22、34、35|3|4,707|外层发送未证|分别追首次与模块发送，内部跳转不算外部触发|
|05|3|1|691|入店同行者表示不同|核准各实际调用传名字还是槽，保留合法旧入口|
|06|2|1|0|特殊对话多层重选|接真实选择、面罩条件、关系处理和返回|
|08|5、6|2|2,939|双方事件结算服务|复用 DIALOGUE_SEX 的参与者、经历、数值和等待|
|09|7、37|2|14,499|同场候选队列|补 TARGETSET_CHECK 的成员、排序、移位与退出，另查 RUNOFF 下游|
|12|23|1|24,196|多人物颜色切换|解析真实颜色参数，保留复色边界|
|14|25、36|2|0|自定义 SCOM 的发送身份|使用实际自定义编号和模块队列，保留各自姿势结果|
|15|33|1|9,332|人物双层图像覆盖|接 IMAGE_CHARA_OVERRIDE 与恢复，区分两个图层|
|17|40、41、43、44|4|0|同一行动前后钩|按真实时点订阅 tick、资格和听众，成功后才按参与者与 PAID 结算|
|18|42|1|0|既有状态加载与迁移|先核实 TF_NATIVE_MIGRATE 的版本和缺值语义，不在普通动作中重做|
|23|50|1|2,488|衣装解除和消息|保留已有数值修正，接真实卸装结果|
|24|51、52、53|3|7,187|衣物前侧属性查询|查询当前人物第 6 格装备属性，核验既有候选|
|25|54、55|2|1,151|场所与降雨守卫|用当前室内外、屋顶、禁雨与季节条件确认原分支|
|31|70、71、89、95|4|4,426|日事件选择与清理|核实共有的日事件派发与参与者来源，分别保留各自选择和清理|
|35|79、80、81、82|4|1,726|场所可用性查询|复用真实地图状态与复位，核验两个命令及其子页|
|36|84、85|2|813|临时立绘尺寸|保存并恢复切换前展示设置|
|42|96|1|805|作者配置版本|绑定配置与版本更新，保留旧副本|
|44|100、101、102|3|74,755|按钮默认值、回显和分支|查明默认和无效输入，保留原回显与分支结果|
|45|104、105、106、107、108、122、123、124|8|7,544|共享图文底层|先做背景开关、清除及头像层。104–108 另验差分合成与第六实参颜色，122–124 另验 CUTSCENESPEAK 与条件等待|
|50|113、114|2|5,721|妊娠类型与数量写回|与阿吽步骤 a 共用已证计数，分查类型、最近一胎数量的生产和恢复|
|51|115、116、117、118|4|2,113|共同分手记录|在真实关系变更处写入历史，许可和日常事件共用只读查询|

**Tier 1 共 24 组 / 74 事件 / 255,860 字符**。按原例触发或给出原生不可达的发送依据。分开记录实际触发、共因继承和仅入包，继承不得掩盖独立分支差异。

### 一次全量无头扫描

- `scan_routes` 调用真实作者选择器与包读取器，双向枚举菜单与作者声明。按槽进入可选配置，检查应有事件、正文或有依据的静默、公共依赖、返回与切出。输出首个缺口的角色、作者、入口、源行、包内目标和原因。只有标识、空体、异作者代填或漏槽都报 AUTHOR_BODY_MISSING。
- 将 D3 来源键和 D6 跳过行关联到最终包来源索引。180 文件 / 2,595 段、123 事件分别清账，交集 4 文件 / 8 段 / 38,132 字符仅在总量去重。Tier 2 仅冻结特殊玩法，仍须说明来源去向。无法分离来源与延期玩法时指出具体行，不降级。
- 使用 W2 的洁净构建命令重新生成实际宿主。扫描同时给出最终包、宿主、表、资源、配置与启用 Mod 的实际身份。保留对应文件供 W5 只读复用。扫描不能代替玩家实际触发。

## 4. 防跑偏红线

1. 禁止停用作者、缩分母、强塞 00、跳过必调、用颜色或别的作者代替正文。
2. 禁止将未决改为废弃、凭文件大小判丢编、全册手改、把延期列为已完成或夹带第三方单事件覆盖。
3. 禁止篡改原稿、直接改状态触发、引入第二世界或旧 JSON 回退。
4. 禁止静默吞错、削弱测试、只凭路由命中或原始字数相同宣布行为等效。

## 5. 最小必要验收

1. 用现有测试模块补四个业务用例。人物换位、SIF 假分支、嵌套读写与短路符合上述原件，旁人不受写入。
2. 阿吽 a–d 逐步满足独立判据，组 50 读回正确。海外版能从菜单发 300，默认版与关闭状态各保留原反应。
3. 四种屏蔽位、输入重试和日程取消不多结算。两名作者切入切出、公共回调和两个 Mod 的私有值不串。
4. 同包双槽与纯核心等待可继续，混合帧拒存，损坏恢复保住原档。共享图文两条独立调用链退出复原，回顾不多播放。
5. 写手单句修改仅触及所选源段，过期差异拒绝。挂载后回顾定位正确。
6. 全量编包一次，来源未决、未确认删改、真丢编均为 0。123/123、180/180 分别可追，Tier 1 的 74 个事件有实证或确证原生静默。
7. 全量扫描可选作者正文缺口 **0**。在隔离候选中移去实际选中正文只留标识、颜色和其他作者，扫描退出 1 并指出 AUTHOR_BODY_MISSING。正常 0，输入或来源不完整 2。

完整输入、独立摘要、RC 组装及签收顺序见[候选执行手册](W3-W5-candidate-runbook.md)。

```powershell
python -B -X utf8 tools/offline_build.py --upstream .local/release-040/host --source .local/b05-ytevjr2f/packages --dotnet .local/win-wave1/sdk9/dotnet.exe
python -B -X utf8 -m pytest -q tests/test_n01_kojo_candidate.py::test_author_and_aunn tests/test_n01_runtime.py::test_shared_state tests/test_n01_tail_media.py::test_shared_scene tests/test_editor_translation.py::test_story_roundtrip
python -B -X utf8 -m tools.n01.pack "$env:PA_SOURCE" "$env:PA_OUT/W4/native.etw" --native-rules --full --formal
python -B -X utf8 -m tools.n01.scan_routes --package "$env:PA_OUT/W4/native.etw" --sources "$env:PA_OUT/W1/sources.csv" --inputs "$env:INPUT_ROOT"
```
