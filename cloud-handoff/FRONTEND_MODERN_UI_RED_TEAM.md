# 现代前端红队复核记录

适用 PR #266，约束见 [ADR 001](../docs/adr/001-modern-ui-only.md)。按玩家误操作、键盘可达性、宿主授权三个角度复核。所有入口必须留在现代壳内。命令只能复用宿主当前 WaitKey，界面不得试写变量或消耗 RNG。

## 可复现的失败与验收条件

| 路径 | 对抗操作 | 判定与证据 |
| --- | --- | --- |
| 限时输入 | 让旧帧跨过 80 ms 再发布，或使无符号时钟回绕 | 不得用渲染时刻给过期输入续期。查 TimedInputChecks 和 W1 的 TIMED_FIXTURE，见 0f99ba8、3f8d8f2 |
| 三级菜单 | 连续同值选择，过滤后回车，输入 1001 查目标再 Esc | 查找只定位，回退恢复入口焦点，当前等待和回执都不变。见 311fb7a、d2cda8b |
| 浮层 | 按下后切隐私，再恢复并释放，或在文件选择器中切出 | 不穿透提交，不露出文件选择器，保留草稿。见 3c99dcf、29c9343 |
| 地图 | 密集点拖动后折返，缓冲人物输出后重绘，旧决定跨进程恢复 | 区分导航和提交，拒绝旧决定，保留可见焦点。检查 COLD_RESTORE 的 sameSaveBytes 和 oldDecisionRefused。见 c9a0d03、b5abf34 |
| 设置 | 复用旧确认，拒写偏好，音频设备或帧率切换失败 | 旧确认无效，按宿主回读显示，拒写后可以重试。见 f6326c7、18b4e8e |
| 作者 | 首稿损坏、切换失败、取消连接后迟到回复 | 允许另选文件，保留原稿及撤销栈，迟到回复不覆盖新连接。见 b0aa0e5、e44c593 |
| 启动与媒体 | 替换主循环、翻译重映射、缺片头或解码器 | 配置不可信则在启动前拒绝，媒体不可用则保留现代界面与可操作提示。见 948979a、688f552 |

## 追加复核

- 输入与焦点。按住 Enter 后按 Esc 再松手，查找不提交、保留查询并回到入口。意图框中 Tab 两次后按 Enter 只查找，Esc 退回常用行动。常规、密集与缓冲 W1 均检查完整目录仍能定位 400、500、600、601。见 24c5cac。
- 地图。无坐标脚本的正负整数命令经文本见证后按原值提交。三次 80 ms 空路线刷新期间不弹只读层，上一条阅读回执不变。重名地点保留编号，禁止共用收藏。见 cd10304、075eb86、d017d48。
- 设置与作者。拒写后同值重试必须再落盘，检查两份配置。作者保存待回读时尝试关闭、隐藏和恢复，确认只写一次。见 e6abec3、6537385。
- 进程。Linux 解码器专项由测试宿主收养孤儿，分别验证监护进程退出、宿主退出及无 Python 时组长先退。关注 stderr 的 Linux setsid group handle，False 表示当前环境没有验证组长先退后的描述符清理。见 14ccb6f。

## 第三轮独立复核

| 复现 | 修复与证据 |
| --- | --- |
| 地图出发时绘卷仍显示上一轮限时请求，或按下后拖出再折返 | 9a947b4、95edeee、e4ab980。仅允许同一内容、载入、决策下的双序号前进。密集 W1 真实过期回执不移动，代理拒绝时留在原选择，打断及折返均不发命令。 |
| COM604 文本工具将「返回标题」当作普通地点指令 | 18effeb、f929e63。中立脚本只打印结果。Enter 打开确认，Esc 回到原按钮，再点击确认得到同一等待的 99。另测 COM400 后置编号、紧凑前缀及错号。 |
| 确认期间设置来源失效 | 6126753。四个现代入口通过，含标题键盘探针的入口使用临时禁用的按钮模拟失效。取消后回当前页签，Tab 留在设置，原生回执不变。实机仍需拔出正在选择的耳机。 |
| 手动切换至缺失或不可读的配乐，原曲被停且不能重试 | b56dc5c。固定画布探针使用真实已载入音轨，注入空结果和读取异常。原流、选项、路径保持一致，自动进入未知地点时清空旧曲。 |

## Linux 复验范围

7d12a27 的隔离宿主通过原生预览、三种 W1、30 组前端检查、慢启动组件和四入口媒体探针。e44c593 另跑作者组件及临时工程。04c04d5 的启动与脚本联合检查通过 64 项及 133 个子项。后续增量和复验范围按[接力清单](CLOUD_LINUX_CONTINUE_frontend-media-shell.md)逐项记录。

9d53455 清除自动启用的上游编辑器插件后，用重新合成的宿主跑过五次原生预览、三种 W1、30 组前端测试、慢启动组件、四入口媒体探针。5b1e34b 之后的启动联合检查通过 65 项和 135 个子项。离线发布检查使用隔离解释器和样包，未执行 Windows 引擎。

在仓库根执行，先按清单恢复 SDK 和构建依赖。HOST 指向已合成并构建的隔离现代宿主，CLIPS 指向仓外测试片段目录。设置 GODOT_BIN 和 ERATW_FFMPEG_DIR，使用支持动画 WebP 的 FFmpeg。各组串行执行以减少时序干扰。

```bash
export PYTHONPATH=".:tests"
python3 -B tools/ci/native.py "$HOST" --prepared-host
python3 -B tools/ci/world_movement.py "$HOST" --dense-atlas
python3 -B tools/ci/world_movement.py "$HOST" --buffered-person-output
python3 -B tools/ci/world_movement.py "$HOST"
dotnet build tests/frontend-godot/FrontendGodot.csproj -c Debug
"$GODOT_BIN" --headless --audio-driver Dummy --path tests/frontend-godot -- --media-root="$CLIPS" --slow-boot
python3 -B tests/frontend/host_probe.py "$HOST" "$CLIPS"
```

## 尚未覆盖

- Godot 4.7 Mono 在 Linux 无界面编辑器退出时报 `export/android/shutdown_adb_on_exit` 读取时 EditorSettings 未实例化。清除上游插件、单独使用 `--import`、延迟四帧退出均复现且退出码为 0。延迟四帧还会中断资源扫描，不能代替完整导入。保留原始日志，运行时探针单独验收。

- Headless 与 Dummy 只能验证事件、布局和播放状态。Windows 仍需验 GPU 截图、DPI、物理音频、JobObject 退出清理和发布包。
- Linux 缺 Python 监护时，宿主骤停仍无法保证清理。仅有 setsid 且不支持进程组 pidfd 信号时，组长先退仍可能留下子进程。确认写入时不强杀作者服务，若写入永久阻塞仍可能等待。
- 私有 PA_SOURCE 和 N01 真工程未签收。不得以合成样本替代原资源验收。
