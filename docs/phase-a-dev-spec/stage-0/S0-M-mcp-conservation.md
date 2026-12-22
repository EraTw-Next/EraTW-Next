# S0-M · 忠实迁移守恒与一次审批

## 元信息头（Metadata）

```json
{
  "id": "S0-M",
  "priority": "P0",
  "requires": ["S0-V"],
  "receipts": ["EVIDENCE_ROOT/S0-V/receipt.json"],
  "scope": "阻止未经批准的文本丢失、串槽、旁路发布和不确定写入重试",
  "parallel": "只在 V 通过后实施，可与 D、F 并行，R 最后合入",
  "spec": "PA-1"
}
```

**批次 2 审核稿**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 3 个仓库新文件、6 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，实际 `base` 取派发记录中的本地隔离提交。先核干净基线与已批准的前置差分，再将审计行号映射到当前树，禁按附近行猜测。
- 前置 `EVIDENCE_ROOT/S0-V/receipt.json` 必须 PASS。按 01 §5 验派发摘要、提交或隔离差分、候选、checks.json 中 16 例和 `tests/pa1_s0_v_probe.py` 全文件（回执中 path 与 after 摘要）。锁定同一树，禁止用未签工作副本。
- 02 C00、C05.1–2、C06.1–2、C10。只取 C05.2 的 good、erased 及 C06 表中十项。六表 D1–D6 不参与写授权，无 CSV 输入。
- `tools/authoring/editor_mcp.py:46–95,98–138,166–223` 写工具集合、固定源及两项直调。`tools/content/agent.py:67–83,197–240` 传输与错误明细。`tools/authoring/editor_service.py:43–88,137–182,216–322` 创建、导入、资源、提案、导出与分派。
- `tools/authoring/__main__.py:12–57,61–90` 直达 CLI。`tools/authoring/document.py:74–116` 原字节区间。`tools/authoring/workspace.py:25–54,67–145,164–221,240–285` 路径、备份、提交、恢复、ZIP。`tools/authoring/file_lock.py:1–4,16–46`、`tools/authoring/recovery.py:51–90` 复用锁及不确定写入证据。
- `tools/authoring/editor_translation.py:131–156,170–192,283–301`、`tools/n01/pack.py:79–84,244–321,331–363` 两种构建与独立命令。测试入口 `tests/test_editor_mcp.py:14–137,153–182`、`tests/test_editor_service.py:14–102`、`tests/test_editor_translation.py:15–45`。共享文件按 V 的 PASS 快照和已核定行号映射定位。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "tools/authoring/conservation.py",
    "tools/authoring/approval.py",
    "tests/pa1_s0_m_probe.py"
  ],
  "modify": [
    "tools/authoring/editor_service.py",
    "tools/authoring/editor_translation.py",
    "tools/authoring/workspace.py",
    "tools/n01/pack.py",
    "tools/authoring/__main__.py",
    "tools/authoring/editor_mcp.py"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S0-M/checks.json",
    "EVIDENCE_ROOT/S0-M/environment.json",
    "EVIDENCE_ROOT/S0-M/changes.diff",
    "EVIDENCE_ROOT/S0-M/receipt.json",
    "EVIDENCE_ROOT/S0-M/blocked.json",
    "EVIDENCE_ROOT/S0-M/logs/{step}.stdout",
    "EVIDENCE_ROOT/S0-M/logs/{step}.stderr",
    "EVIDENCE_ROOT/S0-M/cases/{caseId}/"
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
- `tools/authoring/editor_service.py`、`tools/authoring/editor_translation.py`、`tools/authoring/workspace.py`、`tools/n01/pack.py` 严格 V → M。V 已收口后 M 一次接入守恒，在自己的证据根复跑 V，禁止写 V 的探针、报告或回执。
- 24 项守恒验收含 C05.2 的 erased，叠加 V 的 16 项回归，合计 40 项均须通过。C05.2 的 1 个正常、8 个确定错误及 1 个未批删除均须在 M 交付树上成立。
- 仅本卡实现受信审批 CLI。禁改 GUI、传输层基类、锁与恢复原语、词法规则、真实作者工程。批准演练只在自造临时项目的隔离测试身份下运行。

## 冻结输入、输出与接口规格（Frozen Spec）

- C06.1 在 `tools/authoring/conservation.py` 实现 `plan_change(project, operation, target, candidate_bytes, expected_revision) -> DiffPlan`。在 `approval.py` 实现 `approve_change(plan_id, review_ref) -> ApprovalRecord` 与 `commit_change(plan_id, expected_revision) -> DiagnosticReport`。复用 V 的 `validate_candidate` 和 C05.1，保留 proposal_id 的单独一致性检查。
- 原件、当前稿、待写稿三方逐槽。DiffPlan 固定 `plan_id, project, operation, target, source_manifest_sha256, before_sha256, after_sha256, diff_sha256, slots, validation`。C06.1 八字段、原始字节、规范 JSON 排序、拆合、ABSENT 和多文件规则逐项执行。空差异摘要 `4f53cda18c2baa0c0354bb5f9a3ecbe5ed12ab4d8e11ba873c2f11161202b945`。拒绝审批豁免语法、路径或身份错误。
- C06.2 ApprovalRecord 严格 17 字段，令牌只在服务端。`ISSUED → CONSUMED` 或 `ISSUED → VOID`。项目级本地 OS 排他锁，冻结标记独立。不得把锁、状态或权限交 MCP 客户端。
- CLI 保留 `python -B -X utf8 -m tools.authoring --workspace ROOT --allow-write` 单 JSON stdin。新增同入口 `--approve-plan PLAN_ID`，只允许可信本地人工终端核准已显示的精确计划。拒绝非交互自批。成功 0，业务拒绝 2，结果按 C10。MCP 原协议不改，业务拒绝保留主码、相关行和 validation。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s0_m_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。下表原始流由测试侧另行落盘。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 由受信项目登记和来源清单解析 policy、源身份与目标实际路径。在全部入口校验工作区授权、真实物理路径、版本和权限。来源登记存在时不得通过换名、请求切换自由模式或删标识解除约束。普通自由稿与未改动的保存保持原能力。
2. 从原始字节抽取槽位，按来源修订、作者、角色、事件、分支、随机组、输出次序、槽类型匹配。比较文本、插值、颜色、重数、换行和等待。可还原拆合列全边，无法证明则 SLOT_UNPROVEN。相对原件扣除仅有不可变历史证明的已批差异，再核本次净变化，防止分次删文。
3. 在 proposal 生成后、实际写入前重算精确 diff。删除给 SLOT_LOSS，改写、跨组、重排或重复充抵给 SLOT_CHANGED，未授权同时给 APPROVAL_REQUIRED。输出旧新位置和受影响槽。无授权不产生目标、临时发布包或成功回执。
4. 在 create_document、import_document、apply、restore、recover 进入最终提交前接同一守卫，覆盖 Workspace 直达路径。create_resource 仅新建许可资源，拒绝文档伪装。export、export_mod、build_candidate、build_rule_profile 在发布前重核完整输入、输出、现有许可历史与目标冻结状态。CLI 独立打包及翻译层直调也须执行，避免双重消费。
5. CLI 只显示固定提案、路径、实体摘要和逐槽差异，明确确认才签发。人工拒绝或模型构造的 approved、review_ref、plan_id 不能产生许可。锁内核对 C06.2 每个绑定和到期时间，放行前再读版本。对已识别本次许可执行一次核销，其他人的未用记录不受伪造请求影响。
6. 同卷暂存、刷盘、复读和一次原子发布。确认 after 后同步持久化核销并复读。已知未发布且 before 匹配则保旧稿、VOID。发布后结果不可证时先落目标冻结标记，再令未消费记录 VOID。冻结落盘或隔离不可证时停止受影响写入口并返回 IO_FAILURE。不得把 write_uncertain 回报为正文肯定未动。
7. 接管前持锁核对遗留 ISSUED。before 未变只作废，after 或第三版本冻结。人工核对、手动解冻及新基线重提前禁止自动写出。锁竞争、过期、冻结和发布不确定反例在测试进程外部验证目标字节和记录终态。
8. 重验 V 驱动的交付摘要，完成 §8 B 两组真调用。对比 V 的原始主码、准确位置及副作用。M 必须修复本卡引入的回归，不得修改 V 驱动、基线或预期结果。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止把 proposal_id、模型给出的批准布尔值、字数相等或同名作者当作授权。
2. 不得只拦 EditorService.apply，放过 Workspace、导出、恢复或翻译层构建。
3. 禁止多页审批 UI、第四令牌状态、WAL、CAS、自动补核销或自动解冻。
4. 禁止让测试故障开关、假审批人、路径补丁进入生产或向模型交付明文令牌。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 受信项目登记或原始来源不可确定，`AUTH_MISSING`。不能把忠实工程改为自由稿。
2. V 的 PASS 快照摘要不符或行段漂移无映射，`INPUT_DRIFT`。
3. 无法在授权内隔离写入或冻结故障目标，`IO_FAILURE`。保留现场，禁自动重试。
4. 原件中出现无法判定的槽归属或等待含义，`SLOT_UNPROVEN`。测试故意构造的反例除外。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。先执行 A，实施完成后再执行 B。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A · 当前可运行的只读预检**　需要现有 jsonschema。Python 正向退出 0 并输出 `M_BASE tools=10 fields=17 states=3 rejected=4`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
from tools.authoring.editor_mcp import MUTATING
from jsonschema import Draft202012Validator, FormatChecker
S = blocks[2]
need = set(S["properties"]["operation"]["enum"])
assert set(MUTATING)==need and len(need)==10
v=Draft202012Validator(S,format_checker=FormatChecker())
x={k:"fixture" for k in S["required"]}
x.update({k:"a"*64 for k in x if k.endswith("_sha256") or k=="review_ref"})
x.update(spec="PA-1",policy="faithful",operation="apply",target="demo.story",
         slots=["b"*64],state="ISSUED",expires_utc="2030-01-01T00:00:00Z",consumed_utc=None)
assert len(x)==17 and v.is_valid(x) and v.is_valid(dict(x,state="VOID"))
assert v.is_valid(dict(x,state="CONSUMED",consumed_utc="2029-01-01T00:00:00Z"))
for bad in [dict(x,state="RESERVED"),dict(x,state="CONSUMED"),dict(x,approved=True),
            {k:n for k,n in x.items() if k!="diff_sha256"}]:
    assert not v.is_valid(bad)
print("M_BASE tools=10 fields=17 states=3 rejected=4")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S0-M preflight failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　先跑 M 的 24 例，再用上游驱动跑 16 例（报告 ID 为 V- 加原 ID，输入与断言保持不变）。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

|用例|确定输入与必验后果|
|---|---|
|clean / approved / erased|C05.2 原稿 `场景 SYSTEM_TITLE\n说 A\n说 B\n返回 0\n`，UTF-8 LF。空保存哈希不变。仅批准第 3 行 B→C，目标只变单字节、CONSUMED 一条。删第 3 行未批，原行 3 SLOT_LOSS 加 APPROVAL_REQUIRED，原稿、上个有效包不变|
|swap / duplicate / replace / move / wait / split|分别换序、将 B 换 A、B 换 C、将 B 从 FLAG:1 真支移到假支、删除 B 后独立一行 `等候`（WAIT）、拆合无来源映射。除 split 为 SLOT_UNPROVEN，其他出现 SLOT_CHANGED 或删除等待槽的 SLOT_LOSS。原件和目标摘要不变|
|allTools / cli / model|按 EditorTools.descriptors 和现有测试构造合法参数。一次请求只改一种条件。构建类在受信原件 A+B、当前稿 A 的独立工程复测，禁止伪造提案先删真稿。十入口各做一正一反。正常新建、原样导入、已批写或合法导出应成功。反例依次用换名删 B 的新稿或导入、删 B 的 apply / restore / recover、伪装成稿件的资源、带未批删 B 的 ZIP / Mod / 候选 / 规则包。资源报 PATH_DENIED，其余定位 SLOT_LOSS。输出 10 个不同工具名、各拒绝主码及实际目标摘要。CLI 绕过 proposal 直接用 Workspace 的 apply 请求删 B，expected_revision 取当前哈希，edits 使用 SourceDocument 原字节位置和原文。模型对已创建的未批计划从重定向 stdin 写入 YES 并传 `--approve-plan` 加该计划 ID，须在实际核发之前拒绝|
|scope / stale / expired / replay / race|对真实隔离许可分别只改 project、target、operation、来源、after、diff、slots，逐项拒收。旧稿外改为 D 后使用旧修订、到期时刻恰等于 expires_utc、成功后复用。两个独立写进程在同一项目提交同一许可，恰一成功，另一报 APPROVAL_REPLAY，只产生一次版本变化|
|pre / post / bootBefore / bootAfter / bootOther|测试夹具在同卷临时文件写入前抛 OSError、正文替换成功后写核销记录时抛 OSError。前者 before + VOID，后者 after + 冻结 + 原令牌作废。另以遗留 ISSUED 重启，分别预置 before、after、第三版 D。首种仅 VOID 不冻结，后二者均冻结且字节不动。验证进程重开后标记仍生效|
|frozen / unlocked|冻结中换工具重试写入、导出、构建，自动发布 0 次。模拟可信人工核对后手动解冻，旧令牌仍拒。以当前版本重新提案并获新范围批准才允许一次写入|

allTools 的矩阵主码取 apply 拒绝，其他九个入口各自另作硬断言。矩阵 exit=2 的用例均经真实 CLI 送达。split 直接给无逆向证据的双槽合并映射。CLI 真实子进程测试使用 `sys.executable -B -X utf8 -m tools.authoring --workspace` 后接本例工程路径及 `--allow-write`，向 stdin 写请求原文。审批成功只在隔离人审夹具内调用可信入口。至少保留一次可信人工确认流程记录，自动测试不得冒充真实用户。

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
out=base/"S0-M"
driver=Path("tests/pa1_s0_m_probe.py")
vdriver=Path("tests/pa1_s0_v_probe.py")
vp=base/"S0-V"/"receipt.json"
if not all(f.is_file() for f in (driver,vdriver,vp)): stop("DEP_MISSING")
check_path(vdriver.absolute())
check_path(vp)
vrec=json.loads(vp.read_bytes())
if (vrec["task"],vrec["status"])!=("S0-V","PASS"): stop("DEP_MISSING")
if [f["after"] for f in vrec["files"] if f["path"]==vdriver.as_posix()]!=[hashlib.sha256(vdriver.read_bytes()).hexdigest()]: stop("INPUT_DRIFT")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
run=runpy.run_path(str(driver),run_name="pa1_probe")["probe"]
rows="""clean positive 0 ok
approved positive 0 ok
erased negative 2 SLOT_LOSS
swap negative 2 SLOT_CHANGED
duplicate negative 2 SLOT_CHANGED
replace negative 2 SLOT_CHANGED
move negative 2 SLOT_CHANGED
wait negative 2 SLOT_LOSS
split negative - SLOT_UNPROVEN
allTools negative - SLOT_LOSS
cli negative 2 SLOT_LOSS
model negative 2 AUTH_MISSING
scope negative - APPROVAL_SCOPE
stale negative - APPROVAL_STALE
expired negative - APPROVAL_EXPIRED
replay negative - APPROVAL_REPLAY
race negative - APPROVAL_REPLAY
pre negative - IO_FAILURE
post negative - IO_FAILURE
bootBefore positive - VOID
bootAfter negative - WRITE_CONFLICT
bootOther negative - WRITE_CONFLICT
frozen negative - WRITE_CONFLICT
unlocked negative - APPROVAL_REPLAY""".splitlines()
regression="""good positive 0 generated
unknown negative 2 expression-symbol
talent negative 2 expression-index
shadow negative 2 branch-shadowed
missing negative 2 unresolved-call
forward negative 2 unsupported-transfer
unhandled negative 2 button-unhandled
syntax negative 2 unclosed-if
badwrite negative 2 symbol
partial positive 0 generated
fallback positive 0 generated
optional positive 0 generated
validIndex positive 0 generated
retry positive - passed
dynamic negative - needs-review
unavailable negative - DIAGNOSTICS_UNAVAILABLE""".splitlines()
if len(rows)!=24 or len(regression)!=16: stop("SPEC_CONFLICT")
vprobe=runpy.run_path(str(vdriver),run_name="pa1_v_regression")["probe"]
rows.extend("V-"+row for row in regression)
report=[]
for row in rows:
    key,kind,rc,code=row.split()
    case=out/"cases"/key
    case.mkdir(parents=True,exist_ok=False)
    result=vprobe(key[2:],case) if key.startswith("V-") else run(key,case)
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
if ($LASTEXITCODE -ne 0) { throw "S0-M acceptance failed ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S0-M/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S0-M、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置 S0-V 一条，核验 receipt 原字节摘要及 16 例 PASS，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S0-M/checks.json` 及实际摘要，全文核对 40 个 ID（本卡 24，V- 前缀回归 16）、逐例断言与证据|
|metrics / artifacts|工具覆盖 10/10、未批删改拒收率 100%、旁路成功数 0、单字节偏移、锁竞争成功数 1、重放成功数 0、故障点与冻结后自动写入数 0。每项给 name、value、unit、source。列原始观察、必要命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 S0-R、S2-W 逐工具响应、C06.2 状态与目标字节观测、V 的 16 例回归对照及 C05.2 十例汇总。不得收录明文令牌。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
