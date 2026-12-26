| 云端 RC 手册 · Linux Bash，仓根执行 | 条件与口径 |
|---|---|
| **起跑线** | #264 交付正式 `native.etw`、相邻 `native.etw.report.json`、独立 SHA-256 和所需 sidecar；报告必须是 `bootable=true, publishable=true, titleBound=true` 且非 isolated。不要用 wave69 试排、微型夹具或把试排文件改名。命令据 #265 `8763d2f`；先按 `MERGE_READINESS.md` 接定候选，之后的头需复核参数。 |
| 云端媒体能提供什么 | `eratw-media-fastpath-20261227/mount/media` 是已组合的 actors/scenes/scroll/watch.json（1,276 文件，931,807,237 B）；`reference-media/raw` 是拆出的原图、音频和字体；`PA_SOURCE-media/sound` 是音频，不是游戏源码。**没有原版整容器 resources.pak**；十个外层 ZIP 是运输分片，不是游戏包。不从这些目录推断正式包或真机已就绪。 |
| 外部必需 | 全部变量使用绝对路径。真实 `PA_SOURCE` 必须是匹配这次发行的 4.981 原件（ERB、CSV、约定的 bad/sound/font）；`PA_GAME` 仅有 CSV/，和源 CSV 过滤 .als 后同一批。合法原始 `resources.pak` 必须另外提供；不得将 raw 重压、用空档或用运输 ZIP 冒充原版。 |
| Linux 自包含壳 | `PA_RUNTIME` 是已导入、已构建的匹配架构壳，不是仓库：engine/Godot 4.7 Mono、GodotSharp、host/.godot、runtime/python/bin/python3、runtime/dotnet（及含视频时可执行的 runtime/ffmpeg/ffmpeg、ffprobe）。不得拿 Windows 壳冒充原生 Linux。依据 `tools/signoff/package_rc.py:162–200,388–404`。 |
| 运行位置与权限 | 原件和媒体输入只读；输出、用户观测、临时媒体视图均在仓库外私有路径，输出和输入树互不包含。不要把源树/整包/媒体/摘要明细提交到 Git。下列命令留给真实输入到齐后执行；本次未打包、未启动游戏。 |

| 仅在云 scratch 已失效时恢复（不要重复搬运） | 命令 / 检查 |
|---|---|
| 下载既有私人资料空间文件夹 | 从“EraTW-Next 媒体资产 2026-12-27”将 117 段、10 个索引、manifest、join/restore 脚本放入同一仓外目录，将该目录的绝对路径设为 `LIB_STAGE`。将新的私有还原根设为 `MEDIA_ROOT`（目录名 `eratw-media-fastpath-20261227`）；原目录仍完好则直接使用。 |
| 按原片校验 | `python3 -B "$LIB_STAGE/EraTW-media-join-segments.py" "$LIB_STAGE" && python3 -B "$LIB_STAGE/EraTW-media-restore.py" --bundle "$LIB_STAGE" --verify`；必须 10 片齐全并通过，不能对未齐的片声称已恢复。 |
| 按挂载布局恢复 | `python3 -B "$LIB_STAGE/EraTW-media-restore.py" --bundle "$LIB_STAGE" --group reference-media-4981/composed-media-a11-5f03d1e8995b --out "$MEDIA_ROOT/mount/media"`；原始媒体另用 `--group reference-media-4981/raw --out "$MEDIA_ROOT/reference-media/raw"`，不要覆盖 PA_SOURCE。 |

