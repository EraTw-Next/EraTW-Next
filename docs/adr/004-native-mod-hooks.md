# 004：原生 Mod、行为等效与钩子开发规范

## 一、已生效决策

后续转译和重型扩展优先用**原生 C# Mod + ModHookPipeline**，以玩家可感知行为和玩法逻辑等效为验收标准。不逐行搬 ERB，不整包替换 4.910，不另建游戏状态权威。保留原件；不复制未获授权的文本或素材。

开发前先写一条可复核的行为契约：**前置状态 → 玩家可见入口与可用条件 → 输入、等待与取消 → 事件顺序、消耗和结果 → 存读后状态**。用相同起点和输入对照成功与拒绝分支，涉及随机时固定可比条件。界面出现、指令入队或清单通过都不等于结算成功。找不到依据的行为标为待核实，不猜公式、数值或分支。参见[玩法对照](../product/GAMEPLAY.md)。

**决策生效不等于接口已交付。** 现在做背景或复用已有选项，按第二节写包；受限规则走 [ADR 003](003-rule-profiles.md)。新机制需要宿主开发与验收，第三节不是已发布的 SDK。社区目录不加载 DLL。

## 二、当前可运行的模块与示例

### 1. 选目录和存档绑定

在 Windows 上使用[试玩启动器](../../tools/run_mounted_trial.py)。下文 PowerShell 命令从可信源码根执行；变量先设为实际路径。`$Bundle` 是与源码树分开的已构建试玩根，`$DataRoot` 是安装、内容和运行时树外的独立本机绝对目录，不是存档槽目录。

```powershell
python -B tools/run_mounted_trial.py --bundle $Bundle --data-root $DataRoot --check
```

看输出的 `Data` 确认社区包放在哪里。不传 `--data-root` 时，旧便携包已有存档或等待点目录则沿用包根，否则 Windows 通常用 `%LOCALAPPDATA%/EraTW-Next/player/`。`--check` 校验启动绑定，**不启动 Godot，也不扫描 Mod**。

| `save_binding` | 放置位置与生效方式 | 保存行为 |
| --- | --- | --- |
| `native` | `native_adapter`：官方注册或社区安全引用 | 仅转交已有原生选项；由游戏保存，移除入口不会撤销已保存的选择 |
| `none` | `resource`：社区静态背景，玩家在当前场景应用 | 不写偏好或游戏存档，不切换存档分区 |
| `required` | `rules`：仅作者端离线组合，玩家启动时明确批准 | 绑定所选组合，不能当目录包挂载或自动沿用其他组合的槽 |

- 官方根是**正在运行的脚本**上两级目录下的 `mods/official/`：源码版在仓库根下，随包脚本在包内 `runtime/mods/official/`。信任来自启动器指定的根，不来自 JSON、`--content-bundle`、`--integration-root` 或玩家声明。
- 社区根是 `Data` 下的 `mods/community/`，不存在时由玩家在启动前手动创建，启动器只传入已有目录。每包一个直接子目录，建议与 `id` 同名。两根不能嵌套；使用本机固定盘或可移动盘的普通文件和目录，不用网络路径、链接、重解析点或离线文件。每根最多 128 项，超限不截取子集。

### 2. 三份完整的 schema 1 清单

每包的 `manifest.json` 用 UTF-8，1–32768 字节。以下字段和各自的 `entry` 必须完整，不增删、不重名；列表内 ID 不重复。`id` 用小写点分命名空间，如 `demo.sweep`；`version` 是数字开头的精确版本标签，不写范围。字符串非空、最多 128 个 UTF-16 码元，无首尾空白、控制符或 `<>[]`。不要附带说明文件、脚本、缩略图或未声明的目录。

**官方对照，不要复制到社区根。** [已注册的睡前扫地](../../mods/official/snake.auto-sweep/manifest.json)只有清单，`id` 必须等于 `entry.adapter`：

```json
{
  "schema": 1, "id": "snake.auto-sweep", "name": "睡前扫地", "version": "1.0.0",
  "kind": "native_adapter", "requires": {}, "conflicts": [], "load_after": [],
  "save_binding": "native", "capabilities": ["native.option"],
  "entry": {"adapter": "snake.auto-sweep"}
}
```

**社区背景。** 在 `Data` 下建 `mods/community/demo.title/`，放以下 `manifest.json` 和自己的静态图片 `bg/title.png`，除此之外不放任何文件。

```json
{
  "schema": 1, "id": "demo.title", "name": "标题背景", "version": "1.0.0",
  "kind": "resource", "requires": {}, "conflicts": [], "load_after": [],
  "save_binding": "none", "capabilities": ["resource.background"],
  "entry": {"target": "title", "path": "bg/title.png"}
}
```

