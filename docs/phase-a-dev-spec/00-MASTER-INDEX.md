# EraTW-Next · Phase A 开发规格总控索引

**交付状态　PA-1 已冻结，批次 2 已定向修订，批次 3 六卡待审核。** 本索引、[全局宪法](01-AGENT-CONSTITUTION.md)、[冻结契约](02-ARCH-CONTRACTS.md)对执行会话只读。后续进度仅在本页维护。缺卡、缺派发或门禁未开禁止编码，文档审核不授予产品通过。02 永久固定 SHA-256 为 `06541a87098e19744b7a69d147fbfe07af06a723ab7fe6894c757d082cc669be`。

**目标**　同一局选阿吽海外版后应得到对应 300 正文、等待和结果。编辑 A+B 时，忠实迁移擅删 B 应在服务端被拒。新入口直接运行 C# 口上核心，旧系统留在兼容侧。比较同初态、同操作下玩家看到、听到、选择和后续读回的结果。源码位置和账本用于定位与保全。

|导航|用途|
|---|---|
|[01 · 首读](01-AGENT-CONSTITUTION.md)|七条铁律、独立会话启动、八段卡格式、阻塞与完成回执|
|[02 · 常量和接口](02-ARCH-CONTRACTS.md)|C00 基准，C01 数据，C02 核心与路由，C03 跨桥及存档，C04 二进制，C05 诊断，C06 审批，C07 双账，C08 性能，C09 原生样本，C10 公共验收接口|
|本页|调度者选一张卡，核依赖与回执。执行者只接收 01、02、本卡及卡内指定的真实输入|
|冻结范围|本轮不做联网导演、外发预算、跨日 AI 记忆、正式安装器与发行回退、版权发行清单、第三方单事件覆盖、社区投稿与第二维护者交接。`99-PHASE-B-FROZEN.md` 归第 4 批。Tier 2 是独立的内容增量池|

## 1　五项修订的约束落点

|事项|主责及联验|不可替代的结论|
|---|---|---|
|核心调用、桥和快照|S1-K 开工前路由复核，S1-B、S2-S、S3-S|七节点含 Call，纯值 coreCall 仅准 mode 1 读宿主，不缓存。入口 flags、签名和 1 基槽表不符拒载。核心共用 64 层，纯核心可合法挂起，混合帧一律拒存。原子服务优先，禁跨 VM 栈序列化|
|性能|S1-X、S1-P、S3-P|先测同机空宿主。净增量 5 轮升序第 4 值 ≤350 ms、最大值 ≤400 ms，毛刺必归因，首屏目标 ≤1,000 ms，空宿主 >650 ms 单列优化。稳态四项计数归零|
|归属为零的文件|S0-F 与护栏并行，S1-B 封板前查齐，S2-F 仅修丢编|三种可关闭去向加一个待修状态。未决不得算作其中任何一种。先算全量预算，再封板|
|忠实迁移|S0-M、S0-V、S0-R|十个写工具及 CLI 统一三方守恒、规范 JSON 差异摘要、本地单写者三态核销。写入不确定时冻结目标、令牌作废、人工解冻。可用 CLI 或最简确认框，禁建复杂审批界面|
|分层和数据|S0-F、S1-K、S2-A/F/T1/C、S3-D|C01 冻结六份原表及生效视图。只下发 Tier 1 的 24 组，五组移入 Tier 2。禁止使用旧表的原分层直接排期|

## 2　全局依赖图与回执

箭头表示提供经校验的前置证据。图为主链，紧随的 JSON 是完整直接前置表（32 个节点、61 条边）。多个依赖取交集。阶段开关、输入哈希和写集冲突检查额外生效。单次会话只领一个 ID，组合文档可显式列多个子 ID，分别验收。

```mermaid
flowchart TD
  V[S0-V] --> M[S0-M] --> R[S0-R]
  V --> R
  D[S0-D] --> R
  R --> G0{G0 + 路由复核}
  G0 --> K[S1-K]
  K --> T[S1-T]
  K --> X[S1-X]
  T --> B[S1-B 封板]
  F[S0-F 并行只读] --> B
  B --> L[S1-L]
  L --> P[S1-P]
  X --> P
  P --> G1{G1}
  G1 --> Q[S2-Q → E]
  G1 --> I[S2-I]
  Q --> S[S2-S → D]
  I --> S
  S --> A[S2-A]
  S --> FIX[S2-F]
  F --> FIX
  S --> WORLD[S2-H / V]
  S --> MW[S2-M / W]
  A --> T1[S2-T1]
  FIX --> T1
  WORLD --> T1
  MW --> C[S2-C]
  T1 --> C
  C --> G2{G2 锁包}
  G2 --> ALL[S3-1 / 2 / R / I / S / D / W / P]
  ALL --> G3{G3}
```

