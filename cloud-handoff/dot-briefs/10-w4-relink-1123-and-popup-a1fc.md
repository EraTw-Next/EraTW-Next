| 审计口径 | 冻结快照、实读路径与计数规则 |
| --- | --- |
| 路径 | R=PA_SOURCE；P=R/ERB/口上・メッセージ関連；K=P/個人口上；S=K/049 Satori [さとり]/天空录觉；F=S/FONT_AA(通用字符画).erb；H=S/M_KOJO_K49_イベント.ERB；M=P/KOJO_MESSAGE.ERB；T=tools/n01；G=integrations/gemuera（`F:2`；`H:62`；`M:106`）。 |
| 账本 | W=D:/AI_studio/ERATW-NEXT-work/phase-a；C=W/W1/missing.csv:1–1548；J=W/W3/wave41-fresh/native.etw.report.json:1（单行 JSON，ex 下标从 0 起）；09=W/dot-briefs/09-w4-author-159-and-missing-clusters.md:8–18。B=T/binary_pack.py，以下行号来自当前实读本 SHA-256 1831cd038b09…。 |
| 分母与主因 | C 与 J.nonExecutable 逐段联结 ID、路径、首末行，并核 101 份原件 SHA-256 和 1,123 个头；每项同址 J.exclusions=unresolved source/event。真正共同首拒是 T/pack.py:430–443、T/kojo_candidate.py:1858–1877；下表按已证实的入边/正文绑定方式排互斥施工桶，不把旧 coverage 的 ambiguous 解释成当前都重号。 |
| 独立集合 | 1,098 NO_BOUND_TARGET＋25 CHANGED_BODY＝1,123；三妖精 125/35/28＝188，已包含。另 35 段来自 205 个已编译 ORIGINAL_AUTHOR，只拒事件发布，不与 1,123 相加作缺正文分母。C:2–1548；09:10–18；J:1 originalIntervals/exclusions；B:2334–2357,2393–2405。 |