`target` 只取 `title`（标题）或 `default`（已识别的非标题场景）。路径相对包目录，用 `/`，各段主名仅英文字母、数字、`_`、`-`，避开设备名，大小写与文件一致。只收 `.png`、`.jpg`、`.webp` 静态图；每图最多 12 MiB，单边不超过 4096，总像素不超过 8,400,000。挂载查图片头，应用时还须解码成功。

**社区安全适配。** 在 `Data` 下建 `mods/community/demo.sweep/`，只放以下 `manifest.json`。它引用已有适配，不新增扫地逻辑，不占官方槽。

```json
{
  "schema": 1, "id": "demo.sweep", "name": "睡前扫地入口", "version": "1.0.0",
  "kind": "native_adapter", "requires": {}, "conflicts": [], "load_after": [],
  "save_binding": "native", "capabilities": ["native.option"],
  "entry": {"adapter": "snake.auto-sweep"}
}
```

社区 `id` 禁用 `snake.` 前缀。可引用 `snake.auto-sweep`、`snake.medicine`、`snake.magic-233`、`snake.self-pregnancy`；第五个注册项 `snake.gensokyo-master`（幻想乡之主）限官方，只有玩家原生调试权限。填入任意新名字不会注册适配。

### 3. 解析、排序和使用

1. [ModMount](../../integrations/gemuera/ModMount.cs) 从两根采集一次只读快照，调用 [ModManifest](../../integrations/gemuera/ModManifest.cs) 的 `public static ModManifest Parse(string json, bool official = false)`。`official` 由宿主传入，不是清单字段。
2. [ModRegistry](../../integrations/gemuera/ModRegistry.cs) 的 `public static ModRegistry Resolve(IEnumerable<ModManifest> manifests)` 只放行 `Ordered`。重复 ID 全拒。`requires` 如 `{"demo.title":"1.0.0"}` 是精确硬依赖，缺失、错版或被拒会阻断依赖方。`load_after` 如 `["demo.title"]` 只约束在场的有效包。官方两类前置只能指向注册项。
3. `conflicts` 任一方声明即生效：官方与社区冲突拒社区；同级冲突双方均拒。同一 `background:目标` 或同一 `reference:适配器` 只能有一个社区所有者，争用者全拒。`load_after` 不能覆盖冲突。按依赖拓扑排序，就绪者官方优先，再按 ID 的 Ordinal 序；闭环成员拒绝，重新检查下游。

安装后启动；改包或移出社区根后重启。设置 → **模组管理** → 查看状态或 `不可用 · ID [诊断码]`；“刷新状态”不重扫目录。

```powershell
python -B tools/run_mounted_trial.py --bundle $Bundle --data-root $DataRoot
```

背景在匹配场景点“应用到当前场景”，可“恢复原背景”。原生选项逐步确认，按下一帧读数判断结果。[ModNativeAdapter](../../integrations/gemuera/ModNativeAdapter.cs) 只在可核验的等待点投影；[ModHooks.cs](../../integrations/gemuera/ModHooks.cs) 复核玩家输入权和唯一的同源画面按钮后才提交。过期、重复或来源不符不发输入；“状态未验证”不等于关闭。这里没有通用钩子分派器。

### 4. 离线规则组合与权限

仅在现有规则子集足够时使用。按 [ADR 003 的规则示例](003-rule-profiles.md)准备独立的 `$Package`（仅 `manifest.json` 与 `rules.erb`），不放入社区根。`$Source` 为与 `$Base` 原生包匹配的授权作者输入根，`$RuleDir` 是输入树外、父目录已存在的新目录。多个包重复 `--package` 一次组合；必要时用 `--method-source` 指定原变体。

```powershell
python -B -m tools.n01.rule_profile build --source $Source --base $Base --package $Package --output $RuleDir
```

[构建器](../../tools/n01/rule_profile.py)输出 `native.json`、`receipt.json`，打印收据摘要。玩家从独立可信构建取得 `$Approval`（`receipt.json` 的 SHA-256，64 个小写十六进制字符；不是存档分区 ID、签名、底包摘要或下载包自报的许可）。启动时必须同时传入两项：

```powershell
python -B tools/run_mounted_trial.py --bundle $Bundle --data-root $DataRoot --rule-profile $RuleDir --approve-rules $Approval --check
```

去掉 `--check` 才启动。收据、组合或底包不匹配即拒绝。回到底包同时去掉两个规则参数；恢复时选回原组合和数据根。跨组合只按 ADR 003 显式迁移副本，不覆盖旧槽。

