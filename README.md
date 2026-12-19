# EraTW-Next

**继承 EraTW 社区内容，用 Godot 建设现代沙盒 AVG，并让口上创作对人和 AI 都更友好。**

我们希望承接「画蛇又添足」生态，而不是让社区从零重写内容：保留 ERB／ERH／CSV 的兼容路径，提供现代地图、对话、立绘和演出，以及可独立使用的口上创作工具。

## Windows x64 试玩版

**截至 2026-12-20，`v0.1.0-beta.1` 已在本机封包并跑通首日路线，尚未公开发布。** [PR #159](https://github.com/EraTw-Next/EraTW-Next/pull/159) 仍为草稿，[Windows Bootstrap](https://github.com/EraTw-Next/EraTW-Next/actions/runs/50502693536/job/155829327489) 中的 Godot 导入和 PowerShell 测试超时。公开下载以 [GitHub Releases](https://github.com/EraTw-Next/EraTW-Next/releases) 的附件为准，仓库源码 ZIP 不是试玩包。

已拿到试玩包的测试者：请在 Windows 10/11 x64 上完整解压到新的可写目录，双击 `EraTW-Next.exe`。不要单独移动 EXE 或覆盖旧目录。无需 Git、开发 SDK 或模型密钥。

- **已验证**：新档从仓库出发，经地图移动、相遇和对话，保存后读档回到同一时间、地点和选项，再推进至第二天。打开日志时回车不会推进剧情，自动阅读暂停；读档前发出的建议即使迟到也不会生效。
- **地图限制**：首日仓库地图中，当前位置（`53`）和两个共用编号 `22` 的选项在绘卷中不可选。可从设置切换到「原生全视图」查看原菜单。
- **未验证**：测试环境的 WASAPI 初始化失败，未确认实际出声；本次路线不覆盖所有剧情、地点或在线模型。

## 分支和版本

- `dev` 是唯一长期开发分支，`main` 接收通过审查和 CI 的合并。当前 `dev` 的 Godot 联调原型、gEmuera 接入和作者工具见[基础框架状态](docs/FOUNDATION_STATUS.md)。
- `integration/alpha1-candidate` 是 #159 的临时集成分支。试玩包来自 `533b90e`，后续 `4efd4f9` 只调整了 Windows CI 时限。当前 `dev` 和 `main` 都不包含这套完整试玩内容。
- `feat/T17-admission-main` 为 [PR #243](https://github.com/EraTw-Next/EraTW-Next/pull/243) 保留，不作为日常开发入口。

## 从这里开始

- **运行或接手原型**：[实际运行与验证](docs/FOUNDATION_STATUS.md) → [接入计划](docs/plans/NATIVE_INTEGRATION.md) → [代码复核与证据](docs/reports/FOUNDATION_INTEGRATION_REVIEW.md)。
- **想加入开发**：[新人入口](docs/ONBOARDING.md) → [工作卡与依赖](docs/product/WORK.md) → [协作 SOP](docs/COLLABORATION_SOP.md) → [测试治理](docs/TESTING_GOVERNANCE.md)（先定最低证据和共享硬上限，验够即停）。
- **想了解方向**：[项目定位](docs/PROJECT_CHARTER.md) → [架构建议](docs/ARCHITECTURE.md) → [实施计划](docs/IMPLEMENTATION_PLAN.md)。
- **主要靠 AI 编程**：[AI 协作指南](docs/AI_WORKFLOW.md)；仓库内置六个轻量 Skill，支持按文件读取，不要求购买某一模型。
- **负责维护与招募**：[维护者手册](docs/MAINTAINER_GUIDE.md) → [路线图](docs/ROADMAP.md) → [全部文档](docs/README.md)。

## 开发和验证怎么做

1. 在 [GitHub Issues](https://github.com/EraTw-Next/EraTW-Next/issues) 确认认领与改动范围。日常开发从 `dev` 接续；复现旧候选时，先按[候选接续手册](docs/product/CANDIDATES.md)核对提交和入口。
2. 在原 Issue／PR 写清验收结果。**同因口上成批修，复用现有 CI、Lean 和相关结果，只补尚未覆盖的行为。** 不把逐件实机、宿主回编或多轮联审当常规步骤。
3. 核对差分后提交审查，说明实际命令或复用的证据，以及未验证项。仓库的必需 CI 和人工审批照旧。

只改文档时，从仓库根目录用 Python 3.11+ 运行 `python tools/check_repo.py`（Windows 可用 `py -3 tools/check_repo.py`）。文档检查不能代替游戏实测。历史样本 **4.910／CH2024.01** 的识别信息见[材料审计](docs/research/SOURCE_AUDIT.md)，不代表试玩版的兼容范围。

## 许可与素材

本仓库既有 MIT 许可证保留，适用于本项目原创代码和文档，不会自动覆盖第三方引擎、GPL 编辑器、口上、立绘、配音或其他游戏包。固定上游只在独立工作目录中组合构建；本仓库不再分发上传的 ERA 源码包与沙盒程序，也不发布未经核实授权链的第三方整包。详见[上游与授权](docs/UPSTREAM_AND_LICENSING.md)。

本项目为非官方社区协作计划；不代表东方 Project、原 ERA 开发者或任何候选组件作者。
