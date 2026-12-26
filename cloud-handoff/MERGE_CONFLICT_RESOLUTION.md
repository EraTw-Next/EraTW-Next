# 三 PR 合流决议：时钟权限测试、现代前端、Linux 性能签收

| 固定输入（以下为施工方案，本次没有合并产品分支） | 提交 / 边界 |
|---|---|
| M · #264 | `a1e5b19c54535e937a476237765fee27559375e7`（W3/W4 主线）；本文 M/R/F 行号均相对钉住的原文件。 |
| R · #265 | `ac2e0adbd4d7c141750d694fa8d41ed9ae8886e6`（RC，含三笔终验工具合入）；下文 S 是历史提交，**不是** `R` 或 `R^`。 |
| F · #266 | `42d5b87562fb32831d9f1b21ddbff7cf33e9ec02`（现代前端）。此处的两个 `Program.cs` 都是测试入口，不是玩家启动器。 |
| S · 仅排除重复改动 | `8763d2f83c62f609d10ac735208518425f3c2a1c`，父 `f392dfed899ea7ce57ceffd61d3a6a35b4aa2940`。S 的全部路径仅为下列 P、C；绝不丢弃 R 中 S 之后的 `4e7b8d8`、`4c4b1fc` 和 `ac2e0ad`。 |

| 文件与坐标 | 最终内容（按行保留，不使用整仓 ours/theirs） |
|---|---|
| P = `tests/kojo-core-tests/Program.cs`；M:209–218 / R:193–204 | Git 输出的冲突标记区 :209–219；唯一标记冲突是 `ExerciseOwner` 正反两端的 service-89 站点。用 **M 真实原件站点**，不用 R:193–194 手造的 `clock.erb`、假摘要和固定行。 |
| M:209–210 / R:193–194,197 | 首两行保留 `var site = CompatDispatch.NativeSites().Single(p => p.Operation == 89 && p.Site.Binding == grant.Id).Site;` 和 `var alias = site with { Route = site.Route with { EventKey = "clock" } };`。M `integrations/gemuera/N01Compat/CompatDispatch.cs:1956–1958` 钉住 BATTLE_ATK:86。 |
| M:211–212 / R:195–198 | 其后保留 `var item = new LegacyItem(89, new(3, 1), new(0), site);`、`var approve = CompatDispatch.Policy([new(site, 89), new(alias, 89)]);`；alias **明确列入**许可后再验证拒绝，不可把它从表删掉使负例失效。 |
| M:213–218 / R:199–204 | 两个正例 `Authorize(... "get-millisecond" ...)` 和 `approve(..., item)`；四个负例依次拒 `Site=alias`、`Line=3`、`Operation=56`、`Payload=new(1,9)`，同一 `"service widened"` 断言。R 的精确键语义完整保留。 |
| P 其他改动 | M:118–133 保留数组查询及 2,048 格私帧授权边界，:373–400、402–472 保留 LiveRandomRange/TimedInputModes，:480–493 保留 `--integer-packs` 探针，:500–501 仍执行两组测试。R 除 S 之外对 P、C 无其他变化；F 在自己的共同祖先上未改 P、C。不可按 R 整文件替换而回退 M 的测试。 |
| C = `tests/kojo-core-tests/KojoCoreTests.csproj` | M:21 / R:22 是同一 `<Compile Include="../../integrations/gemuera/KojoHost/PatternCache.cs" />`。留 M:21，删自动合流文件第 23 行的第二条；M:19–20 ReaderSources 四源及 M:22 长 Compile 不动，M:25–28 的 Reader 隔离不放宽。 |
| F · `tests/frontend/Program.cs:7–44` | 前端检查为独立新增文件：保留 `--fixtures`、解码器测试进程与所有 `*Checks.Run` 的执行和失败出口。与 P 不同路径，**不择一覆盖**；保留 `tests/frontend/FrontendChecks.csproj:13–19` 和 `tests/frontend-godot/FrontendGodot.csproj`。 |
| F · 现代 UI 不变量 | `integrations/gemuera/NextWorkbench.cs:145–150` 无条件建现代画布；`ModernUI/Scroll/NextWorkbench.ScrollBinding.cs:50–60`（同目录根）将唯一 ScrollView 挂入 `_modernSlots.Play`；保留 `NextWorkbench.Startup.cs:31–38,54–64` 的错误壳/退出，不回退传统窗口。 |
| F · 不能“解冲突”绕过的验证 | `integrations/gemuera/ModernUI/Tests/NextWorkbench.EntryTests.cs:8–13,20–32` 禁止 EmueraContent、FirstWindow、NextNativeSurface；仍要求一个 ScrollView、非可视原生宿主、原始等待与选择未改。不以本次静态演练宣称实机 UI 通过。 |

