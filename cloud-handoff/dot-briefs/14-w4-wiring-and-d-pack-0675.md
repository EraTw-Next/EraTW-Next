|坐标（以下缩写均为实际路径；冒号后为函数/物理行）|定位|
|---|---|
|T＝`tools/n01`；G＝`integrations/gemuera`；H＝`G/KojoHost`；Q＝`packages/kojo-core`；R＝`eraTW4.981-261127-SHISHASOSEI-ref`；A源＝`R/ERB/口上・メッセージ関連/個人口上/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_日常系コマンド.ERB`|T/pack.py:_full_build/458–484；T/kojo_slots.py:AUNN_COM/34–37|
|W＝`D:/AI_studio/ERATW-NEXT-work/phase-a`；J＝`W/W3/wave52-fresh/native.etw.report.json`；S＝`docs/phase-a-dev-spec/W4-batch-content-fix.md`；13a/b＝`W/dot-briefs/13-w4-parallel-l3-plan-{3472,3cb2}.md`|J 是单行 JSON，以 `J:1#字段/筛选键` 精确定位；T/pack.py:_full_build/505–509；S:94–121；13a:57–68；13b:40–55|

|主线挂点（4 处，拆成 10 个操作）|已实现／精确插位与动作|不可破坏的条件／拒绝行为|
|---|---|---|
|1 · A 计算双证|T/kojo_candidate.py:full_inventory/1792–1810，取得 `groups` 与已核 `digests` 后：`admit = aunn_com300_sources(groups, digests, build.symbols) if build is not None else {}`；实现 T/kojo_slots.py:aunn_com300_sources/40–64。|实本 SHA、非禁隐式目标、海外菜单唯一 1→_egg、父 17:21 调子 24、末返回 7791 同时成立。测量态、换书、缺一页均不得准入。|
|2 · A 仅解除两张票|T/kojo_candidate.py:full_inventory/1739–1757,1825–1827,1874–1885：由 `gaps[(p,s)]` 在合并区间前逐项筛 `(p,s,end,fid)`，仅当 `admit` 中对应六元键等于 `event_keys[(p,s)]` 时从执行否决中略过；两键成对。|只消 D6:120[17,23]、121[24,7795]。原账、原字节范围和 pin 审查保留（同函数/1850–1865,1905–1906）；其他同址 W1、语法、依赖和作者约束照旧，不以进口证明已打包。|
|3 · A 的 TALENT 312|A源:1335–1338 在固定人物 120 读 PREGNANCY_TYPE；R/CSV/Talent.csv:257 与 R/CSV/Talent.als:201,216 核实是 312，注释旧号 310 不生效；T/symbols.py:game_aliases/1004–1024、T/batch.py:2736、T/binary_pack.py:34–38 已有 CSV 别名与二轴 TALENT。|**列名及通用读已覆盖，不要重造服务**。T/kojo_finish_b.py:pregnancy_reads/19–45 仅返回 CFLAG 9170/71/72，不是类型；tests/test_n01_kojo_candidate.py:test_author_and_aunn/39–65 无 1337 列号专断。组50类型生产、冷读及海外路由端到端仍 UNVERIFIED（S:79,118）。|
|4 · B 接发布成功支|T/pack.py:_full_build/509–524：在 523 的 ETW 读回相等后、524 `return 0` 前调用 `from .character_art import publish_f002`、`publish_f002(root, output, sha256(data).hexdigest())`。|守住 W1 conservation、titleBound、限额、verify_package、来源散列与读回；失败分支不产新侧车，不能在写 report 前调用。|
|5 · B 交付只有一对|T/character_art.py:publish_f002/71–96 复核原件、页表，写 `<ETW>.f002`，包内嵌本轮 ETW SHA、两者合计≤171000000 B；G/N01Loader.cs:BinaryArt/113–130,173 已从同名侧车读，G/F002CharacterArtAdapter.cs:F002Archive/23–43,64–67 实际拒错配。|写侧车失败不得返回 0。当前 ETW 先发布且新输出路径不可复用（T/pack.py:463–465,521）；只撤本轮不完整候选或由一次性候选目录整体发布，勿碰已有副本。|
|6 · C 接布局|T/binary_pack.py:full_layout/3108–3115：在 `bound` 判定后、`pending=set(keys)-…` 前，对装有 W4 链的库存调用 `ei,ep,ev = register_frame_routes(inventory,programs,provenance,routes,host_frames)`；T/pack.py:_full_build/476–485 已执行 `install`。|无 W4 的旧入口保留原三元组；T/kojo_relink.py:register_frame_routes/402–425 仅 linked、真发送点、真正文、未重复且有资质才收，非空布局无资质就跳过；不从 CLI/包内自报资质。|
|7 · C 计量与编码分开|T/binary_pack.py:full_layout/3086–3091,3114–3124,3143–3154：用变更后的 routes 算 pending／routed，用原 inventory/programs 算 units／compiledUnits，只给 `encode_programs(ep, ev, routes=routes+dispatch, …, inventory=ei)` 传扩展三元组。|T/kojo_relink.py:register_frame_routes/427–437 的 shim 是新 block、非新原件。只消掉真正发出的六元键的“被参数挡住”路由诊断，不抹真实冲突，不登记有参裸入口。|
|8 · C 主机锁定发送者|H/KojoSession.cs:Start/286–295,Run/401–417：给可信 KOJO_MESSAGE 调用路径增加带六元键、sender SHA、原件行、原帧有类型值的入口；普通 Start 若为非空 shim 必须拒；在 Clear/epoch++ 前校验当前帧和路由。|T/kojo_relink.py:INPUTS/14–26,plan/180–194；106/196→ARG3,4；194→ARGS2,ARG3,4；498→实参空；786 是 IRAI 别混进35。只把实际具备发送侧实现的契约交给构建。|
|9 · C 首帧实参注入|H/KojoSession.cs:Run/421–431 不能只改构造器：同路由复用图也须每次 start 注入。Q/Execution.cs:Dispatch/118–145 在首帧建立处把已校验实参送给 `Frame.Create`；Q/Frames.cs:Create/30–39 顺序拷到 shim locals，余局部才用默认。|匹配布局类型/长度、sender/owner/epoch；不改 v1、不把 Start 伪装为 Restore，Continue/Resume 不重注、不二读、不重耗 RNG。非空 sender 拒绝时不改路由/代次。|
|10 · C 漏接数的含义|T/kojo_relink.py:frame_adapter/366–399,register_frame_routes/421–435；tests/test_phase_a_routes.py:test_parameter_root_w4_relink_delivers_original_sender_operands/354–379,469–475：27 个双整数＋7 个文本/双整数＋1 个真省参，共 35。|34 个须发送者有类型值，1 个可按原件省参/被调方声明缺省；目前发现键不等于发出键。无来源、错作者、非活体或未编出正文均不得计通。|

