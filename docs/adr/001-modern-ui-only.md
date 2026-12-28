# ADR 001 · EraTW-Next 唯一呈现面（永久约束）
白名单  integrations/gemuera/ModernUI/  · Godot 4.7 .NET / C# · ScrollView 卷轴主壳
入口  res://Next/NextWorkbench.tscn → NextWorkbench → ModernUI / ScrollView，开发、测试、发行同路
黑名单  FirstWindow / first_window.tscn、main.tscn 传统显示、NextNativeSurface、InlineNative、FullNative、旧阅读工作台与合成演示入口
失败策略  缺素材、无映射、冷启动、异常、停服都在现代主壳内呈现。禁止启动、显示、切回或复活旧界面。

## 决策与证据
- 分叉点 020b7a9。原仓库 tools/run_mounted_trial.py 的 --next-scroll 路径进入 NextWorkbench.ScrollBinding.cs 的 BuildScrollView。ScrollPaper、ScrollStage、ScrollCast、ScrollActions、ScrollAtlas 构成同一个卷轴界面。原先只有媒体就绪且指定配置的等待能用这条路径，该限制必须撤除。
- apps/player 的 project.godot 自述为合成架构联调，Player.cs 使用 SyntheticRuntime。它不具备真实游戏语义，禁止用它代替正式前端。NextMapStudy、NextPeopleStudy 只是研究样本。
- 将实际卷轴组件及新视图收拢到白名单。旧地址的 NextWorkbench 场景仅为兼容入口，宿主只提供会话、投影、音频和命令运输。Frontend/ 保留纯基础设施和抽象，不落显示入口。
- IHostCommandProxy 校验完整等待身份。IUiOverlayStack 负责互斥、焦点与隐私。IWindowMediaPlayer 隔离解码。IMapNavigationPresenter 只投影可验证地点。IBackendSettingsBridge 区分全局配置与存档观测。IAuthoringWorkbenchHost 复用 tools/authoring。
- 不允许直接写游戏变量、消耗游戏 RNG、修改冻结契约或将参考资源写入仓库。缺少正式映射时仍须提供现代语义选项或可解释的只读提示，禁止向原生视口转交焦点。
- 接受条件包含构建入口静态审计、运行时节点树拒绝旧视图、无媒体与异常分支真图、真实媒体三分辨率几何与键鼠回归。旧界面截图不能作为现代前端证据。
