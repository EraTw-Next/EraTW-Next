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

## 关机前增量
- `452cf8a` 与 `800f378` 完成绘卷主题直选。标题和游戏共用五套主题，纸色独立，分组、滑块和确认框已联动。
- Windows AMD 真机设置专项通过 5 种窗口 × 5 页，62 张实图，7489 个矩形、162551 对检查，重叠与裁切均为 0。
- `33fe397` 修正按下后右击、缩放、拖出再返回误提交，刷新抢焦及重绑后的 F10 编辑器失焦。查找仅取可见正文最近 200 行。
- 这批工作实际在 Windows 完成。组件构建 0 错误，前端 29 组、Python 40 项与 47 个子测试通过。尚待 Linux 复验。
- 真机只跑设置可用 `ERATW_UI_SCOPE=settings python3 tests/frontend/ui_probe.py .local/host .local/evidence/settings`，需 GODOT_BIN 和只读资源。

## Linux 先跑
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

## 云端编码顺序
1. 继续核对在游戏内快速换肤、标题重入、最大字号、小窗与目录弹窗。主题取自 `NextWorkbench.BetaTables.cs` 的 BetaThemes。
2. 继续查找与手势对抗，特别是答案按钮按下后拖出再移回和 80ms 重绘。保留真实 WaitKey 与不提交断言。
3. 将 `NextWorkbench.UiTests.cs`、`NextWorkbench.MapNavigationTests.cs`、`tests/frontend/host_probe.py` 的旧控件断言迁移到真实卷轴。
   继续验证键盘、Esc、编辑态、隐私键、当前页查找、翻页、限时输入和原值回执。禁止启动旧界面做测试。
4. W1 检查 `NextWorkbench.Movement.cs` 的 COM400 重绘退出地图、SKIP_MOVE、人物与场景提示、原生商店正文和冷恢复。
5. 整理隐藏旧工具栏依赖，确保探索路径不能使其可见。作者诊断与保存复用 `tools/authoring/workbench_bridge.py`。

## 回程 Windows 才能签收
- Win32 JobObject 子进程树、音频设备切换、DPI、真实 GPU、FFmpeg 与 FFprobe 退出清零。
- 只读挂载 PA_SOURCE。Bad Apple!! 为 6572 个文本帧加 MP3，外部视频优先。包内 GIF 与拼图动画分别取证。
- `tests/frontend/modern_routes.py`、`tests/frontend/ui_probe.py` 配合真实宿主重跑 720p、1080p、4K 和窗口缩放。
- 按截图、控件 Rect、命令回执与源码做 2–3 轮红队。收口要求 P0/P1、耦合违规、重叠和裁切全部为零。
