# S0-D · 保留投影首因与依赖链

## 元信息头（Metadata）

```json
{
  "id": "S0-D",
  "priority": "P0",
  "requires": [],
  "receipts": [],
  "scope": "让辅助过程失败能定位到真实来源与受影响入口，保护合法静默",
  "parallel": "与 M、V、F 并行，kojo_candidate.py 先 D 后 R",
  "spec": "PA-1"
}
```

**批次 2 审核稿**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 2 个仓库新文件、2 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，实际 `base` 取派发记录中的本地隔离提交。先核干净基线与已批准的前置差分，再将审计行号映射到当前树，禁按附近行猜测。
- 前置回执为空数组，不能添加其他卡的 PASS 依赖。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C05.1、C07.1 的证据边界、C10 错误与回执。无直接 CSV 输入，D6 的事件追踪留给 F/R。只用自造小依赖图和当前投影链。
- `tools/n01/kojo22_h.py:136–145,175–197` 候选形成、异常跳过及私有束裁剪。`tools/n01/terms.py:19–25` Invalid / Unsupported。`tools/n01/kojo_candidate.py:135–186,261–291,343–349,451–455,598,1112–1119,1189–1192,1233–1242,1353–1436,1499–1534` 依赖、闭包、投影、报告、发布。
- `integrations/gemuera/N01Loader.cs:1308–1326` 只读核对原拒载及 stderr 边界。`tests/test_n01_kojo_candidate.py:73–78` 现有缺边/环对照。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "tools/n01/projection_failure.py",
    "tests/pa1_s0_d_probe.py"
  ],
  "modify": [
    "tools/n01/kojo22_h.py",
    "tools/n01/kojo_candidate.py"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S0-D/checks.json",
    "EVIDENCE_ROOT/S0-D/environment.json",
    "EVIDENCE_ROOT/S0-D/changes.diff",
    "EVIDENCE_ROOT/S0-D/receipt.json",
    "EVIDENCE_ROOT/S0-D/blocked.json",
    "EVIDENCE_ROOT/S0-D/logs/{step}.stdout",
    "EVIDENCE_ROOT/S0-D/logs/{step}.stderr",
    "EVIDENCE_ROOT/S0-D/cases/{caseId}/"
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
- `tools/n01/kojo_candidate.py` 本卡先写。R 只能在 D 回执通过后读交付快照，保留 D 的诊断及阻断行为再接总判定。禁止写宿主、pack、现成 rev23 或其他投影器。候选小包、link、blockers、dependencies、coverage 仅在本卡隔离 cases 内生成。

## 冻结输入、输出与接口规格（Frozen Spec）

- 在 `tools/n01/projection_failure.py` 实现 `report_failure(source, stage, cause, via) -> Diagnostic`。沿用 02 C05.1 的 source / related 和 via 的 source、code、dependency 原字段，stage 只取已有枚举。source 为首个真实失败的源位置，不能用生成物行号冒充。via 由入口排至最近依赖。归因只在旁证记录保存原始 sourceSha256、异常类型及受影响入口，不向冻结 Schema 加键。
- 同一根因按原字节摘要、路径、首末行、角色、作者、事件、阶段、原因码及直接异常去重。不同入口各有独立 Diagnostic 和 via。首次 Invalid 或 Unsupported 报 PROJECTION_FAILED。缺必调报 REQUIRED_DEPENDENCY，若原解析已有 unresolved-call 则保留。未解析、未选、合法静默、合法可选缺失分别记录，均不得伪报直接执行。
- 输出沿用隔离构建的 link.json、blockers.json、dependencies.json、coverage.csv，未进入 build.files 的失败也须在链路与汇总可见。无可用整包时保留诊断，禁止覆盖有效候选。加载器原有拒载、false、stage/unit/op 和原始 stderr 不得转为投影成功。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s0_d_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。下表原始流由测试侧另行落盘。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 在 prepare 收集来源时保存原件到生成片段的行映射和来源摘要。区分前置谓词未满足、尝试后失败及真实生成成功。包装 project_in 边界，记录原异常，再延续既有独立候选采集。
2. 分别处理 Invalid、Unsupported、空组、多单元、名称、签名、前置调用和私有帧不符。尝试过的非法投影必须留下直接原因。私有束删除前记录触发删除的具体边，不能只报上层无候选。
3. 在 _prepare_link 的两处接入同一收集器。在 _dependencies 捕获必调的源行和目标，保留原异常因果链。不得覆盖更早的辅助项失败，也不得将所有异常压成 operand-contract。
4. 对每个被选择入口从实际调用边回溯首因。按当前路径检测环，保留不同入口各自的 via。合法 TRY 缺失不转必调，真实空颜色回调不当正文，未选择作者和未触发事件各标证据状态。
5. 将直接失败与传播结果并入 link_errors、依赖记录和报告，即使没有完整链或异常发生在 build.files 之前仍可回读。独立通过项可继续检查，含失败入口的整包禁止发布。保留原非零返回及加载器拒绝消息给 R 消费。
6. 在同一临时图修复叶后重走真实 prepare、依赖闭包和候选检查。比较两父可达行为、无关项与本次诊断，旧失败证据另存，不删历史记录。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止把捕获改成仅打印、返回空字典或统一 operand-contract。
2. 禁止只保留最后一个父调用者、把所有父项合成一条路径，或原地改写异常源行。
3. 禁止以捕获第一个错误后停止全部采集代替隔离，禁止用合法 TRY 掩盖必调缺失。
4. 禁止执行旧构建脚本生成新 rev23、修改旧包或按静态命中率宣称玩家行为通过。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 原件到投影片段的映射不能复现，`INPUT_DRIFT`。
2. 调用是否必需、是否属于未选作者的原生条件存在歧义，`SEMANTICS_UNKNOWN`。
3. 复现需要超出本卡的投影器、宿主写入或额外实机构建，`SCOPE_DENIED`。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。先执行 A，实施完成后再执行 B。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A · 当前可运行的只读预检**　Python 正向退出 0 并输出 `D_BASE cycle=closed missing=blocked propagated=gone`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
from tools.n01.kojo_candidate import _closure, _through_unchanged
edges={"root":{"b"},"b":{"root"}}
assert _closure("root",edges,set())=={"root","b"}
assert _closure("root",{"root":{"b"}},set()) is None
assert _through_unchanged({"h"},{"h":{"deep"},"deep":{"h","gone"}},{"gone"})=={"gone"}
required={"PROJECTION_FAILED","REQUIRED_DEPENDENCY","unresolved-call"}
assert required<=set(blocks[0]["$defs"]["code"]["enum"])
print("D_BASE cycle=closed missing=blocked propagated=gone")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S0-D preflight failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 12 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- 统一自造 UTF-8 LF。用 `a.erb` 的 `@A\nCALL H\nPRINTL a\nRETURN\n` 和 `b.erb` 的同构 B、b 作为两个已选入口。`h.erb` 为 `@H\nPRINTL h\nRETURN\n`。再加 `c.erb` 的 `@C\nPRINTL c\nRETURN\n`。固定同角色、作者和选定事件身份。把 H 作为 prepare 真实候选，测试投影端口按实际生成名关联回 H。注入只允许在测试端口边界，使用真实 prepare 内生成的 key，禁止更改私有辅助过程认可列表。保持真实 _dependencies / _closure 及产物输出，不直接手造最后的诊断。
- invalid / unsupported 分别让 H 的 project_in 在源行 2 抛 Invalid("expression-symbol") / Unsupported("fixture")。实际调用 prepare 的捕获分支，观察 H 一个根因、A:2→H 和 B:2→H 两条路径，C 不受影响。验 source、via、cause、原异常、源 SHA 和位置。空组、双单元、签名期望一参而实得二参分别走 shape，三次均拒绝且原因可区分。
- required 去掉 H，保留 A/B 必调，从原生依赖入口测缺边。compilerMissing 直接编译 C05.2 missing，须保留第 6 行 unresolved-call。optional 把两个 `CALL H` 换成 `TRYCALL H`，H 不存在，仍保留可选执行语义且不记成 H 命中。
- excluded 仅选择 C，A/B 的未选记录不得记成执行成功。silent 为 H 实际存在且仅 `RETURN`，验已选静默与未选区分。cycle 输入 `A→H→A` 以及再加 `H→gone` 的图，前者有限闭合，后者报告缺边且遍历终止。early 在放入 build.files 之前让唯一可达辅助项失败，仍产出记录、旧包未变。
- repaired 以有效 H 重建，A/B 均重新连接，验证语句次序 h→a、h→b，C 仍为 c，失败链归零。仅编译观察标 STATIC，测试执行标 SYNTHETIC。loader 只读解析预置 `N01 bind rejected: InvalidDataException; unit=3; op=4` 和 false，原文与索引必须保留，不把自造日志算成加载器实机验证。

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
out=base/"S0-D"
driver=Path("tests/pa1_s0_d_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
run=runpy.run_path(str(driver),run_name="pa1_probe")["probe"]
rows="""invalid negative - PROJECTION_FAILED
unsupported negative - PROJECTION_FAILED
shape negative - PROJECTION_FAILED
required negative - REQUIRED_DEPENDENCY
compilerMissing negative - unresolved-call
optional positive - optional-miss
excluded positive - unselected
silent positive - silent
cycle negative - REQUIRED_DEPENDENCY
early negative - PROJECTION_FAILED
repaired positive - linked
loader negative - rejected""".splitlines()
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
if ($LASTEXITCODE -ne 0) { throw "S0-D acceptance failed ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S0-D/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S0-D、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为空数组，不能添加其他卡的 PASS 依赖，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S0-D/checks.json` 及实际摘要，全文核对 12 个 ID、逐例断言与证据|
|metrics / artifacts|根因 1、受影响入口 2、每入口独立 via、无关项误报 0、合法 TRY 误报 0、修复后两入口重新接入、遗失的失败记录 0。每项给 name、value、unit、source。列原始观察、必要命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 S0-R、S2-W 失败图、两条经定位的依赖链、修复后对照及隔离候选各报告摘要。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
