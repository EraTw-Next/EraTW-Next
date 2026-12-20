# 官方预制补丁对照表

在「模组管理」按玩法扩展、便捷功能、调试与高风险查看。点开选项只提交本次可见且来源唯一的按钮。需要数值、多步选择或额外授权时，回原生菜单完成。切换后刷新读取游戏实际值。

**范围**：排除睡前扫地、永琳通、魔法 233、自机孕、幻想乡之主、反击过滤及独立魔法。表中 ID 为完整包名；末尾无包的项目用盘点代号。1、22 按版本拆分；39 两版均没有有效入口。

- **A** 表示原生适配。**B** 表示 C# 实现或待移植。状态按 **4.910 交付** 计算；右栏独立说明 4.981 协议的适配，不能据此推断已更换运行底包。`INTEGRATED` 指已接线，不代表实机或每份内容包均已启用。
- #37 在便捷功能首项打开宿主存读档页，手动选择槽位。没有有效档案、输入已提交、计时中或读档换代时不能沿用旧按钮。最后由原有等待点服务判断能否保存。
- #41、#43、#51 在识别的旧协议、已链接对应指令且玩家处于行动或商店主等待时才可启用；仅影响此档。启用后请另存新槽；关闭不移除此档依赖。新版使用原生开关。
- 右栏“仅新版”只限定原生入口。旧版有无 C# 实现以状态栏为准：#41、#43、#51 已接入旧版，其他标为 `SKIPPED` 的新版项目未移植。适配不附送新版内容、素材或服务。详见[存档与接口规范](../adr/004-native-mod-hooks.md)。

