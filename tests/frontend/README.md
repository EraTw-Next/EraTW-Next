# 前端回归检查

需要项目指定的 .NET SDK、.NET 8 运行时、Godot 4.7 Mono 和带 ffprobe 的 FFmpeg。测试在 Windows 上用 FFmpeg 9.0.1，动画 WebP 需要 webp_anim 解复用器。可设置 ERATW_FFMPEG_DIR 指向本地 bin 目录，未设置时查找应用目录下的 ffmpeg、PATH 和 WinGet 的 Gyan.FFmpeg 安装目录。

从仓库根运行，GODOT_BIN 指向 Mono 控制台可执行文件。每次使用新建的临时夹具目录。dotnet test 直接执行断言程序，进程异常会令测试失败。

```powershell
dotnet test tests/frontend -c Release
$clips = Join-Path $env:TEMP ("eratw-fixtures-" + [Guid]::NewGuid())
dotnet tests/frontend/bin/Release/net8.0/FrontendChecks.dll --fixtures $clips
dotnet build tests/frontend-godot
& $env:GODOT_BIN --headless --path tests/frontend-godot -- "--media-root=$clips"
# $hostProject 是已构建并导入的隔离 Gemuera 宿主
python -B -X utf8 tests/frontend/host_probe.py $hostProject $clips
```

期望输出 `ERATW_FRONTEND:PASS`。托管分配量按预热后当前线程的 GC 字节增量计算，包含实际纹理更新，不统计引擎内部原生像素拷贝。宿主端另按 `tools/ci/native.py` 在合成后的隔离宿主上复测。测试素材由本机 FFmpeg 生成，不需要游戏资源或联网。

Windows 解码器通过创建时的 Job 属性绑定进程树，依赖 Windows 10 或更高版本。其他平台显式释放时按进程树清理。WebP 的有限循环通过只读 [ANIM 头](https://developers.google.com/speed/webp/docs/riff_container#animation) 和 [FFmpeg 虚拟文件协议](https://ffmpeg.org/ffmpeg-protocols.html#subfile) 处理。