```json
{
  "S0-M": ["S0-V"],
  "S0-V": [],
  "S0-D": [],
  "S0-F": [],
  "S0-R": ["S0-M","S0-V","S0-D"],
  "S1-K": ["S0-R"],
  "S1-T": ["S1-K"],
  "S1-B": ["S1-K","S1-T","S0-F"],
  "S1-L": ["S1-B"],
  "S1-X": ["S1-K"],
  "S1-P": ["S1-L","S1-X","S0-F"],
  "S2-Q": ["S1-P"],
  "S2-E": ["S2-Q"],
  "S2-I": ["S1-P"],
  "S2-S": ["S2-Q","S2-E","S2-I"],
  "S2-D": ["S2-Q","S2-I","S2-S"],
  "S2-M": ["S2-D","S2-S"],
  "S2-A": ["S2-E","S2-I","S2-S","S2-D"],
  "S2-H": ["S2-D","S2-Q","S2-S"],
  "S2-V": ["S2-I","S2-D"],
  "S2-W": ["S0-M","S0-V","S0-D","S1-B","S2-D"],
  "S2-F": ["S0-F","S2-D","S2-E"],
  "S2-T1": ["S2-A","S2-F","S2-H","S2-V","S2-E","S2-D"],
  "S2-C": ["S2-T1","S2-M","S2-W","S0-R","S0-F"],
  "S3-1": ["S2-C"],
  "S3-2": ["S2-C"],
  "S3-R": ["S2-C"],
  "S3-I": ["S2-C"],
  "S3-S": ["S2-C"],
  "S3-D": ["S2-C"],
  "S3-W": ["S2-C"],
  "S3-P": ["S2-C"]
}
```

- 前置 `X` 的文件固定为 `EVIDENCE_ROOT/X/receipt.json`。派发清单必须提供其 SHA-256 与对应该次工作的源树、候选和契约身份，递归核对继承链。只认 01 §5 的有效 PASS。缺一份、旧哈希、候选串版、摘要不一致均停。禁止只读状态文本。
- **无等待循环**。S0-R 用自造红例验证汇总器，既有缺口保持红。S0-F 不等 S0-R，S1-K 不等 S0-F。S1-B 的正式派发需 S0-F 完整账，未收到前禁止封板。S1-X 可与 S1-T 并行，涉及共享文件时必须串行合入并重核行号。
- S2-D 负责派发机制及全槽差异清单，具体正文修复由 S2-A、S2-F 和 S2-T1 完成。S2-F 中涉及 A、H 或 V 的成员须加对应回执，复用既有修复，不能抢写。S2-C 收全部差异。S3 八项共用同一最终候选，分环境副本采集，S3-P 独占计量环境。
- 跨卡同文件不得并发写。S0-V 独立完成 16 例并 PASS 后才派 S0-M。M 在 V 的通过快照上验 24 例（含 erased），再回归 V 的 16 例。S0-R 收齐 V、M、D 的 PASS 才合入。S0-F 始终在独立原始基线上只读。

## 3　阶段开关

