| 19c：wave61 具名首拒 | 结论／计算口径 | 定位 |
| --- | --- | --- |
| 证据记法 | ERB/ 相对 PA_SOURCE；E/ 是 Emuera 树 ff3ce7e090f33c8f935878765e345e9cf1b8904c。J 是单行 JSON；X[i]、D[i] 分别代表 J:1#/exclusions/i、J:1#/diagnostics/i（零基）。 | `W3/wave61-fresh/native.etw.report.json:1`；`dot-briefs/18c-s15-wave2-anchors.md:3–4` |
| 分母 | 按（原件路径，函数头行）去重，排除仅路由记录；3,149 个 blocked dependency 壳中剔除 18a 已凭具名首拒归属的 192 个。在余下 **2,957 壳 / 1,182 个直接目标名**内统计；不是新出现的独立拒因。 | `dot-briefs/18a-wave61-fanout-and-buckets.md:4–5,24–26`；`W3/wave61-fresh/native.etw.report.json:1#/exclusions` |
| 复算 | 直接目标＝首拒冒号后的完整名称，大小写折叠。第二遍按原件有效 @ 声明反查（先剔除 SKIPSTART…SKIPEND），用相同路径＋头行连接 X：具名壳继续追；callee 取同位置诊断 via 最后一项；到直接拒绝即停。未具报的生成/特化端点不猜。 | `E/Scripts/Emuera/GameProc/ErbLoader.cs:263–279,348–363`；`ERB/ビジュアル関連/STYLE_EFFECTS.ERB:1,504,548`；`ERB/魔改内容/PRINT系/String_Layout_&_Format.ERB:342,397`；`X[21145]`、`X[21146]` |
| 收支 | **2,953** 壳（1,180 个直接名）可归到 **180** 处首拒；**4** 壳（2 名）没有可对齐终点。前 15 个直接名占 **1,135**；其余 1,167 个名共 1,822 壳。一壳一票；共享终点不重复计数，不能换算成修复后净编通数。 | `W3/wave61-fresh/native.etw.report.json:1#/exclusions`；`dot-briefs/18a-wave61-fanout-and-buckets.md:24–26`；`X[6592]`、`X[11949]` |

| 名次／直接目标 | 直接壳数 | 身份；沿首拒追至终点（非调用频次） | 原件:行与报告零基索引【壳 → 目标 → 后继】 |
| --- | --- | --- | --- |
| 1 · `RECOVER` | 128 | 系统恢复；直接叶，尾跳 RECOVER_BASE 签名不合。 | `ERB/COMMON.ERB:602`；`X[6397]`→`X[6396]` |
| 2 · `FSYN_CN` | 113 | 共享中文同义词；转 SPLIT_SINGLE，不是两个修复点。 | `ERB/魔改内容/TRANSLATION/SYNONYMS_CN.ERB:16`；`ERB/fromEN/MISC.ERB:488`；`X[6761]`→`X[21169]`→`X[6819]` |
| 3 · `KOJO_OPTION_ITEM` | 103 | 作者选项的共享菜单；转 SPLIT_SINGLE，不是某位作者的专属叶。 | `ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB:1273`；`ERB/fromEN/MISC.ERB:488`；`X[7408]`→`X[6834]`→`X[6819]` |
| 4 · `睡眠時間` | 102 | 系统睡眠时间；转 睡眠時間２，后者命中 impure debug-if。 | `ERB/COMMON.ERB:1023`；`ERB/COMMON.ERB:1060`；`X[6352]`→`X[6399]`→`X[6400]` |
| 5 · `K17_RS` | 101 | K17 作者本地叶；动态分隔符＋临时帧，范围证明失败。 | `ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_追加ライブラリ.ERB:700`；`X[9370]`→`X[9602]` |
| 6 · `PRINT_MALE_CN` | 90 | 共享语法输出；转 SPLIT_SINGLE。 | `ERB/魔改内容/TRANSLATION/GRAMMAR_CN.ERB:60`；`ERB/fromEN/MISC.ERB:488`；`X[6734]`→`X[21168]`→`X[6819]` |
| 7 · `K53_AUTO_PVOICE` | 79 | K53 作者入口；下游 add_heart 写共享 A 被拒。 | `ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ/追加ファイル/自動喘ぎ/K53_自動喘ぎ.ERB:399`；`ERB/口上・メッセージ関連/個人口上/053 Tewi [てゐ]/てゐ/追加ファイル/自動喘ぎ/K53_自動喘ぎ用関数.ERB:111`；`X[13255]`→`X[13444]`→`X[13445]` |
| 8 · `MUTUAL_KISS` | 78 | 系统共享；ADD_KISS → AddEXP → QOL_ADDEXP，读 EXPNAME 被拒。 | `ERB/COMMON.ERB:3747`；`ERB/魔改内容/Misc.ERB:545`；`X[6901]`→`X[6409]`→`X[6915]`→`X[21138]`→`X[21136]` |
| 9 · `K36_BOYO` | 76 | K36 作者中继；PRINT_MALE_CN → SPLIT_SINGLE。 | `ERB/口上・メッセージ関連/個人口上/036 Orin [お燐]/英语区猫燐/M_KOJO_K36_FUNC.ERB:3`；`ERB/fromEN/MISC.ERB:488`；`X[11435]`→`X[11434]`→`X[21168]`→`X[6819]` |
| 10 · `MOAN_CN` | 58 | 共享文本；RANDLIPS_NAMEHEART_INSERT → SPLIT_SINGLE。 | `ERB/魔改内容/TRANSLATION/SYNONYMS_CN.ERB:485`；`ERB/fromEN/lib/SYNONYMS.ERB:313`；`X[8563]`→`X[21170]`→`X[6907]`→`X[6819]` |
| 11 · `AddEXP` | 54 | 系统经验入口；转 QOL_ADDEXP；与 MUTUAL_KISS 同一终点。 | `ERB/魔改内容/Misc.ERB:615`；`ERB/魔改内容/Misc.ERB:545`；`X[6527]`→`X[21138]`→`X[21136]` |
| 12 · `GET_TALENTNAME` | 53 | 共用名称查询；本体 SPLIT 分隔符/类型拒绝，不能并入同名错误的 SPLIT_SINGLE。 | `ERB/ステータス表示関連/PRINT_TALENTNAME.ERB:426`；`X[6386]`→`X[7367]` |
| 13 · `IS_HERE` | 38 | 系统在场查询；本体 pure FINDELEMENT 被拒。 | `ERB/COMMON.ERB:3824`；`X[6679]`→`X[6410]` |
| 14 · `PATCHOULI_GASPING_VOICE` | 33 | K54 作者本体；TRYCALL SET_KOJOCOLOR 的静态目标未证。 | `ERB/口上・メッセージ関連/個人口上/054 Patchouli [パチュリー]/ぱちぇ/M_KOJO_K54_イベント.ERB:2125`；`X[13624]`→`X[13616]` |
| 15 · `K17_AUTO_PVOICE` | 29 | K17 作者中继；K17_SPLIT_SHUFFLE 的 SPLIT，非 K17_RS。 | `ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_喘ぎ.ERB:167`；`ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_追加ライブラリ.ERB:909`；`X[9401]`→`X[9580]`→`X[9607]` |

