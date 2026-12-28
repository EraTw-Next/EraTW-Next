| 构建热路径（优先级按可避免的重复工作，不是实测耗时排名） | 静态证据与当前行为 | 快编改法；洁净通道不变 | 预期降幅（同机第二轮、输入命中） |
|---|---|---|---|
| B1 · Debug 编译从空中间目录开始 | `tools/offline_build.py:81–104` 每次建新 `.local/b05-*`，再对选定工程执行一次 `build -c Debug --no-restore`；没有显式 Rebuild，但新树无上轮 obj/bin。原生 host 引用 KojoCore（`tools/compose_gemuera.py:552–569`），player 引用 Runtime、链接 WaitCheckpointStore（`apps/player/EraTW.Next.Player.csproj:1–11`）。 | 开发快编用独占稳定路径，按 native/player、上游 pin、实际 SDK、目标框架、配置和平台隔离；同一输入树核对后仅同步变动/删除，保留有效中间产物，交由 MSBuild 判脏。显式洁净/发布仍走原随机隔离路径。不复用别的工作树或用户缓存的产物。 | 无 C# 或项目图变更：受影响图从一次冷编译降为增量检查，节省约 `T冷编译−T增量检查`；只改 host 时仍应重编 host，不能承诺按 C# 单文件编译。 |
| B2 · 原生上游 ZIP 全量展开，再叠加 Next | `tools/offline_build.py:38–57,98–100` 锁定 HEAD 后对整个提交制 ZIP、解到新 host，再运行一次 compose；不是每轮删除旧树，也不是两次复制 Godot 编辑器。`tools/compose_gemuera.py:555–584,598–608` 再读取核心和覆盖文件；按同一选择器取本地文件长度，覆盖层 324 个、117,924,189 B，另有 5 个核心 .cs、53,037 B，不含上游树。 | 每个 pin 保留洁净只读基底，与可写派生目录分开；校验名称、内容和未知附加源码，复用已核实的派生目录。新增、变动及失效清单显式同步；不使用会写回基底的可写硬链接。保留 fixture 编码归一、生成提示词与拒覆写检查。 | 同 pin：制 ZIP/解 ZIP 由各 1 次到 0 次；覆盖内容全同则避免约 118 MB 的这一层重新写盘，仍有清单/摘要读取。省 `T归档+T解压+T重复写−T复核`，首次无此收益。 |
| B3 · 隔离 NuGet 缓存每轮冷启动 | `tools/offline_build.py:72–79,81–97,101–104` 清除默认源，仅接受本地目录；`NUGET_PACKAGES=work/packages` 随临时目录换新，再显式 restore。没有 `--no-cache/--force`，也没有 build 再隐式还原；`packages/kojo-core/EraTW.Next.KojoCore.csproj:3–7` 还限定该工程 RestoreSources。 | 单独复用仅来自当前可信本地源的已验证包，键含实际 SDK、项目图、配置/源内容身份、包版本与内容摘要；同名同版本但内容变更即失效。保留 restore 检查，允许同一快编路径复用匹配的 assets/obj；不能只看 assets 文件存在。 | 命中包的提取/落盘由每轮一次降至零，restore 保留图校验；省 `T冷还原−T热还原`。换 SDK、包或源仍重算。 |
| compose 内部的固定小步 | `tools/compose_gemuera.py:441–450,552–554` 逐路径取原始 blob，工程文件另取；`:585–608` 复核旧清单和冲突、按字节差异写、删已过期受管项，最后总写清单。 | 原始 blob 批量读取、按 pin+路径核身份；身份检查不得改读可变工作树。清单内容相同不改时间戳；覆盖层/脚本/导入助手变化须重新计算生成物。不跳过启动前对全体旧受管文件及未受管冲突的检查。 | 节省逐文件进程启动和重复读取；已是相同字节的受管文件原本就不重写，不能重复计入 B2。 |
| 非瓶颈假设／可计量边界 | `tools/offline_build.py:19–35,85–104` 是 native **或** player 一项，不是串行构建两个宿主；player 依跟踪文件名单复制的是当前工作树内容。代码仅打印目录/SDK，不计时。 | player 快照键必须含跟踪文件实际内容、增删及路径校验，不能只按提交号复用。默认洁净结果独立生成；快编仅用于迭代，不替代洁净门禁。 | “10 分钟”为给定总时长；B1/B2/B3 的真实顺序、具体秒数和总降幅均 `UNVERIFIED`。若基线 600 s，预计净降幅＝上述三个**不重叠阶段**的净节省之和÷600；不能把各自上限相加当实测。 |