| 互斥补链共因／筛选规则 | 段数〔K5/K6/K7〕 | 原件代表／W1 行 | 批量处理：代码修改点与边界 |
| --- | --- | --- | --- |
| 历史歧义事件缺独立正文；coverage:event:ambiguous；按活动作者本 | 325〔0/0/0〕 | `K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:249`；C:12 | K49 さとり 298、天空录觉 5，K66 假酒版 22；从 T/trace_sources.py:443–460,650–657 分出按原址补编的 event，T/kojo_candidate.py:1736–1748 以演员、作者、规范键和原件段对应；真重复留拒，禁按全局同名选首个。 |
| 同文件私有被调段；实体调用 175／表达式方法 46 | 221〔73/8/5〕 | `K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:222` → `K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:224`；C:11 | T/trace_sources.py:410–421,481–486 → T/kojo_candidate.py:1725–1730；按调用点、同书同文件声明及实参类型补私有依赖；B:2272–2279,2291–2301 校验唯一和方法/过程，不发布为玩家事件。 |
| IRAI 作者入口族；IRAI 根 19／数字子分支 189 | 208〔1/1/1〕 | `K/023 Youmu [妖夢]/妖夢別人改変版/M_KOJO_K23_1_依頼.ERB:7`；C:225 | M:780–786 传角色场景与委托号；所示原件:14–21 再按名字／编号分派。T/trace_sources.py:461–472 + T/kojo_delta.py:154–165：根绑定原作者，子目标纳入书内实际分派，不能逐个伪装成无参公共根。 |
| K69 双字符串转发；调用证据含中间 K69_CALLKOJO | 89〔0/0/0〕 | `K/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_日常系コマンド.ERB:36` → `K/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/派生口上/M_KOJO_K69_1_日常系コマンド_拡張.ERB:11`；C:532 | 原书 M_KOJO_K69_1_拡張.ERB:496,515,522,529,536,543,550：空/非空派生后缀及不同实参数签名；T/trace_sources.py:398–409,422–424 对接书内有限目标，不能把两个常量相连后当唯一无条件目标。 |
| 同书跨文件被调段；直接过程 59／表达式方法 5 | 64〔28/1/1〕 | `K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE.ERB:2467` → `K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE_TEXT.ERB:2`；C:2 | T/trace_sources.py:410–421,481–486 → B:2272–2279,2291–2301：同作者书内跨文件解析并保存提供者 SHA/行段；不是跨作者授权，不把 helper 发布为事件。 |
| MESSAGECHECK 判定入口；含 COUNTER 变体 | 50〔5/4/4〕 | `S/M_KOJO_K49_コマンド300~日常系.erb:179`；C:93 | M:239–245,1244–1250；T/kojo_delta.py:162–165 明确排除 MESSAGECHECK 作为正文事件；在 T/trace_sources.py:469–472 所认的检查角色接真实前置判定、沿用 RESULT，绝不当台词重复调用。 |
| COM 名称／可用性入口；COM_NAME、COM_ABLE、CAN_COM | 35〔13/10/10〕 | `K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_THEME.ERB:1`；C:246 | 以 M:1069–1086 的真实用途区别显示名、可用性、带参检查；T/trace_sources.py:461–472/T/kojo_delta.py:154–165 为对应角色建专用入口，不把返回值当互动正文。 |
| SUCCESS_COM 结算判定；作者前缀不同、同一成功判定族 | 33〔0/0/0〕 | `K/049 Satori [さとり]/さとり/M_KOJO_K49_日常系コマンド.ERB:300`；C:256 | T/trace_sources.py:465–472 有识别，T/kojo_delta.py:21–22,154–165 未把 SUCCESS_COM 认作事件；对书内真实入口建立结算判定，保留 RESULT、入参和分支，不与 COM 文本合并。 |
| 新增事件缺已绑定正文；coverage:event:added | 33〔0/2/0〕 | `K/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_日記.ERB:765`；C:671 | T/trace_sources.py:455–460,654–657 → T/kojo_candidate.py:1736–1748：原址新增的 K6×2、K135×27、K142×2、K151×2 先独立取体，再按六键发布；不复用旧 U 标识。 |
| 原作者同名旧体已变更；BASE_ONLY_CHANGE / CHANGED_BODY | 25〔0/0/0〕 | `K/067 Keine [慧音]/TWけね/M_KOJO_K67_性交系コマンド.ERB:968`；C:685 | T/trace_sources.py:640–642 + T/pack.py:430–437：只用 PA_SOURCE 新 SHA/段独立编译，保留同角色作者身份；K23×15、K67×7、K99×2、K113×1，不以旧体标已覆盖。 |
| 公共自定义 COM 动态模板；author-dispatch，均来自 M:1080 | 17〔5/4/4〕 | `M:1080` → `K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_THEME.ERB:9`；C:249 | M:1079–1083 是 TRYCJUMPFORM，有 CATCH；T/trace_sources.py:425–442,476–480 只记活跃证据；在 T/kojo_candidate.py:1736–1748 同作用域生成有限臂，保留 CASE 2 的跳转/错误语义。 |
| D6 与 W1 双门同址；同物理段 2 条拒绝记录，只算一段 | 8〔0/0/0〕 | `K/125 Joon [女苑]/米歇尔制口上/M_KOJO_K125_弾幕勝負.ERB:40`；C:242 | C:242,652,656–659,726–727；J:1 nonExecutable 同址 D6:94/112/86/73/87/74/47/46 均 Tier 2。T/pack.py:434–443、T/kojo_candidate.py:1752–1757,1821–1823：二账同址同作者同步解决，不整批放开 D6。 |
| 三妖精跨角色私有边；真正跨书的 8 条首证据边 | 8〔0/5/3〕 | `K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE.ERB:2465` → `K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_PLACE_TEXT.ERB:2`；C:4 | 三本同作者不等于同域；T/kojo_candidate.py:1566–1589,1591–1618 现限定共享项/方向；按原件 K5 消费→K6/K7 提供、每个调用签名/正文摘要精确登记。B:2272–2295 不放开任意外书查找。 |
| 作者状态初始化／更新；FLAGSETTING／UPDATE | 5〔0/0/0〕 | `K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:83`；C:8 | M:614；T/trace_sources.py:461–472 与 T/kojo_delta.py:20–22,154–165：接选择器所属的初始化／更新回调，不在每次菜单渲染重跑。 |
| CUSTOM_EVENT 角色路由；作者入口而非普通标准 EVENT | 1〔0/0/0〕 | `K/077 Shizuha [静葉]/你好秋姑娘/M_KOJO_K77_自定义事件系.ERB:2`；C:1009 | M:129–149；T/trace_sources.py:461–472、T/kojo_delta.py:154–165：补实际 CUSTOM_EVENT 变体的选择/实参，而非把 CUSTOM 去掉与普通 EVENT 合并。 |
| 编号 selector 缺绑定；coverage:resolver:ambiguous | 1〔0/0/0〕 | `K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:69`；C:7 | C:7；T/kojo_delta.py:129–139,151–153、T/kojo_routes.py:71–79,100–122：按角色49与实际槽3记录 resolver 的返回/RESULTS，不能把 resolver 当普通 event 或伪造作者。 |
| 全量复算 | 1,123〔125/35/28〕 | C:2–1548；J:1 nonExecutable/exclusions；09:13–18 | 调用 382＝221＋89＋64＋8；历史事件/selector 359＝325＋33＋1；作者入口 332＝208＋50＋35＋33＋5＋1；公共模板 17，D6 8，旧体 25。下列分开的 35 个 program 不在本表。 |

