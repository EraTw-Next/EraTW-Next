# S0-V · 保存、检查和构建共享候选诊断

## 元信息头（Metadata）

```json
{
  "id": "S0-V",
  "priority": "P0",
  "requires": [],
  "receipts": [],
  "scope": "避免写手把未检查或有确定错误的版本当成可发布候选",
  "parallel": "可与 D、F 和 M 独占部分并行。共享四文件 V 先交接，M 后接入，R 最后合入",
  "spec": "PA-1"
}
```

**批次 2 审核稿**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 3 个仓库新文件、5 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，实际 `base` 取派发记录中的本地隔离提交。先核干净基线与已批准的前置差分，再将审计行号映射到当前树，禁按附近行猜测。
- 前置回执为空数组，不能添加其他卡的 PASS 依赖。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C05.1–2 全部、C06.1 写前判定与 C06.2 不确定写入返回、C10 作者 CLI 与打包 CLI。C05.2 原 JSON 是唯一十例 body 来源，初态也须按其前文构造。无 D1–D6 输入，不借用整册游戏文本做编辑测试。
- `integrations/kojo/pro03/editor.py:557–577,830–859,941–971` 保存与展示，`tools/authoring/editor_service.py:246–275,295–322` 提案及调用，`tools/authoring/document.py:74–116` 候选原字节，`tools/authoring/workspace.py:112–145,164–221` 提交与恢复，`tools/authoring/__main__.py:12–57,61–90` CLI 分派。
- `tools/authoring/editor_translation.py:40–57,76–127,170–192,283–301`、`tools/authoring/editor_mcp.py:166–223` 共享构建及检查。`tools/n01/compiler.py:182–190,239–263,4042,4116,4555–4578,4610,4893–4952,4974–4985`、`tools/n01/terms.py:19–25,51,1063–1184`、`tools/n01/batch.py:1472–1605,1876,2199–2239`、`tools/n01/pack.py:79–84,244–321,331–363` 查真实解析、依赖与发布点。
- `tests/test_editor_service.py:14–102`、`tests/test_editor_translation.py:15–124`、`tests/test_editor_panel.py:1–14`、`tests/test_n01.py:335–342`、`tests/test_n01_wave1_compiler.py:152–162` 看入口与测试边界。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "tools/authoring/validation.py",
    "tools/n01/candidate_checks.py",
    "tests/pa1_s0_v_probe.py"
  ],
  "modify": [
    "tools/authoring/editor_service.py",
    "tools/authoring/editor_translation.py",
    "tools/authoring/workspace.py",
    "tools/n01/pack.py",
    "integrations/kojo/pro03/editor.py"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S0-V/checks.json",
    "EVIDENCE_ROOT/S0-V/environment.json",
    "EVIDENCE_ROOT/S0-V/changes.diff",
    "EVIDENCE_ROOT/S0-V/receipt.json",
    "EVIDENCE_ROOT/S0-V/blocked.json",
    "EVIDENCE_ROOT/S0-V/logs/{step}.stdout",
    "EVIDENCE_ROOT/S0-V/logs/{step}.stderr",
    "EVIDENCE_ROOT/S0-V/cases/{caseId}/"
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
- **文件互斥，不新增 PASS 依赖**。共享文件仅 `tools/authoring/editor_service.py`、`tools/authoring/editor_translation.py`、`tools/authoring/workspace.py`、`tools/n01/pack.py`。V 先提交诊断接点的隔离差分及四文件前后摘要给派发者，停止写共享文件。M 仅在派发者登记接点版本与变更行映射后串行接入守恒。两卡独占部分可并行。M 不得覆盖 V 的检查结果，V 接手联验时只读 M 版本。返修先交还写权并重新锁定差分。
- 同一合入快照执行 C05.2 十例，V 持有十例报告，M 负责 erased 和审批链独立反例。可按摘要交叉引用同一实测，各自独立出回执，互不等待对方 PASS。联验前不得凭接口替身通过。R 只有收到 M、V、D 三份有效回执才可接手。各卡 diff/files 只归自己写入部分。
- 不改原生解释器、已有编译器词表、M 的批准与锁实现或 R 的总门禁。GUI 仅接现有保存结果和诊断显示。

## 冻结输入、输出与接口规格（Frozen Spec）

- `tools/authoring/validation.py` 实现 C05.1 的 `validate_candidate(project, relative_path, after_bytes, expected_revision, mode) -> DiagnosticReport`，输入是可信项目、规范相对路径、编辑后的原字节、写前修订及核准模式。`tools/n01/candidate_checks.py` 提供共同检查逻辑，复用现有解析和依赖解析，不能复制新文法。
- 报告严格按 C05.1。revision 为 SHA256(after_bytes)，expected_revision 只校验写前版本。spec、syntax_validation、status、writes、diagnostics 均必有。逐项返回 code、severity、stage、source、related、via、cause、message、hint。源行一基闭区间，按路径字节、首末行、code 排序。
- 建议 / 检查不写盘。自由创作已保存错误稿必须 failed / draft-with-errors，禁止发布。忠实迁移确定错误 failed / blocked / writes=false。动态不可证 indeterminate / needs-review。基础不可用 unavailable / blocked / DIAGNOSTICS_UNAVAILABLE。erased 可语法 passed 但守恒 blocked，主码由 M 给出。不得把旧外层 syntax_validation 与 validation 写成两种结论。
- C10 两 CLI 必须保留真实退出 0 或 2。打包失败 stderr 以 `N01: pack failed:` 起始并保留原错误定位。业务拒绝的 CLI 响应保留 error.details.validation。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s0_v_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。下表原始流由测试侧另行落盘。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 用 SourceDocument.edit 形成候选。显式校验提交前摘要，在实际项目的依赖视图中只替换当前缓冲。以候选字节生成 revision，不能从未保存的旧文件重新取 body。隔离处理无 BOM、BOM 和原行尾，不用转换后的列号顶替源行。
2. 复用既有符号、下标、只读目标、结构栈、调用及跳转判定。将实际错误变换成 C05.1 报告并关联调用源和依赖。缺失语法基础显式阻断，不因只通过词法而发布。
3. 在同一 IF 链归一化纯条件中的变量、固定下标和整数区间，按顺序累积前支并集。只有后支可取域扣除并集后为空才报 branch-shadowed，并列出覆盖它的前支。下标改变、写入、调用和随机参与时中止不合法推论。
4. 关联按钮值、同次输入、RESULT、实际 CASE 范围、其余和重试路径。只拒绝可证明没有消费路径的值。重赋值、异次输入或动态选择不可确定时给可定位的待证原因。不能以发现任意 CASE 判已处理。
5. 把报告接入 propose、apply、Workspace 直达保存、恢复、inspect_source、build_candidate、build_rule_profile、独立 pack 和编辑器。拒绝时不调发布，不清空缓冲和诊断。自由稿能保留带错文本，重读后仍见问题。M 的槽位拒绝优先保护已批准原稿。
6. 将四文件接点交 M。合入同一快照后逐一走保存、检查、服务端构建、真实独立打包进程及 GUI 展示路径，比较 revision、主码、来源与 related。另测 CLI 直写和 MCP 构建分派，不关闭守恒以取得十例通过。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止通过字符串搜索特判 FLGA、NOWHERE、十例文件名或数字常量。
2. 禁止在保存成功时清除错误，或把旧稿、空依赖树和编译器不可用当成检查通过。
3. 禁止把部分重叠、不同输入、可达默认、有效 TRY 或合法重试报为确定错误。
4. 禁止用 WinError 5、无权限、错误参数、跳过 CLI 或未实际复读新包冒充语义拒绝或成功。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 候选和实际编译的版本或依赖视图不一致，`INPUT_DRIFT`。
2. 无法调用现有检查基础且需扩展写集，`DIAGNOSTICS_UNAVAILABLE`。
3. 原生条件、副作用或重试语义无证可判，`SEMANTICS_UNKNOWN`。
4. M 接点或可写的真实 CLI 测试副本缺失，联验停在 `DEP_MISSING` 或 `IO_FAILURE`。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。先执行 A，实施完成后再执行 B。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A · 当前可运行的只读预检**　需要现有 jsonschema。Python 正向退出 0 并输出 `V_BASE cases=10 controls=2`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
assert sha(contract.read_bytes())=="2374a33c0be05dc023e3f95c1714ec80b9c24a601ce5fe7de03569c75e631ae4"
blocks=extract(contract)
from jsonschema import Draft202012Validator
v=Draft202012Validator(blocks[0])
fixture=blocks[1]
assert set(fixture)==set("good unknown talent shadow missing forward unhandled syntax badwrite erased".split())
src={k:("场景 SYSTEM_TITLE\n"+s+"\n返回 0\n").encode() for k,s in fixture.items()}
assert src["erased"]==src["good"] and src["shadow"].decode().splitlines()[3]=="另若式 FLAG:1 >= 2"
assert src["missing"].decode().splitlines()[5]=="调用 NOWHERE"
r=dict(spec="PA-1",revision=sha(src["good"]),syntax_validation="passed",
       status="ok",writes=False,diagnostics=[])
assert v.is_valid(r)
assert not v.is_valid(dict(r,syntax_validation="not-performed"))
assert not v.is_valid(dict(r,status="blocked",writes=True))
print("V_BASE cases=10 controls=2")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S0-V preflight failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 17 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

**十例输入**　按本段 A 的 fixture 读取 C05.2 JSON，逐例新建独立 author 项目。文件为 drafts/demo.story，UTF-8、LF、无 BOM。初态 `场景 SYSTEM_TITLE\n说 plain\n返回 0\n`，erased 则为忠实来源的两行 A、B。候选规则与 A 的 src 完全相同。每例同时从未保存缓冲、已保存或隔离候选及实际 CLI 复测。对拒写例只在另一忠实副本预置坏稿，不覆盖受保护的原稿。每个例的打包输出为本例新路径，另核上个有效包摘要未变。

|caseId|打包与保存的共同判据|
|---|---|
|good|语法 passed，保存后读到 A，服务端与 CLI 生成有效新包并复读，未宣称行为通过|
|unknown / talent|第 2 行分别 expression-symbol、expression-index|
|shadow|第 4 行 branch-shadowed，related 包含第 2 行|
|missing / forward|第 6 行 unresolved-call、unsupported-transfer|
|unhandled|第 2 行 button-unhandled，related 指向第 3–5 行，值 1 未处理|
|syntax / badwrite|第 2 行 unclosed-if、symbol，分别指出 IF 起点和 CHARANUM 只读|
|erased|原第 3 行 SLOT_LOSS 和 APPROVAL_REQUIRED，保存与绕过保存构建均拒，另取一次精确批准应成功并在消费后拒绝重放|

- 八个错误先对自由工程保存带诊断草稿，再在忠实工程验证拒写。每个例从其目录以真实参数数组执行 `[sys.executable,"-B","-X","utf8","-m","tools.n01.pack",str(drafts),str(output),"--drafts","--native-rules"]`，cwd 固定 REPO。矩阵 exit 取该子进程，错误行取实际诊断。所有保存路径逐一对齐。仅用服务端 mock 失败。
- 正控 partial 将 shadow 第 2 行改成 `若式 FLAG:1 >= 2`，后支 `另若式 FLAG:1 >= 1`。fallback 给 unhandled 的结束选择前插入 `其余\n说 B`。optional 将 missing 的调用改成 `尝试调用 NOWHERE`。validIndex 用独立原生对照 `CSV/Talent.csv` 写 `7,细心\n`，`main.erb` 写 `@entry\nRETURN TALENT:TARGET:细心\n`，验证名称解析为 7。retry 在 unhandled 按钮前插入 `重试定点 FIRST_TRY`，在结束选择前插入 `其余\n重试转往 FIRST_TRY`，检查结果 1 确实回到原选择。
- dynamic 在输入后插入另一次 `输入整数` 使原关联失效，不能强判 button-unhandled。unavailable 在测试边界令检查基础抛 OSError，必须在写入前拒绝。GUI 观察保存成功和失败后的缓冲、诊断与构建按钮，测试夹具结果和实际交互证据分列。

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
out=base/"S0-V"
driver=Path("tests/pa1_s0_v_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
run=runpy.run_path(str(driver),run_name="pa1_probe")["probe"]
rows="""good positive 0 generated
unknown negative 2 expression-symbol
talent negative 2 expression-index
shadow negative 2 branch-shadowed
missing negative 2 unresolved-call
forward negative 2 unsupported-transfer
unhandled negative 2 button-unhandled
syntax negative 2 unclosed-if
badwrite negative 2 symbol
erased negative 2 SLOT_LOSS
partial positive 0 generated
fallback positive 0 generated
optional positive 0 generated
validIndex positive - passed
retry positive - passed
dynamic negative - needs-review
unavailable negative - DIAGNOSTICS_UNAVAILABLE""".splitlines()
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
if ($LASTEXITCODE -ne 0) { throw "S0-V acceptance failed ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S0-V/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S0-V、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为空数组，不能添加其他卡的 PASS 依赖，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S0-V/checks.json` 及实际摘要，全文核对 17 个 ID、逐例断言与证据|
|metrics / artifacts|十例逐行矩阵、正常 1 / 确定错误 8 / 删行 1、各端摘要及主码差异数 0、合法对照误报 0、错误候选发布 0。每项给 name、value、unit、source。列原始观察、必要命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 S0-M、S0-R、S2-W 候选诊断样例、共享接点基准、真实 CLI 输出和 GUI 观测。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
