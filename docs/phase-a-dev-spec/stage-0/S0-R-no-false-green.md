# S0-R · 统一发布判定与只读派发工具

## 元信息头（Metadata）

```json
{
  "id": "S0-R",
  "priority": "P0",
  "requires": [
    "S0-M",
    "S0-V",
    "S0-D"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S0-M/receipt.json",
    "EVIDENCE_ROOT/S0-V/receipt.json",
    "EVIDENCE_ROOT/S0-D/receipt.json"
  ],
  "scope": "阻止构建、编辑台、MCP、回执和派发链把未完成候选报为通过",
  "parallel": "M、V、D 均 PASS 后串行接入，可与 F 在隔离快照并行",
  "spec": "PA-1"
}
```

**批次 2 审核稿**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 3 个仓库新文件、5 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，实际 `base` 取派发记录中的本地隔离提交。先核干净基线与已批准的前置差分，再将审计行号映射到当前树，禁按附近行猜测。
- 前置回执S0-M、S0-V、S0-D 各一条 task 与 receipt 引用，逐个核 SHA-256、PASS、实际产物及传递依赖。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C01 D6、C05.1–2、C06.2、C07.1–2、C08.1、C10。01 §3–5 的任务定义、Receipt Schema 与语义表。`docs/phase-a-dev-spec/00-MASTER-INDEX.md:62–114,116–164` 只作派发工具的 DAG、路径和模板数据源。按 ID 读取前置回执指向的 M、V、D 冻结卡、派发摘要、交付差分、实测报告、候选与原始日志，不授予上游文件写权。
- `INPUT_ROOT/04-events-123.csv`，D6 的 C01 表头全列，主键跳过CSV行 2…124。取共因组、分层、源路径、作者、入口、首末行、源字符、归属字符、去向与关联零归属函数。核原 SHA、123 唯一行和生效投影摘要，只移动 13/19/29/46/47。校验 Tier 1 为 24 组 74 条，Tier 2 为 28 组 49 条。D1–D5 不作本卡前置，不等待 F。
- `B/finish/close23.py:21–23,33–47,65–82`、`B/rev23-汇总.json:2–38`、`B/rev23-跳过.csv:2–124` 仅重放数据。`tools/n01/kojo_candidate.py:1353–1436,1499–1534`、`tools/n01/pack.py:79–84,331–363`、`tools/authoring/editor_translation.py:170–192,283–301` 发布边界。
- `tools/authoring/editor_mcp.py:166–223`、`tools/content/agent.py:197–240`、`integrations/kojo/pro03/editor.py:830–859,941–971` 传输与展示。`tests/test_editor_translation.py:61–98`、`tests/test_editor_mcp.py:153–182`、`tests/test_editor_panel.py:1–14` 仅取调用方式。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "tools/n01/gate_report.py",
    "tools/gate_helper.py",
    "tests/pa1_s0_r_probe.py"
  ],
  "modify": [
    "tools/n01/kojo_candidate.py",
    "tools/n01/pack.py",
    "tools/authoring/editor_translation.py",
    "tools/authoring/editor_mcp.py",
    "integrations/kojo/pro03/editor.py"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S0-R/checks.json",
    "EVIDENCE_ROOT/S0-R/environment.json",
    "EVIDENCE_ROOT/S0-R/changes.diff",
    "EVIDENCE_ROOT/S0-R/receipt.json",
    "EVIDENCE_ROOT/S0-R/blocked.json",
    "EVIDENCE_ROOT/S0-R/logs/{step}.stdout",
    "EVIDENCE_ROOT/S0-R/logs/{step}.stderr",
    "EVIDENCE_ROOT/S0-R/cases/{caseId}/"
  ],
  "forbidden": [
    "R/",
    "P/",
    "K/",
    "B/",
    "V/",
    "E/",
    "INPUT_ROOT/",
    "docs/phase-a-dev-spec/",
    "其他工位证据、派发记录及所有未列入本卡写集的路径"
  ]
}
```

- 生效写集取派发授权与上表交集。证据须在仓库外独立物理目录，step 只取 preflight、accept、handoff 或对应的用例 ID。cases 下仅以矩阵 caseId 命名，限该例自造工程、测试输入、输出、响应、原始日志、摘要、observation.json 和必要的临时备份。禁止越根、链接逃逸及改写已有证据。
- 在 M、V、D 签定的同一后继快照上接入。pack.py 和 editor_translation.py 必须保留 V→M 结果，editor_mcp.py 继承 M，editor.py 继承 V，kojo_candidate.py 继承 D。写前逐文件核差分与最新锚点。禁止编辑 close23.py、历史汇总、上游回执、真实卡、01、02 或任何派发证据。
- 仅测试驱动可在 cases 生成一次性输入、假候选、被篡改的副本和观察日志。`tools/gate_helper.py` 任何模式的写集均为空，包括缓存、修复回执、写模板。

## 冻结输入、输出与接口规格（Frozen Spec）

- `tools/n01/gate_report.py` 提供 `summarize(contract, diagnostics, ledgers, selectors, traces, performance) -> GateReport`。严格 02 C05.1。contract_ok、diagnostics_ok、files_accounted、events_accounted、complete 为布尔，selectable_body_holes、unsigned_gaps、missing_segments、tier2_open 为非负整数，behavior、performance_a、performance_b、phase_a 为 PASS / FAIL / UNVERIFIED，reasons 是 C05 码数组。缺计数输入时拒绝生成成功报告，LEDGER_OPEN 加缺字段，不能补零。
- `python -B -X utf8 tools/gate_helper.py render --task ID` 按 00 §5 输出单任务 UTF-8 草稿。`python -B -X utf8 tools/gate_helper.py verify --receipt PATH` 输出 UTF-8 JSON `{task,status,receipt_sha256,errors}`，失败原因另写 stderr。0 成功渲染或已验证 PASS，1 有效非 PASS 或前置未放行，2 输入缺失、结构、摘要或证据无效。缺物理文件为 2，确有合法未通过回执为 1。未知错误不得退出 0。
- 打包入口 C10 实际退出 0 / 2；总门禁拒绝保留 `N01: pack failed:` 与主码。编辑台、MCP 业务结果与机器报告使用同一 GateReport 和原因。协议送达成功不等于业务通过。对开发小包编译、Phase A 发布和全项目 complete 分列，编译成功不得单独开启发布。
- 在受信发布上下文按被检项目和实际候选摘要关联六项输入。不存在上下文时，普通作者小包可保持 C05.2 的局部编译返回，完整产品发布缺证据则阻断。不得借请求参数切换到小包模式绕过绑定。回执验签输入来自派发者固定的摘要和候选证据，不能拿待验回执自身的 pins 作信任根。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s0_r_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。下表原始流由测试侧另行落盘。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 按实际来源版本和事件主键核 D6 逐条去向及证据。分别计算未决、真丢编、未签与可选正文缺口。在 F 尚未交付时保留未证状态。G0 验收使用自造账本，不得把真实缺失数据默认置真。
2. 实现统一裁定。选中作者正文为空或仅颜色回调报 AUTHOR_BODY_MISSING。来源漏行、签认失效报 LEDGER_OPEN，缺包和坏摘要按 C10。检查真实包身份、双端行为及性能 A/B，区分 FAIL 和 UNVERIFIED。B 未达仍报告未达，不误判 A，未授权门禁不得放行。
3. 在最终替换前接入 CLI、kojo_candidate、两类 EditorTools 构建、编辑台和机器摘要。所有端显示同一失败主因。保留隔离构建结果和审计轨迹，禁止把未通过的完整产品发布到目标。保持自由稿局部编译原契约，不用尚未完成的 Stage 3 挡住 C05.2 的 good 编译验证。
4. 从 00 的唯一 DAG JSON 和派发目录按 ID 展开组合卡，核元信息、八标题、子 ID、直接前置与传递链。render 计算实际 01/02/整卡及前置回执 SHA-256，核受信派发快照和上游候选，渲染 00 §5 模板。缺授权字段保持草稿。最终文本由派发方固化并计算 dispatch 摘要，工具不自签。
5. verify 逐字节计算 receipt_sha256，拒绝重复键。动态读取 01 §5 Schema 并验证，复验 pins、实际文件路径、允许根、原始两流、产物、前置哈希和状态。历史卡从已签快照读取。按 caseId 回查两种 checks、共享夹具和命令，检查负例确实发生且无额外副作用。数据只能解析，禁止执行其中给出的命令。
6. 测聚合文件摘要不变但缺负例和报告被改但摘要未更新两种独立失败。stderr 为 null、空串或空文件只表示已捕获且真空；非空必须用文件引用。输出中不得带控制命令、凭证或自动接续下一工位的副作用。
7. 对工具输入与整个隔离夹具树先后做文件名和字节摘要对照。用真实三卡回执再验引导期计算结果及本卡新工具，绝不把 gate_helper 自身当作开工前置。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止把 contract_ok、generated、退出 0、MCP isError=false 或一次命中当作全项目完成。
2. 禁止将 123 项跳过、更名、合法静默、未授权作者、缺块或签认过期改成默认作者成功。
3. 禁止在工具里维护第二份 DAG、卡映射或 Schema，禁止只查 PASS 字样、只验证报告路径形状。
4. 禁止为了测试缺卡、坏摘要或缺前置而改真卡或真回执。工具不得落盘、代签或启动外部命令。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 任一 M/V/D 回执、产物或共同快照不可核，`DEP_MISSING` 或 `INPUT_DRIFT`。
2. 冻结派发模板、Schema 与当前任务身份矛盾，`SPEC_CONFLICT`。
3. 传输或显示层必须改变卡外公共协议才能保留业务状态，`SCOPE_DENIED`。
4. 真实材料没有权威判定依据，`LEDGER_OPEN`。仅阻断对该材料的产品通过声明，继续以隔离红例验证护栏。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。先执行 A，实施完成后再执行 B 和后续直接复核。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A · 当前可运行的只读预检**　Python 正向退出 0 并输出 `R_BASE nodes=32 edges=61 gaps=123 historical_complete=false tier=74/49`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
@'
from pathlib import Path
import hashlib,json,os,re
if not __debug__: raise SystemExit("SPEC_CONFLICT")
spec=Path("docs/phase-a-dev-spec")
contract=spec/"02-ARCH-CONTRACTS.md"
def extract(p):
    return [json.loads(t) for t in re.findall(r"(?ms)^\x60{3}json\n(.*?)^\x60{3}$",p.read_text("utf-8"))]
sha=lambda b:hashlib.sha256(b).hexdigest()
assert sha(contract.read_bytes())=="06541a87098e19744b7a69d147fbfe07af06a723ab7fe6894c757d082cc669be"
blocks=extract(contract)
B=Path(".local/kojo-4981-delta/bulk")
inputs=Path(os.environ.get("INPUT_ROOT","C:/Users/derst/AppData/Local/Temp/EraTW-Next-native-plan-5d2a842f"))
from graphlib import TopologicalSorter
import csv, io
d=spec/"00-MASTER-INDEX.md"
dag=extract(d)[0]
rec=extract(spec/"01-AGENT-CONSTITUTION.md")[0]
assert set(TopologicalSorter(dag).static_order())==set(rec["$defs"]["task"]["enum"])
assert len(dag)==32 and sum(map(len,dag.values()))==61 and dag["S0-M"]==["S0-V"] and dag["S0-V"]==[] and dag["S0-R"]==["S0-M","S0-V","S0-D"]
r=json.loads((B/"rev23-汇总.json").read_bytes())
assert r["contract_ok"] is True and r["complete"] is False
assert [r[k] for k in ("base","added","coverage","total","skips")]==[31215,80,31295,31418,123]
assert r["total"]-r["coverage"]==r["skips"]>0
p=inputs/"04-events-123.csv"
assert sha(p.read_bytes())=="4f55e788454cac6aa65ca32b176b40e69f90ae5263bd14a0802d5bf1766fe5cf"
with p.open(encoding="utf-8-sig",newline="") as f: rows=list(csv.DictReader(f))
for row in rows:
    if row["共因组"] in {"13","19","29","46","47"}: row["分层"]="Tier 2"
s=io.StringIO(newline="")
w=csv.DictWriter(s,fieldnames=list(rows[0]))
w.writeheader()
w.writerows(rows)
assert sha(s.getvalue().encode("utf-8-sig"))=="0ae74b2019d47e19302e9187c69eca370cb2b04f3a1c18b0caeb50a868fb6612"
assert sum(x["分层"]=="Tier 1" for x in rows)==74
print("R_BASE nodes=32 edges=61 gaps=123 historical_complete=false tier=74/49")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S0-R preflight failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 25 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- full 是隔离、不可派发的合成候选。四布尔均真、四计数均 0、三类证据均 PASS、有对应来源/行为/包身份，期望 phase_a=PASS、complete=true。tier2 仅令 tier2_open=1，提供来源已清与获准延期依据，phase_a 可 PASS，complete=false。模拟证据不得混入产品回执。
- history 重放原 31215 + 80 = 31295 / 31418，123 跳过。drop 删除唯一来源行，expired 让签认绑定过期源摘要，color 只留下颜色回调，block 删一个列明的包文件。分别从 full 副本启动，把按候选摘要绑定的受信发布输入置于该例隔离工程，真实打包子进程返回 2，三处业务状态与机器报告全红，旧包 SHA 不变。实际运行 `[sys.executable,"-B","-X","utf8","-m","tools.n01.pack",str(root),str(output),"--drafts","--native-rules"]`，root 与 output 由本例隔离夹具指定；接入被测材料须走正式汇总输入，禁开生产测试后门。独立缺块用 C10 PACK_MISSING，文件存在但摘要改动报 PACK_DIGEST。
- pending 去掉双端轨迹，行为 UNVERIFIED，不能宣称通过。perf 对同包分别输入 C08.1 的 350/400 边界有归因、x₄=351、x₅=401、351 无归因、T_host=720 且 T_full=1040，断言 A 为 PASS/FAIL/FAIL/UNVERIFIED/PASS，末例 B=FAIL 并产生宿主子项，矩阵取第 3 例 A。
- render 以真实 S0-R 及三前置渲染，对照 00 §5 再独立重算全部哈希。verify 以 M 实回执验证。下列变体只改临时副本，使用现有签发输入的隔离镜像，保持非目标字段和对应摘要有效。array 为正反例数组，aggregate 改为一份正反例 JSON，stderrNull / stderrEmpty 分别取 null 与空串，stderrFile 给非空原日志引用，均期望退出 0。
- failReceipt 用真实结构的 FAIL 回执，blockedParent 用此回执作直接前置并按实更新引用，render 退出 1。missingParent 在临时根删去一个前置文件，cardByte 单改卡的一个 ASCII 字节不更新签发摘要，badReport 改文件不更新引用，noNegative 删负例后重算报告摘要，badStderr 填裸字符串 `error.log`，skipCase 将负例改为 skipped，分别退出 2。失败必须有非空 stderr 且无可派发正文。矩阵的 rejected / withheld 从退出码、errors 或 stderr、未输出放行指令共同归纳，不新增 C05 错误码。

首次在本卡尚无 cases 和 checks.json 的证据目录执行，先确认测试脚本已交付并核对实际路径。记录原生进程的 $LASTEXITCODE，PowerShell 包装在非零时抛错终止。Python 汇总退出 0 表示全部断言满足，1 表示失败，2 表示缺输入或无权使用该目录。每轮使用新的隔离证据根，失败证据原样保留。若测试驱动、断言或报告缺失，不得签收。

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
@'
import os,sys,runpy,json,hashlib
from pathlib import Path
def stop(msg):
    print(msg,file=sys.stderr)
    raise SystemExit(2)
if not __debug__ or not os.environ.get("EVIDENCE_ROOT"): stop("DEP_MISSING")
base=Path(os.environ["EVIDENCE_ROOT"])
def check_path(p):
    if not p.is_absolute() or ".." in p.parts: stop("SCOPE_DENIED")
    for part in (p,*p.parents):
        if part.is_symlink() or getattr(part.lstat(),"st_file_attributes",0)&0x400:
            stop("SCOPE_DENIED")
if not base.is_dir(): stop("SCOPE_DENIED")
repo=Path.cwd()
check_path(repo)
check_path(base)
if any(p.samefile(repo) for p in (base,*base.parents)): stop("SCOPE_DENIED")
out=base/"S0-R"
driver=Path("tests/pa1_s0_r_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
run=runpy.run_path(str(driver),run_name="pa1_probe")["probe"]
rows="""full positive - PASS
tier2 positive - PASS
history negative 2 LEDGER_OPEN
drop negative 2 LEDGER_OPEN
expired negative 2 LEDGER_OPEN
color negative 2 AUTHOR_BODY_MISSING
block negative 2 PACK_MISSING
digest negative 2 PACK_DIGEST
pending negative - UNVERIFIED
perf negative - FAIL
render positive 0 rendered
verify positive 0 PASS
array positive 0 PASS
aggregate positive 0 PASS
stderrNull positive 0 PASS
stderrEmpty positive 0 PASS
stderrFile positive 0 PASS
failReceipt negative 1 FAIL
blockedParent negative 1 withheld
missingParent negative 2 rejected
cardByte negative 2 rejected
badReport negative 2 rejected
noNegative negative 2 rejected
badStderr negative 2 rejected
skipCase negative 2 rejected""".splitlines()
report=[]
for row in rows:
    key,kind,rc,code=row.split()
    case=out/"cases"/key
    case.mkdir(parents=True,exist_ok=False)
    result=run(key,case)
    expected=[None if rc=="-" else int(rc),code]
    actual=[result["exit"],result["code"]]
    checks=result["assertions"]
    ok=(actual==expected and isinstance(checks,dict) and bool(checks)
        and all(v is True for v in checks.values()) and bool(result["observed"])
        and bool(result["initial"]) and bool(result["input"])
        and result["method"] in ("DIRECT","SYNTHETIC","STATIC","INHERITED"))
    raw=case/"observation.json"
    with raw.open("x",encoding="utf-8") as f: json.dump(result,f,ensure_ascii=False,allow_nan=False)
    report.append(dict(caseId=key,kind=kind,initial=result["initial"],input=result["input"],
        expected=expected,observed=actual,method=result["method"],outcome="PASS" if ok else "FAIL",
        evidence=[dict(path="evidence/"+raw.relative_to(base).as_posix(),
                       sha256=hashlib.sha256(raw.read_bytes()).hexdigest())]))
    print(key,actual,report[-1]["outcome"])
with (out/"checks.json").open("x",encoding="utf-8") as f: json.dump(report,f,ensure_ascii=False)
sys.exit(0 if all(r["outcome"]=="PASS" for r in report) else 1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S0-R acceptance failed ($LASTEXITCODE)" }
```

