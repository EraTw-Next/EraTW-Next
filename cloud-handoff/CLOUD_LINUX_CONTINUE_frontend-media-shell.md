# feat/frontend-media-shell · Linux 云端接力
**永久铁律：任何版本、任何环境、任何降级均永不使用 Gemuera 传统旧界面，100% 只走现代化 UI 前端。**
唯一前端目录 `integrations/gemuera/ModernUI/`。启动场景 `res://Next/NextWorkbench.tscn` → `ScrollView`。
约束见 `docs/adr/001-modern-ui-only.md`。缺媒体、异常、冷启动与未知地图都留在现代壳内。
只在本分支提交。禁止改游戏状态、消耗 RNG、改编译器及打包器热文件、v1、7 节点、D1 或只读素材源。
所有操作经 `IHostCommandProxy` 复用当前 WaitKey。禁止提交原始大媒体、私有工程和 `.planning/`。

## 已入库与已验证
- `b8a0414` 完成入口纠偏与六接口装配。旧场景地址仅为现代主壳别名。备份分支只在原机器。
- FFmpeg、只读资源包、片头连续播放、场景浮窗、浮层栈、地图、设置桥接及 Python 作者桥已入库。
- `ab54cc1` 为普通 ERB 补齐实时输入资格、限时提示和无背景时的绘卷景观，保持序列化契约。
- 该提交前 Windows 宿主增量构建 0 错误，默认及三个显式地址在无媒体条件下均通过入口与输入断言。
- 此前底座 29 组通过。GPU 已跑标题、设置 5 页 × 5 尺寸、作者、原始 GIF 与图集。整套游玩回归尚未通过。
- 未合入的隔离试验与截图不随 Git 迁移。不要把旧版截图、单项通过或演示程序当作整机验收。

## 最新已合入增量
- `452cf8a` 与 `800f378` 完成绘卷主题直选。标题和游戏共用五套主题，纸色独立，分组、滑块和确认框已联动。
- Windows AMD 真机设置专项通过 5 种窗口 × 5 页，62 张实图，7489 个矩形、162551 对检查，重叠与裁切均为 0。
- `33fe397` 修正按下后右击、缩放、拖出再返回误提交，刷新抢焦及重绑后的 F10 编辑器失焦。查找仅取可见正文最近 200 行。
- 这批工作实际在 Windows 完成。组件构建 0 错误，前端 29 组、Python 42 项与 96 个子测试通过。尚待 Linux 复验。
- 真机只跑设置可用 `ERATW_UI_SCOPE=settings python3 tests/frontend/ui_probe.py .local/host .local/evidence/settings`，需 GODOT_BIN 和只读资源。
- `714e328`、`de4fb4f`、`7c89b75` 迁移真实宿主验收。五轮预览、作者恢复、定时焦点及退出释放通过。缺失或重复标记会使测试失败。
- `b55766a` 改按事件坐标取消拖出和折返点击，独立密集菜单 240 次未误提交。
- `47a80a1` 接入 W1 角色、商店、移动与限时地图。合并后基本、密集、缓冲三组均通过跨进程冷恢复。
- `c57de3f` 迁移四入口探针到真实卷轴。独立四入口无窗口回归通过后，又补了小窗焦点和换肤断言，末版仅编译核对。
- 最后一次 Windows 宿主增量构建 0 错误，1 条既有 W3GfxExpr.cs 的 CS9107 警告。未修改冻结文件。
- 远端分支 `feat/frontend-media-shell`，Draft PR #266 指向 `dev`。只在该功能分支续作，不启动或依赖原本机进程。

## Linux 基线命令
从仓库根目录执行。需 Python 3.11+、pytest、符合 `global.json` 的 .NET 10 SDK、net8.0 运行时及目标包。
```bash
export PYTHONPATH=".:tests"
python3 -B -m pytest -p no:cacheprovider -q tests/test_modern_entry.py tests/test_author_bridge.py
python3 -B -m pytest -p no:cacheprovider -q tests/test_native_client.py tests/test_native_result.py tests/test_mounted_preferences.py
dotnet build tests/frontend/FrontendChecks.csproj -c Release --nologo
dotnet test tests/frontend/FrontendChecks.csproj -c Release --no-restore --nologo
```
NuGet 可取得 Godot.NET.Sdk 4.7.0 时另跑 `dotnet build tests/frontend-godot/FrontendGodot.csproj -c Release --nologo`。
上述只覆盖纯逻辑及组件。完整宿主需另备锁定上游、Godot 4.7 .NET 和 .NET 9，参见 `tools/offline_build.py`。