| 终点口径（只计本批 2,957 壳） | 判读 | 定位 |
| --- | --- | --- |
| 优先查的三个共享终点 | **SPLIT_SINGLE 839；QOL_ADDEXP 232；RECOVER 231**，合计 1,302 个不同壳。其中 113＋103＋90 只是直接指向三个共享入口的壳，不能另加到 839 上。三者都不是 SYSTEM_TITLE 入口。 | `ERB/fromEN/MISC.ERB:480,484,488`；`ERB/魔改内容/Misc.ERB:532,545`；`ERB/COMMON.ERB:593,602`；`X[6819]`、`X[21136]`、`X[6396]` |
| 其他隐藏汇点 | 睡眠時間２ 191；K53 add_heart 163；K17_RS 162；GET_TALENTNAME 79；IS_HERE 78；PATCHOULI_GASPING_VOICE 66。共同报 SPLIT 不等于同一函数，write A 等能力首拒也不是放权许可。 | `ERB/COMMON.ERB:1035,1060,3820,3824`；`ERB/口上・メッセージ関連/個人口上/017 Alice [アリス]/アリス/追加ファイル/M_KOJO_K17_追加ライブラリ.ERB:692,696,700`；`X[13445]`、`X[9602]`、`X[7367]`、`X[6410]`、`X[13616]` |
| 18a 已归属／新辨认 | 用（源路径，终点行）和 18a 已有显式 via 或 192 壳唯一终点对照：**172 壳／17 点**回到已知终点（如 カラーマトリクス初期化 63、TFDC_ROUTE 39、TFDF_ROUTE 33）；**2,781 壳／163 点**是该对照集中未列入的终点。K59、K69_CALLKOJO、GET_BASE_RESOURCE 在本批无新可归属壳。 | `dot-briefs/18a-wave61-fanout-and-buckets.md:24–26,30–32,35,39`；`ERB/グラフィック表示ライブラリ/グラフィック合成.ERB:168`；`X[7970]`、`X[7971]`；`W3/wave61-fresh/native.etw.report.json:1#/diagnostics` |
| 余 4 壳：目标名已知，叶子未证 | ASK_CHOICES 3；PRINT_GROUP 1。两个本体都接文本 REF；各自原件声明头在 X 没有直接拒绝记录。ASK_BUTTONS:89 是另一函数；不能把其 refChoices 错归 ASK_CHOICES，也不能凭包的 REF 总数判定原因。 | `ERB/NEWGAME/NEWGAME_UTILS.ERB:38–48,89–90`；`ERB/COMMON.ERB:2692–2696`；`X[6592]`、`X[6593]`、`X[6594]`、`X[6595]`、`X[11949]` |