**授权互不传递。** 幻想乡之主、规则审批、Agent Developer 和 Mod 挂载各自独立。模组管理中的 Agent 热修须另行确认开发权限，仅对当前可核实的 COM300 具名单句做纯文本预览、确认和恢复。[ModPatch](../../integrations/gemuera/ModPatch.cs) 的 `internal AgentResult Stage(AgentPolicy policy, AgentCommand command, out ModPatch next)` 只暂存；[AgentTransaction](../../integrations/gemuera/AgentTransaction.cs) 的 `internal AgentResult Apply(AgentPolicy policy, AgentCommand command, SparseArray<long>? flags, long request, Action publish, long? dialogueBaseline = null)` 负责发布。旧基线拒绝，显式恢复也递增版本；发布异常恢复前值并熔断本局事务写入。这不是规则热加载或通用 Mod 事务。

### 5. 按改动选最小验证

只选对应入口。[离线契约脚本](../../tests/agent/Run-ModChecks.ps1) 从已有 `$BuildRoot` 下的 `host/.godot/mono/temp/bin/Debug/gemuera-c#.dll` 加载[测试](../../integrations/gemuera/ModContractTests.cs)，不编译、不启动场景。用兼容该程序集的 PowerShell；两个 `Only` 开关互斥。

| 目标 | 从源码根执行 | 应区分的结果 |
| --- | --- | --- |
| 清单、排序、投影 | `pwsh -NoProfile -File tests/agent/Run-ModChecks.ps1 -BuildRoot $BuildRoot` | `Run(string officialRoot)` 读取五份官方包；合成用例接受合法背景，拒冒名、`../`、`required`、特权引用、缺依赖、环、冲突和同槽；注入发布失败后回滚并拒下一次写入 |
| 画面按钮 | `pwsh -NoProfile -File tests/agent/Run-ModChecks.ps1 -BuildRoot $BuildRoot -BindingOnly` | `RunBinding()` 绑定画面实例，拒旧读档代、错来源和重复按钮 |
| 单句热修 | `pwsh -NoProfile -File tests/agent/Run-ModChecks.ps1 -BuildRoot $BuildRoot -DeveloperOnly` | `RunDeveloper()` 预览不写入，拒未确认权限和旧基线，恢复原句 |
| 规则审批 | `python -B -m unittest discover -s tests -p test_mod_rule_profile.py -k test_reject_unapproved_or_swapped_base` | [合成组合](../../tests/test_mod_rule_profile.py)拒错误审批、错误底包绑定或替换底包 |

这些入口不扫描你新建的社区包，也不证明实机玩法等效。新包要在相应场景核对实际诊断、可操作项、结果及停用行为；不要用合成投影代替原生回执。

## 三、尚不可调用的目标设计（计划）

以下名称、限额和伪代码均为**计划**，不是 schema 1 字段或可调用签名。原生 C# 模块须经审查、随宿主编入并显式注册；不存在拖入 DLL 即执行的入口。

### ModHookPipeline：八域与写权限（计划）

每个挂点都要有 `Before` / `After`。`Before` 在宿主验证身份、原生实参求值一次之后、产生副作用之前运行。`After` 必须等到真实操作结束：把 `EVENTFIRST` 压入调用栈不等于新局初始化完成。多段事件在最后一段退出或正常场景移交时只收束一次，异常中断不报成功。

| 域 | 成对挂点 | 决策与结算的授权边界 |
| --- | --- | --- |
| ① 生命周期 | 启动、关闭、新开局、保存序列化、读档恢复、版本迁移 | 绑定不符由宿主拒绝，不能由钩子跳过。读取前校验，恢复与迁移后分别通知。 |
| ② 时间 | 跨日、晨间结算、时段推进、回合开始与结束、休息、睡觉 | 可改写获准的时间或恢复增量；不可取消强制结算或重复跨日。 |
| ③ 移动与场景 | 移动请求、到达、场景切换、房间刷新、天气刷新 | 移动意图可否决，候选目的地须通过原生校验；成功写回后才报告抵达。 |
| ④ 指令 | 指令列表生成、`COM_ABLE` 可用性、执行 | 可注册自有菜单指令、改写参数、覆盖允许的判定结果或取消；不能伪造同意或输入权。 |
| ⑤ 商店 | 列表生成、计算价格、购买校验、发放 | 展示与扣款使用同一份报价。发放前拒绝则不得先扣款；发放后只认实际回执。 |
| ⑥ 战斗与弹幕 | 双方开场、回合判定、伤害、消耗、胜负、战利品 | 可改写已授权的伤害和成本，覆盖未提交的判定值；禁止重复发奖。 |
| ⑦ 角色与物品 | 属性、体力、气力、好感、刻印、关系、称号、道具增减、妊娠与特殊状态变化 | 改写只作用于有证据的目标与范围；不改主体身份或跨槽写入。 |
| ⑧ 事件与表现 | 事件触发判定、口上与对白生成、BGM、背景、立绘、特效切换 | 可改写已授权的判定或纯文本候选、取消可选表现；保留作者副作用、交互选项和玩家等待。 |

