| Wave 41 增量：作者槽 | 声明／菜单入口 | 原版 E 执行与实际显示 | 不改原件的判定 |
|---|---|---|---|
| 坐标 | R=PA_SOURCE；K=R/ERB/口上・メッセージ関連/個人口上；T=tools/n01；G=integrations/gemuera；E=.local/kojo-4981-delta/bulk/finish/host22/host/Scripts/Emuera；W=D:/AI_studio/ERATW-NEXT-work/phase-a | Q=R/ERB/魔改内容/qol/qol_update.ERB；I=E/GameProc/Function/Instraction.Child.cs；J=W/W3/wave41-fresh/native.etw.report.json；CSV=W/W1/missing.csv。J 压缩为第 1 行，方括号为零基索引。 | 路径契约：docs/phase-a-dev-spec/00-CONTRACTS-AND-RULES.md:16–24；旧规格见 W/dot-briefs/03-w4-ready-blueprint.md:4–6 与 05-w4-exact-patch-specs.md:15–16；此处补受理与实际菜单链，不复列旧修复卡。 |
| 159/0 · declaration-author-invalid（唯一坏槽） | K/159 先代/M_KOJO_K1[]_イベント SAVE.ERB:22–29；R/ERB/fromEN/NEW_UPDATE/UPDATE_MAIN.ERB:1497,1510–1530,1543–1544；Q:95–104 | @M_KOJO_K159(ARG) 的 ARG 可省略：E/GameProc/ErbLoader.cs:736–749 与 E/GameProc/Process.CalledFunction.cs:297–305 取整型默认 0；I:3959–3988 动态解析调用，I:3572–3581 将 RETURN 1 写入整数 RESULT；不产生署名。 | 以实际声明行＋角色＋槽记录“存在”。按 T/kojo_delta.py:18–20,129–132,196–218 查活动树的无作者分组；其中真实匹配头只有左列这条。作者证据 UNVERIFIED；保留作者缺失，不能按显示名或函数名补人。 |
| 159/0 · menu-author-invalid（同槽第二侧） | 同一声明 K/159 先代/M_KOJO_K1[]_イベント SAVE.ERB:22–29；真实菜单 Q:9,25,75,179–195,208–212,288,334–374 | Q:347–374 对每槽清 RESULT/RESULTS，缺后缀调用，RESULT=1、无名时显示「初始剧本」，无摘要则「无简介」；以 (槽+1)×10000+C_ID 生成按钮，选中为 lime；I:314–334 才实际输出 HTML。Q:57–61 解码并写槽 0。默认“多剧本”过滤要求 >1，单槽不出现在该页，不等于未声明。 | 单独保存 displayLabel、selector、署名；显示成功不填 author。维持 T/scan_routes.py:551–561,876–885 的菜单/声明两条诊断或等价分侧记录；发布仍要求真实作者及正文。活动分母 204 槽，没有第二个未署名槽（W/DECISIONS_AND_GLOSSARY.md:56–57）。 |
| 159／可选 ≠ 正文可达 | K/159 先代/M_KOJO_K1[]_日常系コマンド.ERB:20–25,684；Q:303–329,394–413 | 显示当前剧本走 Q:312–327；更新页走 Q:397–413；二者均可呈现初始名，并非作者注册。 | J:1 exclusions[9331] 父 300 在 :21 的 TRAIN_MESSAGE 阻断，exclusions[32008] 子 300_1 在 :684 的 QUIT 拒绝。归属缺口与编译拒绝分别记账；显示不能替代正文验收（docs/phase-a-dev-spec/W4-batch-content-fix.md:125）。 |

