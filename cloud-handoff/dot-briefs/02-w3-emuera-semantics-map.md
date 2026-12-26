| 标准指令／内建方法 Top 35（E 的 v24 可见基线；不计 Snake 专属 SQL 等，见 `E/Compatibility/LegacyCompatibilityModules.cs:231`） | 缺失频次（W28 正文 unknown_head＋unknown_call；非失败单元数，见 `W3/all-missing-inventory.md:36`） | E/ 实现（路径:行） | 参数与返回类型 | 副作用／RNG／边界（本表均无 RNG 抽取） | 建议落点（指通用可执行绑定，非 `tools/n01/symbols.py:248` 的保留名；以 `tools/n01/binary_pack.py:1464` 为准） |
| --- | --- | --- | --- | --- | --- |
| `MAP_SET` | 78 | `E/GameData/Function/Creator.Method.Map.cs:76` | 图名、键、值（Text）→I64 | 按键覆盖或新增；图缺失 −1，成功 1，null 文本归空串。 | mode=3 |
| `XML_ADDNODE` | 62 | `E/GameData/Function/Creator.Method.Xml.cs:224`；`E/GameData/Function/Creator.Method.Xml.cs:395`；`E/GameData/Function/Creator.Method.Xml.cs:483`；`E/GameData/Function/Creator.Method.Xml.cs:561` | 句柄 I64/内联 XML Text、XPath、子节点 XML[, 插法, 全部]→I64 | 无效句柄 −1，无匹配 0；插法 0 追加、1 前插、2 后插，越界作 0。多匹配但未设“全部”不改树，仍返回匹配数；坏 XML/XPath 抛错。 | mode=4 |
| `MAP_GET` | 45 | `E/GameData/Function/Creator.Method.Map.cs:163` | 图名、键（Text）→Text | 缺图、缺键或 null 值均返回空串；不创建键。 | mode=1 |
| `XML_GET` | 30（19+11） | `E/GameData/Function/Creator.Method.Xml.cs:129`；`E/GameData/Function/Creator.Method.Xml.cs:455`；`E/GameData/Function/Creator.Method.Map.cs:498` | XML 源、XPath[, 输出位/字符串数组引用, 样式]→I64 | 返回节点数，缺句柄 −1；样式 1/2/3/4 取正文/内部 XML/外部 XML/名称。指定输出时按容量回写，不能当纯查询。 | mode=4 |
| `GETVAR` | 14 | `E/GameData/Function/Creator.Method.cs:7994` | 变量名 Text[, 默认 I64]→I64 | 先求默认值；变量无法解析、非整数或读取越界，有默认值则回默认，否则抛错；仅准离线绑定的具体目标。 | mode=1 |
| `MAP_CREATE` | 14 | `E/GameData/Function/Creator.Method.Map.cs:24` | 图名 Text→I64 | 已存在返回 0 且保留内容；新建空表返回 1。 | mode=3 |
| `ERDNAME` | 13 | `E/GameData/Function/Creator.Method.cs:7794`；`E/GameData/Function/Creator.Method.cs:7833` | 变量引用、值 I64[, 维号 I64]→Text | 维号先转 Int32，非负加 @维号；先查 ERD，回退关键字字典；无映射返回空串。 | mode=1 |
| `EXISTVAR` | 13 | `E/GameData/Function/Creator.Method.cs:7585`；`E/GameData/Function/Creator.Method.cs:7621` | 名 Text[, 模式 I64]→I64 | 模式 0 返回类型/常量/维数位掩码（1/2/32、4、8/16），未知为 0；非零检查能否解析，不执行表达式；仅绑定可见域。 | mode=1 |
| `SPRITEPOSX` | 12 | `E/GameData/Function/Creator.Method.cs:4053`；`E/GameData/Function/Creator.Method.cs:4080` | 精灵名 Text→I64 | 返回目标基准 X；精灵不存在、未创建或基准尺寸无效返回 0。只读当前资源。 | mode=1 |
| `SPRITEPOSY` | 12 | `E/GameData/Function/Creator.Method.cs:4053`；`E/GameData/Function/Creator.Method.cs:4082` | 精灵名 Text→I64 | 返回目标基准 Y；缺失、未创建、尺寸无效均为 0，不用图宽高替代坐标。 | mode=1 |
| `EXISTFUNCTION` | 11 | `E/GameData/Function/Creator.Method.cs:5149`；`E/GameData/Function/Creator.Method.cs:5166` | 名 Text→I64 | 按大小写配置及当前方言查找；内建整数/文本/浮点返 2/3/4，其他内建或普通、事件、延迟装载标签返 1，不存在返 0；不调用。 | mode=1 |
| `BINPUT` | 10 | `E/GameProc/Function/Instraction.Child.cs:895` | [默认 I64]→Void；应答→RESULT | 刷新按钮；有当前代数值按钮才等待；无按钮且有默认值直接写 RESULT，否则抛错。不能在原子调用内等待。 | N01Compat（输入转 Interact） |
| `MAP_EXIST` | 10 | `E/GameData/Function/Creator.Method.Map.cs:43` | 图名 Text→I64 | 按当前映射表返回存在 1/不存在 0，不创建；空名也是键。 | mode=1 |
| `MOUSEB` | 10 | `E/GameData/Function/Creator.Method.cs:6636` | ()→Text | 读取当前指针按键文本；null 转空串；不是数值位图。 | mode=1 |
| `EXISTSOUND` | 9 | `E/GameData/Function/Creator.Method.cs:5103` | 音频名 Text→I64 | 查询资源是否存在，返 1/0；不播放，不产生 RNG 抽取。 | mode=1 |
| `MAP_SIZE` | 9 | `E/GameData/Function/Creator.Method.Map.cs:147` | 图名 Text→I64 | 当前条目数，空表 0，不存在 −1。 | mode=1 |
| `GETVARS` | 7 | `E/GameData/Function/Creator.Method.cs:8047` | 变量名 Text[, 默认 Text]→Text | 先求默认值；解析、类型、索引失败按是否给默认值回退或抛错；已读得 null 也回默认文本；限已绑定目标。 | mode=1 |
| `HTML_POPPRINTINGSTR` | 7（3+4） | `E/GameData/Function/Creator.Method.cs:3501`；`E/GameView/EmueraConsole.Print.cs:920` | ()→Text | 取出并清空待显示缓冲，序列化 HTML；未启用或无缓冲返空串，不是读取历史。 | mode=6 |
| `MAP_HAS` | 7 | `E/GameData/Function/Creator.Method.Map.cs:95` | 图名、键（Text）→I64 | 缺图 −1；图存在时有键 1、无键 0，不插入空值。 | mode=1 |
| `MOUSEX` | 7 | `E/GameData/Function/Creator.Method.cs:5037` | ()→I64 | 直接取控制台指针 X；方法不裁剪到窗口范围，不可跨次缓存。 | mode=1 |
| `TOOLTIP_SETDURATION` | 7 | `E/GameProc/Function/Instraction.Child.cs:3108` | 时长 I64→Void | 负数或大于 Int32.MaxValue 抛错；32768..Int32.MaxValue 截为 32767 后提交。 | mode=6 |
| `BITMAP_CACHE_ENABLE` | 6 | `E/GameData/Function/Creator.Method.cs:8153`；`E/GameProc/Function/Instraction.Child.cs:2611` | v24：I64→I64；Snake 语句：I64→Void | 下一行位图缓存提示按非零启用。v24 方法返回 0；Snake 为同名语句，不把两种返回约定合并。 | mode=6 |
| `MAP_RELEASE` | 5 | `E/GameData/Function/Creator.Method.Map.cs:58` | 图名 Text→I64 | 存在就删除，不存在也返回 1；不会创建新表。 | mode=3 |
| `ARRAYMSORTEX` | 4 | `E/GameData/Function/Creator.Method.cs:2415`；`E/GameData/Function/Creator.Method.cs:2430` | 排序基准一维数组/名称、目标名 Text 数组[, 升序, 长度]→I64 | 按同一索引排列各目标；默认升序、长度 −1；0 返 0，低于 −1 或高于 Int32.MaxValue 抛错；逐个写入，不保证回滚。 | N01Compat（仅已绑定数组） |
| `GHEIGHT` | 4 | `E/GameData/Function/Creator.Method.cs:3619`；`E/GameData/Function/Creator.Method.cs:3826`；`E/GameData/Function/Creator.Method.cs:3839` | 图 ID I64→I64 | 未创建返 0，否则返高度；WinAPI 文本模式、负 ID 或超 Int32.MaxValue 抛错；不创建图面。 | mode=1 |
| `GWIDTH` | 4 | `E/GameData/Function/Creator.Method.cs:3619`；`E/GameData/Function/Creator.Method.cs:3826`；`E/GameData/Function/Creator.Method.cs:3837` | 图 ID I64→I64 | 未创建返 0，否则返宽度；同样检查绘制模式和 ID，不把非法 ID 当“缺图”。 | mode=1 |
| `SETVAR` | 4（3+1） | `E/GameData/Function/Creator.Method.cs:7656` | 名 Text、值（I64/Text/浮点）[, 默认 I64]→I64 | 成功写入返 1；目标解析失败、常量或类型错返所给默认值，否则抛错；实际写入的边界错误不在此回退内。预绑定目标；浮点不得冒充 I64。 | N01Compat |
| `XML_ADDATTRIBUTE` | 4 | `E/GameData/Function/Creator.Method.Xml.cs:208`；`E/GameData/Function/Creator.Method.Xml.cs:224`；`E/GameData/Function/Creator.Method.Xml.cs:483` | XML 源、XPath、属性名[, 值 Text, 插法 I64, 全部 I64]→I64 | 默认空值；缺句柄 −1，无匹配 0；单匹配更新，多匹配只在“全部”非零时逐个插入。返回匹配数或失败 0。 | mode=4 |
| `ENDNOSKIP` | 3 | `E/GameProc/Process.ScriptProc.cs:665` | ()→Void | 无配对入口抛错；保存的跳过标志为真才重新启用跳过，不产生输入。 | mode=6 |
| `HTML_SUBSTRING` | 3 | `E/GameData/Function/Creator.Method.cs:3576`；`E/GameView/HtmlManager.cs:85` | HTML Text、显示长度 I64→Text | 长度转 Int32，按显示宽度分割；非正值切出空前缀。片段写 RESULTS，最多写到容量，函数返回首段。 | mode=4 |
| `NOSKIP` | 3 | `E/GameProc/Process.ScriptProc.cs:656` | ()→Void | 要求配对出口；保存当前跳过标志，若正跳过则关闭，直到 ENDNOSKIP。 | mode=6 |
| `GETTEXTBOX` | 2 | `E/GameData/Function/Creator.Method.cs:6583` | ()→Text | 读取文本框内容；null 转空串，不清空、不提交。 | mode=1 |
| `HTML_STRINGLINES` | 2 | `E/GameData/Function/Creator.Method.cs:3595` | HTML Text、行宽 I64→I64 | 行宽转 Int32；空串或宽≤0 返 0，否则按 HTML 显示宽度逐次分割并计行，不写 RESULTS。 | mode=1 |
| `MOUSEY` | 2 | `E/GameData/Function/Creator.Method.cs:5037`；`E/GameData/Function/Creator.Method.cs:5042` | ()→I64 | 直接取控制台指针 Y；不截到窗口范围，无读取即消费的语义。 | mode=1 |
| `PLAYBGM` | 2 | `E/GameProc/Function/Instraction.Child.cs:2391` | 音频名 Text→Void | 解析资源路径并请求播放；非克隆上下文存在 BGM hook 时 Before 可取消，After 仍通知。 | mode=6 |