|D 共享底座|已实现的可复用部分|真正剩余（业务与实包分账）|
|---|---|---|
|人物与词法/控制流|G/ActorBinding.cs:EnsureSameRoute/136–153,IsCurrentCallback/154–166 有身份/代次；T/kojo_scope.py:validate_route/102–112 有域；T/terms.py:slot/1674–1688 区分显式/隐式轴；T/compiler.py:statement/5367–5399 认识 SIF。|不能把这几处等同全体 NO→槽、ARG/循环/别名换位、缺席原分支；U70268 对 1080/1081/1082 及下次 RNG、限定 LOCAL 与阿燐四处求值仍无阶段等效证据。S:19–21,63–64；13a:66。|
|输入／地文四态|G/NativeInputAuthority.cs:BeginConsume/77–82、Q/Execution.cs:Accept/166–181 已校旧等待；原发送流程 R/ERB/口上・メッセージ関連/KOJO_MESSAGE.ERB:238–251,256–277 有 PRI_GENERAL→分项、两个独立 bit、图先出与独立 KOJO_RESULT。|在当前原生作者路由验证 0＝两者、1＝仅口上、2＝仅地文、3＝静默，区分返值与 mask；非法选择留原 WaitKey。局部输入权存在，不证明四态都抵达；S:65,116；13a:66。|
|双槽／等待点|G/WaitCheckpointStore.cs:SaveManual/24–34,Write/63 起已有 previous/独立槽；G/EmueraThread.NextCheckpoint.cs:NextCommitCheckpoint/64–76,379–382 有提交守卫；Q/Execution.cs:73,96–97 明拒 mixed stack/dynamic ref。|缺的是同一候选上双槽冷读、坏档/中断不污染当前与 previous、重建 WaitKey/RNG 和 116 候选分类收据；不是重写存盘格式。S:26–27,39,66；13a:67。|
|既有 Mod|G/ModRegistry.cs:Resolve/23–103、G/ModStateStore.cs:Register/16–26,Prepare/60–92、G/ModHookPipeline.cs:108–130,172–185 已有依赖顺序、按 id/版本准备、取消、事务提交。|未见 W4 同两 Mod 交换枚举/启停、换作者、分别冷读且失败不重复提交的行为配对；不能把作者作为 owner，也不新造 Mod 框架。S:30–31,68；13a:67。|
|日程／行动|T/kojo_action_hooks.py:ACTION_HOOKS/17–25 明言只注册不执行；T/kojo22_f.py:install/302–377 已有特定人物的 BEFORETRAIN/EVENTCOMEND/AFTERTRA 接线；T/kojo22_w.py:_weather/23–38 已有刷新。|区分新入/读档、移动途中真正到达才复位、PAID 与参与/支付/受益者、取消不结算、日清字段与持久量。对应 17/18/25/31 等，不另加到 13 组内。S:32–33,69；13a:66。|
|D 分母与可验性|13a:64–68 的 A2＋B4＋C5＋D13 与 T/kojo_relink.py:TIER/23,plan/203–238 的 C 已接 42 一致；不能照 13b:55 再把42计给D。|J:1#nonExecutable、#exclusions、#pendingEvents 逐原件 (path,首行) 交叉：13 组 32 项均直接命中 unresolved，32 个不同址，与 C 的26条 D6 来源零同址；T/pack.py:_full_gate/448–455 尚不解除。**13 组未闭环，不是13套底层均缺失**；其中可判定合法静默，不要求强制触发。|