| W1 全部 1,547 段 × Wave 41（互斥） | 段数 | 精确归类及反例 | 依据 |
|---|---|---|---|
| 对齐键 | 1,547 个唯一 (source_path, first_line) / 126 文件 | 逐段核原件文件 SHA-256、入口名与函数头；W4 另对 last_line、function_id、MISSING 标记，不按同名合并。ORIGINAL_AUTHOR 按角色/作者/入口核对报告汇总。 | CSV:1–1548；T/pack.py:411–435；T/binary_pack.py:2312–2326；J:1 originalIntervals.ORIGINAL_AUTHOR、nonExecutable、exclusions |
| ① 原件函数体已在 W3 编译通过 | 205 | 170 无同址 exclusions；35 已产 program，但事件路由未发布（重复键、参数或身份判定不满足，不能一律称作者冲突）。35 仍需追路由，是 205 的子集，不是 35 次编译失败。 | J:1 originalIntervals.ORIGINAL_AUTHOR.compiled=205、exclusions[21246]；CSV:3,49；T/binary_pack.py:2252–2274,2307–2322 |
| ② 原件进入编译，仍受 W3 阻塞 | 219 | 135 个 blocked dependency、80 个 callee at、3 个 SPEC_CONFLICT、1 个 begin-owner；只计 W1 命中单元，非 219 个独立根因。例如 F007.023 是传递依赖而非画面函数自身。 | CSV:45,60；J:1 originalIntervals.ORIGINAL_AUTHOR.blocked=219、exclusions[21256]；T/binary_pack.py:2243–2259,2312–2322 |
| ③ 仍需 W4 单独补来源／补链 | 1,123 | 1,098 NO_BOUND_TARGET＋25 CHANGED_BODY；每段在 nonExecutable 有本 function_id 且在 exclusions 为 unresolved source/event，属来源前置隔离，不证明其正文可编译或必失败。含 8 处 D6 同址，各只计 1 次。 | CSV:2,242,652,656–659,726–727,1548；J:1 w1Intervals、nonExecutable、exclusions；T/pack.py:430–443；T/kojo_candidate.py:1858–1877 |
| 合计／另看施工队列 | 205＋219＋1,123＝1,547 | 若以“还要处理已知路由”为优先级：170 个已编译未报同址路由拒绝、219 个编译阻塞、1,158 个来源/路由待办（1,123＋35）。170 也不等于实机通过。 | J:1 originalIntervals、bootable=false、publishable=false；T/binary_pack.py:2260–2274；W/DECISIONS_AND_GLOSSARY.md:11,24 |

