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
```

期望输出 `ERATW_FRONTEND:PASS`。托管分配量按预热后当前线程的 GC 字节增量计算，包含实际纹理更新，不统计引擎内部原生像素拷贝。宿主端另按 `tools/ci/native.py` 在合成后的隔离宿主上复测。测试素材由本机 FFmpeg 生成，不需要游戏资源或联网。

`--slow-boot` 对缺失、损坏、有效片头各保留 5 秒加载阶段。Dummy 驱动下用 AudioEffectCapture 测 660 Hz 音轨跨标题的连续性。图形模式额外用纯白和纯黑视频量测菜单的实际像素。宿主探针分别从工作台、默认入口、启动器背景进场，向原生自定义标题点击 710 和 711，检查回标题、加载、换代和清理。

## 本地素材

把自备片头放在 `user://media/bad_apple.mp4` 或宿主的 `res://assets/boot/bad_apple.mp4`，也可使用 WebM、GIF、WebP、APNG。独立启动器可能为每次启动分配临时 user://，这时推荐把 `ERATW_BOOT_MEDIA` 设为本地绝对文件名，或在偏好目录的 `next-frontend.json` 填 `BootVideo`。H 切换加载提示，Esc 跳过。默认背景由程序绘制，未附带视频。

蛇版窗口素材目录为 `user://media/snake`，可用 `ERATW_SCENE_MEDIA` 指向本地外置目录。按实际呈现的精灵键提供同名文件，例如 `NEXT_STATIC.gif`。测试不写游戏包或存档。

Windows 解码器通过创建时的 Job 属性绑定进程树，依赖 Windows 10 或更高版本。其他平台显式释放时按进程树清理。WebP 的有限循环通过只读 [ANIM 头](https://developers.google.com/speed/webp/docs/riff_container#animation) 和 [FFmpeg 虚拟文件协议](https://ffmpeg.org/ffmpeg-protocols.html#subfile) 处理。