### 可逐行执行（仅未来**获准**的干净临时集成分支；Bash）

```bash
set -eu
M=a1e5b19c54535e937a476237765fee27559375e7; R=ac2e0adbd4d7c141750d694fa8d41ed9ae8886e6; F=42d5b87562fb32831d9f1b21ddbff7cf33e9ec02
S=8763d2f83c62f609d10ac735208518425f3c2a1c
P=tests/kojo-core-tests/Program.cs; C=tests/kojo-core-tests/KojoCoreTests.csproj
git fetch origin
test "$(git rev-parse origin/codex/phase-a-local-only)" = "$M"
test "$(git rev-parse origin/feat/phase-a-rc-prep)" = "$R"
test "$(git rev-parse origin/feat/frontend-media-shell)" = "$F"
test -z "$(git status --porcelain)"
git switch -c integration/phase-a-reviewed-"$(git rev-parse --short "$R")" "$M"
git merge --no-ff --no-edit "$F"
if git merge --no-ff --no-commit "$R"; then exit 2; else test "$?" -eq 1; fi
test "$(git diff --name-only --diff-filter=U)" = "$P"
git restore --source="$M" --staged --worktree -- "$P" "$C"
test -z "$(git ls-files -u)"
test "$(git write-tree)" = dcd4c1cb330f95c4f8ac2613a3b733ae8ef45147
git commit -m 'merge: preserve pinned clock checks, modern frontend and all RC changes'
```

| 演练 / Linux 性能阻塞 | 裁决与最小修改（此文不改代码） |
|---|---|
| 全历史合并与按补丁跳过 S | 上述方案保留全部三 PR 的父历史，只舍弃 S 的重复**内容**。若采用补丁路线，在已合 M+F 的集成枝先 `git merge --no-ff --no-edit "$S^"`，再 `git cherry-pick --stdin < <(git rev-list --reverse --first-parent "$S..$R")`，按初始固定头实测两路线目标树均为 `dcd4c1cb330f95c4f8ac2613a3b733ae8ef45147`。不要只合 `S^` 后停手；三个新 RC 提交必须在最终树内。 |
| R · `tools/benchmark_kojo.py:264–269` | 配对开始前，开发端 `GODOT_BIN` SHA 与硬编码 Win64 文件相比。复用 `tools/signoff/package_rc.py:166–187` 的 engine_path / 候选引擎清单；实际执行须挑本机架构、要求可执行、限制于已核准 runtime/engine，校验候选收据与 SHA，保留宿主 DLL 双侧同摘要。跨平台**盘点**允许的 Win64 回退不等于 Linux 可启动。 |
| R · `tools/benchmark_kojo.py:294–301,173–175` | 参考端只接 .exe/.py。保留显式绝对 `PA_REF/PA_REV23`、非链接、可选 pin 双检；复用 `tools/signoff/probe_env.py:25–31` 的本地入口规则，执行时过滤异平台、POSIX 需可执行，允许明确指定的 ELF/脚本。Python 仍用当前解释器，原生用 argv 直启；不要 shell 拼接或改名伪装。 |
| R · 实际挂载启动器 | `tools/benchmark_kojo.py:313–320` 调的是仓内 `tools/run_mounted_trial.py`，不是 `Play.py --check`。该启动器 :289–301 的必需文件和 SHA 仍写死 Win64，:362–369 执行同一 exe；与前置比较共用同一平台选择、路径约束及收据。只动 benchmark 的预检无法修通 `cloud-handoff/CLOUD_RC_RUNBOOK.md:39` 所述的挂载轨。 |
| 不降低验收 | 保持 `benchmark_kojo.py:184–207,320–343,384–386,409–431` 的受控冷启动/同机时钟、两轨各五对、独立参考与耗时归因。缺正式包、可执行环境或有效观测仍为 `UNVERIFIED / 2`；按原规则判真失败为 1，不拿 Linux 夹具或 Windows 结果代验。 |