| 系统变量／特殊语法 Top 15（同频按名称；只计当前缺少相应读／写绑定的原生变量） | 缺失频次（W36 首因单元；读＋写；`W3/stage5/step0.md:1` 指向 wave36-fresh，非 W28 正文次数） | E/ 定义（路径:行） | 读写权限与维数（E 权限，不等于口上授权；N01 按 `tools/n01/binary_pack.py:1484`、`:1494` 分别判定） | 默认容量／越界语义 |
| --- | --- | --- | --- | --- |
| `Y` | 46（45＋1） | `E/GameData/Variable/VariableCode.cs:89` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `A` | 21（1＋20） | `E/GameData/Variable/VariableCode.cs:65` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `I` | 9（0＋9） | `E/GameData/Variable/VariableCode.cs:73` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `M` | 6（3＋3） | `E/GameData/Variable/VariableCode.cs:77` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `MARKNAME` | 4（4＋0） | `E/GameData/Variable/VariableCode.cs:213` | 只读；常量 Text 一维表，按 CSV 列号查名称。 | 默认 100；与对应角色数组协商实际长度。索引 <0 或 ≥实际长度抛 CodeEE。`E/GameData/ConstantData.cs:150`；`E/GameData/ConstantData.cs:540`；`E/GameData/Variable/VariableToken.cs:1660` |
| `NAME` | 3（0＋3） | `E/GameData/Variable/VariableCode.cs:166` | E 允许读写；每角色一个 Text 标量。现有 N01 已登记读，表中只计缺失的写。 | 每个在场角色 1 格，无固定槽数；按实时角色槽索引，负值或 ≥角色数抛 CodeEE，不以角色 NO 代索引。`E/GameData/Variable/VariableToken.cs:328`；`E/GameData/Variable/VariableToken.cs:1370` |
| `EXNAME` | 2（2＋0） | `E/GameData/Variable/VariableCode.cs:217` | 只读；常量 Text 一维表，按 CSV 列号查名称。 | 默认 100；与对应角色数组协商实际长度。索引 <0 或 ≥实际长度抛 CodeEE。`E/GameData/ConstantData.cs:156`；`E/GameData/ConstantData.cs:543`；`E/GameData/Variable/VariableToken.cs:1660` |
| `EXPNAME` | 2（2＋0） | `E/GameData/Variable/VariableCode.cs:209` | 只读；常量 Text 一维表，按 CSV 列号查名称。 | 默认 100；与对应角色数组协商实际长度。索引 <0 或 ≥实际长度抛 CodeEE。`E/GameData/ConstantData.cs:149`；`E/GameData/ConstantData.cs:539`；`E/GameData/Variable/VariableToken.cs:1660` |
| `R` | 2（0＋2） | `E/GameData/Variable/VariableCode.cs:82` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `T` | 2（0＋2） | `E/GameData/Variable/VariableCode.cs:84` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `C` | 1（0＋1） | `E/GameData/Variable/VariableCode.cs:67` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `N` | 1（0＋1） | `E/GameData/Variable/VariableCode.cs:78` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
| `NICKNAME` | 1（0＋1） | `E/GameData/Variable/VariableCode.cs:168` | E 允许读写；每角色一个 Text 标量。现有 N01 已登记读，表中只计缺失的写。 | 每个在场角色 1 格，无固定槽数；按实时角色槽索引，负值或 ≥角色数抛 CodeEE，不以角色 NO 代索引。`E/GameData/Variable/VariableToken.cs:328`；`E/GameData/Variable/VariableToken.cs:1370` |
| `NO` | 1（0＋1） | `E/GameData/Variable/VariableCode.cs:135` | E 允许读写；每角色一个 I64 标量。现有 N01 已登记读，表中只计缺失的写。 | 每个在场角色 1 格，无固定槽数；按实时角色槽索引，负值或 ≥角色数抛 CodeEE，不以角色 NO 代索引。`E/GameData/Variable/VariableToken.cs:328`；`E/GameData/Variable/VariableToken.cs:1281` |
| `P` | 1（0＋1） | `E/GameData/Variable/VariableCode.cs:80` | 读写；共享 I64 一维数组，不是私有帧。 | 默认 1000，可按 VariableSize 配置；有效索引 [0,容量)，越界 CodeEE，不截断。`E/GameData/ConstantData.cs:189`；`E/GameData/Variable/VariableToken.cs:904` |