| Wave 47：退出码与冻结桶 | 结论、分母与证据 |
|---|---|
| 快照定位 | 下文 R=`W3/wave47-fresh/native.etw.report.json:1`（整个 JSON 只有一行；方括号为零基数组索引），A=`DECISIONS_AND_GLOSSARY.md`；ERB 路径取 R 原始坐标。R 的 `units=120658, compiledUnits=105265, blockedUnits=15393`，编译率 87.24%；1,238 **已在** 15,393 内。 |
| 退出 2 的直接判定 | **否。** `tools/n01/pack.py:473–476,488–507,519–539` 将 exclusions 写报告，不判断 `excludedIntervals>0` 或 `blockedUnits>0` 来返回 2；守恒错→标题未绑定→数据/体积→验证/摘要/写后复读是不同门。R 无 conservationError，`linked=true, titleBound=false`，命中 :495–496，异常在 :537–539 转 2。没有运行打包命令。 |
| 当前首个标题证据 | R `titleFailure=ERB/TITLE.ERB:3: callee at 128`；R `diagnostics[902]` 的 via 为 `ERB/TITLE.ERB:128 → ERB/魔改内容/示例函数/PLAY_GOMOKU.ERB:162`，原因为 `operand`（R `exclusions[9225]`）。`tools/n01/binary_pack.py:2702–2718,2749–2755,2793–2795` 排除失败单元，仅全局已链接、存在可执行无形参 SYSTEM_TITLE 才 bound。此链非冻结来源；它不是其余标题分支均已通过的证明。 |
| 1,238 是什么 | R `nonExecutable` 为 1,123 条 W1 MISSING＋123 条 D6（Tier 1=74、Tier 2=49）；按 (path,first) 去重 1,238，163 个文件。互斥分层：仅 W1 1,115、仅 Tier 1 74、仅 Tier 2 41、W1∩Tier 2 8。去重键集与 R 中 1,238 个该首拒单元键集相等；不能把 1,246 条账记录当 1,246 个函数。`tools/n01/pack.py:419–444,488–492`；`tools/n01/kojo_candidate.py:1820–1824,1858–1884`。 |
| 哪类门槛仍受影响 | 来源区间相交使该单元不进入可执行图，若它是必调子项可间接传播；不得据“不是退出码条件”宣称无内容缺口。`tools/n01/binary_pack.py:2556–2563,2702–2708,2728–2733,2754–2758`；A:24,79,84–86。R 文件 76,055,306 B、`measuredWithinLimit=true`，但 `sizeAccepted=false, bootable=false, publishable=false`。打包退出 0、全覆盖、可发布和实机验收不等价（`tools/n01/pack.py:473–479,495–507`）。 |
| 冻结归口 | 1,115 交 W4 核作者/入口/原址与实际绑定；74＋41 交 D6 逐事件绑定；8 个共址保留**两条**证据但单元只计一次。无证不注册、不删除账项、不放宽全包或改 CLI。仅用户可裁定退休（A:11,23–25,84–86；`tools/n01/pack.py:425–444`）。 |

| S11 去重与并行施工边界 | 算式及可复算证据 |
|---|---|
| 先分独立与级联 | R `unitFailures`：15,393＝7,175 `callee at N`＋4,892 `blocked dependency: …`＋3,326 独立首拒（含冻结 1,238）；非冻结独立 **2,088**。R `exclusions` 中另有 10,730 个 `ambiguous author/event or parameterized route`，是已编译单元的路由拒绝，不加到此分母。A:79；`tools/n01/binary_pack.py:2728–2733,2766–2769`。 |
| S10 阶段数字不是 Wave 47 数字 | `dot-briefs/11-s10-wave44-buckets-and-c7-8090.md:12–13` 的 858、316 是 Wave 44 基线。R 同型 `SPEC_CONFLICT: 函数:行:op` 现 382（全部留给既有波次，含 clear-array 5、fill-row 3、fill 1）；`unbound private declaration NAME` 现 318，按同拒绝标识整桶避让。当前源码同文案有两条路径，不把 318 全断为原文 REF。`tools/n01/kojo_core.py:1467–1470`、`tools/n01/binary_pack.py:657–668,826–833`。 |
| C2–C7 跨波只按声明身份匹配 | `dot-briefs/08-boot-closure-title-to-shop.md:9–10,14–49,53–55,70,88` 的 C2–C7 标记按 (path,声明行) 并集 339；R 中 129 不在失败集、9 仅传播、201 直接。后者 C2=65、C4=2、C5=36、C6=1、C7=97；C3 两个商店函数 R `ERB/魔改内容/qol/隨時操作存檔.ERB:261,356` 都只传播。201 中 1 已进冻结、10 已进 op，另避让 **190**。这是防撞写集，不是 201 个新契约或都获批；细分见 `dot-briefs/11-s10-wave44-buckets-and-c7-8090.md:31–36,40–45`。 |
| 两个可操作分母 | 严格按上列桶排除：2,088−382−318−190＝**1,198**；其中另有 187 个与 REF 施工共享调用/帧语义但**不等于 316 声明桶**：private borrow 88、ref-argument 49、unresolved private argument binding 27、non-value private parameter 16、ref-body 3、ref-declaration 2、ref-signature 2。若整族让 S10 做，稳妥并行余 **1,011**。R `unitFailures/exclusions`；`tools/n01/binary_pack.py:817–833,887–895`；A:58,100。 |
| 排名口径 | 每个声明只取 R 中自己的首拒；剥离尾部诊断行号，读/写各合并为同一许可检查；private borrow 仅折叠变量名。相同通用诊断可有不止一个代码分支：下面列定位入口而不伪称从 JSON 知道每个分支。并列按表中顺序展示；未加 via、候选计数或预估级联净收益。`tools/n01/kojo_candidate.py:1865–1884`、`tools/n01/binary_pack.py:2766–2769,2784–2791`。 |