| 300×40：是否影响启动／W4 | 原件与影响 | 定位 |
| --- | --- | --- |
| 矩阵归属 | **系统周回继承**，不是 K49/K18 的作者私有数组。@強行開始新的游戏 持有整数 DYNAMIC PREV_PANTSU[300,40]；BACKUP 的第 5 参、RESTORE 的第 3 参均为二维 REF，清除前后以同一 owner 保存／还原每人 CFLAG[100..139]。口上继承槽及选择器用另两个一维数组。 | `ERB/NEWGAME/強くてニューゲーム.ERB:5,8–14,31–34,47–56,74–76,95–98,205–215,227–236` |
| 当前首拒不是矩阵 | 12,000 格超过 1,000 格证明上限；BACKUP 快照首拒首先是 PREV_BASE（3 格）。周回总入口快照则先选 RESTORE → WIFE_THE_DUST_PROCESSING:60（character-file-name）。与数组上限是不同阻断；不能用修掉其中一个宣称周回打通。 | `ERB/NEWGAME/強くてニューゲーム.ERB:8–13,31–33,47–54,247`；`ERB/fromEN/Addition/Marriage/Add_Wife the Dust.ERB:60`；`dot-briefs/18c-s15-wave2-anchors.md:46`；`X[6596]`、`D[427]` |
| 首次冷启动：非必需 | 标题新开走 RESETDATA／ADDCHARA／BEGIN FIRST → EVENTFIRST → 普通 NEWGAME → BEGIN SHOP；不是周回函数。当前 titleFailure 的 via 为 TITLE:115 → EVENTFIRST:30 → USERSHOP:325 → COM447:77 → NAME_FROM_PLACE:261，未经过矩阵。 | `ERB/TITLE.ERB:93–115`；`ERB/SYSTEM.ERB:8–12,27–30`；`ERB/NEWGAME/NEWGAME.ERB:4`；`D[471]` |
| 引擎扩展后的可达闭包：有条件可达 | SHOP 等输入后引擎把选择交给 USERSHOP。-400 → OPTION → 200，或 400 → QOL_OPTION 页面注册并动态调用 QOL_BITE_THE_DUST；均有 DAY>124、倍率未启用、确认条件。故静态全分支不能排除，但普通新档启动不依赖它。 | `E/Scripts/Emuera/GameProc/Process.State.cs:48–52`；`E/Scripts/Emuera/GameProc/Process.SystemProc.cs:763–768`；`ERB/SHOP関連/SHOP.ERB:391–394`；`ERB/SHOP関連/OPTION.ERB:36–40,63–75`；`ERB/魔改内容/qol/qol_option.ERB:86–89,98–111,249–259` |
| W4 有效链：49/2，NK | 古明地觉试制版原件槽 2 声明 _NK 且 RETURN 1。COM300 正文 → 子正文 → 条件满足时 RESTART_310 → 确认后周回。D[3372] 也实列这条边。保持拒绝影响该作者的条件重启分支，不等于当前运行已选中此作者，也不是全体作者都受阻。 | `ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉_试制口上v0.053/一般/M_KOJO_K49_310_初期处理.ERB:22–33`；`ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉_试制口上v0.053/一般/M_KOJO_K49_310_会话.ERB:18–30,35–41`；`ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉_试制口上v0.053/自作/M_KOJO_K49_310_重启.ERB:1–5,16–28,34–36`；`D[3372]`、`D[3375]` |
| W4 假阳性：18 | Lilystory2 的 CASE 13 虽写有调用，但文件第 1 行 SKIPSTART 至 2706 SKIPEND，E 不加载该体；不计活跃莉莉白调用。原件 ERB/ERH 直接调用周回共 4 个文本位置：2 个系统、1 个有效作者、1 个整段跳过。 | `ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/Lilystory2.ERB:1–2,2601–2603,2706`；`E/Scripts/Emuera/GameProc/ErbLoader.cs:263–279,348–363`；`ERB/SHOP関連/OPTION.ERB:75`；`ERB/魔改内容/qol/qol_option.ERB:111`；`ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/古明地觉_试制口上v0.053/自作/M_KOJO_K49_310_重启.ERB:36` |
| 处置 | **保留 1,000 格硬拒**。普通 title 启动没有扩大上限的依据；将系统周回和 49/2 重启标为受影响，勿截断到 1,000 格、按每行分别计限或假装成功。 | `dot-briefs/18c-s15-wave2-anchors.md:46`；`ERB/NEWGAME/強くてニューゲーム.ERB:12,95–96,227–233`；`D[471]`、`D[3372]` |
