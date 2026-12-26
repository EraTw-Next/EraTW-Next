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
1. 最新优先项为撤掉设置页固定青灰样式。复用 `integrations/gemuera/NextWorkbench.BetaTables.cs` 的五套 BetaThemes。
   在 `ModernUI/Components/Shell/PresentationDrawer*.cs`、`CommandSheet.cs` 统一面板、焦点、滑块、目录与确认框。
   在 `NextWorkbench.BackendMedia.cs` 解开标题页主题只读限制，同步绘卷主题与预览，保留独立纸色设置。换肤尚未实现。
2. `ModernUI/Scroll/NextWorkbench.ScrollReading.cs` 复测左键按下后右键、拖出再返回或缩放误提交，取消过期手势。
3. 将 `NextWorkbench.UiTests.cs`、`NextWorkbench.MapNavigationTests.cs`、`tests/frontend/host_probe.py` 的旧控件断言迁移到真实卷轴。
   继续验证键盘、Esc、编辑态、隐私键、当前页查找、翻页、限时输入和原值回执。禁止启动旧界面做测试。
4. W1 检查 `NextWorkbench.Movement.cs` 的 COM400 重绘退出地图、SKIP_MOVE、人物与场景提示、原生商店正文和冷恢复。
5. 整理隐藏旧工具栏依赖，确保探索路径不能使其可见。作者诊断与保存复用 `tools/authoring/workbench_bridge.py`。

## 回程 Windows 才能签收
- Win32 JobObject 子进程树、音频设备切换、DPI、真实 GPU、FFmpeg 与 FFprobe 退出清零。
- 只读挂载 PA_SOURCE。Bad Apple!! 为 6572 个文本帧加 MP3，外部视频优先。包内 GIF 与拼图动画分别取证。
- `tests/frontend/modern_routes.py`、`tests/frontend/ui_probe.py` 配合真实宿主重跑 720p、1080p、4K 和窗口缩放。
- 按截图、控件 Rect、命令回执与源码做 2–3 轮红队。收口要求 P0/P1、耦合违规、重叠和裁切全部为零。
