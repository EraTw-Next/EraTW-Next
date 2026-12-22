---
name: eratw-plan
description: Plan the smallest coherent EraTW-Next change and its necessary evidence.
license: MIT
---

# eratw-plan

游戏移植和口上转译只以原生行为等效立项。写卡、派工和续作前必须指出：不做这项工作，玩家能观察到什么差异，或哪项真实运行契约会失败？任何以静态等效为目标的连续操作均视为违规，立即停下并改写为行为问题；没有行为或运行契约需求的工作直接撤下。旧计划不例外。

先读仓库根 AGENTS.md、[测试治理](../../../docs/TESTING_GOVERNANCE.md)、关联 Issue 和相关实现。核对基线、真实 Git 状态与未提交修改。

普通任务在原 Issue 写目标、不做什么、范围、依赖、协作风险与最短验收。复用已有证据；只为本次改动未覆盖的行为选择检查。涉及公共接口、存档、授权、依赖或改变范围时按 SOP 确认。批量同构任务使用 [eratw-batch-kojo](../eratw-batch-kojo/SKILL.md)，不按对象数量强制拆席。