## 云端继续顺序
1. 先核对 `git status -sb` 和 `git log -1 --oneline`，运行以上命令。所有路径相对仓库根目录，宿主路径按实际准备位置替换。
2. 持续复测 `tests/frontend/host_probe.py` 的编辑器、主题和 640×360 密集选项页焦点断言，保留偏好拒写用例。
3. 真实卷轴探针已改用可见控件。复查 `NextWorkbench.UiTests.cs` 和 `NextWorkbench.MapNavigationTests.cs`。
   已移除两处脚本中的 _send、_choiceButtons、_travel 隐藏控件引用，完整实图仍须回程验收。
4. 检查快速换肤、标题重入、最大字号与确认框，保留独立纸色和键盘焦点。清理探索路径的隐藏工具栏依赖。
5. 用真实等待复测 COM400、SKIP_MOVE、角色和商店提示。保留原值回执、过期拒绝与只读断言。作者校验仍走 Python。
6. 完整已导入宿主可运行 `python3 -B tools/ci/native.py .local/host --prepared-host` 以及 `python3 -B tools/ci/world_movement.py .local/host`。

## 回程 Windows 才能签收
- Win32 JobObject 子进程树、音频设备切换、DPI、真实 GPU、FFmpeg 与 FFprobe 退出清零。
- 只读挂载 PA_SOURCE。Bad Apple!! 为 6572 个文本帧加 MP3，外部视频优先。包内 GIF 与拼图动画分别取证。
- `tests/frontend/modern_routes.py`、`tests/frontend/ui_probe.py` 配合真实宿主重跑 720p、1080p、4K 和窗口缩放。
- 按截图、控件 Rect、命令回执与源码做 2–3 轮红队。收口要求 P0/P1、耦合违规、重叠和裁切全部为零。

