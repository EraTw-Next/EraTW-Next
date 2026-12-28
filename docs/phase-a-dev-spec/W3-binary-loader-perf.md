# W3 · 一次离线编包、双入口懒加载与运行基线

## 1. 目标与依赖

依赖 [00 的 ETWKJ001 与性能口径](00-CONTRACTS-AND-RULES.md)、W1 来源结果、W2 核心和可构建的宿主。开发和挂载直接运行同一全量二进制包，测出当前可达内容的真实成本。W4 完成后由 W5 用同一个测量脚本复测完整玩法。

## 2. 源码锚点与文件写白名单

|定位|文件与行号（只读定位，写权另列）|
|---|---|
|编包|`T/pack.py:79–109,134–321,244–321,331–359,343–363`、`T/kojo_parts.py:71–149,71–200,151–200`、`T/kojo_compact.py:20–45`|
|编包|`T/kojo_candidate.py:83–102,1353–1436,1499–1534,1540–1547`、`A/editor_translation.py:170–192`、`T/rule_pack.py:54–89,273–345,473–492`|
|编包|`T/rule_profile.py:35–126`|
|启动|`tools/run_player.py:23–28,102–114,162–180,167–177,228–235,273–280,283–288`、`tools/run_mounted_trial.py:108–127,163–185,163–204,249–261`|
|启动|`T/launch.py:34–52,96–108,111–172,236–255,273–314,335–349,387–424,436–482`、`G/NextWorkbench.Startup.cs:14–42,14–44,123–155`|
|启动|`G/N01Loader.cs:911–1003,1042,1219–1230,1219–1335,1219–1422,1308–1335,1338–1422`、`G/N01Instructions.cs:352–413,448–527,2534–2551`|
|启动|`G/NativeN01CheckpointIdentity.cs:16–40`、`G/N01Terms.cs:11–25,475–506,852`、`G/N01CoreActions.cs:9–20`、`G/N01TimedInput.cs:3–30`|
|热路|`E/GameData/Function/Creator.Method.cs:2132–2225,2848–2869,3040–3063,3173–3183`、`G/NativeKojo.cs:33–35`|
|热路|`tools/compose_gemuera.py:357–369,420–427,420–449,545–556,587–588`、`G/AgentDispatch.cs:164`、`T/terms.py:327–346`|
|热路|`tests/test_n01_wave10_try.py:23,32`、`tests/test_n01_pack.py:2431,2747,2773`|
|实测|`G/NextWorkbench.cs:11,56–83,487`、`G/NextWorkbench.ScrollBinding.cs:564–566`、`G/NextWorkbench.ArtReviewTests.cs:54`|
|实测|`G/NextWorkbench.TrialAcceptance.cs:63–90,137`|

- **修改编包** `T/pack.py`、`T/kojo_candidate.py`、`T/rule_pack.py`、`T/rule_profile.py`、`A/editor_translation.py`。新增 `T/binary_pack.py`、`T/binary_verify.py`。
- **修改双入口** `tools/run_player.py`、`tools/run_mounted_trial.py`、`T/launch.py`、`G/N01Loader.cs`、`G/N01Instructions.cs`、`G/N01Terms.cs`、`G/N01CoreActions.cs`、`G/N01TimedInput.cs`、`G/NativeN01CheckpointIdentity.cs`、`G/NextWorkbench.Startup.cs`。
- **运行层** 在 `G/KojoHost/` 新增 PackageReader.cs、PackageIndex.cs、BlockLease.cs、PackageSession.cs、PatternCache.cs、RouteCounters.cs，修改 `G/KojoHost/KojoSession.cs`、`G/KojoHost/RouteDispatch.cs`。另改 `G/N01Compat/CompatDispatch.cs`。
- **组合与测量** 仅改 `tools/compose_gemuera.py` 的 Regex 接入点、`G/NextWorkbench.cs`、`G/NextWorkbench.ScrollBinding.cs`。新增 `tools/kojo_regex_overlay.py`、`G/NextWorkbench.Performance.cs`、`tools/benchmark_kojo.py`。测试只补 `tests/test_n01_pack.py`、`tests/test_n01_launch.py`。
- 禁改原件、旧包、E、上游、系统配置、W2 ABI 及 Phase B。`PA_OUT/W1/sources.csv` 与 `missing.csv` 只读。测量数据只去本机工作目录或标准输出。

## 3. 工业化批处理与实施要点

### 全量编包

