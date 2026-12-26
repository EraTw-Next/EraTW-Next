| 17b · Wave58 值输出首拒 | 核验结果 | 定位 |
|---|---|---|
| 路径 | 下表 ERB 相对原件根 P＝`D:/AI_studio/ERATW-NEXT/eraTW4.981-261127-SHISHASOSEI-ref/`；E＝上游提交 `ff3ce7e090f33c8f935878765e345e9cf1b8904c:Scripts/Emuera/`；tools、packages、integrations 相对主仓。R＝指定单行 JSON，x 为 /exclusions/ 的零基下标。 | `W3/wave58-fresh/native.etw.report.json:1`；`E/GameProc/Function/Instraction.Child.cs:42–47` |
| 分母 | 仅计 reason 完整匹配 `SPEC_CONFLICT: <函数>:<语句行>: print-values` 的本体；每个 (原路径, 声明行) 仅一项；45 条与 unitFailures 的 45 个各 1 次条目对应。表末逐项列明。 | `dot-briefs/16a-wave58-buckets-and-ref-gap.md:5,13`；`W3/wave58-fresh/native.etw.report.json:1` /unitFailures、/exclusions |
| 形态 | **45/45 均为无后缀 PRINTV**；不是 PRINTVL、PRINTVW 或格式串。三类：五实参 LV 模板 42（乘 1/2/3：24/8/10）、三实参比例 1、单实参数字 2（MARK/CFLAG 各 1）。这些是首拒的 45 个单元，并非全原件只有 45 条 PRINTV；按这些声明至下一 @ 的物理文本计有 740 行行首 PRINTV，不代表 740 个独立解锁。 | `W3/wave58-fresh/native.etw.report.json:1` /exclusions/7132…10164（仅逐项表所列）；`ERB/コマンド関連/COMORDER.ERB:3–7` |
| LV×1 / ×2 / ×3 | 拼接文字 LV、实时读取 ABL:欲望、文字左括号、再次读取同一槽后乘原常量、文字右括号；例 ABL=3、系数 2 → `LV3(6)`。五项按原序求值，不把两个源表达式合一，不附空格或换行。 | `ERB/コマンド関連/COMF/COMF120 クンニ強制.ERB:92`；`ERB/コマンド関連/COMF/COMF122 助手を犯させる.ERB:23`；`ERB/コマンド関連/COMF/COMF13 アナル開帳.ERB:110` |
| 比例 | 输出 `(` + 十进制整数 `(30 * FLAG:催眠強度) / 100` + `)`；保留乘除顺序及整数截断。累计 A、前段文字和 S 的赋值是相邻独立指令，不拼入本操作。 | `ERB/コマンド関連/COMORDER.ERB:3–8`；`tools/n01/kojo_core.py:178–199` |
| 单项 | MARK 的命名索引与 CFLAG 的显式双轴（18、1108）仍走原绑定；只输出该值。两处都接在相邻前后输出之间；不可擅加 LV、刷新、换行或等待。 | `ERB/ステータス計算関連/ABL/ABLUP99.ERB:42–44`；`ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/m_kojo_k18_イベント.erb:4881–4883` |
| E 词法、类型 | PRINTV 专用单引号只标志文字开始，到下个未转义逗号或行尾，不成对；逗号不输出。反斜杠按 ReadString 解码；文字里的分号非注释。其他项按表达式解析，列表中间的空项拒绝；不要把已经解出的文字再作 PRINTFORM 二次解释。 | `E/Sub/LexicalAnalyzer.cs:553–598,1033–1054`；`E/GameProc/Function/ArgumentBuilder.cs:454–469`；`tools/n01/compiler.py:919–973` |
| E 的运行顺序 | 先查 SkipPrint，跳过即不读任何实参；否则使用用户样式和当前颜色，逐项依次求值，数值 ToString、字符串原样，拼成一串只输出一次。无 L/W 无换行、无读键；E 可读 float，但这 45 行只有文字与整数，不据此扩充 v1 类型。 | `E/GameProc/Function/Instraction.Child.cs:42–48,97–111,120–143,162–170`；`E/GameData/Expression/ExpressionMediator.cs:60–74`；`E/GameData/Function/Creator.Method.cs:532–543` |
| 首拒落点 | 编译器已产 `Op("print-values", tuple, at)`；core 既有 _OUTPUT 不含该 kind，落入默认 CoreLoweringError；打包器只是记录异常。不是源 ERB 语法错，也不是 v1 缺渲染能力。 | `tools/n01/compiler.py:281,4851–4856`；`tools/n01/kojo_core.py:16–19,748–754,1396–1406,1661–1663`；`tools/n01/binary_pack.py:3205–3213` |
| 最小改 1 / 2：降级 | 仅原件 `not unit.author and k == "print-values"`：计数在既有 1 基础上 +1，发射 `Branch(ISSKIP ? 原后继 : 下一节点)`，再发 `Say(body.template(Format(v)), style=0, flags=2, next=原后继)`；两节点都带原 at。Format 仅包住已解析的 tuple，不能把 tuple 整体交给 expr，也不逐项发 Say。 | `tools/n01/kojo_core.py:666–675,1087–1094,1168–1171,1396–1406,1554–1558`；`tools/n01/terms.py:2768–2769` |
| 最小改 2 / 2：能力收集 | 在原件要求集中像已有 print guard 一样登记零参 ISSKIP；槽/算式继续按 tuple 递归采集，不新设 print-values 宿主服务，不直接把它塞进 _PRINT_EFFECTS（后者会注册服务签名）。不改作者权限、纯度和 wait 边界；这 45 个原件首拒不要求新增方法/浮点/后缀契约。 | `tools/n01/binary_pack.py:376–382,480–496,557–559,647–663`；`tools/n01/kojo_core.py:292–305,1163–1167`；`tools/n01/compiler.py:4851–4855` |
| 复用 v1，不改字节 | Say(tag 1)+Branch(tag 2)，文字片段用 tag 1，实时插值用 tag 2 / format=0；引擎时序为先 Render/Eval 再调用宿主 Say，故宿主自身 SkipPrint 检查太晚，不能代替上述 Branch。宿主 0 样式、flags=2 对应续写；沿用现有整数十进制渲染，不另加 opcode/写端/加载器。 | `tools/n01/binary_pack.py:2148–2156,2202–2218`；`packages/kojo-core/Execution.cs:210–221,298`；`integrations/gemuera/N01Instructions.cs:1597–1624` |
| 交付边界 | 实测净解锁数不等于 45：报告只给当前各自首拒，后续依赖或正文内其他操作仍可能拒绝；本表给的是能去掉该首拒的编码规格，未做运行验收。 | `tools/n01/binary_pack.py:3209–3213,3222–3232`；`W3/wave58-fresh/native.etw.report.json:1` /unitFailures、/exclusions |

