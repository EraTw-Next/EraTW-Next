# 从 4.981 原件到 W5 验收

下列 Bash 命令在仓库根目录执行，使用 Python 3.11 或更高版本。把示例绝对路径换成本机路径。每次出候选都用仓库外的新 `PA_OUT`，与只读输入和 rev23 的父目录分开。保留历史版本、冻结输入和失败诊断。命令按阶段执行，失败时停止该阶段。

## 一、W1 来源账

- `PA_SOURCE` 指向完整的 4.981-261127 原件，含 `ERB/`、`CSV/` 及其登记的别名表、翻译资源、字符画原件和 `bad/bad_apple1.txt` 到 `bad/bad_apple6572.txt`。RC 还使用原版 `resources.pak` 和原有 `sound/`、`font/`。
- `INPUT_ROOT` 直接放置 `rev23.files.csv`、`02-routing-354.csv`、`04-files-180.csv`、`04-functions-2595.csv`、`04-unit-candidates.csv`、`04-extra-109.csv` 和 `04-events-123.csv`。保持[冻结字节和行数](00-CONTRACTS-AND-RULES.md)。D6 生效投影只在内存生成。
- 重建 W1 时，`REV23_BASELINE` 指向原审计基线目录，含 `native.json`、`native.0.json`、`native.1.json`、`receipt.json`、`link.json` 和 `coverage.csv`。已有同一输入的可信 W1 时，可直接复用 `$PA_OUT/W1/sources.csv`、`missing.csv` 并跳过追溯命令。W3 重核原件、区间、归属和两账一致性。

```bash
set -euo pipefail
export PA_SOURCE=/data/eraTW4.981-261127-SHISHASOSEI-ref
export INPUT_ROOT=/data/ERATW-NEXT-inputs/phase-a
export REV23_BASELINE=/data/history/bulk/rev23
export PA_OUT=/work/alpha/candidate-001
mkdir -p "$PA_OUT"
python3 -B -X utf8 -m tools.n01.trace_sources \
  --inputs "$INPUT_ROOT" --source "$PA_SOURCE" \
  --baseline "$REV23_BASELINE" --out "$PA_OUT/W1"
```

`OPEN` 需要裁定。历史 `MISSING` 单独记账，只有最终包原作者、原区间和可执行证据能清项。冻结特殊玩法只承认 D6 已裁定的来源保留。

## 二、W3 试排和 W4 正式编译候选

先按需试排。已知缺口可以留在隔离候选中。没有可执行的 `SYSTEM_TITLE` 或二进制复读失败时只保留诊断。`*.diagnostic.json` 和 `ISOLATED` 都不能交给 RC。

```bash
python3 -B -X utf8 -m tools.n01.pack "$PA_SOURCE" "$PA_OUT/W3/native.etw" \
  --native-rules --full
```

正式编译重新走同一条全量路径。`W4` 目录必须尚不存在。若还有必须部署的脚本 ZIP，在这条编译命令后逐项追加 `--script-resource /绝对路径/文件.zip`。F002 和 Bad Apple 由编译器从原件生成。禁止手改报告、覆盖已有版本或将隔离包改名晋级。

```bash
export PACK="$PA_OUT/W4/native.etw"
python3 -B -X utf8 -m tools.n01.pack "$PA_SOURCE" "$PACK" \
  --native-rules --full --formal
sha256sum "$PACK" | tee "$PA_OUT/native.etw.sha256"
export PA_PACKAGE_SHA256="$(cut -d' ' -f1 "$PA_OUT/native.etw.sha256")"
python3 -B -X utf8 -m tools.n01.scan_routes --package "$PACK" \
  --source "$PA_SOURCE" --sources "$PA_OUT/W1/sources.csv" \
  --inputs "$INPUT_ROOT" > "$PA_OUT/w4-routes.json"
```

在可信构建机上独立记录并保管 `native.etw.sha256`，后续复验沿用这份摘要。主包、`native.etw.f002`、`native.identity`、`text/` 与 `native.etw.report.json` 复读一致后整目录提交。正式编译要求语法、守恒和链接通过，未解操作、编译缺口及待接路由为零。W4 检查 2,595 个区间、74 个 Tier 1 的已编码调用或路由、49 个 Tier 2 的冻结来源、204 个有效槽及 35 个带参根。静态闭合不证明玩家实际触发。

`fileBytes` 为核心、兼容、文本、索引和元数据五项之和。`pendingRouteRawBudget` 只计尚缺的唯一键、增页和新增符号，受影响共享页的重压缩余量单列。缺少正文、行为、验证或旁文件证据时，保留 `unknownIncrement`，无完整上界。闭合后 `totalUpperBound` 覆盖主包和未编码增量，`scriptUpperBound` 再加实际 `requiredSidecarBytes`。`headroomBytes` 按 171,000,000 十进制字节扣减。超限拒绝，未知不通过。

## 三、组装并复验同平台 RC