|开关|置位条件|失败与后续|
|---|---|---|
|G0 安全护栏|M、V、D、R 均通过。十例逐项符合 C05，删 B 实拒，越权、重放、旁路、吞错及假绿灯反例全验证，核验不确定写入冻结及只读 gate_helper。S0-F 同阶段独立启动|开关未开禁止大规模迁移、批量内容修复。S0-F 只读取和分类，不授权改内容。G0 后仍须 C02 路由复核才可写 S1-K|
|F0 规模冻结|S0-F 回执通过。180 文件、2,595 段，全部按 C07 处置，未决 0。丢编项带可追修复清单与全量规模，任何批准都有独立证据|未通过不得封 S1-B 或签 S1-P。真丢编逐项保留红色，处理它们是 S2-F 的工作|
|G1 架构与基准|G0、F0、S1 六卡通过。分层、五处偏移移除、二进制按需加载、统一入口、零分配断言、全量规模预算和 C08 双轨测量齐备|A 的第 4 值 >350 ms 或最大值 >400 ms 一票否决，毛刺缺归因不放行。B 超目标保持未达标并归因，不能默许放行。空宿主 >650 ms 必须单列宿主优化，不能据此判容器失败。S1 数值不得冒充补齐后的实测|
|G2 内容与候选|S2-C 及其全部依赖通过。双账独立清账，可选作者正文缺口 0，未签项 0，纯栈与混合帧、输入、状态、作者链证据齐备|锁定最终完整包、宿主、表与配置。Tier 2 玩法不阻塞，但不得据此核销来源缺失。更换包使对应实机结论失效|
|G3 实机验收|同一 G2 候选的 S3 八项均有逐步对照。C08 对最终全量重测，15 项按下表核验|保留原始差异和未验，不混用旧候选、合成轨迹或统计覆盖率。只有达成全部适用条件方可报 Phase A 通过，不能宣称 Phase B 已交付|

所有开关初值为 **CLOSED**。调度者从回执重新计算，不能由实现者手工编辑布尔值。硬门禁状态、内容完备性和产品范围分别报告。恢复只从最后一个哈希仍有效的依赖继续。

## 4　派发目录

Stage 0、Stage 1 的路径已落盘。Stage 2、Stage 3 路径为待交付位置。斜线分隔的子 ID 各自继承相同前缀。S2-T1 为 Tier 1 执行索引的任务标识。C00、C01 中适用数据项与 C10 是共用输入。

|ID|相对本目录的任务文件|必读契约|责任范围|
|---|---|---|---|
|S0-M|`stage-0/S0-M-mcp-conservation.md`|C05–C06|V 通过后验 24 + 16 例。服务端守恒、单写者三态核销和目标冻结。只用 CLI 或最小确认框|
|S0-V|`stage-0/S0-V-shared-diagnostics.md`|C05–C06|独立验 16 例。保存、检查、构建共用诊断及八类确定错误|
|S0-D|`stage-0/S0-D-stop-swallowing.md`|C05、C07|保留异常首因、依赖与影响链|
|S0-R|`stage-0/S0-R-no-false-green.md`|C05–C07、C10、00 §5、01 §5|统一构建、MCP、编辑台和机器状态，交付只读 `gate_helper`|
|S0-F|`stage-0/S0-F-180files-readonly-trace.md`|C01、C07、C09|只读来源追踪、分段裁定、缺失集和全量规模|
|S1-K|`stage-1/S1-K-core-eval-and-bridge.md`|C01–C04、C08|人工签认 C01 模板后实施七节点、纯值函数、局部赋值、23 项运算、栈限与混合帧保护|
|S1-T|`stage-1/S1-T-wait-intent-no-hardcode.md`|C02–C04、C09|五处重绘与真实超时解耦|
|S1-B|`stage-1/S1-B-binary-container-lazy.md`|C01–C04、C07–C08|以完整语料边界封板，二进制按需读|
|S1-L|`stage-1/S1-L-unified-loader-entry.md`|C04–C05、C08|统一入口与版本、摘要、失败退出|
|S1-X|`stage-1/S1-X-regex-and-zero-alloc.md`|C02–C03、C08|常量正则复用与三类路由分配清零|
|S1-P|`stage-1/S1-P-perf-budget-benchmark.md`|C04、C07–C08|先测空宿主，再测净增量与真实首屏|
|S2-A|`stage-2/S2-A-aunn-egg-com300.md`|C01–C03、C07、C09|01 组唯一修复点，a–d 同作者整链交付|
|S2-F|`stage-2/S2-F-missing-files-fix.md`|C01–C04、C07、C09|只修 S0-F 确证丢编及其必需依赖|
|S2-Q/E/I/S/D/M|`stage-2/S2-Runtime-Boundaries.md`|C02–C05、C07、C09|槽位、求值、输入、存档、派发、既有 Mod 隔离|
|S2-H/V/W|`stage-2/S2-World-Media-Author.md`|C02–C03、C05–C07、C09|真实行动钩、共享图文、作者编辑闭环|
|S2-T1|`stage-2/S2-Tier1-Events.md`|C01–C03、C07、C09|24 组按共因复用，逐事件独立判断|
|S2-C|`stage-2/S2-C-dual-ledger-closeout.md`|C01、C05、C07、C10|两账独立核清，签认与实测分开|
|S3-1/2/R/I/S/D/W/P|`stage-3/S3-E2E-Verification-Spec.md`|C01–C10 取对应条款|W1、W2、三样本、交互、双槽、多作者、写手、性能|

