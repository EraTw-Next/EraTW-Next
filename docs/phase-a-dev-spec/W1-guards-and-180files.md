# W1 · 统一写入、诊断和 180 文件来源清账

## 1. 目标与依赖

以 [00 的固定输入与边界](00-CONTRACTS-AND-RULES.md) 为起点，保证写手知道哪一行错、哪些台词会变，未确认的删改进不了工程和成品。在同一会话并行启动只读来源扫描，交给 W3 全量预算，交给 W4 可直接补链的缺失清单。

## 2. 源码锚点与文件写白名单

|定位|文件与行号（只读定位，写权另列）|
|---|---|
|旧包数据|`V/receipt.json:1`、`V/native.json:1`、`V/native.0.json:1`、`V/native.1.json:1`、`V/link.json:1`、`V/coverage.csv:1,1–86339`|
|旧包数据|`B/rev23-跳过.csv:2–124`、`V/dependencies.json:1`|
|写入|`A/editor_mcp.py:46–95,98–138,166–223`、`A/editor_service.py:43–88,71–88,137–182,216–318,216–322,246–275,295–322`|
|写入|`A/editor_translation.py:40–57,76–127,131–156,170–192,283–301`、`tools/content/agent.py:67–83,197–240`、`A/__main__.py:12–57,61–90,61–68`|
|写入|`integrations/kojo/pro03/editor.py:557–577,830–855,830–859,941–971`、`A/document.py:74–116`|
|写入|`A/workspace.py:25–54,67–145,67–110,112–145,116–145,164–221,240–285`、`A/file_lock.py:1–4,16–46`、`A/recovery.py:51–90`|
|语义|`T/compiler.py:182–190,239–263,4042,4116,4555–4578,4610,4893–4952,4974–4985`、`T/terms.py:19–25,51,1063–1184`|
|语义|`T/batch.py:1472–1605,1876,2199–2239`、`T/pack.py:79–84,244–321,331–359,331–363`|
|依赖|`T/kojo22_h.py:136–145,175–197,179–188`|
|依赖|`T/kojo_candidate.py:135–186,261–291,343–349,451–455,598,1112–1119,1189–1192,1233–1242,1353–1436,1499–1533,1499–1534`|
|依赖|`G/N01Loader.cs:1308–1326`、`B/finish/close23.py:21–23,33–47,65–82`、`B/rev23-汇总.json:2–38`|
|计数|`T/kojo_delta.py:18,55–79,189–243`、`T/kojo_fairies.py:60–66,279–291`|
|三妖精|`K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE_TEXT.ERB:2–34395`、`K/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_PLACE_TEXT.ERB:2–6958`|
|三妖精|`K/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_PLACE_TEXT.ERB:2–7329`、`K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_PLACE_TEXT.ERB:2–7620`|
|觉与复合来源|`tests/test_editor_mcp.py:14–137,153–182`、`K/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb:2–5875`|
|觉与复合来源|`K/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント.ERB:62–7164,198`、`K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:69–8333`|
|觉与复合来源|`K/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB:4–3076`、`K/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB:496–497`|
|回归|`tests/test_editor_service.py:14–102`、`tests/test_editor_translation.py:15–45,15–124,61–98`、`tests/test_editor_panel.py:1–14`|
|回归|`tests/test_n01.py:335–342`、`tests/test_n01_wave1_compiler.py:152–162`、`tests/test_n01_kojo_candidate.py:73–78`|

- D0 `rev23.files.csv:1–2602` 对应原审计 `update23/rev23.files.csv:1–2602`，只读固定副本。D2–D5 定位段和候选，D6 定位事件，D1 只核指纹。表中旧包路径只定位历史数据，不生成新回执。旧包 n01.77 / IR 66，5,071 来源，link 中 2,065 条 provenance。
- **允许修改** `A/__main__.py`、`A/editor_service.py`、`A/editor_translation.py`、`A/editor_mcp.py`、`A/workspace.py`、`integrations/kojo/pro03/editor.py`、`T/pack.py`、`T/kojo22_h.py`、`T/kojo_candidate.py`。
- **允许新增** `A/validation.py`、`A/conservation.py`、`T/trace_sources.py`。回归只可补在 `tests/test_editor_service.py`、`tests/test_editor_mcp.py`、`tests/test_n01_kojo_candidate.py`。
- 扫描器只读源和历史包，仅向 `PA_OUT/W1/` 写业务 CSV。禁改 R/P/K、B/V/E、原表、现有权限与恢复基础设施。Phase B 全部禁做。

## 3. 工业化批处理与实施要点

### 同一候选，同一诊断