| 35 个已编译 program／W1 行 | PA_SOURCE 真正的函数头 | 声明（原拼写） | 唯一可直接证实的共同拒绝点 |
| --- | --- | --- | --- |
| 归因与修法 | M:106,194–196,498；H:62–65；S 的 actor=49；K97 选择器见其事件文件:25–33 | 27 个 (I,I)，7 个 (S,I,I)，1 个 (I)；35/35 参数非空；不由模糊错误串推断作者冲突。 | B:2194–2198,2343–2357：program 已入表，但 not program.parameters 对 35/35 为假；G/KojoHost/PackageSession.cs:400–404,427–444 也拒带参根。保留守卫，按 M 的真实调用方桥接有类型参数/原默认值；不能置零或删形参。 |
| `F007.012`／C:49 | `H:380` | `@M_KOJO_SPEVENT_K49_1(ARG,ARG:1)` | J:1 exclusions[21246]；B:2352–2357（非空参数） |
| `F007.013`／C:50 | `H:418` | `@M_KOJO_SPEVENT_K49_2(ARG,ARG:1)` | J:1 exclusions[21247]；B:2352–2357（非空参数） |
| `F007.014`／C:51 | `H:613` | `@M_KOJO_SPEVENT_K49_3(ARG,ARG:1)` | J:1 exclusions[21248]；B:2352–2357（非空参数） |
| `F007.018`／C:55 | `H:1513` | `@M_KOJO_EVENT_K49_5(ARG,ARG:1)` | J:1 exclusions[21252]；B:2352–2357（非空参数） |
| `F007.019`／C:56 | `H:1545` | `@M_KOJO_EVENT_K49_6(ARG,ARG:1)` | J:1 exclusions[21253]；B:2352–2357（非空参数） |
| `F007.020`／C:57 | `H:1712` | `@M_KOJO_EVENT_K49_7(ARG,ARG:1)` | J:1 exclusions[21254]；B:2352–2357（非空参数） |
| `F007.021`／C:58 | `H:1917` | `@M_KOJO_EVENT_K49_8(ARG,ARG:1)` | J:1 exclusions[21255]；B:2352–2357（非空参数） |
| `F007.024`／C:61 | `H:2439` | `@M_KOJO_EVENT_K49_11(ARG,ARG:1)` | J:1 exclusions[21257]；B:2352–2357（非空参数） |
| `F007.025`／C:62 | `H:2525` | `@M_KOJO_EVENT_K49_12(ARG,ARG:1)` | J:1 exclusions[21258]；B:2352–2357（非空参数） |
| `F007.026`／C:63 | `H:2732` | `@M_KOJO_EVENT_K49_13(ARG,ARG:1)` | J:1 exclusions[21259]；B:2352–2357（非空参数） |
| `F007.027`／C:64 | `H:2778` | `@M_KOJO_EVENT_K49_14(ARG,ARG:1)` | J:1 exclusions[21260]；B:2352–2357（非空参数） |
| `F007.028`／C:65 | `H:2852` | `@M_KOJO_EVENT_K49_15(ARG,ARG:1)` | J:1 exclusions[21261]；B:2352–2357（非空参数） |
| `F007.029`／C:66 | `H:3189` | `@M_KOJO_EVENT_K49_16(ARG,ARG:1)` | J:1 exclusions[21262]；B:2352–2357（非空参数） |
| `F007.031`／C:68 | `H:4040` | `@M_KOJO_EVENT_K49_18(ARG,ARG:1)` | J:1 exclusions[21263]；B:2352–2357（非空参数） |
| `F007.032`／C:69 | `H:4263` | `@M_KOJO_EVENT_K49_19(ARG,ARG:1)` | J:1 exclusions[21264]；B:2352–2357（非空参数） |
| `F007.033`／C:70 | `H:4429` | `@M_KOJO_EVENT_K49_20(ARG,ARG:1)` | J:1 exclusions[21265]；B:2352–2357（非空参数） |
| `F007.034`／C:71 | `H:4582` | `@M_KOJO_EVENT_K49_21(ARG,ARG:1)` | J:1 exclusions[21266]；B:2352–2357（非空参数） |
| `F007.035`／C:72 | `H:4770` | `@M_KOJO_EVENT_K49_22(ARG,ARG:1)` | J:1 exclusions[21267]；B:2352–2357（非空参数） |
| `F007.036`／C:73 | `H:5605` | `@M_KOJO_EVENT_K49_23(ARG,ARG:1)` | J:1 exclusions[21268]；B:2352–2357（非空参数） |
| `F007.037`／C:74 | `H:5683` | `@M_KOJO_EVENT_K49_24(ARG,ARG:1)` | J:1 exclusions[21269]；B:2352–2357（非空参数） |
| `F007.038`／C:75 | `H:5736` | `@M_KOJO_EVENT_K49_25(ARG,ARG:1)` | J:1 exclusions[21270]；B:2352–2357（非空参数） |
| `F007.039`／C:76 | `H:5784` | `@M_KOJO_EVENT_K49_26(ARG,ARG:1)` | J:1 exclusions[21271]；B:2352–2357（非空参数） |
| `F007.040`／C:77 | `H:6068` | `@M_KOJO_EVENT_K49_27(ARG,ARG:1)` | J:1 exclusions[21272]；B:2352–2357（非空参数） |
| `F007.041`／C:78 | `H:6213` | `@M_KOJO_EVENT_K49_28(ARG,ARG:1)` | J:1 exclusions[21273]；B:2352–2357（非空参数） |
| `F007.042`／C:79 | `H:6512` | `@M_KOJO_EVENT_K49_29(ARG,ARG:1)` | J:1 exclusions[21274]；B:2352–2357（非空参数） |
| `F007.043`／C:80 | `H:6558` | `@M_KOJO_EVENT_K49_30(ARG,ARG:1)` | J:1 exclusions[21275]；B:2352–2357（非空参数） |
| `F024.018`／C:494 | `S/M_KOJO_K49_絶頂.ERB:1725` | `@M_KOJO_MESSAGE_PALAMCNG_F_K49(ARG)` | J:1 exclusions[21442]；B:2352–2357（非空参数） |
| `F040.012`／C:673 | `K/097 Seija [正邪]/OwO自制正邪/NO.1M_KOJO_K97_OwO_事件系.ERB:1215` | `@M_KOJO_OwO_EVENT_K97_12(ARG,ARG:1)` | J:1 exclusions[26927]；B:2352–2357（非空参数） |
| `F094.012`／C:1120 | `S/M_KOJO_K49_育児イベント.ERB:126` | `@M_KOJO_EVENT_K49_CHILD_RAISING_登下校(ARGS,ARG,ARG:1)` | J:1 exclusions[21444]；B:2352–2357（非空参数） |
| `F094.013`／C:1121 | `S/M_KOJO_K49_育児イベント.ERB:137` | `@M_KOJO_EVENT_K49_CHILD_RAISING_食事(ARGS,ARG,ARG:1)` | J:1 exclusions[21445]；B:2352–2357（非空参数） |
| `F094.014`／C:1122 | `S/M_KOJO_K49_育児イベント.ERB:150` | `@M_KOJO_EVENT_K49_CHILD_RAISING_BATH(ARGS,ARG,ARG:1)` | J:1 exclusions[21446]；B:2352–2357（非空参数） |
| `F094.015`／C:1123 | `S/M_KOJO_K49_育児イベント.ERB:161` | `@M_KOJO_EVENT_K49_CHILD_RAISING_SLEEPING(ARGS,ARG,ARG:1)` | J:1 exclusions[21447]；B:2352–2357（非空参数） |
| `F094.016`／C:1124 | `S/M_KOJO_K49_育児イベント.ERB:172` | `@M_KOJO_EVENT_K49_CHILD_RAISING_OYASUMI(ARGS,ARG,ARG:1)` | J:1 exclusions[21448]；B:2352–2357（非空参数） |
| `F094.017`／C:1125 | `S/M_KOJO_K49_育児イベント.ERB:177` | `@M_KOJO_EVENT_K49_CHILD_RAISING_TOY(ARGS,ARG,ARG:1)` | J:1 exclusions[21449]；B:2352–2357（非空参数） |
| `F094.018`／C:1126 | `S/M_KOJO_K49_育児イベント.ERB:188` | `@M_KOJO_EVENT_K49_CHILD_RAISING_OTHER(ARGS,ARG,ARG:1)` | J:1 exclusions[21450]；B:2352–2357（非空参数） |