|D 组（实际32个原件首拒）|D6 跳过表行号（非原件行）|精确原件样本；各组独立缺口|
|---|---|---|
|17（4）|40,41,43,44|R/ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_NATIVE.ERB:@M_KOJO_三妖精_EVENT_K5_EVENTCOMEND/52；S:107；T/kojo22_f.py:install/302–377 已有指名钩；缺四真实 tick 在中断、取消、参与者与 PAID 条件下的投递/结算。|
|18（1）|42|R/ERB/口上・メッセージ関連/個人口上/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_NATIVE.ERB:@M_KOJO_三妖精_EVENT_K5_AFTERTRAIN_BEGIN/62；S:108；G/ModStateStore.cs:Prepare/60–92 处理已登记版本，不能替代 TF_NATIVE_MIGRATE；缺入场时按旧版本、缺值条件一次迁移。|
|23（1）|50|R/ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/华扇-金水科工/M_KOJO_K43_1153_事件系.ERB:@M_KOJO_TPP_EVENT_K43_9/1709；S:109；T/kojo22_w.py:_outfit/109–117 明限婚装；不能据此认领华扇解除后数值与消息。保留已有数值修正、接实际卸装。|
|24（3）|51,52,53|R/ERB/口上・メッセージ関連/個人口上/043 Kasen [華扇]/華扇/M_KOJO_K43_コマンド.ERB:@M_KOJO_MESSAGE_COM_K43_330/3812；S:110；T/kojo22_w.py:_front/49–63 已有前侧属性 CASE；三入口须从当前人物第六装备格取值，不能拿静态表存在当行为通过。|
|25（2）|54,55|R/ERB/口上・メッセージ関連/個人口上/135 Mike [ミケ]/三色之花/M_KOJO_K135_日常系指令.ERB:@M_KOJO_三色之花_MESSAGE_COM_K135_410_1/4724；S:111；T/kojo22_w.py:_weather/23–38 有刷新矩阵；两原入口尚须实际屋顶、室内外、禁雨、季节守卫。|
|31（4）|70,71,89,95|R/ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB:@M_KOJO_EGG_EVENT_K60_2/2390；S:112；T/kojo_action_hooks.py:ACTION_HOOKS/17–25 只定义签名；四个日事件对各自参与者、选择和清理建立发送证据。|
|35（4）|79,80,81,82|R/ERB/口上・メッセージ関連/個人口上/011 Marisa [魔理沙]/eraTW用霧雨魔理沙口上ver,0.03/M_KOJO_K11_日常系コマンド.ERB:@M_KOJO_MESSAGE_COM_K11_350/2530；S:113；地图运行态非可用性回执；两命令两子页须读当前场所、命中时复位且不串人。现状按 S:113 和 J 同址首拒，不宣称查表函数不存在。|
|44（3）|100,101,102|R/ERB/口上・メッセージ関連/個人口上/059 Koakuma [小悪魔]/魅影之花/M_KOJO_K59_2_事件系.ERB:@M_KOJO_魅影之花_EVENT_K59_1/914；S:116；Q/Execution.cs:Accept/166–181 区分默认与非法响应；三事件仍缺原默认、回显及分支去向的实际作者链。|
|51（4）|115,116,117,118|R/ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB:@M_KOJO_EGG_EVENT_K60_PERMISSION_1/9108；S:119；T/kojo_finish_b.py:78,379 已知 Parsee 状态名；缺关系改变时唯一写入与四个许可/日常入口同源读回。|
|05（1）|3|R/ERB/口上・メッセージ関連/個人口上/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB:@M_KOJO_EVENT_K70_1_ENTER_SUZUNAAN/1893；S:100；入店同行者：T/kojo21_c4.py:16 已识别入口；核实两方传入姓名还是槽，逐调用保留原合法样式。|
|06（1）|2|R/ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_everyday_commmands.ERB:@M_KOJO_EGG_MESSAGE_COM_K51_300/24；S:101；界面已有等待授权（G/NativeInputAuthority.cs:33–82）；接多级重选、面罩、关系处理及返回，零字符不是可删事件。|
|08（2）|5,6|R/ERB/口上・メッセージ関連/個人口上/051 Nitori [にとり]/Nitori/M_KOJO_K51_events.ERB:@M_KOJO_EGG_EVENT_K51_21/2734；S:102；T/kojo22_h.py:_dialogue/104–133 已投影 DIALOGUE_SEX 与历史；缺两人物参与者及状态、经历、等待的真实结算对。|
|09（2）|7,37|R/ERB/口上・メッセージ関連/個人口上/060 Parsee [パルスィ]/Parsee/M_KOJO_K60_2_イベント.ERB:@M_KOJO_EGG_EVENT_K60_17/5441；S:103；T/kojo22_h.py:prepare/168–170 已取 TARGETSET_CHECK/RUNOFF；仍须把两原入口连回同场成员顺序、移位及退出。|

