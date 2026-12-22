---
name: eratw-compatibility
description: Investigate an ERB or runtime compatibility difference using a pinned baseline and the smallest evidence.
license: MIT
---

# eratw-compatibility

移植兼容性只按原生行为等效判断。先指出玩家或后续游戏状态能区分两种实现的情景。禁止把还原旧源码、帧、签名或调用图本身作为持续操作目标；发现即按违规停止。定位真实行为或保护原生执行与存档契约的检查不等于追求静态等效。

先读 [测试治理](../../../docs/TESTING_GOVERNANCE.md)、材料审计与任务基准。固定引擎、配置、输入和相关版本，复用已有对照；必要时用最小中性复现区分预期与实际。只检查本次受影响的加载、等待、状态或保存行为。

批量同构问题用 [eratw-batch-kojo](../eratw-batch-kojo/SKILL.md)。未知随机性、未跑平台、作者声明与实测分别写。不执行未知 EXE，不上传真实语料。报告实际结果和未覆盖范围，不把静态结果写成实机。
