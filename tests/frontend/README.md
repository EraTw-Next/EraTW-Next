# 前端回归检查

需要项目指定的 .NET SDK、.NET 8 运行时、Godot 4.7 Mono 和带 ffprobe 的 FFmpeg。测试在 Windows 上用 FFmpeg 9.0.1，动画 WebP 需要 webp_anim 解复用器。可设置 ERATW_FFMPEG_DIR 指向本地 bin 目录，未设置时查找应用目录下的 ffmpeg、PATH 和 WinGet 的 Gyan.FFmpeg 安装目录。

从仓库根运行，GODOT_BIN 指向 Mono 控制台可执行文件。每次使用新建的临时夹具目录。dotnet test 直接执行断言程序，进程异常会令测试失败。

```powershell
dotnet test tests/frontend -c Release
$clips = Join-Path $env:TEMP ("eratw-fixtures-" + [Guid]::NewGuid())
dotnet tests/frontend/bin/Release/net8.0/FrontendChecks.dll --fixtures $clips
dotnet build tests/frontend-godot
& $env:GODOT_BIN --headless --audio-driver Dummy --path tests/frontend-godot -- "--media-root=$clips" --slow-boot
# 可选实渲。仅在有图形设备时使用，在新目录保存原始截图
& $env:GODOT_BIN --audio-driver Dummy --path tests/frontend-godot -- "--media-root=$clips" --slow-boot "--capture-dir=$clips/screens"
# $hostProject 是已构建并导入的隔离 Gemuera 宿主
python -B -X utf8 tests/frontend/host_probe.py $hostProject $clips
# 可选，在真实渲染窗口检查缩放、停靠、鼠标命中，输出原尺寸 PNG
python -B -X utf8 tests/frontend/host_probe.py $hostProject $clips --capture-dir "$clips/display"
# 仅 Windows，需 pywin32。单独创建测试桌面，使用 Dummy 驱动
python -B -X utf8 tests/frontend/focus_windows.py --evidence-dir "$clips/focus"
```

期望输出 `ERATW_FRONTEND:PASS`。托管分配量按预热后当前线程的 GC 字节增量计算，包含实际纹理更新，不统计引擎内部原生像素拷贝。宿主端另按 `tools/ci/native.py` 在合成后的隔离宿主上复测。测试素材由本机 FFmpeg 生成，不需要游戏资源或联网。

`--slow-boot` 对缺失、损坏、有效片头各保留 5 秒加载阶段。Dummy 驱动下用 AudioEffectCapture 测 660 Hz 音轨跨标题的连续性。图形模式额外用纯白和纯黑视频量测菜单的实际像素。宿主探针分别从工作台、默认入口、启动器背景进场，向原生自定义标题点击 710 和 711，检查回标题、加载、换代和清理。

- `ERATW_SELECTOR:PASS` 从带 200% 偏好的启动器开始，检查五次布局后点击临时目录项和 Start 按钮。探针使用临时目录，跳过上游最近使用目录的写入。`ERATW_SELECTOR_SCALE:PASS` 核对同一解码进程进入标题且恢复工作台缩放。目录页沿用启动器原有画布，文字下方有单独的暗色背景。