| K49 全部字面直调（不计注释／SKIP） | 原件调用行 → 实参 ARG（同一路径内） | 父段 Wave41 状态（按物理函数头，不以文件为粒度） |
| --- | --- | --- |
| 75 处、14 文件、47 个父体；不是 75 条已可玩路线 | 逐头与 J:1 exclusions 左联；H:2084,2535,4884，S/M_KOJO_K49_イベント_会话.erb:6 是注释，不把 65535 计入。 | 42 个正文被拒（63 个调用点）；2 个已编译但拒发布（8 点）；3 个父体无同址拒绝（4 点）。F:2 是被调者；J:1 bootable=false，不据此声称已显示。 |
| `H` | 2084→351、2195→15、2535→12、4780→9、4884→1003、4939→1000、4989→1001、5009→1002、5046→1004、5092→1003 | 正文拒编:2048；已编译但拒发布:2525,4770（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_1001(UPDATE.erb` | 54→1100 | 正文拒编:4（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_1022(阿空的画).erb` | 14→1117 | 无同址拒绝:6（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_1500(杂谈集).erb` | 43→1005、2186→1005 | 无同址拒绝:4（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_DANMAKU(弹幕战斗模板).ERB` | 698→1101、708→1102、719→1103、725→1104、732→1105、738→1107、745→1108、751→1109、758→1110、1486→1106、1550→1111、1572→1112、1598→1113、1642→1114、1663→1115、1691→1116 | 正文拒编:681,1476,1529（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_会话.erb` | 611→0 | 正文拒编:4（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_初见.erb` | 6→1118 | 正文拒编:4（J:1 exclusions） |
| `S/M_KOJO_K49_イベント_遭遇.erb` | 82→0 | 正文拒编:4（J:1 exclusions） |
| `S/M_KOJO_K49_コマンド000～愛撫.ERB` | 140→1、266→3、421→6、568→9、740→6 | 正文拒编:131,257,412,560,731（J:1 exclusions） |
| `S/M_KOJO_K49_コマンド060～性交.ERB` | 26→59、28→60、175→59、177→61、322→59、466→59、601→351、684→59、686→65、767→59、850→59、852→67、936→59、938→67、1019→59、1093→59、1175→59、1239→59、1313→59、1386→59、1461→59 | 正文拒编:17,163,313,457,595,672,758,838,924,1010,1084,1164,1228,1302,1377,1450（J:1 exclusions） |
| `S/M_KOJO_K49_コマンド080～奉仕.ERB` | 11→80、77→81 | 正文拒编:7,68（J:1 exclusions） |
| `S/M_KOJO_K49_コマンド300~日常系.erb` | 223→0、465→303、865→306、2298→350、2690→59 | 正文拒编:193,462,855,2015,2682（J:1 exclusions） |
| `S/M_KOJO_K49_セクハラコマンド.ERB.erb` | 48→310、315→312、884→3、930→59、932→65、971→59、973→65、1017→330 | 正文拒编:39,307,875,921,962；无同址拒绝:1009（J:1 exclusions） |
| `S/M_KOJO_K49_弾幕勝負.ERB` | 100→480 | 正文拒编:4（J:1 exclusions） |

| 从 FONT_AA_49 到玩家可见面板：逐跳结论 | 实际源码证据 | 施工落点（编号为独立断点） |
| --- | --- | --- |
| 原件已经分派；1117 不是缺一幅待补的图 | F:2,28–41,4925–4988,5871–5873；H:2084,2535,4884；S/M_KOJO_K49_イベント_1022(阿空的画).erb:6,14。 | CFLAG 禁用即返回；1101–1116 走旁路；1118 有 CASE（F:4944），1117 无 CASE，字体可用时不出画，缺字体时保留 F:4979–4980 告知。不把 1117 填成第 1 页。 |
| 编译和允许列表不是一件事；已存在的上游段 | T/compiler.py:6619–6631,6656–6676；T/terms.py:589–590；T/kojo_core.py:1229–1239；B:467–470,1732–1736。 | 已将原稿 SHA 对应的实际执行组压成 aa.show(Text)／aa.close() 的 kind-6 mode-6 effect；PRINTDW 保留独立等待。不要改成逐行打印、删等待或再做一次 RAND。 |
| 缺口 1／宿主签名准入 | G/N01Loader.cs:114–124；G/KojoHost/PackageSession.cs:155–162；G/N01Compat/CompatDispatch.cs:1550–1554,1572–1585,1655–1660。 | aa.close() 落到零参表的 false，aa.show(Text) 落到 mode-6 的 _ => false；排摘要名次并非许可。按 T/terms.py:589–590 精确准入两条签名，绝不通配 aa.*。 |
| 缺口 2／多行执行位置被写成同一行 | T/compiler.py:6625–6630 把末行字节 stop 纳入，B:1923–1938 却以 at.line 写 First 和 Last；G/KojoHost/PackageSession.cs:192–205；G/F002CharacterArtAdapter.cs:31–43。 | 如 94–132 会登记 94–94（字节 stop 仍属 132 行），现有 Begin 拒绝。以可信原稿的 byte stop 恢复闭区间末行，或在写源表时输出真实 Last；不从调用参数猜末行。 |
| 缺口 3／运行时 effect 没有送到 UI 适配器 | G/N01Loader.cs:180–201；G/N01Instructions.cs:512–519,796；G/KojoHost/KojoSession.cs:8–11,407–415；G/ActorBinding.cs:81–100,150–163；G/F002CharacterArtAdapter.cs:26–47。 | 即使准入也进入 BinaryEffect 的 CAPABILITY_DENIED。加专属宿主服务，从执行节点核对源 DataRef、演员49、作者、事件、实际 ARG、代次，投递 UI 线程 Begin/Close；Effect 不请求输入，也不令 VM 再抽分支。 |
| 缺口 4／Begin 的页表只认 7/174 个物理组 | G/F002CharacterArtAdapter.cs:26–47；T/character_art.py:18–22,34–51；F:93–247,512–620,2460–2568,4979–4980,4989–5870。 | 已有 1001/2/3/4→4/5/6/7、351→19/20/21（由实际区间决定）；缺 167 个组的映射，包括 12→76–79，1100→156、1118→157、缺字体→158、1101–1116→159–174。按已执行 (SHA,字节区间) 取页，勿把帧号当 ARG。 |
| 缺口 5／已校验的资源没有同包挂载读取链 | T/character_art.py:25–31,61–73,90–106,109–129；T/pack.py:465–472；B:2416–2419；G/F002CharacterArtAdapter.cs:43–57。 | Python 已定义 6,572＋174 个独立记录、包摘要和按页解压，但 pack_character_art 仅返回内存记录，公开封包调用链未接，Show 只接收 text。生产端挂载受信的包/资源摘要和只读索引，按 F002,page 解出该页后以原回调身份 Show。 |
| 缺口 6／模型没有 Godot 可见控件及退场订阅 | G/CharacterArtPopup.cs:7–34,46–74 只置 Key/Frame/Text；G/F002CharacterArtAdapter.cs:13–19,50–80；G/NextWorkbench.cs:123–129,149–174；G/NextWorkbench.Stage.cs:73–90。 | 工程内目标类型仅定义与适配器持有；已有舞台字幕会换行，不是 AA 窗。挂独立等宽、不换行面板；绑定 Show/Close/Skip/换代/Dispose 和旧回调丢弃，输入归原 PRINTDW 的等待。 |
| 汇总：6 个生产接线断点 | F:2,94–132；B:1936–1938；G/N01Compat/CompatDispatch.cs:1572–1585；G/N01Instructions.cs:796；G/F002CharacterArtAdapter.cs:26–57；G/CharacterArtPopup.cs:23–34。 | 按准入、位置、运行派发、选页、资源、控件六个接口计，不把 167 张页、35 个有参根或上游 42 个失败父体重复算作弹窗断点。 |