**工具交付后直接复核**　在 REPO 与上述环境运行。前两条退出 0，末条输入路径必须不存在，工具退出 2，脚本校验该预期后继续。真实 M 回执无效即停，不能把负例当替代。

```powershell
python -B -X utf8 tools/gate_helper.py render --task S0-R
if ($LASTEXITCODE -ne 0) { throw 'render failed' }
python -B -X utf8 tools/gate_helper.py verify --receipt "$env:EVIDENCE_ROOT/S0-M/receipt.json"
if ($LASTEXITCODE -ne 0) { throw 'M receipt invalid' }
$missing = Join-Path $env:EVIDENCE_ROOT 'S0-R/not-issued/receipt.json'
if (Test-Path -LiteralPath $missing) { throw 'fixture collision' }
python -B -X utf8 tools/gate_helper.py verify --receipt $missing
if ($LASTEXITCODE -ne 2) { throw 'missing input falsely accepted' }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S0-R/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S0-R、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置S0-M、S0-V、S0-D 各一条 task 与 receipt 引用，逐个核 SHA-256、PASS、实际产物及传递依赖，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S0-R/checks.json` 及实际摘要，全文核对 25 个 ID、逐例断言与证据|
|metrics / artifacts|32 节点、61 边、前置实回执 3/3、历史缺口 123、各端状态差异数 0、假绿数 0、工具写入 0、正反例分退出码计数。每项给 name、value、unit、source。列原始观察、必要命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 S1-K、S2-C 汇总红例、GateReport、工具源码哈希和三份核验记录。路由签认仍是 S1-K 独立门禁。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