## Linux 复验 · f8a6fc0 之后
- 80 ms 等待按单调计时差处理 uint 回绕。入队和消费均拦截已过期输入，语义选项只解析一次，提交锁定完整等待，禁止重试。
- W1 同决策且投影一致的限时重绘保留地图控件，释放仍校验实时请求。地图探针改用卷轴。
- .NET 10.0.100 构建锁定宿主通过（既有 CS9107），TimedInput、MapNavigation、Command 专项通过。Linux Python 基线 42 项及 96 个子测试通过。完整媒体回归在 AudioGap 停滞，继续排查。真机项目仍待 Windows。
- 启动器、预制宿主、发行与探针共用入口检查，正式入口移除 --demo。Python 扩展 53 项与 110 子测试通过。PRO05 分批 45 通过、4 跳过。
- 设置桥报告拒写和解码工具文件检测结果，退栈起点过期时恢复当前卷轴焦点。作者帮助避开 F6 老板键冲突。专项与完整宿主编译通过，实际拒写待验。
- Linux 30 组前端测试全过（独立 FFmpeg master，系统 7.1 不支持动画 WebP）。修复稀疏音轨第 48 帧互锁及空音轨 EOF。Linux setsid 分组清理通过，Windows JobObject 与强杀宿主仍待验。
- Linux 追踪显示 TINPUT 80 ms 期间整壳换肤导致绑定时常仅余 4 ms。相同语义的限时文本仅重刷行样式，按键权限照常重绑。Ctrl+F 真实卷轴入口与跨重绘释放通过首轮无窗口宿主断言。多页行动增加查找，实图探针迁移到卷轴，仍待 Windows。
- 普通 Linux 用户将临时偏好目录改为 0500，实测拒写时磁盘未改、内存保持、无临时残留，恢复权限后 Flush 成功且不重复应用。步进与直选都拒绝未注册副本。
- 二轮红队修复同值选项、搜索拖出折返、输入法组合、空结果回车、限时重绘页码和非限时键盘导航。真实 720×420 搜索 117、退栈焦点与刷新释放首轮通过。四入口无媒体、带媒体无窗口探针均已通过首轮验证，偏好及主题覆盖。Python 53 项与 112 子测试通过。
- 呈现日志空闲时订阅下次写入，工作线程预取，不在 VM 或 UI 线程解码。呈现 30 项通过，空闲唤醒专项连续 15 次通过。密集 W1 已通过移动及跨进程冷恢复，原 80 ms 和 40 ms 余量不变，继续复测耗时。零秒定时器试验曾出现 SIGSEGV，已撤回，未入库。
- 呈现检查 31 项通过。正文和提示分批追加时连续预取，128 条封顶，满后按半页补读。先读短暂的显示证据再读实时帧，提交仍只认宿主。密集 W1 两轮分别 15→16、16→17 通过限时夹具与冷恢复，仍要求 80 ms 等待余量至少 40 ms。
- 第三轮红队：已连接的作者工程路径只读可复制，遮蔽恢复可回焦，Tab 到选择目录，Esc 回到卷轴入口。隔离临时 .story 工程已在无窗口宿主通过前三轮回焦与释放检查，Python 标记校验 11 项通过。密集 W1 另一轮 16→17、热冷恢复也通过。
- 真实预览五轮均通过作者只读路径回焦与同等待退出。现代入口恢复已保存的受支持窗口高度，按当前宽高比向上取整，尊重显式尺寸、无窗口、全屏和移动设备。锁定宿主构建通过，前端 30 组全过。Windows 待验多屏切换、边框与 DPI 冷启动。
- 地图在同决策的日志追赶阶段保留原面板，显示投影仅复用同一帧，释放必重算。宿主构建和 5 组专项通过，密集地图 15→16、热恢复和跨进程冷恢复通过。
- W1 标准 9→10、缓冲 10→11 均通过热冷恢复。新增 Godot 音频输出会话选择，目标按名称确认，热插拔后重核来源与目标，拒绝静默重置。Dummy 混音与设置专项、宿主构建通过，物理切换、热插拔及真实扬声器延迟留 Windows 验证。
- 无窗口组件测试发现 Linux 字符画 14 行时内容高 375 px 超出 369 px。按等宽字体真实行高选择字号，消除行间空隙。244–400 px 四种宽度、12–17 行共 24 组无重叠无滚动条，边界检查无引擎变量和 RNG 引用。后续浮窗首帧断言待排查。
- 浮窗首帧失败已定位为组件探针未提供安全区。补测获准前已解码仍不可见且静音，获准后可见并恢复音量。窗口 10 次切换、字符画滚动缩放、老板键 10 轮均过，未放宽生产路径。
- 现代标题的跳过只终止影片并保留原等待，修正过期的淡出断言。两次跳过只发一次事件，不自动提交，点选仍为 revision 9、值 710。无窗口完整组件 ERATW_FRONTEND:PASS，另跑过慢启动缺片、坏片、正常片三组。
- 第四轮红队修复设备拒切。切换和回滚期间独立保护静音，回滚失败保留静音，确认实际设备后才解除。假驱动测拒切和拔出，Godot Dummy 真实混音切换保护 -200 dB，手动、失焦和老板键静音仍有效。锁定宿主构建通过，物理缓冲尾音待验。
- Linux 有 /usr/bin/python3 时使用隔离监护进程，以宿主管道 EOF 和进程退出触发组清理，保留实际解码 PID 和退出码。无此路径时使用 setsid 或进程树主动清理，不保证异常断电式退出。自有进程骤停、组长先退、管道与参数专项连过 8 轮，前端 30 组全过。Win32 仍走 JobObject，待实机验收。
- 作者服务退出处理覆盖阻塞的只读请求，强制退树时不在 Godot 主线程等待。隔离测试让服务拒读 2 MiB 请求并确认退出，已接收的写入延迟超过 2 秒仍能返回原回执。已确认保存不强杀，服务永久卡死时仍可能等待。组件及前端构建零警告。
- 监护进程在派生解码器之前先独立建组，避免宿主整组终止时丢失清理者。三方进程组身份断言、宿主骤停与组长先退专项连续 8 轮通过，未向工作区进程组发送信号。
- 七条 CI 宿主路径在导入或启动前统一验入口。只接受锁定上游的两个无界面自启动服务，拒绝二进制覆盖、外置配置、脚本重映射及非标准工作台场景。真实合成目录预检通过，Python 56 项及 126 个子测试通过，现有 anyio 弃用警告一条。