- `ERATW_TITLE_KEYS:PASS` 正反向各走 30 次 Tab，覆盖方向键、设置抽屉和被遮住的后层提交。跨进程的 `ERATW_COLD_PROFILE:PASS` 比较两次启动的完整显示偏好和阅读排版。
- `ERATW_TIMED_MEDIA:PASS` 在同一条动画的 20 次短等待间检查单一代次、帧号与进程。下一条不同指令要清空旧流。
- `MediaStreamChecks` 还覆盖声明了音轨却没有可解码音频包的 WebM。首帧交付前视频就绪、PCM 连续缺失 500 毫秒时只允许重试一次纯视频。播放设备暂停消费不会触发重试。
- `DisplayAspectChecks` 核对 2∶1 非方形像素与四种转角的首尾颜色。`AudioTailChecks` 检查 1 秒图像、18 秒声音的 MP4 与 WebM。第 1.5 至 17 秒须保持白色末帧，下一轮按原音频时钟重现黑帧，单帧封面始终为白色。Windows 下仅本组临时将测试进程及其子进程限制在一个逻辑处理器，复现双管道阻塞，结束时还原。`FrameQueueChecks` 覆盖解码迟到与上传中缓冲区的独占。
- `ERATW_STACK:PASS` 在 244、300、360、400 像素宽的空间放置真实双窗，检查停靠方向、交叠和 12–17 行等宽拉丁字母文本的滚动条。其他字体、宽字符和更高内容允许正常滚动。
- `ERATW_BOUNDARY:PASS` 校验独立探针 DLL 和运行中模块的版本 ID 一致，在引用表排除游戏程序集和常见 RNG 调用，用真实 GIF 走 40 次别名和显隐，检查设置事件、夹具目录与换代清理。这项检查覆盖独立前端组件，宿主薄挂点另由原生等待与回执测试覆盖。
- `ERATW_TYPE_DIALOG:PASS` 在 640×360 打开 36 组排版设置并交替点击应用、取消，检查按钮全部可见。搜索结果页也可用 Ctrl+滚轮，保留命中顺序和草稿。
- `ERATW_STACK:PASS` 检查 Esc 先退出搜索、再退出历史。用 F2 从回顾切换设置，退出后返回最初的输入框。编辑中用 Ctrl+F2 和 Ctrl+老板键，裸 F2、F11 和老板键不执行全局操作。恢复需松开修饰键，再单独按一次老板键。
- `ERATW_LIVE_REBIND:PASS` 检查按住旧键改绑后的 20 次首次切换，含新旧键同时按下和手动静音。`ERATW_INTERRUPTED:PASS` 覆盖 90 次按住选项跨设置、隐私和待机幕释放，核对焦点、回执、草稿及按压状态。
- `ERATW_DENSE_HITS:PASS` 在普通窗口和 640×360 的 18、30、36 号字体下正反向预览、按下并拖出取消共 240 次。实渲另外增加两组各 60 次，共 360 次。再用 27 跨页预览。
- `ERATW_CHOICE_FOCUS:PASS` 覆盖 Tab、Shift+Tab、直接转移焦点与滚动后确认。两种尺寸下各 10 次，选项在屏幕外时先定位，按下和松开之间滚出视口也不得提交。W1 存取、移动和无地图回退测试先等待焦点行进入视口，再确认并核对原生回执。
- `ERATW_KEY_RELEASE:PASS` 检查数字、方向键、Ctrl 在主窗按下、子窗释放，回到正文后首次操作均有效。`ERATW_DRAWER_PRESS:PASS` 以纯色幕中断 30 次滑块及 20 次开关操作，检查绘制、实际值和重读的偏好。
- `ERATW_TOGGLE_DRAG:PASS` 按住自动静音和纯色幕开关，向左拖出 120 像素，依次跨过隐私切换或失焦通知。移回松手不能更改磁盘和下一次隐私操作。另有 20 次不中断对照。`ERATW_CHILD_TOGGLE:PASS` 在独立原生子窗内从未聚焦状态直接按下，检查 20 次中断和 10 次正常释放。

- `ERATW_CHOICE_EDGES:PASS` 和 `ERATW_TITLE_CLIP:PASS` 校验仅露 1–6 像素的普通选项、滚出视野的标题项，以及按住后滚走的情形。首次确认只把该项移入可读区，再次确认才提交。超长选项可以翻页，`ERATW_CHOICE_WRAP:PASS` 使用标点、中日文和拉丁字母检查实际排版高度和末行，`ERATW_CHOICE_REFLOW:PASS` 复查字号变化后的焦点。
- `ERATW_PRIVATE_BOARD:PASS` 在 CBG 原生图像输入板按住键后切换隐私，普通隐藏和纯色幕各 10 次。图形模式还比较图像内的亮度取样。`ERATW_TYPE_DIALOG:PASS` 用应用和取消两个按钮、鼠标和空格键交叉测试 40 次幕内松手。
- `LoopSyncChecks` 用 0.2、1、4、8 秒的 MP4 和 WebM 连续比对 60 秒解码内容的闪光、音量标记和静音间隔。时钟由 PCM 消费端推进，测量不含声卡延迟。起点、时长和帧数对齐且不超过 4 秒的 AAC 或 Opus 可在同一进程内重用最多 192000 帧双声道浮点采样，其余流沿原始时间戳重采样。`AudioGapChecks` 另检查有意保留的 15 秒音轨间隙和恢复后的画面进度。
- `AudioDamageChecks` 只破坏临时 MP4 里的 AAC 包，分别覆盖剩下有效开头和全部音频损坏的情形。有效开头每轮只出现一次，其余区间静音。`AudioClockChecks` 模拟 44.1 kHz 的 4096 帧混音块、48 kHz 媒体、三种输出延迟和暂停。播放时在已经消费的 PCM 范围内估计混音进度，避免把整块样本一次性计成已经播放。