| R:1 /exclusions/x | 形态 | 原件 P/ 路径:首拒语句行 | 函数（声明行） |
|---:|---|---|---|
| 7132 | LV×1 | `ERB/fromEN/Custom_Commands/Add_CUSTOM_COM228 脇コキ.ERB:108` | `add_custom_can_com228`（85） |
| 7458 | LV×1 | `ERB/コマンド関連/COMF/COMF120 クンニ強制.ERB:92` | `can_com120`（73） |
| 7459 | LV×2 | `ERB/コマンド関連/COMF/COMF122 助手を犯させる.ERB:23` | `com122`（5） |
| 7460 | LV×1 | `ERB/コマンド関連/COMF/COMF124 手淫する.ERB:117` | `can_com124`（95） |
| 7461 | LV×1 | `ERB/コマンド関連/COMF/COMF125 愛撫させる.ERB:103` | `can_com125`（83） |
| 7462 | LV×3 | `ERB/コマンド関連/COMF/COMF13 アナル開帳.ERB:110` | `can_com13`（90） |
| 7463 | LV×1 | `ERB/コマンド関連/COMF/COMF140 イラマチオ.ERB:140` | `can_com140`（117） |
| 7464 | LV×1 | `ERB/コマンド関連/COMF/COMF145 アナル奉仕.ERB:81` | `can_com145`（62） |
| 7465 | LV×1 | `ERB/コマンド関連/COMF/COMF150 胸の谷間を犯す.ERB:105` | `can_com150`（82） |
| 7466 | LV×2 | `ERB/コマンド関連/COMF/COMF185 助手を犯す.ERB:23` | `com185`（5） |
| 7470 | LV×1 | `ERB/コマンド関連/COMF/COMF192 排卵誘発剤.ERB:74` | `can_com192`（53） |
| 7472 | LV×1 | `ERB/コマンド関連/COMF/COMF20 キス.ERB:117` | `can_com20`（94） |
| 7476 | LV×1 | `ERB/コマンド関連/COMF/COMF511 二本フェラ.ERB:93` | `can_com511`（75） |
| 7480 | LV×3 | `ERB/コマンド関連/COMF/COMF62 正常位アナル.ERB:159` | `can_com62`（126） |
| 7482 | LV×3 | `ERB/コマンド関連/COMF/COMF63 後背位アナル.ERB:152` | `can_com63`（118） |
| 7485 | LV×3 | `ERB/コマンド関連/COMF/COMF66 騎乗位アナル.ERB:132` | `can_com66`（109） |
| 7489 | LV×3 | `ERB/コマンド関連/COMF/COMF69 対面座位アナル.ERB:141` | `can_com69`（116） |
| 7491 | LV×3 | `ERB/コマンド関連/COMF/COMF70 背面座位アナル.ERB:142` | `can_com70`（118） |
| 7492 | LV×3 | `ERB/コマンド関連/COMF/COMF8 秘貝開帳.ERB:110` | `can_com8`（90） |
| 7493 | LV×1 | `ERB/コマンド関連/COMF/COMF80 手淫.ERB:104` | `can_com80`（81） |
| 7494 | LV×1 | `ERB/コマンド関連/COMF/COMF81 フェラチオ.ERB:167` | `can_com81`（145） |
| 7495 | LV×1 | `ERB/コマンド関連/COMF/COMF82 パイズリ.ERB:110` | `can_com82`（87） |
| 7496 | LV×2 | `ERB/コマンド関連/COMF/COMF83 素股.ERB:105` | `can_com83`（82） |
| 7497 | LV×1 | `ERB/コマンド関連/COMF/COMF84 泡踊り.ERB:115` | `can_com84`（92） |
| 7498 | LV×1 | `ERB/コマンド関連/COMF/COMF85 足コキ.ERB:95` | `can_com85`（72） |
| 7499 | LV×1 | `ERB/コマンド関連/COMF/COMF88 バキュームフェラ.ERB:115` | `can_com88`（93） |
| 7501 | LV×1 | `ERB/コマンド関連/COMF/COMF90 アナル愛撫される.ERB:80` | `can_com90`（61） |
| 7502 | LV×1 | `ERB/コマンド関連/COMF/COMF91 アナル舐めされる.ERB:82` | `can_com91`（63） |
| 7503 | LV×2 | `ERB/コマンド関連/COMF/COMF92 Ａ正常位される.ERB:115` | `can_com92`（89） |
| 7504 | LV×2 | `ERB/コマンド関連/COMF/COMF93 Ａ後背位される.ERB:115` | `can_com93`（90） |
| 7505 | LV×2 | `ERB/コマンド関連/COMF/COMF94 Ａ騎乗位する.ERB:121` | `can_com94`（95） |
| 7683 | 比例 | `ERB/コマンド関連/COMORDER.ERB:6` | `com_order`（1） |
| 7684 | LV×2 | `ERB/コマンド関連/SCOMF/SCOMF1 シックスナイン.ERB:230` | `can_scom1`（207） |
| 7685 | LV×2 | `ERB/コマンド関連/SCOMF/SCOMF10 ダブル素股.ERB:129` | `can_scom10`（106） |
| 7686 | LV×1 | `ERB/コマンド関連/SCOMF/SCOMF11 ダブルパイズリ.ERB:123` | `can_scom11`（104） |
| 7687 | LV×1 | `ERB/コマンド関連/SCOMF/SCOMF12 パイズリフェラ.ERB:117` | `can_scom12`（94） |
| 7688 | LV×3 | `ERB/コマンド関連/SCOMF/SCOMF13 交互挿入.ERB:196` | `can_scom13`（171） |
| 7691 | LV×3 | `ERB/コマンド関連/SCOMF/SCOMF16 アナル交互挿入.ERB:169` | `can_scom16`（144） |
| 7692 | LV×1 | `ERB/コマンド関連/SCOMF/SCOMF19 授乳プレイ.ERB:156` | `can_scom19`（135） |
| 7693 | LV×3 | `ERB/コマンド関連/SCOMF/SCOMF4 乱れ牡丹.ERB:142` | `can_scom4`（118） |
| 7694 | LV×1 | `ERB/コマンド関連/SCOMF/SCOMF5 手淫フェラ.ERB:36` | `can_scom5`（17） |
| 7699 | LV×1 | `ERB/コマンド関連/SCOMF/SCOMF8 ６９パイズリ.ERB:110` | `can_scom8`（91） |
| 7701 | LV×1 | `ERB/コマンド関連/SCOMF/SCOMF9 ダブルフェラ.ERB:138` | `can_scom9`（115） |
| 7785 | MARK | `ERB/ステータス計算関連/ABL/ABLUP99.ERB:43` | `ablup99`（31） |
| 10164 | CFLAG | `ERB/口上・メッセージ関連/個人口上/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/m_kojo_k18_イベント.erb:4882` | `m_kojo_tokicoli_event_k18_25`（4740） |