| 严格 Top 8／留整族 REF 后 Top 8 | 剩余独立首拒（互斥，括号为筛前） | 报告内代表位置与实现定位 | S11 处理边界 |
|---|---|---|---|
| 1／1 | `directive` **90**（93） | `ERB/BBAS_MOB/MOB_CHOOSE_COLOR.ERB:6`，R `exclusions[6]`；`tools/n01/compiler.py:4496–4514,6459–6461` | 按具体 #DIM 形状／方括号指令拆，比对作用域、类型、容量；不把所有 # 开头行静默忽略。 |
| 2／留 S10 联调 | `unbound private borrow NAME` **88**（115） | `ERB/BODY_INFO/SHOW_PANTIES.ERB:1`（声明，R `exclusions[9344]`）；`tools/n01/binary_pack.py:887–895` | 此处是已有帧名作裸借用实际值，不是私有 REF 声明被拒；只走可证同包、同型、同秩借用。 |
| 3／2 | `function` **76**（131） | `ERB/BBAS_MOB/MOB_ADAPTER.ERB:392`，R `exclusions[5]`；`tools/n01/terms.py:718–725,2013–2032` | 按实际 token、签名、同域方法与受信入口分流；C 表内函数已剔，不把未知方法一律建成纯函数。 |
| 4／3 | `CAPABILITY_DENIED: read NAME` **73**（82） | `ERB/fromEN/Custom_Commands/Add_CUSTOM_COM228 脇コキ.ERB:6`（声明，R `exclusions[10078]`）；`tools/n01/kojo_core.py:386–396` | Y 占 50；仅将已证明的 token/类型/维数挂入受信 mode 1 读表，不给隐式写。 |
| 并列 5／留 S10 联调 | `ref-argument` **49**（56） | `ERB/DLC/GENSOKYO_MAP_FIX/幻想乡地图重修.ERB:123`，R `exclusions[198]`；`tools/n01/batch.py:1215–1243,2187–2218` | 调用点的形参/实参不匹配不同于声明拒绝；无真实目标/别名证明不自动补零、不以拷贝替代回写。 |
| 并列 5／4 | `CAPABILITY_DENIED: write NAME` **49**（55） | `ERB/fromEN/QOL/QoL_BetterUI.ERB:625`（声明，R `exclusions[10227]`）；`tools/n01/kojo_core.py:386–396` | A 占 21、I 占 13。绑定可写真实槽、owner、范围及权限；不能从已允许读推导可写。 |
| 7／5 | `unproven compound write axes` **46**（49） | `ERB/CASINO/CASINO.ERB:1541`（声明，R `exclusions[9355]`）；`tools/n01/kojo_core.py:637–648` | 证明旧值读取与回写落在原轴，按原求值顺序处理有副作用的 RHS；没有证明就继续拒绝。 |
| 8／6 | `unknown` **45**（57） | `ERB/BODY_INFO/GET_BODY_SETS.ERB:113`，R `exclusions[94]`；`tools/n01/compiler.py:1235–1254,6513` | 先按原语句分成可登记操作、外部能力、确不支持；不可将此桶当 45 条同指令或 45 个净解锁。 |
| 9／7 | `builtin-arguments` **29**（32，不含另有专码的数值 TOINT） | `ERB/BODY_INFO/BODY_INFO.ERB:705`，R `exclusions[90]`；`tools/n01/terms.py:718–723,818,922–940`、A:49–53,85 | 对具体重载核实类型、参数数目、缺省；9 个 `TOINT requires string` 单列原拒，不放宽。 |
| 10／8 | `expression-function` **28**（28） | `ERB/COMMON.ERB:4381,4452`，R `exclusions[150–151]`；`tools/n01/compiler.py:5256–5261`、`tools/n01/terms.py:2013–2032` | 拆条件内的方法和语句上下文；有副作用的调用不得降成纯表达式，短路未选分支仍不求值。 |
| 小计 | 严格榜前八 **516/1,198**；整族避让榜前八 **436/1,011** | R `exclusions`、`unitFailures`；`tools/n01/binary_pack.py:2702–2708,2766–2769` | 两榜是同一组单元的两个并行边界，不相加；计数是已观察首拒，不是修后可启动或清零承诺。 |
