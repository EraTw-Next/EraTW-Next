# W2 · 核心执行、跨桥挂起与地图计时

## 1. 目标与依赖

以 [00 的 ABI、节点与字节布局](00-CONTRACTS-AND-RULES.md)、D1 和 W1 的真实诊断入口为输入。在洁净宿主中运行带帧的核心口上，等待能恢复，刷新不替玩家做选择，越界调用在发生效果前失败。

## 2. 源码锚点与文件写白名单

|定位|文件与行号（只读定位，写权另列）|
|---|---|
|编译|`T/compiler.py:73–157,182–193,239–255,360–399,3375,4188,4318,4498–4504,5061–5082,5253–5260,5317–5318`|
|编译|`T/kojo_candidate.py:1353–1436,1499–1533`、`T/kojo_parts.py:71–149`、`T/terms.py:150–314,240–249,287–304,1902–2055`|
|编译|`T/timed_input.py:6–32`|
|执行|`G/N01Loader.cs:911–958,961–1003,1219–1230,1240–1308,1328–1335`|
|执行|`G/N01Instructions.cs:73–136,352–413,448–527,652–660,2261–2308,2373–2396,2387–3825,2534–2551,2677–2684,3288–3289`|
|执行|`G/N01Terms.cs:15–25,121–128,204–222,460–468,465–467,475–506,1191–1203,1193,1774–1812`|
|执行|`E/GameData/Variable/VariableToken.cs:1275,1310–1319`、`E/GameProc/Process.CalledFunction.cs:39–106,186–198`|
|执行|`E/GameProc/Process.LazyLoading.cs:79–85`、`G/NativeKojo.cs:15–49`、`E/GameData/Expression/OperatorMethod.cs:276–287,665–731,778–789`|
|实样|`K/038 Koishi [こいし]/古明地恋_试制口上v0.053/自作/M_KOJO_K38_514_关系判定.ERB:1–13,17,22–29`|
|挂起|`G/NativeRandomCheckpoint.cs:8–24`、`G/NextBridge.cs:98–127,117–180,146–156`、`G/ProcessState.Next.cs:14–32,50–63`|
|挂起|`G/EmueraThread.NextCheckpoint.cs:186–220,224–249,275–284`、`G/Process.NextCheckpoint.cs:52–100`、`G/WaitCheckpointStore.cs:25–32,54–72`|
|挂起|`G/EmueraThread.Next.cs:152–166,226`|
|刷新|`G/N01TimedInput.cs:9–30`、`G/NextWorkbench.ScrollAtlas.cs:12–53,97–147,237–262`、`tests/test_n01_timed_input.py:11–73`|
|刷新|`G/NextWorkbench.TimedTests.cs:9–37`|
|组合|`tools/compose_gemuera.py:241–270,420–427,545–556,546,587–588`、`G/AgentDispatch.cs:164`、`tools/offline_build.py:38–57,60–100`|

- **修改** `T/compiler.py`、`T/timed_input.py`、`tools/compose_gemuera.py`、`G/N01Instructions.cs`、`G/N01TimedInput.cs`、`G/NextBridge.cs`、`G/NextWorkbench.ScrollAtlas.cs`。
- **快照接入** 仅改 `G/EmueraThread.NextCheckpoint.cs`、`G/Process.NextCheckpoint.cs`、`G/ProcessState.Next.cs`、`G/WaitCheckpointStore.cs`。
- **新增** `packages/kojo-core/` 下 `EraTW.Next.KojoCore.csproj`、`Contracts.cs`、`Nodes.cs`、`Verifier.cs`、`Execution.cs`、`Frames.cs`。新增 `G/KojoHost/` 下 `KojoSession.cs`、`RouteDispatch.cs`、`WaitCapture.cs`、`WaitClock.cs`。
- **新增** `G/N01Compat/CompatDispatch.cs`、`T/kojo_core.py`、`T/wait_intent.py`。Python 集成测试仅补 `tests/test_n01_runtime.py`、`tests/test_n01_timed_input.py`。
- **允许新增** `tests/kojo-core-tests/`，放置一个轻量 C# 测试项目，直接用 `dotnet test` 快速验证 7 种节点、23 项运算符、64 层合法与第 65 层拒绝、纯函数约束及混合帧拒存。
- 下表和 `R/ERB/BATTLE.ERB:231–256` 是对照输入。原件、冻结宿主、D1 与 `G/agent.md` 只读。禁改 W3 载入器、其他游戏系统或 Phase B。