| 一次配置：用实交付方给的值，在同一个 Bash 中设置并导出 | 必须是什么 |
|---|---|
| `PA_OUT`、`PACK`、`PA_PACKAGE_SHA256` | 仓外 W1/W3/W5 工作根；#264 正式 native.etw 的原位置（保留相邻报告及 F002）；独立发布收据给出的 **64 位小写十六进制**。不要对待验包现场取哈希当独立 pin。 |
| `PA_SOURCE`、`PA_GAME`、`PA_RUNTIME`、`MEDIA_ROOT`、`PAK` | 前述真实源根、CSV-only 根、预构建 Linux 壳和媒体恢复根；PAK 指向经独立身份核验的原始资源容器，通常 `$PA_SOURCE/resources.pak`。审计器在源根找 resources.pak 或 resources/，不是靠读取 PA_BUNDLE 推断源材料。 |
| `PA_REF`、`PA_REV23`、`PA_REF_DRIVER`、`PA_NEXT_DRIVER` | 两个真正隔离的参考程序、两侧已授权的 W5 观测驱动，能启动真实指定程序并按步骤产生记录。不是把启动码 0 当观测。W3 另须真实冷启动观察者响应每轮 REQUEST、ready.json、observation.json；可选 `PA_LOADER_PROBE` 供冷块及 5 坏包证据。参见 `tools/benchmark_kojo.py:8–17,173–207`。 |
| `PA_PRESET`、`PA_STORY`、`PA_STORY_OFFSET`、`INPUT_ROOT` | 有权限的起始存档、真实 CP932 .story、事先确认的单字节位置、W4 已核实的目录/输入清单；不可空造。另需 `$PA_OUT/W1/{sources,missing}.csv`。 |
| 默认安装位置和架构 | `export PA_BUNDLE="$PA_OUT/release-candidate-$PA_PACKAGE_SHA256" PA_NEXT="$PA_RUNTIME/host"; export GODOT_BIN="$(python3 -B -c 'import os; from pathlib import Path; from tools.signoff.package_rc import engine_path; print(engine_path(Path(os.environ["PA_RUNTIME"])))')"`；确认 GODOT_BIN 是本机匹配的可执行文件。PA_BUNDLE 初次必须不存在；已有同 SHA 的合格 RC 可跳过组装。 |
| 实际媒体视图 | `MEDIA_VIEW="$MEDIA_ROOT/mount/media"; SC=()`。如果这次正式发布分别交付了额外的已审核脚本文本 ZIP，对每个执行 `SC+=(--script-resource "$APPROVED_SCRIPT_ZIP")`；同一数组用于组装、签收。相邻 native.etw.f002 自动识别。`--media` 只接选定目录，不接整个归档根；sound/font 由 PA_SOURCE 选取。 |
| 实际视图缺项时 | 若该次交付要蛇版 GIF 或开场视频，检查 `$MEDIA_VIEW/snake`、`$MEDIA_VIEW/boot` 是否**有真实媒体**。缺件先选取有授权的对应原始布局，在仓外私有暂存组成完整 MEDIA_VIEW，不改只读原树。空目录、其他作者图片、静态流程返回 0 都不是实机视觉验收。 |