- 旧主清单和两片分别 969,290、252,427,024、251,475,856 B，共 504,872,170 B。旧路径累计解析 19/1,879/5,212 ms，加索引 6,143 ms。工作集增 2,218,766,336 B，堆增 2,259,407,576 B，分配 3,278,763,528 B，峰值 2,391,404,544 B。历史解析未控页缓存，不能作空宿主。
- 批处理入口 `tools.n01.pack ROOT OUTPUT --native-rules --full` 新增 --full。ROOT 为只读 4.981 源根 PA_SOURCE。按实际作者、事件、公共依赖和兼容服务枚举，调用 W1 诊断与守恒、W2 编译器。作者稿 --drafts 走同一写包器。开发候选不覆盖可玩包，失败退出 2 并保留首因。
- 对照旧 87,379 单元（口上 80,943，其他 6,436），口上旧记录 457,426,675 B。旧 3,762,334 操作、3,108,101 类型实例仅用于分析成本。按来源去重实际输出，兼容和不可达但必须保留的正文不能藏在包外。
- W3 在全范围构建中显式打印 W1 已确认待补区间与 D6 待接事件，标出不可执行内容。按最终编码试排缺失内容和新增路由，核实际存储、复用、索引与保守增量，避免交集双算。实际总量和加未入包预算后均须 ≤171,000,000 B。无法界定增量时不得宣称体积达标。已知缺口留在隔离候选，W5 只认最终实包。
- 预算参考 130 MB，正文/行为/兼容/索引/其他依次 60/32/20/8/10 MB。87,379 键×32 B 为 2,796,128 B。925 个动态点、134,891 引用按两 u32 为 1,079,128 B。U6000 旧体 2,329,611 B，单点 33,814 目标占 270,512 B，必须分页。
- 先定符号、绑定、来源和稳定 ID，再按语义边分 64–256 KiB 块，分开热启动与角色冷正文。写 128 B 头、五个 64 B 目录项、64 B 块描述和 32 B 路由。逐块选原样或独立压缩。复读全引用、类型、权限、来源和父子摘要，原子发布。禁止丢失必要数据以达分项预算。

### 一套读取逻辑

1. Python 负责打包和入口传参。C# 的 PackageReader 在首次正式导入完整验证并绑定只读版本。复用 W2 Verifier。PackageSession 冷开只认相同可信身份和稳定句柄，校验头、目录、访问页、BOOT 和状态表。替换、截断、越界、未知能力、错误绑定或非法入口在产生副作用前按 00 拒绝。
2. PackageIndex 对路由根和叶页二分查六元键。BlockLease 持有活动帧、待答与返回续点所需页。缓存按实际解码字节限额逐出空闲页，释放前不能误清世界或跨页引用。计读取偏移、实际字节、解码、固定页、淘汰和首次进入延迟。
3. 开发 `tools/run_player.py --game GAME --n01-pack PACK --n01-save-root STORE` 与挂载 `tools/run_mounted_trial.py --bundle BUNDLE --data-root DATA` 接同一版本。GAME 是从 PA_SOURCE 取相同表制成的隔离 CSV-only 目录 PA_GAME，严禁直接把含 ERB 的源根交给 --n01-pack。导入时把同包注册到隔离 BUNDLE，分别用独立存档。挂载 --check 只作预检，随后真启并完成一次输入。
4. 通过启动、续读、作者切换和回调保持包身份。包错退出 1，参数错 2，正常操作退出 0。错误保留 Native player could not start 或 Native trial、PACK 码、文件与首个相关块、事件、偏移、行段和 cause。不得在缺包时选择默认内容。

### 常量模式复用和派发

- 旧 STRCOUNT 1,649、REPLACE 218，共 1,867/43,162，口上 893/36,790。模式实参 1,768 个 Literal，另 99 个按可证明常量或动态分类。Creator.Method.cs:2861,3054 通过固定上游组合变换接入，命中点漂移即停，既有复用点不重改。
- PatternCache 以模式原值、选项、文化和超时行为区分，有容量上限，保留无效模式异常的原时机。常量首用、逐出重入、动态模式另计。编译期把拼名路由转为预绑定值键，调用参数在本帧跨等待保活，重入不覆盖父帧。
- 以非空实际工作量填充后重复同输入。`probePoints` 是必非空的构造、查找和参数准备监控位置，`unexpectedStacks` 只收稳态四类违规的实际调用栈，正常恰为 `[]`。跨线程计数，采集丢失或无命中不能通过。其余分配注明用途，唯一扣除为最终必要输出文字。

### 一个轻量测量入口