## 5　新会话启动模板

派发者一次只授权一个独立写集。模板中的授权、资源、候选及范围由派发者据实给出。摘要、路径与依赖交给只读工具计算。原件、基准表和前置证据只读，执行者不从聊天记录补前置。

**S0-R 新增的只读命令**　在仓库根运行，使用派发环境的 INPUT_ROOT 与 EVIDENCE_ROOT。下列是待交付接口，批次 1 不创建脚本。引导期 S0-V/D/F、其后的 S0-M 及 S0-R 自身不依赖尚未交付的工具。引导期按本节模板及 01 §5 复核，用 `Get-FileHash -Algorithm SHA256 -LiteralPath` 批量取实际文件摘要，S0-R 验收时用同批材料复核工具结果。不得反向添加 DAG 依赖。

```powershell
python -B -X utf8 tools/gate_helper.py render --task S1-K
python -B -X utf8 tools/gate_helper.py verify --receipt "$env:EVIDENCE_ROOT/S0-R/receipt.json"
```

- `render --task ID` 从 §2 的 JSON 取直接前置及继承链，从 §4 定位实际卡文件及子卡。自动计算 01、02、整张卡文件、前置回执的 SHA-256，核对已签发版本、前置 PASS、摘要与本次证据身份，按下方模板将实值渲染到 stdout。组合卡固定整文件摘要并指定子 ID。原生行为与许可等人工字段可在草稿中保留，正式派发前必须填实。缺卡、缺子卡、依赖漂移或前置无效时不得输出可派发指令。
- `verify --receipt PATH` 从 01 §5 读取 PA-1 Receipt Schema，严格解析、验结构并核对文件引用、摘要、证据与前置。输出 JSON `{task,status,receipt_sha256,errors}`。两命令退出 0 表示成功渲染草稿或回执核验通过且为 PASS，1 表示有效回执未通过或前置未放行，2 表示输入、Schema、哈希或证据无效。失败原因写 stderr。不得执行测试、写文件、代签或自动派卡。
- 工具不计算含自身摘要的正文。派发者将填实的最终文本作为独立只读证据发放，01 的 `pins.dispatch` 取其实际字节 SHA-256。执行者复核四个 pin，不能用草稿哈希替代。S1-K 另须 C01 产出的模板经人工填完并在派发记录中绑定签认件，未签不得开工。

```text
本次仅执行 {ID 和子卡 ID}，需求版本 PA-1。Issue 或用户授权依据为 {可核验记录}。
先读 docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md，再读同目录 02-ARCH-CONTRACTS.md 规定条款，最后读 {任务文件与子卡}。
冻结三个输入的 SHA-256 为 {constitution,contracts,card}。工作区 {root}，基准提交 {base}，许可差分清单 {path,sha256}。
INPUT_ROOT={只读六表位置}，EVIDENCE_ROOT={此次隔离证据根}，候选={版本、清单摘要、宿主摘要、配置摘要或本卡无运行包的依据}。
直接前置={ID,receipt相对路径,sha256 列表}，阶段证据={门禁及附加签认路径与摘要}。
本卡实际可写文件={与卡内白名单取交集}，禁止项={冻结区和并行占用}。可执行验证={卡内命令、样例、资源授权}。
先回报同初态、输入、差异及前置核查。发生未知或越界立即停止，按 01 §4 上报。完成按 01 §5 交原始证据与回执。不得顺手开始下一卡。
```

## 6　原审计 15 项收口映射

保留 **5 FAIL / 9 WARN / 1 UNVERIFIED**。表中为原判与将来判据，均无本轮产品通过含义。