- `AnimationTimingChecks` 用透明的五色小图检查 GIF、APNG 和 WebP。源帧分别持续 120、280、320、80、200 ms。在无声媒体的虚拟时钟下逐帧比对 60 轮的颜色、透明度和解码进程，预热后不增加当前线程托管分配。
- `ERATW_READING_INTERRUPTS:PASS` 覆盖拖选、已有选区、滚动、隐私、失焦与抽屉等 12 种情况。`ERATW_READING_ADVANCE:PASS` 让同一次左键按下和释放跨过主键盘或小键盘 Enter，分别检查 10 次原生回执，另有两次正常点击。鼠标停在正文时，松开也要交给富文本控件结束选择。`ERATW_RELOCK:PASS` 检查窗口放大后继续下滚、End、Page Down、下方向键能恢复跟随。
- `ERATW_DRAWER_VISIBILITY:PASS` 验证设置控件滚走后首次按键只负责定位，重复事件及松键不写盘。再次明确操作才改变偏好。另检查仅露出 4 像素的控件、三种确认键与待机幕。
- `ERATW_CHOICE_PAGE_BURST:PASS` 在长项上下两端同帧连按、重复和换向，不移到相邻项。`ERATW_READING_HEIGHT:PASS` 逐组检查 17 种窗口与字号，覆盖 919 到 920 像素切换、末行、回底提示及输入边界。对齐 36 号字的旧行，分别核对普通回底提示和 100 条新消息。图形模式输出 17 张 `threshold-*.png` 和 12 张 `return-*.png`。

## 阅读与回顾

在可见正文或历史上用 Ctrl+滚轮缩放，排版对话框调整行距、边距和主题。正文向上滚动会暂停跟随，点击“叙事记录”标题行右侧的新消息提示或自行滚到底部即可恢复。打开历史后按 Ctrl+F 搜索，Enter 与 Shift+Enter 逐条移动，“复制此行”仅写入该条的可见文字。清空搜索框可回到原页。

`ERATW_READING:PASS` 检查相同文字的不同记录、上滚后追加 100 行、旧行淘汰、重挂阅读栏与胶囊点击。`ERATW_TYPE:PASS` 和 `ERATW_BACKLOG:PASS` 由真实宿主送入 500 行中日文及重复命中，校验排版、文字对比度、输入草稿与等待点。自动化复制只写入内存接收器。`ERATW_AUDIO_RETIRE:PASS` 检查最后一块 PCM 的所有权以及混音结束后的释放。

玩家回顾只收录同一分支已经完成的剧情。若无此类记录且普通阅读区正在展示可搜索的正文，改为提供明确标注的“仅查找当前正文”，范围与屏幕最近 200 条一致。不会自动切到技术日志。Tab 到匹配正文后，方向键、PageUp、PageDown、Home、End 均可翻读。`ERATW_PAGE_SEARCH:PASS` 和 `ERATW_LONG_MATCH:PASS` 检查空回顾与长结果，另有 W1 的真实玩家回顾及书签往返检查。

原生画布仍按原来的 UTF-16 单元推进。跨两个单元的字符在首格整字绘制，尾格留位，孤立代理项显示替代符。`GridGlyphChecks` 检查字形、缓存碰撞和重复绘制的托管分配。

## 键鼠与隐私