- 新增 benchmark_kojo.py，直接驱动两个入口。按 00 区分编译用 PA_SOURCE 与实启用 PA_GAME。读取本机授权的 `PA_GAME`、`PA_BUNDLE`、`PA_REF`、`PA_REV23`（游戏根、挂载目录、参考端与历史端启动入口），在 PA_OUT 下分别隔离档案。W2 自动收编的所有 .cs 都须经过同一洁净构建。不得执行未知程序。输出原始采样行和简短结论，0 达标、1 硬线失败、2 条件不全。
- 先测 T_host。双入口分别按 00 做五对独立冷开，逐对输出冷条件、后台 CPU/磁盘/同步/查杀、时钟频率与各阶段 ticks、T_host、T_full、T_kojo、首句延迟。按区间并集计净值。旧包另作历史对照。沿用本地受控测试启动模式，只在隔离实测中支持首抽前设种和只读观察随机游标、输入及效果，供 W5 复用，正式游玩不开启。
- 两端各自 `x4 ≤ 350 ms` 且 `x5 ≤ 400 ms`，>350 ms 留同期 OS 或磁盘证据。A 越限直接失败。每轮 T_full >1,000 ms 都据实记 B=FAIL。每轮 T_host >650 ms 均单列 Godot/.NET 空宿主启动优化项，写进程、引擎、资源、绘制、输入耗时与复测命令。
- 当 A、体积、常驻、热路与速度通过，所有 B 失败均来自同轮 T_host >650 ms 并已查明宿主原因，B 不阻断容器验收，保留超时事实。存在同轮 T_host ≤650 ms 却超时仍失败。缺对照或归因不可放行。
- `--stage baseline` 只测 **title / interactive / authors / reload / rotation**。依次为操作首屏、已通事件、切作者、同版本读回和长时轮转。与同场景空宿主配对，固定采样间隔与起止，给进程树去重驻留曲线、最大稳定增量和峰值。五窗不依赖日终、双槽或阿吽。
- 用 4.981、rev23、当前候选同可达的非空事件集合。逐项核输入、触发、输出与效果后才记 workloadMatched。报告不可达项，分开 CPU、GC、解码、条件、格式化、渲染，比较去玩家等待 P50/P95 与吞吐，另报含等待体验。同步提供 `--stage final`，复用相同测量逻辑，由 W5 传入八窗真实剧情并运行。W3 仅执行 baseline。

## 4. 防跑偏红线

1. 禁止以压缩 JSON、旧标签 DOM、临时转码、解包成源码或失败回退满足新格式。运行内容、索引和兼容调度零 JSON 依赖。
2. 禁止启动全表扫描、偷预热或延后必要加载，禁止把必需文件和工作集搬到统计外。
3. 禁止把常量改列动态、用无限缓存、强制 GC 或用空采样签零分配。
4. 禁止吞错、删断言、调低对照工作量或拿未完成的 W4 玩法阻塞本工段。

## 5. 最小必要验收

1. 增补下列两个现有 pytest 模块的实际载入用例。相同输入可复建，同一新包由两入口完成真实选择并返回。移开历史 JSON 后仍可运行。首次冷开未访问角色独占块实读 **0 B**，首次命中才读，逐出后重新访问语义一致。
2. 从有效母包只做下列五个坏包，在真实导入端各跑一次。除目标错误外保持其余层合法。变异内部记录时重新封装、回算外层摘要，禁止被无关外层检查截获。拒载后无运行写入。

|实际修改|首个错误|
|---|---|
|截至 127 B|PACK_BOUNDS|
|翻转一个有效数据块存储字节且保留原摘要|PACK_DIGEST|
|偏移 8 写 u16 major=2|PACK_VERSION|
|偏移 48 的 requiredCaps 设置 bit 63|PACK_CAPABILITY|
|核心节点记录 +1 处 flags=0x02|PACK_DECODE|

3. 打印全量各部分实测字节与待补增量。验证 171 MB 上限、A 双限、B 独立结论和五窗最大增量 ≤314,572,800 B。相同工作量核心处理快于原引擎且吞吐更高，倍率超出实测波动。
4. `constant_requests > 0`、`route_hits > 0`、`constant_hits == constant_requests`。实际观察到缓存复用、动态模式改变、未命中与跨作者重入，稳态只统计命中段。
5. `constant_regex_constructions`、`route_temp_dictionary_allocations`、`route_temp_array_allocations`、`route_concat_key_allocations` 全为 0，后三者还须各 0 B。`probePoints` 非空且 `unexpectedStacks == []`。

完整输入、独立摘要、RC 组装及签收顺序见[候选执行手册](W3-W5-candidate-runbook.md)。

```powershell
$env:PA_SOURCE = (Resolve-Path -LiteralPath 'eraTW4.981-261127-SHISHASOSEI-ref').Path
python -B -X utf8 -m tools.n01.pack "$env:PA_SOURCE" "$env:PA_OUT/W3/native.etw" --native-rules --full
python -B -X utf8 tools/offline_build.py --upstream .local/release-040/host --source .local/b05-ytevjr2f/packages --dotnet .local/win-wave1/sdk9/dotnet.exe
python -B -X utf8 -m pytest -q tests/test_n01_pack.py::test_binary_load tests/test_n01_launch.py::test_same_candidate
python -B -X utf8 tools/benchmark_kojo.py --package "$env:PA_OUT/W4/native.etw" --expected-sha256 "$env:PA_PACKAGE_SHA256" --stage baseline
```