|wave52 独立首拒 Top 5（保留被拒对象，只折叠诊断行号）|直接单元|定位、S12 排除边界|
|---|---:|---|
|1 · unresolved source/event|1,238|T/kojo_candidate.py:full_inventory/1874–1884；J:1#unitFailures[unresolved source/event]。按被冻结区间与函数相交先拒，非首错后续；既不是 1,238 个缺实现，也不等价于阻止 pack 退出0。|
|2 · SPEC_CONFLICT: unproved frame formal AA|136|T/binary_pack.py:_frame_unit/946–955；原例 R/ERB/COLOREDMAPS/COLOREDFIELD.ERB:1–4（REF 文本向量），J:1#exclusions[该文件,1]。这是 AA 类型/形状/实际借用证明，不是 C7 大帧额度、也不是 C5 卡牌写回。|
|3 · function at <源行>|71|T/terms.py:parse/2199–2218,_builtin/885–891,921–925；例 R/ERB/BBAS_MOB/MOB_ADAPTER.ERB:186,392 为 SPRITEPOSX。此为同一诊断类，未推断71个同一函数；R/ERB/魔改内容/Misc.ERB:712,719 首拒 GETVARS，嵌套有 TOINT 不等于本单元因数值 TOINT 首拒。J:1#unitFailures。|
|4 · ref-argument at <源行>|57|T/batch.py:_procedure_borrows/1231–1259,link_form/1998–2001；R/ERB/BBAS_MOB/MOB_SET_COMBINATION.ERB:5–13 为动态调用借用；不是 57 个 C5 卡牌发送者，也不能给所有 REF 裸写权限。J:1#unitFailures。|
|5 · SPEC_CONFLICT: unproven compound write axes|54|T/kojo_core.py:store/696–704；J:1#exclusions[ERB/CASINO/CASINO.ERB,1541]，原函数 R/ERB/CASINO/CASINO.ERB:1541。保住轴只求一次及 RHS 顺序，不是跳过写权限检查。|
|分母与去重|2,684 个直接首拒（筛前）|J:1#units/#compiledUnits/#blockedUnits/#unitFailures：120658−108293＝12365；排掉 callee 6784 与 blocked dependency 2897，只留每声明首拒一次；不数 23387 条 exclusions、不将级联算解锁。T/binary_pack.py:full_layout/3059–3065,3125–3128,3143–3146。|
|S12 的筛法|Top 5 均非所排原因|过滤的是首拒本身：数值 TOINT 9 次；源行 GETCONFIG("FPS") 3 次均为 builtin-arguments（R/ERB/COLOREDMAPS/COLOREDOPTION.ERB:5、R/ERB/SHOP関連/OPTION.ERB:376,610；T/terms.py:_builtin/885–891,1009–1012），不是上表 function。C3–C7 保留原裁定边界、不列为新桶：卡牌 C5 见 R/ERB/魔改内容/qol/qol_card_effect.ERB:34,77,94,108，C4 定点资源见 T/compiler.py:4947–4955,6091–6099，不把所有动态 XML/私有数组同名销账。未重编后的实际解锁数 UNVERIFIED。|
|大类交叉索引（不重复相加）|REF 形参 236；宿主 bank 写 90／读 85（J 原始大类）|T/binary_pack.py:_frame_unit/946–955：AA=136 已含在236中，另有 C5 的 MOD_VALUE=1（J:1#exclusions[ERB/魔改内容/qol/qol_card_effect.ERB,34]）；T/kojo_core.py:host/416–425：写S=42、读Y=52分别已含在90/85中。此口径按共用拒绝点汇总，**不是**236/175份相同修复或实测解锁。|