| 三妖精增量：文件／角色 | Wave 41 来源隔离段数 | 原件锚点（按 CSV 拆段） | W1 行号／冻结报告 |
|---|---|---|---|
| 口径／188 段 | K5=125、K6=35、K7=28，均为③。下列按 30 个文件无重叠列出；每行“源”是该文件所列首个缺段的函数头，不将整文件当缺段。 | K5=K/005 Sunny [サニー]/幻想乡最完美的三妖精；K6=K/006 Luna [ルナ]/幻想乡最完美的三妖精；K7=K/007 Star [スター]/幻想乡最完美的三妖精。 | CSV:2,4–6,1539–1544；J:1 nonExecutable；W/DECISIONS_AND_GLOSSARY.md:84；docs/phase-a-dev-spec/W4-batch-content-fix.md:90–91 |
| K5 / F001 | 1（被调1） | K5/THREE_FAIRIES_PLACE_TEXT.ERB:2 · TFPT_TEXT_SHARED | CSV:2；J:1 nonExecutable[0] 起（按行键复核） |
| K7 / F003 | 1（被调1） | K7/M_KOJO_K7_PLACE_TEXT.ERB:2 · TFPT_TEXT_K7 | CSV:4；J:1 nonExecutable[1] 起（按行键复核） |
| K6 / F004 | 1（被调1） | K6/M_KOJO_K6_PLACE_TEXT.ERB:2 · TFPT_TEXT_K6 | CSV:5；J:1 nonExecutable[2] 起（按行键复核） |
| K5 / F005 | 1（被调1） | K5/M_KOJO_K5_PLACE_TEXT.ERB:2 · TFPT_TEXT_K5 | CSV:6；J:1 nonExecutable[3] 起（按行键复核） |
| K5 / F008 | 4（被调4） | K5/THREE_FAIRIES_ACTIVITY_TEXT.ERB:2 · TFA_TEXT | CSV:85–88；J:1 nonExecutable[42] 起（按行键复核） |
| K7 / F013 | 6（事件5、被调1） | K7/M_KOJO_K7_THEME.ERB:1 · KOJO_三妖精_COM_NAME_K7_6 | CSV:246–251；J:1 nonExecutable[87] 起（按行键复核） |
| K6 / F015 | 6（事件5、被调1） | K6/M_KOJO_K6_THEME.ERB:1 · KOJO_三妖精_COM_NAME_K6_6 | CSV:383–388；J:1 nonExecutable[224] 起（按行键复核） |
| K5 / F016 | 6（事件5、被调1） | K5/M_KOJO_K5_THEME.ERB:1 · KOJO_三妖精_COM_NAME_K5_6 | CSV:389–394；J:1 nonExecutable[230] 起（按行键复核） |
| K5 / F017 | 10（被调10） | K5/THREE_FAIRIES_GARDEN_TEXT.ERB:2 · TFG_TEXT | CSV:395–404；J:1 nonExecutable[236] 起（按行键复核） |
| K6 / F029 | 1（被调1） | K6/LUNA_MOON_TEXT.ERB:2 · LMT_TEXT | CSV:629；J:1 nonExecutable[430] 起（按行键复核） |
| K5 / F034 | 1（被调1） | K5/SUNNY_DUEL_TEXT.ERB:2 · SFD_TEXT | CSV:655；J:1 nonExecutable[450] 起（按行键复核） |
| K6 / F039 | 2（事件2） | K6/M_KOJO_K6_日記.ERB:765 · M_KOJO_三妖精_MESSAGE_COM_K6_406 | CSV:671–672；J:1 nonExecutable[460] 起（按行键复核） |
| K7 / F049 | 1（被调1） | K7/STAR_MISTAKE_TEXT.ERB:2 · SKM_TEXT | CSV:692；J:1 nonExecutable[470] 起（按行键复核） |
| K5 / F062 | 6（被调6） | K5/M_KOJO_K5_THREE_FAIRIES_FAMILY.ERB:6 · TF_NATIVE_FAMILY_BEGIN | CSV:733–738；J:1 nonExecutable[508] 起（按行键复核） |
| K5 / F088 | 32（被调27、事件5） | K5/SUNNY_DUEL.ERB:2 · SFD_FIT | CSV:1074–1105；J:1 nonExecutable[714] 起（按行键复核） |
| K5 / F103 | 10（被调10） | K5/THREE_FAIRIES_THEME.ERB:1 · TFT_GATE | CSV:1150–1159；J:1 nonExecutable[767] 起（按行键复核） |
| K5 / F116 | 18（被调18） | K5/THREE_FAIRIES_GARDEN.ERB:2 · TFG_NAME | CSV:1238–1255；J:1 nonExecutable[854] 起（按行键复核） |
| K5 / F124 | 18（被调13、事件5） | K5/THREE_FAIRIES_ACTIVITY.ERB:2 · TFA_BOND | CSV:1273–1290；J:1 nonExecutable[889] 起（按行键复核） |
| K6 / F129 | 3（事件1、被调2） | K6/M_KOJO_K6_依頼.erb:1 · M_KOJO_三妖精_IRAI_K6 | CSV:1340–1342；J:1 nonExecutable[922] 起（按行键复核） |
| K7 / F134 | 2（事件1、被调1） | K7/M_KOJO_K7_依頼.erb:1 · M_KOJO_三妖精_IRAI_K7 | CSV:1363–1364；J:1 nonExecutable[945] 起（按行键复核） |
| K5 / F136 | 1（被调1） | K5/THREE_FAIRIES_DAILY_PLUS.ERB:70 · TFI_STATUS | CSV:1365；J:1 nonExecutable[947] 起（按行键复核） |
| K5 / F148 | 3（事件1、被调2） | K5/M_KOJO_K5_依頼.ERB:1 · M_KOJO_三妖精_IRAI_K5 | CSV:1396–1398；J:1 nonExecutable[978] 起（按行键复核） |
| K7 / F159 | 5（事件5） | K7/M_KOJO_K7_ACTIVITY.ERB:2 · KOJO_三妖精_COM_NAME_K7_4 | CSV:1418–1422；J:1 nonExecutable[1000] 起（按行键复核） |
| K6 / F161 | 5（事件5） | K6/M_KOJO_K6_ACTIVITY.ERB:2 · KOJO_三妖精_COM_NAME_K6_4 | CSV:1429–1433；J:1 nonExecutable[1011] 起（按行键复核） |
| K7 / F163 | 5（被调5） | K7/STAR_MISTAKE.ERB:2 · SKM_PRESENT | CSV:1434–1438；J:1 nonExecutable[1016] 起（按行键复核） |
| K5 / F166 | 8（事件8） | K5/M_KOJO_K5_IDOL.ERB:2 · KOJO_三妖精_COM_NAME_K5_1 | CSV:1485–1492；J:1 nonExecutable[1067] 起（按行键复核） |
| K6 / F167 | 8（事件8） | K6/M_KOJO_K6_IDOL.ERB:2 · KOJO_三妖精_COM_NAME_K6_1 | CSV:1493–1500；J:1 nonExecutable[1075] 起（按行键复核） |
| K7 / F168 | 8（事件8） | K7/M_KOJO_K7_IDOL.ERB:2 · KOJO_三妖精_COM_NAME_K7_1 | CSV:1501–1508；J:1 nonExecutable[1083] 起（按行键复核） |
| K6 / F173 | 9（被调9） | K6/LUNA_MOON.ERB:1 · LMT_FREE | CSV:1510–1518；J:1 nonExecutable[1092] 起（按行键复核） |
| K5 / F178 | 6（被调6） | K5/THREE_FAIRIES_HOME.ERB:33 · TFP26_TREE | CSV:1539–1544；J:1 nonExecutable[1121] 起（按行键复核） |