## 3. 工业化批处理与实施要点

### 一次划分执行权

- 开工前直接按 D1 的类型、旧标签与行号复核 354 项，按语义族双向复核高频控制流与高危宿主指令。旧包实用 196/210 操作、47/48 类型、88/96 内建，准入分层按 00。异常项列在命令输出，误分先停，结论写短摘要。
- call 168,421、call-method 3,373、return-method 2,152、continue 1,040、local-edge 1,029、break 767 都是位置数。按静态目标和副作用分流。口上互调编成 Call 或纯 coreCall，循环、重试与局部跳转还原控制流，保留条件短路和参数原顺序。
- 只将跨宿主、动态名称与旧系统调用交给有授权目标集的 N01Compat。反查 delete-save、do-train、gcreate、save/load、init-rand、randomize、角色重排、底层图形、任意引用写和动态求值，全部无核心执行权。未知权限 CAPABILITY_DENIED。
- Python 编译器按 00 顺序产出类型化节点和来源，C# 实现 `IKojoExecution.Advance/Resume`、`IAtomicHost.Invoke`、`IWaitCaptureGuard.CanCapture`。在内存编译结果上先走真实核心，W3 复用同一验证器和求值器。只保留一处语义实现。旧六类值 419,519 个、直接字符串 0 仅为历史基线，运行时仍须测核心求值和跨桥次数。

### 调用、返回和保存

1. 实现 Say / Branch / Pool / Interact / Effect / Return / Call 七节点和 Expr 0…8。位 0 为过程入口，位 1 要求位 0 且传递纯。验 signatureId、arity、1 基局部类型表、返回目的与跳转。普通节点、02 标志、签名不符或跨块伪目标报 PACK_DECODE。
2. `Call(tag=7)` 保存调用者 next 和目的槽。实参一次求值复制至槽 1..arity，持久 #DIM 仍由宿主拥有。`Effect(cap=0)` 只将一个表达式结果赋至本帧同型槽。`Expr.tag=8 coreCall` 只准 mode=1 宿主读和帧内纯运算，逐次读取，禁止输出、抽取、写宿主、等待与跨调用缓存。
3. 23 运算按 00 实现。6/7 同型判等或判异，Text 按 UTF-8 字节。16 同型惰性三元。17…22 按 64 位补码、移位计数取低六位。23 仅拼 Text。递归和跨块都累计核心深度，根 1，第 65 帧前 CORE_STACK_LIMIT。
4. 桥接前保留父请求与活动深度，finally 配平。只授权无等待无重入的原子服务。公共 ERB 的合法等待由旧调度器负责。意外重入或挂起报 BRIDGE_ATOMIC_VIOLATION。宿主按 invocationId 保证效果只提交一次。
5. 自动、手动和直接捕获先查整链，覆盖跨线程父帧和 Compat 回调核心。混合帧先拒 CHECKPOINT_MIXED_STACK，后按 00 检查未知、引用和在途输入。检查在成功标记、抓屏、临时文件与写槽前，提交前复核 epoch。手动说明返回后重试，自动只记一次。
6. 纯栈 WaitCheckpoint 保存每帧入口、游标、续点、槽值、返回目标与类型、已提交效果、等待选项与 RNG。隔离校验包、表、所有者、帧深和布局后由 owner 切换。新 WaitKey 重发当前等待，旧按钮 INPUT_STALE，不重抽、不补跑前序。

### 删除五处地图偏移


|旧场景|4.981 的实际计时输入行|rev23 包定位 U / op / at|旧超时返回与猜测偏移|
|---|---|---|---|
|SET_MAINHOME|`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:102`|699 / 84 / 99|99999，+4|
|引っ越し初期位置設定|`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:395`|704 / 47 / 334|1234，+6|
|OTHERREGIONS|`R/ERB/MOVEMENTS/物件関連/OTHERREGION.ERB:107`|726 / 52 / 67|1234，+23|
|COM604|`R/ERB/コマンド関連/COMF/外出系/COMF604 散策する.ERB:94`|4141 / 74 / 86|1234，+42|
|COM400|`R/ERB/コマンド関連/COMF/日常系/COMF400 移動.ERB:191`|4377 / 126 / 147|文本 UPDATE，+6|