- **顺序**：两个阶段均依次按 `load_order`（已解析的依赖拓扑次序）、`priority` 升序、稳定注册序号执行。独占覆盖者冲突在注册时拒绝。`Before` 可在许可范围改参或取消。`After` 对尚未发布的决策结果可申请覆盖返回值，已经落盘或执行的结果只能观察。先校验提案，再执行一次。取消不伪装成功。
- **事务**：持有 VM 的线程复核会话、内容代、等待版本、权限、写入范围与前值。每个钩子独立暂存，异常时只丢弃该钩子提案并熔断本局该钩子，保留先前成功的候选值，不把异常抛给主循环。原版写入须经 `AgentTransaction` 或等效的受控事务桥；提交或发布失败，逆序恢复联合写集。记录模块、挂点和原因，回滚失败或必需模块不可用时停止依赖写入，不盲目重试。不可恢复的操作只允许观察。
- **重入**：同一事务内禁止活动的 `(mod_id, 挂点, 实体)` 再入；跨点嵌套拟最多 8 层，超限或成环走同一回滚与熔断路径。重绘不触发第二次结算。钩子不得借 Agent 热修或幻想乡之主提权，也不向二者转授权限。

### 状态、表与声明（计划）

- **ModStateStore**：按 `mod_id` 隔离，绑定模块版本、状态结构版本、表摘要、底包与规则组合、原生槽及保存代。新局才初始化。保存时保留上个完整代，暂存模块数据，原生槽确认成功后校验双方摘要，最后发布同代关联。中断留下的半份不生效，不假设跨文件原子写。读档先核对整组，必需模块或状态缺失、版本不兼容、损坏、串代均拒绝；只共同恢复匹配的原生槽与模块状态，或显式迁移到新副本。不得拿同槽旧状态补齐。见[保存与恢复边界](../product/RUNTIME.md)。
- **ModDataTable**：用 `(mod_id, table_id, key)` 定位。UTF-8 JSON 顶层对象每个键对应一行，或 CSV 首列表头 `key`。如 `{"tap":{"step":1,"cap":2}}` 与 CSV 表头 `key,step,cap`、行 `tap,1,2` 语义相同。字段以字符串或 Int64 表示；消费端按列定义检查类型与数值范围。限制每表 256 KiB、4096 行、64 列、单格 1024 字符，拒绝重复键、重复列、宽度错误、越界与坏引用。加载后只读，不执行公式或改动底包 CSV。
- **声明式指标与指令**：指标声明带命名空间的 ID、主体、类型、范围、初值、可见性与持久化策略；指令声明 ID、显示名、入口、可用条件、输入、效果与取消点。注册冲突即拒，展示条件纯读，不提前跑结算。**状态桥**只暴露有权限的类型化快照和带前值条件的写入提案；未知不当零，不直写 VM 数组、跨模块状态或槽文件。

### 重型模块端到端示范与测试（计划，伪代码，不可运行）

以未来的 `snake.magic-system` 为例，先分别登记学习、购买、施法的前置条件、消耗和失败回执；用 `ModStateStore` 隔离法力、等级及已学集合，用 `ModDataTable` 描述条目与已核实的成本。UI 只读取法力条和等级，提交命令 ID 与等待身份。战斗、弹幕回合回调共用施法结算；取消、法力不足或回执失败不扣费、不发奖励。不要把已有 `snake.magic-233` 当作该系统。无来源依据的数值不能作为发行默认值。

“操作计数板”是合成测试模块，不描述底包玩法。假设宿主已授权该指令通过状态桥更新一个初值为 0 的测试计数器。成功时原生计数和模块指标应一起变化，用于检出重复结算与错代恢复。

```text
注册 demo.tally，模块版本 1，状态结构 1，必需绑定
表 limits（CSV 表头 key,step,cap；示例行 tap,1,2）
声明指标 demo.tally.count：玩家整数，0..cap，新局 0，可见，持久化
声明指令 demo.tally.tap：菜单“计数”，玩家确认，条件 count < cap
Before 指令执行：从状态桥取当前玩家、请求版本与夹具计数；读 limits[tap]
  过期或重复请求 → 拒绝；取消或达到上限 → 不执行
  暂存夹具计数按前值增加 step 的提案
宿主：复核并在可回滚事务内执行一次
After 指令执行：仅成功时暂存本玩家 count += step，更新指标展示提案
宿主：联合发布；保存时关联同代原生槽和 demo.tally；恢复后重算可用性

测试（伪代码）：新局确认一次 → 两计数均为 1；保存，再确认 → 均为 2，指令不可用
读回上一代 → 均为 1，指令可用；取消或重放旧请求 → 均不变
注入发布异常 → 两侧回到前值，本局后续写被熔断；缺必需状态 → 拒绝读档，不覆盖原槽
```
