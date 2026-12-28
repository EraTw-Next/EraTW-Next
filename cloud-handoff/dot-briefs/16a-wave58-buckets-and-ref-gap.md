| 16a · Wave58 计数口径 | 实数与核对方法 | 证据（原报告 R 为单行 JSON，数组下标从 0 起） |
|---|---|---|
| 物理声明 | 120,658 = 110,068 编通 + 10,590 受阻。R.exclusions 有 21,678 个不同 (path,header)；剔除 11,088 条 `ambiguous author/event or parameterized route` 后，原因直方图逐键等于 unitFailures。路由拒绝不是编译拒绝。 | `W3/wave58-fresh/native.etw.report.json:1`（R，/units、/exclusions、/unitFailures）；`tools/n01/binary_pack.py:3229–3232,3260–3263,3297–3299` |
| 冻结 | 本轮具名 `unresolved source/event` 119，等于 excludedIntervals；剔除后 10,471。历史 1,238 不是本轮首拒频数，不能直接减成 9,352；指定输入无历史 1,238 项身份表，无法把已改原因的旧 ID 逐一勾销。 | `W3/wave58-fresh/native.etw.report.json:1`（/excludedIntervals、/unitFailures、/exclusions/1302） |
| 排除派生拒绝 | 10,471 − 5,978 个 `callee at …` − 3,188 个 `blocked dependency: …` − 52 个 dependency 阶段 ref-argument − 13 个 dependency 阶段 format-method = **1,240 个本体直接首拒**；按源路径、实际行及 code 关联 diagnostics.stage，不把同一被调者乘以调用者数。 | `W3/wave58-fresh/native.etw.report.json:1`（/exclusions、/diagnostics）；`tools/n01/binary_pack.py:3169–3170,3222–3232` |
| 易错的 REF 实参数 | 61 个首拒标签 ref-argument = 9 个解析现场 + 52 个依赖现场。后者的终点：IFOn 44，EagloV_ADD_EFFECT_FACE 1，K11 的 complexity 6，GET_UFUFU_NUMBER/operator 1。未把 61 当作独立根因。 | `ERB/DLC/DLCCHIOSEMENU.ERB:40`；`ERB/ステータス表示関連/EagloV/EagloV_ImgFunc.ERB:2832`；`s13-final-direct.log:10`；`ERB/魔改内容/UFUFU_LOG.ERB:135`；R:1 /diagnostics |
| 桶键 | 解析按错误码，核心操作按被拒 opcode；形参名、私有借用名、函数/位置不分桶；宿主授权按 read/write/pure 分开，等待选项按共同校验分桶。不混合解析失败、打包拒绝与传播。下表“声明”是报告所存入口行，不冒充操作行。 | `W3/wave58-fresh/native.etw.report.json:1`（/unitFailures、/exclusions、/diagnostics）；`tools/n01/binary_pack.py:2969–2973,3203–3213,3235–3241` |

| 顺位 | 精确拒绝键／语法或能力 | 独立声明数 | 可定位的首拒例（x = R:1 /exclusions/ 下标） |
|---:|---|---:|---|
| 1 | `unproved frame formal <name>`：REF 形参缺失有效形状、秩或唯一参数位；AA 136，其余 83 | **219** | `tools/n01/binary_pack.py:970–976`；`ERB/COMMON.ERB:2623`（声明，HIT_LIST；x6719） |
| 2 | `unproven compound write axes`：复合写入的目标索引轴未证实 | **63** | `ERB/コマンド関連/COMF/日常系/COMF410 掃除.ERB:217`（声明，x7603）；`s13-final-direct.log:2` |
| 3 | `SPEC_CONFLICT: <owner>:<line>: print-values`：值输出操作未能编码；与纯度拒绝及格式解析错误分开 | **45** | `ERB/コマンド関連/COMORDER.ERB:6`（x7683）；`tools/n01/binary_pack.py:3209–3213` |
| 4= | `unresolved private argument binding`：私有实参重写后不能无损还原原参数容器 | **36** | `tools/n01/binary_pack.py:1482–1488`；`ERB/NOUMIN.ERB:72`（声明，x6979） |
| 4= | `CAPABILITY_DENIED: write <bank>`：写授权；A 16、I 11、CALLNAME 4、其余 5 | **36** | `ERB/SHOP関連/キャラメイク.ERB:8`（声明，x7010）；`tools/n01/binary_pack.py:3206–3213` |
| 6 | `unknown at <line>`：解析器未识别语句，未把不同操作推定为同一个修复 | **35** | `ERB/DLC/开锁系统.ERB:230`（x277）；`ERB/衣服/PANTS.ERB:245` |
| 7 | `CAPABILITY_DENIED: read <bank>`：读授权；PALAMNAME 5、MARKNAME 4、EXPNAME 3、其余 20 | **32** | `ERB/DLC/DEBUG.ERB:302`（声明，x6752）；`s13-final-direct.log:2` |
| 8 | `unsupported timed options: <kind>`：等待选项组合；timed-int 15、timed-wait 12、timed-one-text 1 | **28** | `ERB/BATTLE.ERB:221`（声明，x6558）；`ERB/コマンド関連/願掛けパッチ.ERB:345`（声明） |
| 9 | `CAPABILITY_DENIED: pure <method>`：纯调用授权；FINDELEMENT 6、GETANIMETIMER 5、SQL_P_EXECUTE_SCALAR_STRING 4、其余 11 | **26** | `ERB/COMMON.ERB:3820`（声明，x6725）；`tools/n01/binary_pack.py:3206–3213` |
| 10= | `operands-format-mode at <line>`：命令操作数格式模式不受支持 | **25** | `ERB/口上・メッセージ関連/個人口上/047 Rika [里香]/里香/M_KOJO_K47_FUNC.ERB:83`（x3072） |
| 10= | `unbound private borrow <name>`：裸私有槽／无宿主绑定的借用向量；妊肚 6、strImgSet1 4、ADD_GAME_WINNERS 4、其余 11 | **25** | `tools/n01/binary_pack.py:1064–1070`；`ERB/魔改内容/GRAPH系.ERB:361`（声明，x21561） |
| 12= | `PA-1: branch-shadowed`：先前分支遮蔽；22 是以它为首拒的物理声明，并非全部诊断记录数 | **22** | `ERB/VIDEO.ERB:284`（声明行 1，x419）；`W3/wave58-fresh/native.etw.report.json:1`（/diagnostics） |
| 12 位并列补记 | 另有 `builtin-arguments` 22 与 `function` 22，同分不劣于上行。主表列出的 12 桶合计 592/1,240；含两项并列为 636/1,240。这些数是当前直接首拒，不是清完即编通的承诺。 | **22 / 22** | `ERB/DLC/DEBUG.ERB:718`（x152）；`ERB/魔改内容/Misc.ERB:225`（x6402）；`s13-final-direct.log:3,5` |