| 编号 / ID | 名称 | 通道 | 状态（4.910） | 原因或已接入行为 | 原生适配 |
| --- | --- | --- | --- | --- | --- |
| 1 / `snake.sky-sound` | 天声提示 | A | INTEGRATED | 旧版天之声，新版同号为神签 | 仅旧版 |
| 1 / `snake.fortune-slip` | 神签增强 | B | SKIPPED | 旧版同号为天之声，缺神签效果分派 | 仅新版 |
| 2 / `snake.encounter` | 特殊遭遇 | A | INTEGRATED | 防袭击与特殊遭遇，不是任意改概率 | 两版 |
| 3 / `snake.weather` | 扩展天气 | A | INTEGRATED | 原生天气开关与列表；直接调天气仍须掌控授权 | 两版 |
| 5 / `snake.shape` | 形状调整 | A | INTEGRATED | 形状重选由原生菜单确认 | 两版 |
| 6 / `snake.achievement` | 实绩门槛 | A | INTEGRATED | 原生输入 50–100，100 恢复默认 | 两版 |
| 7 / `snake.apology` | 道歉扩展 | A | INTEGRATED | 原生道歉耗时 | 两版 |
| 8 / `snake.home-visit` | 访问条件 | A | INTEGRATED | 访问准入条件 | 两版 |
| 9 / `snake.work-event` | 工作中推倒 | A | INTEGRATED | 工作中指令可用性 | 两版 |
| 10 / `snake.drugs` | 用药扩展 | A | INTEGRATED | 原生药物使用门槛 | 两版 |
| 11 / `snake.ability-cost` | 能力提升消耗 | A | INTEGRATED | 原生输入 0–90 | 两版 |
| 12 / `snake.danmaku` | 弹幕强化 | A | INTEGRATED | 原生弹幕战条件 | 两版 |
| 13 / `snake.marriage` | 妻子扩展 | A | INTEGRATED | 原生角色资格 | 两版 |
| 14 / `snake.danmaku-pants` | 弹幕胖次战 | A | INTEGRATED | 同时要求角色分表 | 两版 |
| 15 / `snake.meet-memory` | 记忆与关系 | A | INTEGRATED | 记忆、好感及信赖；不覆盖全员关系 | 两版 |
| 16 / `snake.banquet` | 宅邸宴会 | A | INTEGRATED | 原生宴会入口 | 两版 |
| 17 / `snake.sleep-together` | 同寝 | A | INTEGRATED | 仅旧版同居与陪睡 | 仅旧版 |
| 18 / `snake.household` | 后宫同住 | A | INTEGRATED | 入住条件 | 两版 |
| 19 / `snake.handbook` | 收藏手册 | A | INTEGRATED | 原生手册入口 | 两版 |
| 20 / `snake.auto-water` | 自动浇水 | A | INTEGRATED | 原生浇水事件，不是农业大修 | 两版 |
| 21 / `snake.pregnancy` | 怀孕扩展 | A | INTEGRATED | 原生获取子女事件 | 两版 |
| 22 / `snake.recolored-maps` | 彩色地图 | A | INTEGRATED | 仅旧版地图；动画与移动仍由原生设置 | 仅旧版 |
| 22 / `snake.outfit-boost` | 特殊服装增强 | B | SKIPPED | 旧版同号为地图，缺新版批量角色操作 | 仅新版 |
| 23 / `snake.development` | 身体成长 | A | INTEGRATED | 两版分别核验成长开关和模式 | 两版 |
| 24 / `snake.shooting-star` | 射精倍率 | A | INTEGRATED | 倍率与数值确认由底包处理 | 两版 |
| 25 / `snake.sweep-god` | 扫除强化 | A | INTEGRATED | 原生一键扫除，不是睡前扫地 | 两版 |
| 26 / `snake.hypnosis-boost` | 催眠强化 | A | INTEGRATED | 原生强化，不是新版独立系统 | 两版 |
| 27 / `snake.residue` | 精液残留 | A | INTEGRATED | 日末及行动准备阶段 | 两版 |
| 29 / `snake.tattoo` | 刻印系统 | A | INTEGRATED | 原生刻印入口 | 两版 |
| 30 / `snake.food-guard` | 防抢饭 | A | INTEGRATED | 关闭、判定或禁止 | 两版 |
| 31 / `snake.family-hotel` | 旅店系统 | A | INTEGRATED | 关闭、邀请或旅店 | 两版 |
| 35 / `snake.one-minute` | 一分钟模式 | A | INTEGRATED | 原生命令耗时，不是睡眠 | 两版 |
| 36 / `snake.eye-mask` | 眼罩强化 | A | INTEGRATED | 原生事件条件 | 两版 |
| 37 / `snake.safe-save` | 随时操作存档 | B | INTEGRATED | 复用宿主手动槽与覆盖确认，无直接写盘 | 宿主图库 |
| 38 / `snake.umbrella-repair` | 自动修伞 | A | INTEGRATED | 原生购买、TSP 或作弊模式 | 两版 |
| 40 / `snake.double-play` | 双重玩法 | B | SKIPPED | 需四个新命令和多人结算 | 仅新版 |
| 41 / `snake.no-onanism` | 禁止自慰 | B | INTEGRATED | 仅禁止日末自动子调用，玩家指令不变 | 仅新版 |
| 42 / `snake.crazy-thursday` | 疯狂星期四 | B | SKIPPED | 缺每周宴会事件及参与者规则 | 仅新版 |
| 43 / `snake.always-follow` | 持续同行 | B | INTEGRATED | 保留正数同行计时，阻止假日脱队；不招募角色 | 仅新版 |
| 44 / `snake.growth-speed` | 妊娠育儿加速 | B | SKIPPED | 缺同步育儿与孵化进度更新 | 仅新版 |
| 45 / `snake.xray` | 透视显示 | B | SKIPPED | 缺对应图层与显示管线 | 仅新版 |
| 46 / `snake.lockpick` | 开锁系统 | B | SKIPPED | 缺宝箱生成、开锁与奖励链 | 仅新版 |
| 47 / `snake.random-characters` | 路人扩展 | B | SKIPPED | 新版标注未完成，不补造路人生成 | 仅新版 |
| 48 / `snake.photography` | 摄影系统 | B | SKIPPED | 新版标注未完成，不补造摄影数据 | 仅新版 |
| 49 / `snake.hypnosis` | 催眠系统 | B | SKIPPED | 缺独立系统与权限判定 | 仅新版 |
| 50 / `snake.induce-reversal` | 诱导逆推 | B | SKIPPED | 缺地点判定和后续事件链 | 仅新版 |
| 51 / `snake.short-sleep` | 一分钟睡眠 | B | INTEGRATED | 自机最短睡眠 1 分钟，保留有效闹钟；不改变 NPC | 仅新版 |
| 52 / `snake.player-portrait` | 自机立绘 | B | SKIPPED | 缺自机对应的立绘槽及授权素材 | 仅新版 |
| 53 / `snake.preferences` | 自机喜好 | B | SKIPPED | 缺偏好数据及约会赠礼结算 | 仅新版 |
| 54 / `snake.birth-options` | 生育类型设置 | B | SKIPPED | 按当前目标读取类型；旧版缺对应受孕、孵化和多胎结算 | 仅新版 |
| 55 / `snake.polyamour` | 多恋人作弊 | B | SKIPPED | 缺可复用的多恋人奖励消费点 | 仅新版 |
| 56 / `snake.bathrobe` | 浴袍立绘 | B | SKIPPED | 依赖角色差分与配套素材 | 仅新版 |
| 57 / `snake.map-fix` | 地图重修 | B | SKIPPED | 缺整套地图拓扑和移动规则 | 仅新版 |
| 58 / `snake.expanded-affinities` | 关系性扩展 | B | SKIPPED | 全员关系须原生确认；旧版缺新版关系数据与迁移 | 仅新版 |
| 59 / `snake.exhibition-diary` | 露出日记 | B | SKIPPED | 缺原生指令扩展与日记数据 | 仅新版 |
| 60 / `snake.weighted-pants` | 内裤选择权重 | B | SKIPPED | 缺特有衣物权重分派 | 仅新版 |
| 62 / `snake.lumbering` | 伐木增强 | B | SKIPPED | 缺新伐木结算及配套锯木流程 | 仅新版 |
| 63 / `snake.education` | 再教育与悟性 | B | SKIPPED | 缺教育与悟性成长消费点 | 仅新版 |
| 64 / `snake.music` | 音乐扩展 | B | SKIPPED | 需要地点曲目及映射，宿主换曲不等于该协议 | 仅新版 |
| 65 / `snake.moving-home` | 搬家意愿 | B | SKIPPED | 缺跨图迁居、房间命名与祈愿链 | 仅新版 |
| 66 / `snake.practical-settings` | 实用设置 | B | SKIPPED | 设置聚合依赖多项新版能力 | 仅新版 |
| 67 / `snake.fantasy` | 妄想自慰 | B | SKIPPED | 旧版指令 460 未注册且准入提前返回 | 仅新版 |
| 68 / `snake.backgrounds` | 背景图设置 | B | SKIPPED | 依赖新版场景映射，不以社区背景替代 | 仅新版 |
| 69 / `snake.life` | 生活系统 | B | SKIPPED | 原生分项菜单，缺配套生产链 | 仅新版 |
| 70 / `snake.ai-dialogue` | 原生 AI 对话 | B | SKIPPED | 仅原生入口；不授予联网、代理或密钥访问 | 仅新版 |
| 71 / `snake.child-actors` | 子女角色系统 | B | SKIPPED | 仅原生导航，关闭可能释放实体；缺旧版实体迁移 | 仅新版 |
| 199 | 示例补丁 | B | SKIPPED | 测试模板，未见独立玩法 | 无包 |
| FARM | 更多农业 | B | SKIPPED | 两版只有被注释的声明及菜单 | 无包 |
| COOK | 料理操作 | B | SKIPPED | 声明和选项被注释，未见可执行契约 | 无包 |
| PLAY | 一键演奏 | B | SKIPPED | 仅调试菜单注释，未见处理器 | 无包 |

旧版共 36 项接入（32 项原生、4 项宿主实现），30 项只有新版适配，另 4 项无正式包。#51 未承诺全员睡眠行为；#47、#48 不代表上游已完工。