- 阅读区按住 Ctrl 或正文右键 180 毫秒可加快已交付的文字显示。松开、离开应用或遇到新的输入请求即停止。复制、缩放、编辑框、原生图形输入和弹窗保留自己的操作。
- 普通行动列表支持数字、退格、方向键预览，Esc 清空，Enter 确认。1、10、11 分别匹配完整的原始选项值。原生画布上的选项沿用原控件。F11 或 Alt+Enter 切换全屏。
- F10 临时隐藏菜单与浮窗、锁住操作并静音，再次按键恢复。可在 next-frontend.json 设置 PrivacyKey 为 6–10 或 12，对应功能键，PrivacyCurtain 设为 true 时整窗盖上纯色幕。只控制本游戏的显示和声音。两扇浮窗可分别拖动和停靠，空间不足时优先保留交互区。
- 宿主探针在 23 个连续 WAIT 中检查 20 次长按和 22 次推进，另查含图片的原生菜单、纯文本 30 项跨页选择和重绑 F8 后的纯色幕。纯文本列表不输出图片，测试通过窗口 API 在当前代次播放真实 GIF，并向 CharacterArtPopup 发送中性字符画。图形模式下另检查子窗口遮罩像素与 12 次全屏切换。

## 声音与显示

- 点“设置”或按 F2，左右键调音量，Tab 在抽屉内循环，Esc 或 F2 收起。主音量相对于宿主入场音量生效。背景轨控制舞台、配乐和环境声，媒体轨控制片头和场景浮窗。常规调节有约 120 毫秒过渡，老板键和失焦静音立即生效。旧绘卷的音量会在首次使用时沿用。
- 界面默认跟随显示器 DPI，也可选 100%、125%、150%、175% 或 200%。窄屏优先保留输入和滚动空间，停靠偏好会在放大后恢复。原生全画布与固定画布保留原坐标系。缩放、音量、失焦静音和老板键写入独立的 `next-frontend.json`。
- `ERATW_MIXER:PASS` 用两个已知频率测试分轨、淡变、静音和既有总线还原。`ERATW_HOST_PCM` 验证原生 PLAYBGM 加载临时生成的 440 Hz AudioStreamWAV 资源（.tres），与 660 Hz 片头同步采样。没有覆盖宿主不支持的外置裸 WAV。`ERATW_FOCUS:PASS` 通过真实 HWND 切换检查失焦和回焦，不发系统快捷键，不测试物理扬声器。
- `ERATW_FOCUS_PERIOD:PASS` 先比较相隔整秒的两段 PCM。每次聚焦后同时校验采样峰值、均方根、实际音量和静音后的总线峰值。测试 WAV 在循环终点重复首样本，让跨过终点的混音块保持连续。
- `ERATW_DRAWER:PASS` 检查 5 次打开、焦点循环、草稿、音量落盘和同一等待。`ERATW_DISPLAY:PASS` 使用 1080p、1440p 两档缩放和 4K 共四组帧缓冲，保存原图、字形局部与三种主题的黑白背景对照。每组在指定尺寸与 640×360 之间往返 3 次。手工核对图像时检查笔画、按钮边界、首末行与遮挡。

## 本地素材

把自备片头放在 `user://media/bad_apple.mp4` 或宿主的 `res://assets/boot/bad_apple.mp4`，也可使用 WebM、GIF、WebP、APNG。独立启动器可能为每次启动分配临时 user://，这时推荐把 `ERATW_BOOT_MEDIA` 设为本地绝对文件名，或在偏好目录的 `next-frontend.json` 填 `BootVideo`。H 切换加载提示，Esc 跳过。默认背景由程序绘制，未附带视频。

启动时在后台构建本地索引。扫描完成时只对当前正在显示的场景重新匹配，退出会取消扫描。`ERATW_INDEX:PASS` 包含人为延迟、24 帧更新、读档和取消后的迟到结果检查。原绘卷的 `--next-media` 参数仍需完整绘卷目录结构，单独提供场景动图时请用 `ERATW_SCENE_MEDIA`。

蛇版窗口素材目录为 `user://media/snake`，可用 `ERATW_SCENE_MEDIA` 指向本地外置目录。按实际呈现的精灵键提供同名文件，例如 `NEXT_STATIC.gif`。测试不写游戏包或存档。

Windows 解码器通过创建时的 Job 属性绑定进程树，依赖 Windows 10 或更高版本。其他平台显式释放时按进程树清理。WebP 的有限循环通过只读 [ANIM 头](https://developers.google.com/speed/webp/docs/riff_container#animation) 和 [FFmpeg 虚拟文件协议](https://ffmpeg.org/ffmpeg-protocols.html#subfile) 处理。
