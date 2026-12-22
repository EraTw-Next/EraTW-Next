# 004：原生 Mod、行为等效与钩子开发规范

## 一、已生效决策

从[原生行为与现代界面](../product/CLIENT.md#原生行为与现代界面)确定目标。缺少能力时走[最小通用扩展与兼容验收](../product/VERIFY.md#原生扩展验收)，验证后独立提 PR。

后续转译和重型扩展优先用**原生 C# Mod + ModHookPipeline**，以玩家可感知行为和玩法逻辑等效为验收标准。不逐行搬 ERB，不整包替换 4.910，不另建游戏状态权威。保留原件；不复制未获授权的文本或素材。

开发前先写一条可复核的行为契约：**前置状态 → 玩家可见入口与可用条件 → 输入、等待与取消 → 事件顺序、消耗和结果 → 存读后状态**。用相同起点和输入对照成功与拒绝分支，涉及随机时固定可比条件。界面出现、指令入队或清单通过都不等于结算成功。找不到依据的行为标为待核实，不猜公式、数值或分支。参见[玩法对照](../product/GAMEPLAY.md)。

**社区包**按第二节声明背景、只读表或引用已有选项；受限规则走 [ADR 003](003-rule-profiles.md)。**原生 C# 模块**按第三节开发，必须通过宿主注册和验收。内部接口不构成外部 SDK，社区目录不加载 DLL。

## 二、当前可运行的模块与示例

完整清单见[官方预制补丁对照表](../product/OFFICIAL_PRESETS.md)。原生适配以已装载菜单、真实变量和已验证的输入为准，不以清单存在推断已启用。官方包不包含原始脚本和美术。

### 1. 选目录和存档绑定

在 Windows 上使用[试玩启动器](../../tools/run_mounted_trial.py)。下文 PowerShell 命令从可信源码根执行；变量先设为实际路径。`$Bundle` 是与源码树分开的已构建试玩根，`$DataRoot` 是安装、内容和运行时树外的独立本机绝对目录，不是存档槽目录。

```powershell
python -B tools/run_mounted_trial.py --bundle $Bundle --data-root $DataRoot --check
```

看输出的 `Data` 确认社区包放在哪里。不传 `--data-root` 时，旧便携包已有存档或等待点目录则沿用包根，否则 Windows 通常用 `%LOCALAPPDATA%/EraTW-Next/player/`。`--check` 校验启动绑定，**不启动 Godot，也不扫描 Mod**。

| `save_binding` | 放置位置与生效方式 | 保存行为 |
| --- | --- | --- |
| `native` | `native_adapter`：官方注册或社区安全引用 | 复用原生状态；授权的掌控操作也写原生值，移除入口不会撤销已保存的选择 |
| `none` | `resource`：社区静态背景或只读数据表 | 不写偏好或游戏存档，不切换存档分区 |
| `none` | `native_module`：官方 `snake.safe-save`，能力仅 `native.checkpoint` | 只打开宿主图库，无独立存档；仍须选槽、确认和宿主安全点复核 |
| `required` | `native_adapter`：官方 #41、#43、#51 的 `native.option` 与 `native.legacy` 双协议 | 新版仍由原生存档记录；旧版首次启用才绑定版本、结构及运行包，显式关闭保留关闭记录 |
| `required` | `native_module`：仅官方注册的独立魔法，按档显式启用 | 启用前保持旧档格式，启用后存档绑定模块、表与运行包 |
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

社区 `id` 禁用 `snake.` 前缀。可引用 `snake.auto-sweep`、`snake.medicine`、`snake.magic-233`、`snake.self-pregnancy`；第五个注册项 `snake.gensokyo-master`（幻想乡之主）限官方，只有玩家原生调试权限。填入任意新名字不会注册适配。第六包 `snake.magic-system` 是官方编译模块，不是可由社区引用的适配器。

**社区只读表**：以上述背景包为基础，改为独立 ID `demo.limits`，`capabilities` 改为 `["resource.table"]`，`entry` 改为 `{"path":"limits.csv"}`。包根仅放清单和表，文件名用小写字母开头、主名至多 64 字符，扩展名 `.csv` 或 `.json`。例如首行 `key,step,cap`，下一行 `tap,1,2`。管理器显示行数，不赋予代码执行权。

### 3. 解析、排序和使用

1. [ModMount](../../integrations/gemuera/ModMount.cs) 从两根采集一次只读快照，调用 [ModManifest](../../integrations/gemuera/ModManifest.cs) 的 `public static ModManifest Parse(string json, bool official = false)`。`official` 由宿主传入，不是清单字段。
2. [ModRegistry](../../integrations/gemuera/ModRegistry.cs) 的 `public static ModRegistry Resolve(IEnumerable<ModManifest> manifests)` 只放行 `Ordered`。重复 ID 全拒。`requires` 如 `{"demo.title":"1.0.0"}` 是精确硬依赖，缺失、错版或被拒会阻断依赖方。`load_after` 如 `["demo.title"]` 只约束在场的有效包。官方两类前置只能指向注册项。
3. `conflicts` 任一方声明即生效：官方与社区冲突拒社区；同级冲突双方均拒。同一 `background:目标` 或同一 `reference:适配器` 只能有一个社区所有者，争用者全拒。`load_after` 不能覆盖冲突。按依赖拓扑排序，就绪者官方优先，再按 ID 的 Ordinal 序；闭环成员拒绝，重新检查下游。

安装后启动；改包或移出社区根后重启。设置 → **模组管理** → 查看状态或 `不可用 · ID [诊断码]`；“刷新状态”不重扫目录。

```powershell
python -B tools/run_mounted_trial.py --bundle $Bundle --data-root $DataRoot
```

背景在匹配场景点“应用到当前场景”，可“恢复原背景”。原生选项逐步确认，按下一帧读数判断结果。[ModNativeAdapter](../../integrations/gemuera/ModNativeAdapter.cs) 只在可核验的等待点投影；[ModHooks.cs](../../integrations/gemuera/ModHooks.cs) 复核玩家输入权和唯一的同源画面按钮后才提交。过期、重复或来源不符不发输入；“状态未验证”不等于关闭。这些原生按钮不经过第三节的自定义命令结算。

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
| 清单、排序、投影 | `pwsh -NoProfile -File tests/agent/Run-ModChecks.ps1 -BuildRoot $BuildRoot` | `Run(string officialRoot)` 读取六份官方包；合成用例接受合法背景，拒冒名、`../`、社区 `required`、特权引用、缺依赖、环、冲突和同槽；注入发布失败后回滚并拒下一次写入 |
| Hook 平台 | `pwsh -NoProfile -File tests/agent/Run-PlatformChecks.ps1 -BuildRoot $BuildRoot -Stage 1` | `ModPlatformTests.Run(string officialRoot)`：真实 VM 栈的多段开局、交接与中断，分派、隔离、回滚、存档配对和表解析 |
| 官方模块 | `pwsh -NoProfile -File tests/agent/Run-PlatformChecks.ps1 -BuildRoot $BuildRoot -Stage 2` | `ModOfficialTests.Run(string officialRoot)` 包含上一行；另验六包、购学施法、伤害与回合、旧档启用、权限隔离。原生字段用内存夹具，不是实机证明 |
| 画面按钮 | `pwsh -NoProfile -File tests/agent/Run-ModChecks.ps1 -BuildRoot $BuildRoot -BindingOnly` | `RunBinding()` 绑定画面实例，拒旧读档代、错来源和重复按钮 |
| 单句热修 | `pwsh -NoProfile -File tests/agent/Run-ModChecks.ps1 -BuildRoot $BuildRoot -DeveloperOnly` | `RunDeveloper()` 预览不写入，拒未确认权限和旧基线，恢复原句 |
| 规则审批 | `python -B -m unittest discover -s tests -p test_mod_rule_profile.py -k test_reject_unapproved_or_swapped_base` | [合成组合](../../tests/test_mod_rule_profile.py)拒错误审批、错误底包绑定或替换底包 |

这些入口不扫描你新建的社区包，也不证明实机玩法等效。新包要在相应场景核对实际诊断、可操作项、结果及停用行为；不要用合成投影代替原生回执。

## 三、宿主内部接口（已落地）

[ModOfficial.cs](../../integrations/gemuera/ModOfficial.cs) 从可信根的 `ModMount.Ordered` 选择已编入宿主的实现。清单不能指定类名、脚本或 DLL。只有注册过的字段和回调可以参与结算。

### ModHookPipeline：八域接线

[管线](../../integrations/gemuera/ModHookPipeline.cs) 在 VM 所有者线程运行。下表列出[装配层](../../tools/mod_vm_hooks.py)和 [VM 回调](../../integrations/gemuera/ModVmHooks.cs)的代表性接线。`Before` 和 `After` 区分阶段，不代表每个点都接受改写；取消、异常或原生提前退出不保证产生成功回执。

| 域 | 已接入的代表性边界 | 操作约束 |
| --- | --- | --- |
| 生命周期 | `Startup`、`Shutdown`、`NewGame`、`Save`、`Load`、`Migration` | `EVENTFIRST` 根帧进入前重置，最后一段出栈或正常场景移交后收束一次。回标题、重新开局和异常中断不算成功。迁移通知围绕匹配快照的安装，不是跨版转换器。 |
| 时间 | `DayChange`、`Morning`、`TimeAdvance`、`TurnStart`、`TurnEnd`、`Rest`、`Sleep` | 按调用标签或实际写入区分；同一回合的多个结束通知需要消费方去重。 |
| 地图与场景 | `MoveRequest`、`Arrival`、`Scene`、`Room`、`Weather` | `MAP_CAN_MOVE` 可否决，不制造成功；`SKIP_MOVE` 到达要求主人房间实际写回目标值。 |
| 指令 | `CommandList`、`CommandAvailable`、`Command` | 可覆盖 `COM_ABLE` 的 0/1 结果。只有已知签名、无引用等限制均满足时，才以原生拒绝码取消。 |
| 商店 | `ShopList`、`Price`、`Purchase`、`Grant` | 仅接受正数折价；原生 `BuyItem` 发放否决在扣款前。`GET_ITEM` 仅可改已求值的正数量。 |
| 战斗与弹幕 | `BattleStart`、`DanmakuStart`、`BattleTurn`、`Damage`、`Cost`、`BattleEnd`、`Loot` | `BATTLE_DEF` 的角色体力写入和敌方计数按键区分；仅支持规定的减免，胜负与奖励以原生回执为准。 |
| 角色与物品 | `Attribute`、`Stamina`、`Spirit`、`Affection`、`Mark`、`Relationship`、`Title`、`Item`、`Pregnancy`、`SpecialState` | 按已识别槽位观察变化，例如 `Title` 对应 `TALENT:274`；不提供任意下标写入。 |
| 事件与表现 | `Event`、`Kojo`、`Dialogue`、`Bgm`、`Background`、`Portrait`、`Effect` | 事件按标签分派。仅限允许的纯文本替换和可取消的表现指令，不以文本代替玩家选择。 |

**注册示例**（在已注册 `owner` 的宿主代码内，`pipeline` 为 `ModHookPipeline`）：

```csharp
pipeline.On(owner, ModPoint.Price, ModPhase.Before, 10, context =>
{
    if (context.Key.StartsWith("ITEMPRICE:", StringComparison.Ordinal) && context.Value > 1)
        context.Value -= 1;
});
```

- `Register(string owner, string version, bool required)` 建立命名空间。`On(string owner, ModPoint point, ModPhase phase, int priority, Action<ModContext> callback)` 依次按模块注册顺序、优先级升序、稳定注册序号执行。`Dispatch(ModPoint point, ModPhase phase, string key, ModSignal signal)` 返回 `ModSignal`。只有接线处采纳的 `Value`、`Text` 或 `Cancel()` 才能影响原生行为。
- `Get` / `Set` 只访问本模块的整数状态。回调抛错则丢弃该回调的草稿，熔断本局该回调，其他回调继续。活动中的同一 `(point, phase)` 不可再入，嵌套最多 8 层。
- `Metric(string owner, string id, string label, Func<ModRead,long?> read)`、`CommandFor(string owner, string id, string label, Func<ModRead,bool> enabled, Func<ModCommand,bool> execute, params ModField[] allowed)` 声明面板。`Describe()` 只返回不可变读数和可用命令；UI 不持有 VM 令牌或回调。
- [命令邮箱](../../integrations/gemuera/ModCommandVm.cs) 与原生输入、等待点和 Agent 互斥。执行时复核玩家、同一等待、读档代、内容代和目标。`Execute(string owner, string id, Action publish)` 通过 `AgentTransaction.CommitMod` 联合写入，经授权的 `ModCommand.Write` 还必须满足字段范围。失败尝试逆序恢复并熔断该命令；这不赋予 Agent 调用玩家命令的权限。

### 状态与表（已落地）

- [ModStateStore](../../integrations/gemuera/ModStateStore.cs) 的 `byte[]? Capture()` 和 `Action Prepare(byte[]? bytes)` 分离快照、预检和安装。每个模块最多 256 个整数键。`BindOnUse` 允许玩家尚未启用规则时不产生依赖；已写入的模块记录必须逐项匹配，不能静默丢弃。原生普通槽使用同一文件的头尾标识、完整性摘要及一次原子替换；等待点使用 `NativeVmCheckpoint.ModState`。旧档无扩展数据时不会继承上一档的法术。已绑定的记录缺模块、版本不符或状态无效会拒载，不自动迁移。
- [ModDataTable](../../integrations/gemuera/ModDataTable.cs) 的 `Parse(string extension, byte[] bytes)` 支持严格 UTF-8 JSON/CSV；`Keys` 按 Ordinal 排序，`Get(string key, string column)` 缺值返回 `null`。JSON 顶层是以键索引的对象，单元格为字符串或 Int64；CSV 首列名 `key`，不支持跨行字段。限 256 KiB、4096 行、64 列（CSV 含 `key`）、单格 1024 字符。列含义和数值范围由模块验证。

### 官方模块（已落地）

在已挂载的原生行动或商店主菜单，打开**设置 → 模组管理**。只有可核实、非计时的玩家等待才提供增强命令；再次点击同一项确认，刷新或关闭取消。请先保留原槽，启用后另存新槽。

**独立魔法 #61 · Next 双术**：[清单](../../mods/official/snake.magic-system/manifest.json)只接受 `native_module`、`native.magic`、`required` 和 [spells.json](../../mods/official/snake.magic-system/spells.json)。`ModMagic.Install(ModHookPipeline pipeline, ModDataTable table)` 注册以下核心循环，独立于 `snake.magic-233`。这些是显式选择的 Next 规则与平衡值，不是 4.981 全表或旧档转换实现。

1. `enable` 只初始化当前档：1 级、20 法力。后续存档绑定模块版本、结构版本、法术表字节摘要和 N01 运行包摘要；更新表前保留对应版本。
2. `buy.heal` 消耗原生资金 300，`learn.heal` 读书升至 2 级。`cast.heal` 消耗 4 法力，恢复最多 500 体力，不超过上限。
3. `buy.ward` 花费 600，`learn.ward` 升至 3 级。`cast.ward` 消耗 6 法力，不能叠加；下次 `BATTLE_DEF` 中主人受到至少 2 点体力伤害时减免最多 300，至少承受 1 点。不对敌人伤害或弹幕残机生效。
4. 成功行动后遇到 `EVENTCOMEND` 或 `EVENTTURNEND` 仅回 1 点；休息 `COM403` 改为回 6 点，不重复结算。购书、习得、法力、待结算恢复和护盾均随档恢复。

**幻想乡之主**：[官方包](../../mods/official/snake.gensokyo-master/manifest.json)在 `native.option` 之外声明 `native.master`。`ModMaster.Install(ModHookPipeline pipeline)` 只在原生调试开启时提供掌控操作。新旧协议共用 `ModNativeAdapter.MasterSwitch()`；新版 `DEBUGGER` 协议不完整时不回退到旧 `DEBUGGERR`。可查看体力、气力和日期；调整自身战斗能力、已核实目标的好感、当日时刻（每次 10 分钟，不跨日）和天气编号（0–13）。时间与天气只改当前值，不补跑事件。不能以 `AgentMode.Developer` 代替玩家的原生调试授权，反之亦然。

**验证边界**：离线定向测试覆盖处理器、组合、真实 VM 退栈和夹具事务。实际玩家菜单、不同底包的战斗分支、真实存档往返仍需单独实机验收。旧版等效规则的 `ModPoint.LegacyRule` 只对经核验的调用、比较或写入生效；没有开放第三方可执行插件。
