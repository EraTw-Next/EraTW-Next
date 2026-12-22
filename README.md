# EraTW-Next

**继承 EraTW 社区内容，用 Godot 建设现代沙盒 AVG，并让口上创作对人和 AI 都更友好。**

我们希望承接「画蛇又添足」生态，而不是让社区从零重写内容：保留 ERB／ERH／CSV 的兼容路径，提供现代地图、对话、立绘和演出，以及可独立使用的口上创作工具。

开发与验收从[原生行为与现代界面](docs/product/CLIENT.md#原生行为与现代界面)入手。强烈建议通过原生协议还原口上和补丁的动态表现，保留旧内容兼容能力，绝不追求源码等同。

## Windows x64 试玩版

**[下载 v0.2.0-rc.1 试玩候选包（约 1.19 GB）](https://github.com/EraTw-Next/EraTW-Next/releases/download/v0.2.0-rc.1/EraTW-Next-v0.2.0-candidate-c35bd7b-win-x64.zip)** · [更新说明与 SHA-256](https://github.com/EraTw-Next/EraTW-Next/releases/tag/v0.2.0-rc.1) · [旧版 Beta 1](https://github.com/EraTw-Next/EraTW-Next/releases/tag/v0.1.0-beta.1)

请在 Windows 10/11 x64 上完整解压到新的可写目录，双击 `EraTW-Next.exe`。不要单独移动 EXE 或覆盖旧目录。无需 Git、开发 SDK 或模型密钥。GitHub 的 Source code 压缩包不含试玩运行环境。升级前请分别备份 `n01-saves/` 和 `n01-checkpoints/`。

- **本版新增**：48 张可选背景、12 张地图、出行与跨区列表。绘卷沿用「阅读与外观」布局，从「更多设置」进入六页设置；有备份的手动存档可读取上一版。
- **验证范围**：构建提交 `c35bd7b` 的[原生集成已通过](https://github.com/EraTw-Next/EraTW-Next/actions/runs/50533232724)。ZIP 已核对运行入口、宿主、引擎、内容和美术清单，尚未在本机解压试玩。Beta 1 的首日路线实测不代表本版实测；音频输出、在线模型和跨版本读档仍待验证。

## 选包和找回原生存档

需要选包或恢复时，运行候选包内的 `runtime/tools/Start-MountedTrial.ps1`，选择解压好的试玩目录。源码模式使用 `tools/Start-MountedTrial.ps1`（需 Python 3.11+）。它不会替换已发布的 EXE。另选内容包时，只使用与当前宿主、引擎匹配的本机 `mount/` 数据；不运行内容包内的程序。请选择可信内容。

旧安装已有 `n01-saves/` 或 `n01-checkpoints/` 时默认继续原位使用。新安装默认用 `%LOCALAPPDATA%\EraTW-Next\player`。可指定独立的可写玩家目录；切换目录不迁移旧档，回到原目录即可找回。`--check` 可查看实际位置，并检查启动组件和本次会话副本所需的最低磁盘空间。勾选「保留历史」或使用 `--keep-history` 时，新版挂载宿主按内容版本把本局明文日志保存在玩家目录的 `history/` 下，可能包含私人输入，请勿分享。默认不额外保留。

异常退出或发布失败后，先关闭游戏，选同一内容和原数据目录，列出可恢复的原生槽。快照按最近的文件修改时间排列，区分中断、当前和历史；不要仅凭时间推断哪份已生效。**恢复只复制到全新目录，不替换当前档。** 断电可能留下未写完的文件，能列出不代表一定可以读回。原生槽与 H05 等待点是两套档案；这里不导出 H05、设置、私聊或历史。请保留旧目录，直到在新目录确认能读档。

也可在源码根目录使用 PowerShell：

```powershell
$bundle = Read-Host '可信试玩包绝对路径'
python -I -B -X utf8 tools/run_mounted_trial.py --bundle $bundle --check
python -I -B -X utf8 tools/run_mounted_trial.py --bundle $bundle --list-recovery
$id = Read-Host '从上面列表复制完整 id'
$copy = Read-Host '新玩家目录绝对路径（父目录须存在）'
python -I -B -X utf8 tools/run_mounted_trial.py --bundle $bundle --recover $id --recover-to $copy
if ($LASTEXITCODE -eq 0) { python -I -B -X utf8 tools/run_mounted_trial.py --bundle $bundle --data-root $copy }
```

地图上的「出行」只列出当前原生菜单的可选指令；「列表 / 翻页」可查文字目的地和跨区选项。出现歧义请用原生菜单，不自动连续移动。

## 绘卷设置与可选 AI

以下绘卷入口已随 RC 1 提供，旧版 Beta 1 不包含这些功能。作者批量工具和控制端命令需另用源码运行。

- 绘卷右上角齿轮先打开「阅读与外观」。点「更多设置」进入画面、阅读、控制、声音、AI 连接、委托与记忆。挂载启动时，Windows 阅读、主题与声音偏好保存在 `%LOCALAPPDATA%\EraTW-Next\preferences`，不依赖临时游戏目录。手动槽显示写入时间；有备份时可用「读取上一版」，不会覆盖当前槽。
- 默认离线。若需要联网，填入兼容 Chat Completions 的完整 HTTPS 端点（本机回环可用 HTTP）、模型和可选会话密钥，设次数上限后启用。连接测试也会消耗一次。密钥与外发授权不随存档保存。没有接入服务时，✧ 仍可做本地排序。
- 通过「意图」输入发言，只有开启私密发言授权才发送给模型。`/` 检索仍离线，原生问题用「提交答案」。角色闲聊与游戏事实分开。行动名与记忆外发分别授权；切换角色后，记忆外发需要重新开启。计划每步都须玩家确认，原生未核实的行动仅供参考。「留至明日」仅在本局次日同一人物、来源和选项再次匹配时提醒，不写入日程，读档失效。当前 v17 挂载版没有可信 NPC 决策声明，**未接通 NPC 自主行动**。
- 「委托与记忆」默认不记录。开启后，同一存档分支总共保留最近 40 轮简短对话，查看和使用时按角色分开。保存和读取前都要开启「随手动档保留」才会关联记忆。私人摘要另存为本机明文，不要分享偏好目录。读滚动档、上一版或其他不匹配的档案时不载入这些摘要。
- 原文显示完毕并滚至页首后，在 AI 连接页预览短片段，选扩写或转写。个人认可的附注最多保留 64 条，按人物、意图、原文和版本化来源精确匹配；命中可离线复用，不改原文。
- 作者可用 `python -m tools.ai author-batch --help` 查看批量预制和退修格式。默认只补允许复用的空缺或稀疏槽。要扩写或转写已有台词，可在任务中明确指定 `"operation":"expand"` 或 `"operation":"rewrite"`，并在 `slot` 内配置 `bake: true` 和准确的原文字节区间 `references`。刻意沉默和未知覆盖不处理。未提供本地稿时默认只预览；联网另需供应商、共享预算及明确授权。
- 扩写、转写只发引用、必要设定、声明的原生绑定和演出白名单。单次服务请求按序列化后的 UTF-8 字节计算，上限 20,000 字节或供应商配置的更低值；超出时请拆分原文。相同任务在同一输出目录精确命中时返回 `cached`，不重发。退修不覆盖旧稿，生成后仍需审核才可离线复用，不改写 ERB。

### 原生受托服务（开发接口）

`python -m tools.ai serve --help` 中的 `--director` 指定本机可信策略文件。须同时提供带版本的口上档案、原生观察端点、共享预算、模型和联网授权；按角色单独开启 `--allow-npc-choices` 或 `--allow-player-choices`。由可信宿主为每个等待点发放一次性许可，模型不能给自己授权。

例如，下面的策略只在角色为 7、原生已记录会面且为第 2 天时考虑指定回复。示例键名、行号、值和标签必须对应实际原生脚本及观察项，不能直接用于任意内容包。

```json
{
  "target_key": "npc", "target": 7, "source_line": 3, "day_key": "day",
  "max_steps": 2, "ttl_seconds": 60,
  "actions": [{"value": "1", "label": "Follow up", "cost": 0,
    "side_effects": false, "irreversible": false,
    "when": {"day": 2, "meeting_recorded": 1}}]
}
```

本机控制端发送一行 `{"operation":"arm"}` 启用；在原生决策事件到达时发 `{"operation":"tick"}`，每次最多提交一个明确许可的选项。`status` 查询剩余步数，`stop` 停止后续委托。已经排队的输入由宿主撤权，不视为已发生的剧情。角色变化、读档或过期会中止委托；费用、结果未知的玩家命令不自动执行。这不是试玩包内的全自动开关，不能替代未接入的 NPC 决策点或原生日程登记。

## 分支和版本

- `dev` 是唯一长期开发分支，日常开发从这里接续。`main` 是发布主线。
- 本次候选包对应 [v0.2.0-rc.1 源码](https://github.com/EraTw-Next/EraTW-Next/tree/v0.2.0-rc.1)（`c35bd7b`），与持续更新的 `dev` 分开标识。
- [PR #159](https://github.com/EraTw-Next/EraTW-Next/pull/159) 已合入 `main` 并同步到 `dev`。复现旧版请使用 [v0.1.0-beta.1 源码](https://github.com/EraTw-Next/EraTW-Next/tree/v0.1.0-beta.1)（合并提交 `7e658c4`），不要依赖临时集成分支。
- `feat/T17-admission-main` 为 [PR #243](https://github.com/EraTw-Next/EraTW-Next/pull/243) 保留，不作为日常开发入口。

## 从这里开始

- **运行或接手原型**：[实际运行与验证](docs/FOUNDATION_STATUS.md) → [接入计划](docs/plans/NATIVE_INTEGRATION.md) → [代码复核与证据](docs/reports/FOUNDATION_INTEGRATION_REVIEW.md)。
- **想加入开发**：[新人入口](docs/ONBOARDING.md) → [工作卡与依赖](docs/product/WORK.md) → [协作 SOP](docs/COLLABORATION_SOP.md) → [测试治理](docs/TESTING_GOVERNANCE.md)（先定最低证据和共享硬上限，验够即停）。
- **想了解方向**：[项目定位](docs/PROJECT_CHARTER.md) → [架构建议](docs/ARCHITECTURE.md) → [全周期总案](docs/product/README.md) → [实施计划](docs/IMPLEMENTATION_PLAN.md)。
- **主要靠 AI 编程**：[AI 协作指南](docs/AI_WORKFLOW.md)；仓库内置六个轻量 Skill，支持按文件读取，不要求购买某一模型。
- **负责维护与招募**：[维护者手册](docs/MAINTAINER_GUIDE.md) → [路线图](docs/ROADMAP.md) → [全部文档](docs/README.md)。

## 开发和验证怎么做

接手已有工作时，先查[既有移植与组合顺序](docs/product/BASELINE.md)，用[验收手册](docs/product/VERIFY.md)核对目标版本和未覆盖项。

1. 在 [GitHub Issues](https://github.com/EraTw-Next/EraTW-Next/issues) 确认认领与改动范围。日常开发从 `dev` 接续；复现旧候选时，先按[候选接续手册](docs/product/CANDIDATES.md)核对提交和入口。
2. 在原 Issue／PR 写清验收结果。**同因口上成批修，复用现有 CI、Lean 和相关结果，只补尚未覆盖的行为。** 不把逐件实机、宿主回编或多轮联审当常规步骤。
3. 核对差分后提交审查，说明实际命令或复用的证据，以及未验证项。仓库的必需 CI 和人工审批照旧。

只改文档时，从仓库根目录用 Python 3.11+ 运行 `python tools/check_repo.py`（Windows 可用 `py -3 tools/check_repo.py`）。文档检查不能代替游戏实测。历史样本 **4.910／CH2024.01** 的识别信息见[材料审计](docs/research/SOURCE_AUDIT.md)，不代表试玩版的兼容范围。

## 许可与素材

本仓库既有 MIT 许可证保留，适用于本项目原创代码和文档，不会自动覆盖第三方引擎、GPL 编辑器、口上、立绘、配音或其他游戏包。固定上游只在独立工作目录中组合构建；本仓库不再分发上传的 ERA 源码包与沙盒程序，也不发布未经核实授权链的第三方整包。详见[上游与授权](docs/UPSTREAM_AND_LICENSING.md)。

本项目为非官方社区协作计划；不代表东方 Project、原 ERA 开发者或任何候选组件作者。