- `validate_candidate(project, relative_path, after_bytes, expected_revision, mode) -> DiagnosticReport`。用待写字节、真实依赖、符号表和该工程 CSV 校验，不能重读旧稿代替。保存、检查、编辑器、MCP、CLI、构建共用实际解析器。
- 沿用 `spec=PA-1, revision, syntax_validation, status, writes, diagnostics`。revision 为候选字节摘要。诊断含 code、severity、stage、source、related、via、cause、message、hint。source 给真实路径、首末行、角色、作者、事件。via 从入口到首个失败依赖。保留原异常，按路径、行、码稳定排序。
- 确定错误为 failed，忠实稿拒写，自由稿可保存为 draft-with-errors，均禁止构建。动态目标证据不足为 indeterminate / needs-review，检查不可用报 DIAGNOSTICS_UNAVAILABLE。语义 passed 仍须过守恒。写后复读，writes 只反映真实落盘。
- 对同一无副作用变量与固定下标，前支区间并集覆盖整个后支才报遮蔽。按钮须追到同一次输入、同一值的分支、默认或真重试。重写结果或另次输入不可武断拒绝。
- 作者 CLI 沿用 `python -B -X utf8 -m tools.authoring --workspace ROOT --allow-write`，单个 JSON 请求走 stdin。成功 0 取 result.validation，业务拒绝 2 取 error.details.validation。打包 `python -B -X utf8 -m tools.n01.pack ROOT OUTPUT --drafts --native-rules` 成功 0 复读，拒绝 2 且 stderr 保留 `N01: pack failed:`、首码和源行。

### 忠实迁移只做槽位守恒和本人确认

- 服务端对原件、当前稿、候选三方按来源、作者、人物、事件、分支、池组、输出次序、槽类型对齐。逐槽比文本原字节、插值、重数、换行、颜色与等待。拆合须能回查，映射不明 SLOT_UNPROVEN。
- 已核实无损的候选直接放行。删除 SLOT_LOSS，替换 SLOT_CHANGED。先向本地操作者显示具体目标、逐行及槽位 diff 和前后摘要，CLI 或最简弹窗任选一种。确认只对当前工程、目标、before_sha256、after_sha256 及眼前这份 diff 有效，落笔前重读，不一致 WRITE_CONFLICT，重新展示。模型、MCP、输入文档和请求参数无确认权。
- 直接导出和打包重新核实际字节。可复用工程已有的、操作者确认过的同版本基线，缺可信依据就当场确认，否则 APPROVAL_REQUIRED。不得借改名、另存、资源伪装或客户端切换模式绕开。保留已有备份与原子写，不另建审批系统。
- 十个 MCP 写工具统一接入。`create_document / import_document / apply` 核目标，`restore / recover` 核回写版本，`create_resource` 不准覆盖稿件，`export / export_mod / build_candidate / build_rule_profile` 核实际发布内容。CLI 直达 Workspace、翻译层直调、GUI 保存与直接打包同样执行。

### 让构建反映实际缺口

- 在 kojo22_h 第 182–183 行捕获 Invalid / Unsupported 后记录 PROJECTION_FAILED 和源行，沿必调链传播。按首因合并日志，保留每个父入口的 via，环内不重复展开。缺必调保留 unresolved-call 或 REQUIRED_DEPENDENCY。合法 TRY、未选作者、原生静默、尚未触发分列。
- 一次聚合检查、来源和真实行为。旧统计 base=31,215、added=80、coverage=31,295、total=31,418、skips=123，contract_ok=true 仍是 complete=false。缺数写未知，不填 0。未解决正文、未签差异、语义错误或真丢编不得发布。诊断包与可玩包分开，不能替换有效包。
- 同一结果用于 stdout、编辑器和 MCP。区分语法有效、构建成功、Phase A 达标、全部内容完成。Tier 2 仅玩法待做可通过 Phase A，不能据此把 complete 置真。

### 一次扫描，按区间给出修复输入

1. 用 D0 过滤后对齐 D2 路径和源摘要。180 文件、65,223 片段、1,887,300 直接文本字符。2,704 个去前导空白的 @ 头，D5 排除 52 个成对 SKIP 内头和 57 个字符串表达式。D3 实有 2,595 段，687 有直接文本，1,908 仍查调用、状态和静默。
2. 一次建立来源、绑定、调用者及目标反向索引。D4 的 1,399 个单元按分片半开区间读，保留原路径再拆 # 后缀与复合路径。核 17 文件单路径命中 40 单元、F037 另命中 25、162 无命中。旧绑定 2,465 unmapped、77 same、28 linked、25 base-only。
3. 同址同名 27、同址异名 2、同文件异行 1、仅异址同名 921、无候选 1,644，只作找证顺序。向两端追拆合、内联、作者、条件、随机组、输出、等待与状态，跨作者同名、颜色和总字符都不能销账。
4. 按 D3 原顺序及源字节区间写 `sources.csv`，每行给函数ID、文件ID、原摘要、首末行、源区间、状态、目标及区间、证据、直接根因、事件行。段内允许分区间，不能留空洞。PACKED 真实入包，MAPPED 有双向改名或外移映射，RETIRED 有用户明确废弃依据及有效范围，MISSING 已证应入包且确实丢编。未决单列，报 LEDGER_OPEN，不能猜成 MISSING。
5. 只将 MISSING 区间按根因写入 `missing.csv`，空集仅表头。stdout 打印四类与未决数、有效字节、映射去重、缺失增量、槽/路由键数、索引和按实际编码压缩估算的上界。真丢编不阻止完成追踪，但未决不为零不能封板。不得用字符代字节。