`PA_RUNTIME` 是已有的独立预构建目录。`host/` 含现代工程、导入资源、`.godot/mono/temp/bin/Debug/` 和 `Next/media/yuan/` 下唯一模型、tokenizer、清单与许可证。`engine/` 含 Godot 4.7 Mono 和 `GodotSharp/`。`runtime/` 含 `dotnet/` 下 .NET 9、`python/bin/python3` 或 `python/python.exe`、视频所需的 `ffmpeg/` 下 ffmpeg 和 ffprobe。可选媒体放在 `media/`。Linux x64、Linux ARM64、Windows x64 分别使用对应的 Godot 和 RID 原生库，每个平台单独组装。`PA_NEXT` 选同一次构建的开发宿主，须在 RC 目录外。

```bash
export PA_RUNTIME=/build/linux-x64
export PA_NEXT="$PA_RUNTIME/host"
export GODOT_BIN="$PA_RUNTIME/engine/Godot_v4.7-stable_mono_linux.x86_64"
export PA_GAME="$PA_OUT/game"
export PA_BUNDLE="$PA_OUT/release-candidate"
python3 -B -X utf8 -c 'from pathlib import Path
import sys
from tools.signoff.package_rc import prepare_game
prepare_game(Path(sys.argv[1]), None, Path(sys.argv[2]))' "$PA_SOURCE" "$PA_GAME"
sha256sum -c "$PA_OUT/native.etw.sha256"
python3 -B -X utf8 -m tools.signoff.package_rc --build "$PA_RUNTIME" \
  --pack "$PACK" --expected-sha256 "$PA_PACKAGE_SHA256" \
  --source "$PA_SOURCE" --game "$PA_GAME" --out "$PA_BUNDLE"
python3 -B -X utf8 -m tools.signoff.package_rc --verify "$PA_BUNDLE" \
  --expected-sha256 "$PA_PACKAGE_SHA256"
"$PA_BUNDLE/Play" --check
```

`PA_GAME` 仅含 `CSV/`。已有同源、经核对的目录可跳过 `prepare_game`。Linux ARM64 的引擎文件名为 `Godot_v4.7-stable_mono_linux.arm64`。Windows x64 为 `Godot_v4.7-stable_mono_win64.exe`，预检用 `Play.cmd --check`，可用 `(Get-FileHash -Algorithm SHA256 $env:PACK).Hash.ToLowerInvariant()` 独立取摘要。`RELEASE_MANIFEST.json` 记录每个文件及脚本、媒体、运行库分层。原版媒体、音频和 Yuan 不抵扣脚本余量。`--external-runtime` 只用于外部运行库模式。预检不启动 Godot。

## 四、W5 真机签收

配置已授权的本机入口和真实输入。`PA_REF`、`PA_REV23` 为受控 .py 或 .exe 启动器，可另设同名加 `_SHA256` 的独立摘要。脚本启动参考端时 `PA_REF_IMAGE` 指向实际引擎。`PA_STORY_OFFSET` 取 U70728 原 CP932 稿中已核对的 ASCII A 字节位置，按零起算。`PA_PRESET` 为合法初始存档。

```bash
export PA_REF=/authorized/ref.py
export PA_REV23=/authorized/rev23.py
export PA_REF_IMAGE=/authorized/ref-engine
export PA_REF_DRIVER=/authorized/ref-driver.py
export PA_NEXT_DRIVER=/authorized/next-driver.py
export PA_STORY=/data/author/U70728.story
export PA_PRESET=/data/saves/initial.sav
export PA_STORY_OFFSET="$U70728_VERIFIED_BYTE_OFFSET"
python3 -B -X utf8 -m tools.signoff.run_phase_a_signoff \
  --package "$PACK" --expected-sha256 "$PA_PACKAGE_SHA256" --dry-run || test "$?" -eq 2
```

`--dry-run` 只核命令顺序，五项实测仍为 `UNVERIFIED`。正式执行前接好现有 W3 冷启动观察端和 W5 双进程驱动。观察端从标准错误实时读 `REQUEST`，按 `tools/benchmark_kojo.py` 的协议写入独立 `ready.json` 和 `observation.json`，提供两入口冷页和五个坏包的导入证据。若这些导入证据由授权探针提供，设 `PA_LOADER_PROBE` 为其绝对路径。探针不代替性能采样。

```bash
python3 -B -X utf8 -m tools.signoff.run_phase_a_signoff \
  --package "$PACK" --expected-sha256 "$PA_PACKAGE_SHA256" \
  --source "$PA_SOURCE" --inputs "$INPUT_ROOT" \
  --sources "$PA_OUT/W1/sources.csv" --out "$PA_OUT"
```

按同一摘要进行资源预算、双入口 baseline、原件与路由复核、final 八窗和两种子 4981 / 261127 的实时对照。输出在 `W3/`、`W5/final/`、`W5/live-*/`、`signoff.json` 和 `signoff.md`。只有总验收退出 0 且全部通过才算签收。退出 1 为明确失败，2 为证据不足。上述步骤均不对外发布。