|检查点|原判及实测起点|阶段与源码锚点|硬验收|
|---|---|---|---|
|1.1|FAIL · 阿吽 74,354 字符正文无该作者入口，另有统计误归属|S0-M、S0-F → S2-A / S2-F → S2-C → S3-D。`B/rev23-跳过.csv:120–121`|a–d 全链实触，123 与 180 双账分别 100% 核清，删除与错作者替代为零|
|1.2|WARN · 123 未接入，投影丢异常|S0-D、S0-R、S0-F → S2-C。`T/kojo22_h.py:179–188`|必调、TRY、未选和待证分开。每次失败可追到行与首个依赖，未签即红|
|1.3|UNVERIFIED · 3 段、32 池仅静态对读|S1-K → S2-V → S3-R。`T/compiler.py:5061–5082`|三段同候选、固定 RNG 真实双端轨迹，组选择、下一抽、等待、换行及颜色作用域一致|
|2.1|WARN · 161 条间隔 SIF 中 113 条可对读，限定 LOCAL 返回 LEGACY|S1-K → S2-E → S3-2。`T/compiler.py:4945–4952`|假分支、静态与动态重入、限定所有者、嵌套 RESULT 副作用与原引擎相同，未解析不可错绑|
|2.2|WARN · 十按钮重试未实测。原件 ONEINPUT 为 0，合成探针被阻断|S1-T → S2-I → S3-I。`P/KOJO_MESSAGE.ERB:238–277`|四种拦截、非法重选、有效输入、超时和文本返回一致。ONEINPUT 不能偷换成整数输入，未支持项精确阻断，不冒报覆盖|
|2.3|WARN · 50,967 个 CFLAG 槽表达式中有 6,571 个数字目的项|S2-Q → S3-D、S3-S。`T/terms.py:1102–1123`|多人、换位、离场和冷读后角色、发言及写回一致。无证据不批量改数字下标|
|2.4|WARN · 116 个动态变量与等待共存候选，旧槽 0 夹具不同包|S2-S → S3-S。`G/EmueraThread.NextCheckpoint.cs:186–249,275–304`|双槽 A→B→A 同进程及冷开，合法续点、混合帧一律拒建 WaitCheckpoint，受限拒绝、损坏恢复均有证据。无重复结算或旧缓存残留|
|2.5|FAIL · 有 _EGG 和颜色，无对应 300 与同前缀 00 路由|S2-A、S2-D → S3-D。`T/kojo_slots.py:220–273,416–427`|与 1.1 共修一次，另验公共互调和返值、同作者真实回退规则、每个可选槽的应有正文，缺口 0|
|3.1|WARN · 六类值 419,519 个，直接字符串 0，运行调用占比未验|S1-K、S1-X → S3-P。`G/N01Terms.cs:1191–1203,1774–1812`|实测核心旧求值和字符串二次解释 0。分列调用、桥接与分配，常量 Regex 100% 有界复用，C08 的稳态构造、字典、数组和拼键分配均为 0|
|3.2|WARN · 子步骤 6,143 ms、工作集增 2.066 GiB|S1-B、S1-L、S1-P → S3-P。`G/N01Loader.cs:911–1003,1219–1335`|最终全包 ≤171,000,000 B，先测 T_host，净增 5 轮第 4 值 ≤350 ms 且最大值 ≤400 ms，毛刺须有 OS 或磁盘归因，首屏目标 ≤1,000 ms，T_host >650 ms 单列宿主优化，常驻增量 ≤314,572,800 B，附旧引擎实测及热路径收益|
|4.1|WARN · U70728 运行 JSON 是原段 3.415 倍|S0-V → S2-W → S3-W。`A/editor_translation.py:76–127,170–192`|真实写手用纯文本完成单句、条件和随机组修改，手填机器字段 0，诊断能回源，挂载实触，单字节往返通过|
|4.2|FAIL · 五处等待名称与固定偏移，静态 5/5 命中|S1-K、S1-T → S3-I。`G/N01Instructions.cs:2261–2308,2677–2684`|核心与兼容物理分离，旧系统指令不进核心，通用装配器作品硬编码和偏移猜测均为零，五点与真超时反例全过|
|4.3|WARN · 52 个多槽角色。合成规则能追加，具体作者命令注册和配对基包拒绝|S2-D、S2-M → S3-D、S3-S。`G/ModStateStore.cs:44–108`、`T/rule_pack.py:54–89,273–345`|内置作者切换、读档与既有 Mod 状态互不污染。第三方单事件覆盖只记录冻结，旧合成结果不算通过|
|5.1|FAIL · 10/10 保存未校验，漏掉遮蔽和按钮无处理|S0-V、S0-R → S3-W。`A/editor_service.py:246–275`|保存即有诊断，八类确定错误全拒，合法控制不误拒，真实 CLI 与服务端输出均验证|
|5.2|FAIL · 3 份短例往返通过，删除 B 仍能生成候选|S0-M → S2-W → S3-W。`A/editor_mcp.py:166–223`、`A/workspace.py:112–221`|未经明确 diff 批准的删改 100% 拒收，十个入口无旁路，前后及 diff 绑定的审批令牌仅核销一次，获准最小改动只变对应字节，冲突和恢复保全原稿|