**重点核查**。三妖精 30 文件、224 段、914,873 字符。F001 共用 454,194，F005/F004/F003 各 91,390/96,959/104,850，四者 747,393。查 TFPT_TEXT_SHARED 与 K5/6/7，换人、换地、刚见面前后分别定位，状态钩不能抵正文。
觉 K49 共 42 文件、920 段、760,111 字符。其中天空录觉 30 文件、500 段、615,693 字符。F002 的 358,920 字符不能由旧作者 `ERB/口上・メッセージ関連/個人口上/【49】さとり(23.11.26)/FONT_AA(通用字符画).erb:2` 的 U31015 认领，核字符画空格、字宽、清屏与时点。
F007/F006 各 61,447/75,135，F007:198 → U65875 仅一操作。F060:496 → U70215 同样是异名候选。F037 的 9 段、5,195 字符须拆 U87351–U87375 的九路复合来源。候选尚未确证，不预填丢编结论。

## 4. 防跑偏红线

1. 禁止靠总槽数相等、空白补齐或替换作者放过删改，禁止模型自批和复杂审批 UI。
2. 禁止吞错、修改测试迁就实现、用磁盘拒绝冒充语义拒绝或以成功生成包宣称内容完整。
3. 禁止手工逐文件重编、直接改旧账或在扫描时修正文。缺失只交 W4。
4. 禁止借校验或导出恢复旧 JSON 运行路径，禁止给仓库生产代码加临时路径补丁。

## 5. 最小必要验收

**C05.2 十例共用夹具**。历史定位 `phase35/editor_probe.py:48–72`，旧版 10/10 保存未校验，以下直接使用内联正文。`drafts/demo.story` 用 UTF-8 无 BOM、LF，拼成 `场景 SYSTEM_TITLE\n` + body + `\n返回 0\n`。普通初稿为 `说 plain`。erased 使用忠实初稿 `说 A\n说 B`。下列转义换行写入时展开。

```json
{
  "good": "说 A",
  "unknown": "若式 FLGA:1 == 1\n说 A\n结束",
  "talent": "若式 TALENT:TARGET:NotARealTalent == 1\n说 A\n结束",
  "shadow": "若式 FLAG:1 >= 1\n说 A\n另若式 FLAG:1 >= 2\n说 B\n结束",
  "missing": "按钮 \"[1] A\", 1\n输入整数\n选择 RESULT\n取值 1\n调用 NOWHERE\n结束选择",
  "forward": "按钮 \"[1] A\", 1\n输入整数\n选择 RESULT\n取值 1\n前跳 999\n结束选择",
  "unhandled": "按钮 \"[1] A\", 1\n输入整数\n选择 RESULT\n取值 2\n说 B\n结束选择",
  "syntax": "若式 FLAG:1 == 0\n说 A",
  "badwrite": "赋值 CHARANUM = 7\n说 A",
  "erased": "说 A"
}
```

1. 用一个参数化测试走保存、检查、服务构建与真实 CLI。good 生成并复读。unknown/talent 第 2 行分别 expression-symbol / expression-index，syntax/badwrite 第 2 行分别 unclosed-if / symbol。missing/forward 第 6 行分别 unresolved-call / unsupported-transfer。坏稿均不可发布。
2. shadow 第 4 行 branch-shadowed 关联 2。unhandled 第 2 行 button-unhandled 关联 3–5。部分重叠、实际默认或重试及合法可选 TRY 不误判。
3. **validIndex** 与 talent 使用同一工程词表 `drafts/CSV/Talent.csv`，UTF-8 `7,细心\n`。只替换 .story 第 2 行为 `若式 TALENT:TARGET:细心 == 1`，解析到 7，保存、检查及真实打包成功。
4. erased 原第 3 行未批删除 SLOT_LOSS在保存和直接打包均拒绝，原稿与旧包不变。本人确认 B→C 后只变该字节，确认后另改稿则不写。十工具和 CLI 通过同一真实服务入口。
5. 实际候选中必调失败能追到首个异常和全部受影响入口，合法 TRY 可继续。用 rev23 原数据确认缺 123 项时界面和 CLI 均未完成。
6. 从固定表一次产出 180 文件、2,595 段与缺失区间，未决 0，重点样本有具体去向。核查后按根因交接，不重复扫表。

在上述现有测试文件中增加以下直接业务用例，命令在实现后运行。扫描返回 0 表示归类闭合，1 表示未决，2 表示输入无效。

```powershell
python -B -X utf8 -m tools.n01.trace_sources --inputs "$env:INPUT_ROOT" --out "$env:PA_OUT/W1"
python -B -X utf8 -m pytest -q tests/test_editor_service.py::test_story_diagnostics tests/test_editor_mcp.py::test_confirmed_text_diff tests/test_n01_kojo_candidate.py::test_projection_failure
```