| REF：59 个历史候选 vs 本轮“3” | 可核结论 | 锚点 |
|---|---|---|
| “3/59”并非实测保留率 | `refSpecializedUnits=3` 数的是同一物理被调者已出现至少两种不同完整布局、分配了克隆的声明数（过滤及编译结果出来前）；不是成功调用点数，也不是最终至少有一种实现存活的声明数。 | `tools/n01/w3_ref_closure.py:247–266`；`tools/n01/binary_pack.py:2885–2897,3317–3322`；`W3/wave58-fresh/native.etw.report.json:1` |
| 实际保留了什么 | 3 个物理声明共分配 5 个额外块。最终 `compiledRefExtraBlocks=2` 是所有存活实现数减去其去重物理声明数；**真正有多种实现存活的声明只有 1 或 2 个**（1 个留下 3 种，或 2 个各留下 2 种），报告不列身份。 | `tools/n01/binary_pack.py:3229–3232,3235–3247,3319–3322`；`W3/wave58-fresh/native.etw.report.json:1`（/refExtraBlocks、/compiledRefExtraBlocks） |
| 命中条件 | 证明器只看保留的 ops 与 prefix_calls。动态 FORM 需可枚举且目标唯一、可见；实参还要同作用域／合法公共、秩和类型相符，并能回溯整组轴长。调用者“受阻”本身不等于没有形状证据；部分前缀仍可贡献。 | `tools/n01/w3_ref_closure.py:95–106,108–132,136–156,157–179,181–203,227–254` |
| 上游现场 | GMF_MAP_METHOD 与 GMF_MAP_METHODM 各在自己的解析阶段首拒 REF 实参（诊断仅指自身）；DRAW_COLOREDMAP:45 → DRAW_MAP:55 → MAP_0_1:4 → PRINT_DESTINATION:14 → NAME_FROM_PLACE:261 的终因则是 format-method。能证明两个上游问题，不能反推出每个下游 REF 调用是否进入 prefix_calls。 | `ERB/DLC/GENSOKYO_MAP_FIX/幻想乡地图重修.ERB:123,251`；`ERB/COLOREDMAPS/DRAW_COLOREDMAP.ERB:45`；`ERB/MOVEMENTS/DRAW_MAP.ERB:55`；`ERB/MOVEMENTS/物件関連/PLACE_拠点別分岐.ERB:261`；R:1 /diagnostics/156,219,220,422 |
| AA 不是笼统“其他路径已消化” | 本轮明确有 136 个原声明以 `unproved frame formal AA` 拒绝：COLOREDMAPS 68、MOVEMENTS 66、DLC 2；这些声明没有任何存活布局。该异常合并了缺形状、秩不合、参数位不唯一等条件，单凭错误串不能倒推出是哪一项。 | `ERB/COLOREDMAPS/COLOREDMAP_00.ERB:1`、`ERB/MOVEMENTS/物件関連/00神社/MAP_00.ERB:11`、`ERB/DLC/大别墅.ERB:1`（声明；x6639,6866,6802）；`tools/n01/binary_pack.py:970–976,3229–3232` |
| 单布局也不计“3” | 只有一种已证布局时复用原块；单布局 REF 方法或已证明同形的过程还可能走既有 linked_layouts 路径。它们不生成 origins 项，不能由 3 或 5 倒推出数量。 | `tools/n01/w3_ref_closure.py:255–272,273–284`；`tools/n01/binary_pack.py:883–889,938–948,2955–2966` |
| 余 56 的逐项归因 | **UNVERIFIED**：指定输入无历史 59 项的 (声明路径、行、调用点、轴长) 对照表，也未输出每条边在哪个条件丢失。只能确认上游受阻、AA 未过形参校验及单布局不计数三种不同事实；不能将 59−3 强拆成“截断／条件未中／已由别路消化”的实测人数。 | `W3/wave58-fresh/native.etw.report.json:1`（3 个 REF 聚合字段）；`s13-final-direct.log:1–10`；`tools/n01/w3_ref_closure.py:180–203,227–236,255–266`；`tools/n01/binary_pack.py:3317–3322` |