## 7　只读定位目录

以下为原审计树的只读定位，按 ID 取用。实际派发基线取 02 C00 规定的 `base`，原行号经核准差分映射到当前版本。作者入口和 W1/W2 的必需行为分别内联于 02 C02.2、C09.3。任务卡须直接列出所需源码位置，不能以本索引替代 Exact Read Set。

|任务域|原始源码或快照位置|
|---|---|
|起点|`V/receipt.json:1`　`V/native.json:1`　`V/native.0.json:1`　`V/native.1.json:1`　`V/link.json:1`　`V/coverage.csv:1`　`B/rev23-跳过.csv:2–124`|
|S0-M|`A/editor_mcp.py:46–95,98–138,166–223`　`A/editor_service.py:71–88,137–182,216–318`　`A/editor_translation.py:131–156,170–192,283–301`　`tools/content/agent.py:67–83,197–240`　`tools/authoring/__main__.py:12–57`|
|S0-V|`integrations/kojo/pro03/editor.py:557–577,830–855`　`A/editor_service.py:246–275`　`A/editor_translation.py:40–57,76–127,170–192`　`T/compiler.py:4555–4578,4893–4952`　`T/terms.py:1063–1184`　`T/batch.py:1472–1605`　`T/pack.py:244–321,331–359`|
|S0-D / R|`T/kojo22_h.py:136–145,179–188`　`T/kojo_candidate.py:343–349,451–455,1112–1119,1353–1436,1499–1533`　`G/N01Loader.cs:1308–1326`　`B/finish/close23.py:21–23,33–47,65–82`　`B/rev23-汇总.json:2–38`　`T/pack.py:331–359`|
|S0-F / S2-F|`T/kojo_delta.py:18,55–79,189–243`　`K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE_TEXT.ERB:2–34395`　`T/kojo_fairies.py:60–66,279–291`　`K/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_PLACE_TEXT.ERB:2–6958`　`K/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_PLACE_TEXT.ERB:2–7329`　`K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_PLACE_TEXT.ERB:2–7620`　`K/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb:2–5875`　`K/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント.ERB:62–7164,198`　`K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:69–8333`　`K/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB:4–3076`|
|S1-K · 现链与分层|`T/compiler.py:3375,4318,4498–4504`　`T/kojo_candidate.py:1353–1436,1499–1533`　`T/kojo_parts.py:71–149`　`G/N01Loader.cs:911–958,961–1003`　`G/N01Loader.cs:1219–1230,1240–1308,1328–1335`　`G/N01Instructions.cs:2373–2396,2387–3825`　02 C02.2（作者入口）　`T/compiler.py:182–193,239–255`　`T/compiler.py:73–157,360–399,5061–5082`　`T/terms.py:150–314,1902–2055`　`G/N01Terms.cs:15–25,121–128,204–222,1191–1203,1774–1812`　`E/GameData/Variable/VariableToken.cs:1275,1310–1319`　`G/NativeRandomCheckpoint.cs:8–24`　`G/N01Instructions.cs:73–136,352–413,448–527,652–660,3288–3289`　`E/GameProc/Process.CalledFunction.cs:39–106,186–198`　`E/GameProc/Process.LazyLoading.cs:79–85`　`tools/compose_gemuera.py:241–270,546`　`G/NativeKojo.cs:15–49`　`G/NextBridge.cs:117–180`　`G/ProcessState.Next.cs:14–32,50–63`　`G/N01Terms.cs:475–506`　`G/N01Terms.cs:121–128,204–222,460–468`　`T/terms.py:240–249,287–304`|
|S1-T · 重绘|`G/N01Instructions.cs:2261–2308,2677–2684`　`G/N01TimedInput.cs:9–30`　`G/NextWorkbench.ScrollAtlas.cs:12–53,97–147,237–262`　`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:102`　`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:395`　`R/ERB/MOVEMENTS/物件関連/OTHERREGION.ERB:107`　`R/ERB/コマンド関連/COMF/外出系/COMF604 散策する.ERB:94`　`R/ERB/コマンド関連/COMF/日常系/COMF400 移動.ERB:191`|
|S1-B / L|`T/pack.py:244–321,331–359`　`T/kojo_parts.py:71–149,151–200`　`T/kojo_compact.py:20–45`　`tools/run_player.py:167–177,228–235,273–280`　`tools/run_mounted_trial.py:163–185`　`T/launch.py:96–108,335–349,387–424`　`G/NextWorkbench.Startup.cs:14–42,123–155`　`G/N01Loader.cs:911–1003,1042,1219–1230,1308–1335`　`G/N01Loader.cs:1338–1422`　`G/N01Instructions.cs:2534–2551`　`T/kojo_parts.py:71–200`　`G/N01Loader.cs:911–1003,1219–1335`　`tools/run_player.py:228–235,273–280`|
|S1-X / P|`G/N01Instructions.cs:352–413,448–527`　`E/GameData/Function/Creator.Method.cs:2848–2869,3040–3063`　`E/GameData/Function/Creator.Method.cs:2132–2225,3173–3183`　`G/NativeKojo.cs:33–35`　`G/N01Loader.cs:911–1003,1219–1335`　`G/NextWorkbench.Startup.cs:14–42,123–155`|
|S2-A|`B/rev23-跳过.csv:120–121`　`K/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_日常系コマンド.ERB:17–32,584,675–683,1302,1335–1338,1529,2287,5660`　`K/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB:24–34,78–84`　`P/COMMON_KOJO.ERB:14–29,55–68`　`P/KOJO_MESSAGE.ERB:238–277`　`T/kojo22_g.py:38–39,250–269`　`T/kojo_candidate.py:635–659,1036–1059,1112–1119,1353–1436`　`R/CSV/CFLAG.als:301–302`　`R/ERB/イベント関連/妊娠関連/BIRTH.ERB:15–29`　`R/ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB:359,407,564–565,584–598`　`T/kojo_finish_b.py:48–57,91–93,340–343`　`T/kojo_finish_a.py:435–437,466,1149–1150`　`T/terms.py:1063–1184,1427–1461`　`T/compiler.py:4023–4055,4579–4608`　`T/compiler.py:1186–1265,4893–4916`　`T/kojo_slots.py:220–273,416–427`　`T/kojo_dispatch.py:237–263`|
|S2-Q|`R/CSV/_Rename.csv:76`　`K/070 Kosuzu [小鈴]/小鈴/M_KOJO_K70_01_イベント.ERB:6088–6092`　`T/terms.py:1063–1123`　`G/N01Terms.cs:121–128,204–222,305,360`　`E/GameData/Variable/VariableToken.cs:1275,1310–1319`|
|S2-E|`T/compiler.py:4945–4952,6596–6621`　`T/terms.py:870–872`　`G/N01Loader.cs:1385–1422`　`E/GameData/Expression/OperatorMethod.cs:301,368–384,464`　`E/GameProc/Process.cs:520–575`　`K/036 Orin [お燐]/【36】阿燐-吧友自制/M_KOJO_K36_1_日常系コマンド.ERB:3888,3960,4026,4099`|
|S2-I|`G/NextBridge.cs:48–75,117–180,191–236`　`G/NativeInputAuthority.cs:33–82`　`G/NativeDecision.cs:16–64`　`G/EmueraConsole.Next.cs:120–155,364–417`　`G/NextWorkbench.ScrollReading.cs:133–159,321–375`　`packages/runtime/RuntimeSession.cs:40–77,154–211`　`P/KOJO_MESSAGE.ERB:238–277`　`T/kojo_dispatch.py:237–263`|
|S2-S|`G/N01CoreActions.cs:49–50`　`E/GameProc/Process.SystemProc.cs:838–855,932–947,995–1062`　`G/EmueraThread.NextCheckpoint.cs:186–249,275–304`　`G/WaitCheckpointStore.cs:25–32,54–70`　`G/NextWorkbench.Checkpoints.cs:361–389,452–486`　`T/launch.py:180–235,436–496`　`K/017 Alice [アリス]/アリス/M_KOJO_K17_イベント.ERB:619–620,800`|
|S2-D|`P/COMMON_KOJO.ERB:14–68`　`P/EVENT_MESSAGE_COM.ERB:16–25`　`T/kojo_slots.py:220–273,416–427`　`T/kojo_public_events.py:12–39,60–87`　`T/kojo_state.py:39–63,112–126`　`R/ERB/ステータス計算関連/COUNTER/COUNTER_脱衣.ERB:67`|
|S2-M|`G/ModManifest.cs:34–85`　`G/ModRegistry.cs:23–103`　`G/ModMount.cs:24–58,139–166`　`G/ModHookPipeline.cs:98–130,147–180`　`G/ModStateStore.cs:44–108`　`G/ModVmHooks.cs:505–523`|
|S2-H|`R/ERB/イベント関連/BEFORETRAIN.ERB:12–50`　`R/ERB/イベント関連/EVENTCOMEND.ERB:8–48`　`R/ERB/イベント関連/AFTERTRA.ERB:4–60,1183–1210`　`R/ERB/イベント関連/EVENTTURNEND.ERB:1–42`　`T/kojo22_f.py:302–385`　`T/kojo22_w.py:23–65,280–314`|
|S2-V|`T/kojo22_s.py:78–108,127–145`　`T/kojo22_h.py:153–160,267–279`　`T/kojo22_g.py:63–101,250–289`　`G/NextWorkbench.MediaRuntime.cs:210–273,418–505,613–639,691–734`　`G/NextWorkbench.ScrollStage.cs:78–108,166–242`　`G/N01Sound.cs:14–46`　`G/NextWorkbench.GameAudio.cs:16–69,98–134`|
|S2-W|`tools/content/source.py:19–34,88–117`　`A/fragment_anchor.py:40–62,108–126`　`integrations/kojo/pro03/editor.py:18–45,557–577,807–814`　`A/document.py:49–118`　`A/workspace.py:112–221`　`A/publication.py:28–67`|
|S3 随机与样本|`G/NativeRandomCheckpoint.cs:8–24`　`K/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_弾幕勝負.ERB:5–210`　`K/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_日常系コマンド.ERB:23–831`　`K/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_弾幕勝負.ERB:126–359`|
|S3-1|02 C09.3（W1）　`R/ERB/TITLE.ERB:3–36`　`R/ERB/SYSTEM.ERB:8–38,99–113`　`R/ERB/コマンド関連/USERCOM.ERB:8–42,768–805`　`G/NextWorkbench.TrialAcceptance.cs:63–90`|
|S3-2|02 C09.3（W2）　`R/ERB/SHOP関連/SHOP.ERB:8–64`　`R/ERB/イベント関連/EVENTTURNEND.ERB:1–42`|
|S3-R|`T/compiler.py:360–399,5061–5082,5529–5540`　`G/N01Instructions.cs:2482–2511,2868–2881,3810–3815`　`E/GameProc/Function/Instraction.Child.cs:259–337`　`G/NextWorkbench.ScrollPlayback.cs:93–134,210–266`|
|S3-I|`K/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB:1298–1916,1316–1332,1556–1558`　`T/compiler.py:4555–4577,4893–4916,5163,5253`|
|S3-S|`G/Process.NextCheckpoint.cs:39–44,52–100`　`G/VariableData.Next.cs:10–37`　`G/NextWorkbench.Checkpoints.cs:361–389,452–486`|
|S3-D|`P/COMMON_KOJO.ERB:14–68`　`P/KOJO_MESSAGE.ERB:238–277`|
|S3-W|`K/072 Eirin [永琳]/永琳/M_KOJO_K72_イベント.ERB:9924–10051,9934,9942,9944,9949,10038`　`A/fragment_anchor.py:40–62,108–126`|
|S3-P|`T/launch.py:335–349,387–424`　`G/N01Loader.cs:911–1003,1219–1335`　`G/NextWorkbench.Startup.cs:14–42,123–155`|

各事件原件行段与独立反例由 C01 的 123 行表按源路径、首末行无损保留。完整路由实现行号见 354 行表。基准原计划 SHA-256 为 `88956dc42eed333b5e8fa1b435481851d09f37a4a8771f1431ae1959d1ef59f0`，仅供追溯，旧排期、旧门禁和旧分层不生效。