| 可复制的 Bash 步骤（先定义，再执行“一键”行） | 命令 |
|---|---|
| 01 必备变量存在，否则 UNVERIFIED/2 | `rc_vars() { local n; for n in PA_OUT PACK PA_PACKAGE_SHA256 PA_SOURCE PA_GAME PA_RUNTIME MEDIA_VIEW PAK PA_BUNDLE PA_NEXT GODOT_BIN PA_REF PA_REV23 PA_REF_DRIVER PA_NEXT_DRIVER PA_PRESET PA_STORY PA_STORY_OFFSET INPUT_ROOT; do if [[ -z ${!n:-} ]]; then printf 'UNVERIFIED: unset %s\n' "$n" >&2; return 2; fi; done; }` |
| 02 必备证据存在，否则 UNVERIFIED/2 | `rc_files() { local p; for p in "$PACK" "$PACK.report.json" "$PACK.f002" "$PAK" "$GODOT_BIN" "$PA_REF" "$PA_REV23" "$PA_REF_DRIVER" "$PA_NEXT_DRIVER" "$PA_STORY" "$PA_PRESET" "$PA_OUT/W1/sources.csv" "$PA_OUT/W1/missing.csv"; do if [[ ! -s "$p" ]]; then printf 'UNVERIFIED: missing %s\n' "$p" >&2; return 2; fi; done; for p in "$PA_SOURCE/ERB" "$PA_SOURCE/CSV" "$PA_GAME/CSV" "$MEDIA_VIEW"; do if [[ ! -d "$p" ]]; then printf 'UNVERIFIED: missing %s\n' "$p" >&2; return 2; fi; done; if [[ ! -e "$INPUT_ROOT" ]]; then printf 'UNVERIFIED: W4 input missing\n' >&2; return 2; fi; }` |
| 03 正式组装（默认自包含） | `rc_make() { python3 -B -m tools.signoff.package_rc --build "$PA_RUNTIME" --source "$PA_SOURCE" --game "$PA_GAME" --pack "$PACK" --expected-sha256 "$PA_PACKAGE_SHA256" --resources-pak "$PAK" --media "$MEDIA_VIEW" "${SC[@]}" --out "$PA_BUNDLE"; }` |
| 04 迁移后静态挂载检查 | `rc_check() { "$PA_BUNDLE/runtime/python/bin/python3" -I -B -X utf8 "$PA_BUNDLE/Play.py" --check; }`；预期说明 Godot 未启动。若复制到新路径，先更新 PA_BUNDLE 再调用。 |
| 05 同一候选全签收 | `rc_sign() { python3 -B -m tools.signoff.run_phase_a_signoff --package "$PACK" --expected-sha256 "$PA_PACKAGE_SHA256" --reference "$PA_REF" --rev23 "$PA_REV23" --bundle "$PA_BUNDLE" --game "$PA_GAME" --host "$PA_NEXT" --godot "$GODOT_BIN" --ref-driver "$PA_REF_DRIVER" --next-driver "$PA_NEXT_DRIVER" --preset "$PA_PRESET" --source "$PA_SOURCE" --sources "$PA_OUT/W1/sources.csv" --missing "$PA_OUT/W1/missing.csv" --inputs "$INPUT_ROOT" --story "$PA_STORY" --offset "$PA_STORY_OFFSET" "${SC[@]}" --out "$PA_OUT/W5/signoff"; }`；读正式 PACK 的收据、比对挂载副本，勿把 PACK 改指没有收据的安装副本。 |
| **一键（新目录）** | **`rc_vars && rc_files && rc_make && rc_check && rc_sign`**。沿用最后执行阶段的退出码。若已有验证过的同身份 RC，只执行 `rc_vars && rc_files && rc_check && rc_sign`；不要覆盖。 |
| 单测/预演不作签收 | `python3 -B -m tools.signoff.run_phase_a_signoff --dry-run --out "$PA_OUT/W5/dry-run"` 只验命令和状态优先级，预期退出 2；不得代替上行。轻开发 `--external-runtime` 不拷引擎和媒体、通过 PA_RUNTIME 定位外部依赖，不作自包含 RC。 |

| 读结果 | 判据 / 已知阻塞 |
|---|---|
| 171 MB 只看第一层 | `$PA_BUNDLE/RELEASE_MANIFEST.json` 的 `layers.script_payload` 含 native.etw、F002、脚本侧压缩文本（含源 bad/ 生成的字符帧）；≤171,000,000 B。runtime 含壳/CSV/启动器；media_assets 含原版 resources.pak、音轨、视频、GIF。后两层照实记字节和文件 SHA，不套脚本红线。 |
| 六门签收 | `$PA_OUT/W5/signoff/{signoff.json,signoff.md}`：同候选身份、脚本体积、加载/热路径、双轨性能、W4 路由、W5 对拍。0 仅全实证 PASS，1 有 FAIL，2 无 FAIL 但证据不全；命令组装 PASS 或 Play 预检不替代真机。 |
| **原生 Linux 当前不能宣称终绿** | #265 `tools/benchmark_kojo.py:264–268,295–301` 校验挂载引擎时仍读取 Win64 .exe 路径；参考启动器也只认 .exe/.py。在正确的纯 Linux bundle 上，配对性能样本因缺 Win64 路径而无法采集，完整正式签收不能给 PASS。不要复制/改名 Linux 二进制伪装 Windows；后续由另行获准的平台适配或匹配平台的真实观测闭环。 |
| 外部输入不齐 | 探测 `python3 -B -m tools.signoff.probe_env --source "$PA_SOURCE" --search-root "$PA_RUNTIME" --out "$PA_OUT/probe"`；读 `LOCAL_ENV_PROBE.json` 的 missing 并核对源身份、授权和观察者能力。#265 基线退出 0 只表示探测完成。此手册不要求重新构建、重打全包或发布原始媒体。 |