| F002：入口、正文与可见弹窗分别记账 | Wave 41 所见 | 原件／宿主落点 |
|---|---|---|
| 定位／正文 | F002.001 原作者正文已编译：在 424 个 ORIGINAL_AUTHOR 内，原件哈希、头/作者匹配且无同址编译拒绝。不能据此认定玩家能看见图。 | S=K/049 Satori [さとり]/天空录觉；F=S/FONT_AA(通用字符画).erb:2–5875；H=S/M_KOJO_K49_イベント.ERB:2048；CSV:3；J:1 originalIntervals、exclusions；T/binary_pack.py:2252–2262,2312–2322 |
| 按实际入口分三种 | H:2084 的 ARG=351 落在 F007.023，其父单元被 event_49_1500_bounus 阻塞；H:2535 的 12 属 F007.025，H:4884 等的 1003 属 F007.035：两父体已编译但未注册事件路由；另 S/M_KOJO_K49_イベント_1022(阿空的画).erb:6,14 的 1117 调用与 F002 本体均无同址编译拒绝。 | CSV:3,60,62,72；J:1 exclusions[21256],[21258],[21267]；T/binary_pack.py:2252–2274；可达与可见仍需不同证据。 |
| 适配边界 | F002 源摘要匹配才按原段发 aa.show；PRINTDW 另保留 wait。ARG=351 等在取到真实分支之后传执行区间；1117 虽有实际调用，现在不在 Begin 映射，将返回 null。不要重抽、不以页 1 兜底。 | F:28–41,512–620；T/compiler.py:6619–6631,6656–6671；G/F002CharacterArtAdapter.cs:26–47,50–57；G/CharacterArtPopup.cs:23–34；同包资源读出→同代次可见控件 UNVERIFIED（W/DECISIONS_AND_GLOSSARY.md:42–44）。 |