- 删除 `AtlasRepaintWait` 及调用。沿 TINPUT / TINPUTS 的默认结果到清行、重绘和循环续点做数据流判别。编译为 Interact 的 accepted、retry、expired、refresh 显式边，适用边必填。计时参数和提示按原顺序只求一次。
- 五处保留 `ANIMATERECOLOREDMAPS && !QOL_TIMESTOP_IS_ACTIVE()` 及各自外层门槛。前四处距下一拍 `周期 − GETMILLISECOND() % 周期`，COM400 按整周期，UPDATE 路径清行后 BREAK。关闭动画时用原普通输入。FLUSHTIME 和旧返回值都不能证明仅刷新。
- timing 0 无、1 截止、2 刷新、3 双时钟。画面 tick 只重画，不调 Resume、不写 RESULT(S)、不重置真实截止。滚动仅订阅。玩家、系统取消、真到期按同一 WaitKey 首个合法提交生效，保持 TONEINPUTS 单字符与提示。

### 自动装配

- `tools/compose_gemuera.py` 复用第 545–556 行的递归装配，按固定根自动纳入 `integrations/gemuera/KojoHost/**/*.cs`、`integrations/gemuera/N01Compat/**/*.cs`，含根下直接文件，按相对路径排序、保留层级。后续工段新增 .cs 自动进入洁净构建，不维护逐文件名单。
- 将 `packages/kojo-core/EraTW.Next.KojoCore.csproj` 与源码纳入 Next/ 下独立受管子目录，保留原装配器按文件校验和清理的能力。宿主用相对 ProjectReference 引入一次，去除重复 Compile，排除 bin/obj。Core 单独可编译且零 Godot/gEmuera/N01 引用。`integrations/gemuera/agent.md` 仅为编译素材，缺失报路径，禁止伪造。
- 复用 offline_build 的本地 NuGet 源和 .NET 9，取固定上游 `ff3ce7e090f33c8f935878765e345e9cf1b8904c` 的干净快照，调用 compose 后 restore、build `gemuera-c#.csproj`。不得借用上轮生成物。

## 4. 防跑偏红线

1. 禁止把整册送旧机、强制全量内联、动态 Eval、通用 Builtin 透传或隐藏 JSON 执行。
2. 禁止清零桥深、序列化跨 VM 协程、截帧保档或将拒存改为普通存档。
3. 禁止把场景名、行号、U 号、默认值或偏移换个文件继续特判，禁止把真到期消成无限输入。
4. 禁止吞掉帧、权限和构建故障，禁止改断言、改原件或改上游来迎合实现。

## 5. 最小必要验收

1. 现有测试文件新增两项集成测试，调用实际编译器与已装配核心。K38 的 `@关系_514(0)` 固定反発刻印 0、CFLAG:38:3100=1、恋人真、欲望 30。清い交際 从 0 变 1，返回 116→117，调用者槽仍 0，未选支零读取。
2. 同一核心过程用 1 左移 65 取得 2，文本按原字节比较后仅求值选中拼接支。64 层合法，第 65 层显式失败且无回填。纯函数夹带 RAND 拒绝。
3. 跨块两次 Call 到等待，深度 (3,0,0)。冷读返回子槽 9 到父槽 2，父槽 1 保持 5。core→Compat 内等待及 Compat→公共 ERB→核心回调均拒存，槽、旧档和当前会话不受损。
4. 静态确认旧名消失。每处真实地图只做一个副本，同时改入口名、同步调用并在输入与目标之间插入无副作用语句使位置移动。对照原件比重绘、焦点、清行、路线、耗时和最终选择。刷新无玩家效果，选择只提交一次。
5. 一次真实超时竞争用 BATTLE:244，限时到期先提交默认 p，随后到达的 w 为 INPUT_STALE。RESULTS=p，返回 −1 一次，不能改成 0。
6. 洁净构建退出 0、错误 0，核实两个目录与独立核心均参与编译。宿主加载同一执行链，无旧解释器热路回退。

```powershell
dotnet test tests/kojo-core-tests/
if (Select-String -LiteralPath integrations/gemuera/N01Instructions.cs -SimpleMatch AtlasRepaintWait -Quiet) { throw 'AtlasRepaintWait' }
python -B -X utf8 tools/offline_build.py --upstream .local/release-040/host --source .local/b05-ytevjr2f/packages --dotnet .local/win-wave1/sdk9/dotnet.exe
python -B -X utf8 -m pytest -q tests/test_n01_runtime.py::test_core_execution tests/test_n01_timed_input.py::test_map_and_timeout
```
