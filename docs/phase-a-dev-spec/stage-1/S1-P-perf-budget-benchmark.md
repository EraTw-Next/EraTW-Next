# S1-P · 全量包冷启动、常驻与性能裁定

## 元信息头（Metadata）

```json
{
  "id": "S1-P",
  "priority": "P0",
  "requires": [
    "S1-L",
    "S1-X",
    "S0-F"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S1-L/receipt.json",
    "EVIDENCE_ROOT/S1-X/receipt.json",
    "EVIDENCE_ROOT/S0-F/receipt.json"
  ],
  "scope": "玩家从真实启动到可输入的时间、首次口上延迟和长时轮转成本均有实测",
  "parallel": "L、X 和 F0 后独占实机计量环境，禁止同机并行构建、压测或 S3-P",
  "spec": "PA-1"
}
```

**PA-1 · Stage 1**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 3 个仓库新文件、3 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，原始定位 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e`，实际 base 取派发记录。先按派发差分核对原锚点，禁按附近行猜测。
- 前置回执为 S1-L、S1-X、S0-F 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C01、C04.3、C05.1、C07.1–2、C08.1–3、C09.3 W1/W2、C10。`INPUT_ROOT/04-files-180.csv`、`INPUT_ROOT/04-events-123.csv` 按 C01:39,43,49,53,59–64,154–173 的原字节摘要、表头、文件ID 与跳过CSV行。核 180 文件规模和 123 事件，组 13/19/29/46/47 只在内存改 Tier 2。核 24 组 74 件与 28 组 49 件，按共因和作者取负载，不得把 Tier 2 正文从体积扣掉。
- 必验 `EVIDENCE_ROOT/S0-F/volume.json`、同目录 files.jsonl、segments.jsonl、missing.jsonl、unresolved.jsonl 及 repeat/ 下五个同名文件。A2 核回执、两轮原字节和 C07.1:695–697，全量 180 文件、2595 段、1887300 字符、未决 0。按文件ID、段与区间复算覆盖及 MISSING 增量，重复映射只计一次。activeBytes、mappedBytes、retiredBytes、missingBytes 均以实字节计，逐项核 uniqueSlots、routeKeys、indexBytes、projectedStoredBytes、basis、assumptions。估算与实测分列，禁止把修复预测当实包。
- `EVIDENCE_ROOT/S1-L/entry-manifest.json`、`EVIDENCE_ROOT/S1-X/allocation.json`、经 L 追溯的 `EVIDENCE_ROOT/S1-B/pack-manifest.json` 和 `EVIDENCE_ROOT/S1-B/budget.json`，及各自实物。`V/receipt.json:1` 与 `V/native.json:1`、`V/native.0.json:1`、`V/native.1.json:1` 只作对照。
- `tools/run_player.py:23–28,228–235,273–280`、`tools/run_mounted_trial.py:163–185,249–261`、`G/N01Loader.cs:911–1003,1219–1335`、`G/NextWorkbench.cs:11,56–83,487`、`G/NextWorkbench.ScrollBinding.cs:564–566`、`G/NextWorkbench.ArtReviewTests.cs:54`、`G/NextWorkbench.Startup.cs:14–44,123–155`、`G/NextWorkbench.TrialAcceptance.cs:63–90,137`。
- `R/ERB/TITLE.ERB:3–36`、`R/ERB/SYSTEM.ERB:8–38,99–113`、`R/ERB/コマンド関連/USERCOM.ERB:8–42,768–805`、`R/ERB/SHOP関連/SHOP.ERB:8–64`、`R/ERB/イベント関連/EVENTTURNEND.ERB:1–42`。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "integrations/gemuera/NextWorkbench.Performance.cs",
    "tools/pa1_benchmark.py",
    "tests/pa1_s1_p_probe.py"
  ],
  "modify": [
    "integrations/gemuera/NextWorkbench.cs",
    "integrations/gemuera/NextWorkbench.ScrollBinding.cs",
    "integrations/gemuera/KojoHost/PackageSession.cs"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S1-P/checks.json",
    "EVIDENCE_ROOT/S1-P/environment.json",
    "EVIDENCE_ROOT/S1-P/changes.diff",
    "EVIDENCE_ROOT/S1-P/receipt.json",
    "EVIDENCE_ROOT/S1-P/blocked.json",
    "EVIDENCE_ROOT/S1-P/logs/{step}.stdout",
    "EVIDENCE_ROOT/S1-P/logs/{step}.stderr",
    "EVIDENCE_ROOT/S1-P/cases/{caseId}/",
    "EVIDENCE_ROOT/S1-P/benchmark.json",
    "EVIDENCE_ROOT/S1-P/host-optimization.json"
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
- 案例目录亦容纳按 ID 隔离的 host/、work/、build/、save/、trace/，分别限授权宿主副本、输入副本、派生编译缓存及二进制、隔离档和观察数据。所有临时输出包括 obj/bin 重定向到本例，原件、上游产物及其他卡证据只读。禁止把缺少的旧文件从归档带回。
- P 只加测试计时、观察及受控空宿主对照开关。正常发布行为不变。L 交接后才能改已创建的 PackageSession.cs。实测机独占，冷缓存手段、引擎与真实交互必须已授权。禁止关闭系统保护、更改排除、清工作集、改电源配置或复用真实存档。host-optimization.json 仅在触发时创建。

## 冻结输入、输出与接口规格（Frozen Spec）

- 本卡新交 `python -B -X utf8 tools/pa1_benchmark.py measure --config CONFIG --out OUT` 与 `python -B -X utf8 tools/pa1_benchmark.py judge --samples FILE`。由 B 段适配器逐次以 argv 传物理绝对路径。CONFIG 为本例 work/config.json，含 entry、hostArgv、fullArgv、受信 build 与 candidate 清单、environmentHash、coldProtocol、clock、workloads、windowPlan 和原始证明位置。OUT 为本例空 trace/，FILE 为本例 work/samples.json 或真实 OUT/samples.json。stdout 报逐轨结论和原始文件引用，stderr 报因果，0 全过、1 有效实测未达、2 证据无效或不足。报告词不新增产品错误码。
- C08.1 第一次实机启动必须是同机 T_host。每端 dev 和 mount 各一组 5 对，逐对 host→重建冷条件→full。先登记同一 Godot/.NET、OS、硬件、电源、构建配置、渲染、分辨率、首屏资源、启动器和测量工具。host 只关闭口上及其引起的工作。冷证明分两份，保留 CPU 争用、磁盘、同步、索引、实时查杀和排除状态。没有授权或无法证冷不得开测。
- 同钟从用户入口创建首进程，到真实绘制、初始化、首个可操作输入三者最晚时刻。完整端还须完成索引、启动块与绑定。记 T_full−T_host 用于解释。将口上专属准备、索引、块 I/O 和解码、绑定、依赖等待各自按同钟区间并集去重，`netTicks=U_full−U_base`，`T_kojo=1000×netTicks/clockHz`。仅扣能一一举证的相同工作，无对应取 0。100/120/130 ms 为分解参考。
- 升序 x1…x5，A 硬限 `P95_PA=x4 ≤ 350 ms` 且 `x5 ≤ 400 ms`。常规最近秩 P95=x5，中位数 x3 单列。超过 350 的每轮都留同窗口 OS 调度或磁盘轨迹和归因。数值越限 FAIL 优先，达数值却缺归因 A=UNVERIFIED。B 每轮 T_full ≤ 1000 ms。任何 T_host > 650 ms 单列“Godot/.NET 空宿主启动优化子项”，恰好 650 不触发。A、B 分判，B 未过不放 G1。无对照、时间缺失、负净值、差异无法解释或伪冷报 MEASURE_INVALID，双轨 UNVERIFIED。
- benchmark.json 的 groups 每项 entry、candidateHash、environmentHash、pairs、原序和排序 pairId、x3、P95_PA、最近秩 P95、最大值、归因与 verdictA/verdictB。pair 必填 C08.1:734 全部字段，另存 order、原始两端时刻、启动树和全链差。spans 用 side=host/full、phase=index/boot/bind/prepare、相对 start/end ticks、thread 和对应证据 matchEvidence。coldProof.host/full、spikeEvidence 和窗口 trace 以 01 §5 文件引用记录，含原始轨迹和解释。host-optimization.json 含 pairs、breakdown、retest，按组与原轮次列 [entry,pairId]，逐项引进程/引擎/同步资源/绘制/输入与单独复测命令。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s1_p_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。一行含多个变体时逐个留下可定位的初态、实参、结果、原始流和命名断言。漏一个变体即 FAIL。矩阵必须在本卡交付树实际执行，继承材料只能辅助定位。下表原始流由测试侧另行落盘。live 必须 DIRECT。另交 `collect(out: Path) -> None`，仅从本轮已核原始结果独占新建 `benchmark.json`，逐项带来源路径与 SHA-256，禁止用候选自报值替代复算。真实测量未达或无效时同样收集原始证据、原状态和适用的宿主子项，严禁补齐缺测字段冒充有效。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 核 A2 和 A1。把 L、X 合成同一已复核树，记录构建哈希、受信不可变内容、两入口、授权实机配置和派发冷协议。先查 X 的命中报告与 L 的冷块证据。实际复跑排在冷组之后，不得预热完整候选。
2. 在首进程、FramePostDraw、真实帧绑定、可用焦点和输入确认处采同钟事件。在加载会话挂索引、启动块、绑定与等待区间。每端先 host 后 full，各 5 对独立冷启。留第一条口上延迟，核实工作没有搬到首次点击。
3. 保留原始 ticks 和每轮顺序。按有理数计算，排序只用于报告。逐项核毛刺轨迹与 650 触发，缺数据与实测超限分列。对未达组仍产出原始审计材料和适用的宿主子项。
4. 核全量实物。分母 2556 个口上 ERB 共 171746037 B，另列 45 ERH 共 48788 B。分子 requiredFiles 按实际部署清单逐文件核摘要及长度，含公共、兼容、来源、目录、回执、词典和全部必需旁文件。totalBytes ≤ 171000000 B。130 MB 是目标，60/32/20/8/10 MB 分项不替总限。低于 85873019 B 复核保真，列与 87379 单元及旧包的差。分列 S0-F 恢复增量、上界与风险。
5. 按 C09.3 在独立副本从标题新开、选作者、移动、选路相遇、会话 300、保存、重启读回走 W1。W2 换两人、门槛与拒绝、购用、日界、次日结算与旧档改选。加首屏、换作者、读档、跨日、双槽和全作者长轮转。每个稳定窗口记录 scene、start/end、interval、samples、trace。宿主和完整端同场景对齐，按进程树实际驻留页去重，含原生、托管、映射和子进程。每点存 hostUniqueBytes/fullUniqueBytes，记录峰值、曲线和稳定窗口最大差 maxResidentDeltaBytes ≤ 314572800 B。
6. 同一有效输入和输出工作量对照 4.981、rev23 与候选。逐事件记录 CPU、分配、GC、调度、求值、格式化、效果、渲染，分无玩家等待的 P50/P95、吞吐与含等待体验，报倍率和离散。工作量匹配 workloadMatched，核心耗时低于原引擎且吞吐更高且差异超波动方可 speedVerdict=PASS。无法比较列原因，禁止删样。
7. 固化原始测量、核算、异常和首个失败项。将实际全基线与修复后预测分开，预算超限不准宣称封板。缺实际 W1/W2 或资源标未验，禁止借用 S3 的将来证据。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止把历史 6143 ms、普通重启、预热后启动、NEXT_READY 或仅绘制当真实基线和终点。
2. 禁止以 T_full−T_host、扣整个宿主、均值、中位数或四舍五入替代区间并集及双限。
3. 禁止删慢轮、挑快轮、缺归因放行或借宿主优化豁免 A。
4. 禁止省作者、外移必需缓存、强制 GC、仅报托管堆或缩小原版对照工作量。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 缺实机授权、可信对照或独占计量环境报 AUTH_MISSING / DEP_MISSING。
2. 无可复核冷证明、时钟不同源、轨迹缺失、窗口不可比或毛刺无证据报 MEASURE_INVALID，按 C08 分轨保留。
3. F0、候选、CSV 或配置串版报 INPUT_DRIFT，覆盖未闭合报 LEDGER_OPEN。
4. 同输入工作量、真实 W1/W2 或启动终点无法核实，标 UNVERIFIED，禁止用合成替代实测。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。正式执行先过 A2 再过 A1，实施完成后执行 B 和后续直接复核。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A1 · 当前可运行的只读输入自检，不能单独开工**　Python 正向退出 0 并输出 `P_INPUT C08=8 precision=1 tier=74/49`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
@'
from pathlib import Path
import hashlib,json,os,re,ast,csv
if not __debug__: raise SystemExit("SPEC_CONFLICT")
spec=Path("docs/phase-a-dev-spec")
contract=spec/"02-ARCH-CONTRACTS.md"
sha=lambda b:hashlib.sha256(b).hexdigest()
assert sha(contract.read_bytes())=="06541a87098e19744b7a69d147fbfe07af06a723ab7fe6894c757d082cc669be"
doc=contract.read_text("utf-8")
def source(s):
    return Path(s).read_text("utf-8-sig")
G=Path("integrations/gemuera")
T=Path("tools/n01")
inputs=Path(os.environ.get("INPUT_ROOT","C:/Users/derst/AppData/Local/Temp/EraTW-Next-native-plan-5d2a842f"))
code=re.search(r"(?ms)^\x60{3}python\n(.*?)^\x60{3}$",doc)[1]
pins=next(ast.literal_eval(n.value) for n in ast.parse(code).body
          if isinstance(n,ast.Assign) and getattr(n.targets[0],"id",None)=="pins")
tables={}
for key in ["D2","D6"]:
    name,n,h=pins[key]
    p=inputs/name
    assert sha(p.read_bytes())==h
    with p.open(encoding="utf-8-sig",newline="") as f:
        rows=list(csv.DictReader(f,strict=True))
    assert len(rows)==n and key+" "+",".join(rows[0]) in doc
    tables[key]=rows
from fractions import Fraction as F
assert sum(int(r["源字符"]) for r in tables["D2"])==1887300
events=tables["D6"]
assert [int(r["跳过CSV行"]) for r in events]==list(range(2,125))
for r in events:
    if r["共因组"] in ("13","19","29","46","47"): r["分层"]="Tier 2"
for tier,g,n,c,b in [("Tier 1",24,74,255860,60468),("Tier 2",28,49,104538,22880)]:
    z=[r for r in events if r["分层"]==tier]
    assert (len({r["共因组"] for r in z}),len(z),sum(int(r["源字符"]) for r in z),sum(int(r["归属字符"]) for r in z))==(g,n,c,b)
def judge(xs,h,f,proof):
    if h is None or len(xs)!=5 or min(xs)<0: return ("UNVERIFIED","UNVERIFIED",None)
    x=sorted(xs)
    a="FAIL" if x[3]>350 or x[4]>400 else ("UNVERIFIED" if x[-1]>350 and not proof else "PASS")
    return (a,"PASS" if f<=1000 else "FAIL",h>650)
assert judge([350,330,320,340,350],650,1000,False)==("PASS","PASS",False)
assert judge([400,320,340,330,350],500,900,True)==("PASS","PASS",False)
assert judge([320,330,340,350,351],500,851,False)[0]=="UNVERIFIED"
assert judge([320,330,340,351,360],500,860,True)[0]=="FAIL"
assert judge([320,330,340,350,401],500,901,True)[0]=="FAIL"
assert judge([300,305,310,315,320],720,1040,True)==("PASS","FAIL",True)
assert judge([280,285,290,295,300],670,970,True)==("PASS","PASS",True)
assert judge([280,285,290,295,300],None,950,False)==("UNVERIFIED","UNVERIFIED",None)
assert judge([1,2,3,F(350001,1000),400],600,1000,True)[0]=="FAIL"
assert 300*1024**2==314572800 and 171*1000**2==171000000
print("P_INPUT C08=8 precision=1 tier=74/49")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-P inputs failed ($LASTEXITCODE)" }
```

**A2 · 写入前强制门禁**　正式派发按物理路径先核授权、全部前置回执的外部固定摘要、实际差分与 01 §1。A1 可单独做文档自检。正式开工必须通过 A2 和 A1。下面的命令依赖 S0-R 交付的只读工具，成功退出 0 打印 `S1-P_DEPS_OK`。前置确有未通过回执为 1，缺失为 2 DEP_MISSING，摘要不合为 2 INPUT_DRIFT。非零即停。工具原始错误码和两流一并保存。

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
@'
import sys,os,json,re,hashlib,subprocess
from pathlib import Path
def stop(code):
    print(code,file=sys.stderr)
    raise SystemExit(2)
def unique(items):
    if len(dict(items))!=len(items): stop("INPUT_DRIFT")
    return dict(items)
def read(p):
    try: return json.loads(p.read_bytes().decode("utf-8"),object_pairs_hook=unique,parse_constant=lambda _:stop("INPUT_DRIFT"))
    except (ValueError,OSError): stop("INPUT_DRIFT")
def digest(p): return hashlib.sha256(p.read_bytes()).hexdigest()
base=Path(os.environ.get("EVIDENCE_ROOT",""))
contract=Path("docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md")
if digest(contract)!="06541a87098e19744b7a69d147fbfe07af06a723ab7fe6894c757d082cc669be": stop("INPUT_DRIFT")
if not __debug__: stop("SPEC_CONFLICT")

if not base.is_absolute() or not base.is_dir(): stop("DEP_MISSING")
if any(p.samefile(Path.cwd()) for p in (base,*base.parents)): stop("SCOPE_DENIED")
deps={"S1-L":["entry-manifest.json"],"S1-X":["allocation.json"],"S0-F":["segments.jsonl","files.jsonl","missing.jsonl","unresolved.jsonl","volume.json"]}
tool=Path("tools/gate_helper.py")
if not tool.is_file(): stop("DEP_MISSING")
for task,names in deps.items():
    root=base/task
    p=root/"receipt.json"
    if not p.is_file(): stop("DEP_MISSING")
    rc=subprocess.call([sys.executable,"-B","-X","utf8",str(tool),"verify","--receipt",str(p)])
    if rc: raise SystemExit(rc)
    rec=read(p)
    if (rec["task"],rec["spec"],rec["status"])!=(task,"PA-1","PASS"): stop("DEP_MISSING")
    for name in names:
        f=root/name
        if not f.is_file(): stop("DEP_MISSING")
        refs=[v["sha256"] for v in rec["artifacts"] if v["path"]=="evidence/"+task+"/"+name]
        if refs!=[digest(f)]: stop("INPUT_DRIFT")
fr=base/"S0-F"
v=read(fr/"volume.json")
if not set("sourceFiles segments directChars activeBytes mappedBytes retiredBytes missingBytes unresolvedCount uniqueSlots routeKeys indexBytes projectedStoredBytes basis assumptions".split())<=v.keys(): stop("INPUT_DRIFT")
if [v[k] for k in ("sourceFiles","segments","directChars","unresolvedCount")]!=[180,2595,1887300,0]: stop("LEDGER_OPEN")
if (fr/"unresolved.jsonl").read_bytes(): stop("LEDGER_OPEN")
for k in ("activeBytes","mappedBytes","retiredBytes","missingBytes","uniqueSlots","routeKeys","indexBytes","projectedStoredBytes"):
    if type(v[k]) is not int or v[k]<0: stop("INPUT_DRIFT")
if not v["basis"] or not v["projectedStoredBytes"]: stop("INPUT_DRIFT")
for name in deps["S0-F"]:
    copy=fr/"repeat"/name
    if not copy.is_file() or digest(fr/name)!=digest(copy): stop("INPUT_DRIFT")
print("F0",v["missingBytes"],v["indexBytes"],v["projectedStoredBytes"],digest(fr/"volume.json"))
print("S1-P_DEPS_OK",list(deps))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-P gate failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 20 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- live 必须先启动空宿主。完整执行 measure 两组原始样本与实物计量，报告只用真实测量。live 每端逐次调用 measure，分别检验实际退出码，仅在两端都合格时合并，负向 judge 的结果单列。已知旧三件 969290/252427024/251475856 B，累计 19/1879/5212/6143 ms，堆增 2259407576 B、分配 3278763528 B、工作集增 2218766336 B、峰值 2391404544 B，只读核对，不替代此次测量。
- 其余为 judge 的独立合成反例和边界正控。C08.1:738–745 八行依次命名 limit、spike、noProof、rank、maximum、slowHost、hostOnly、absent。逐行使用原表五值及 host/full 上界，令频率 1000000 Hz，净区间毫秒乘 1000 得 ticks，host 不扣项，设一组完整三段并生成独立测试证明。每组逐项验 A/B、排序 pairId、子项触发和退出码。合成不进 benchmark.json 的实机组。
- limit 为 x4=350、host=650、full=1000。spike 第 1 轮 400 有归因。noProof 351 缺归因，仅 A 未验。rank 第 4 值 351，maximum 第 5 值 401，即使有证据也失败。slowHost 720/1040 须 A 过 B 失败且触发子项。hostOnly 670/970 双过仍出子项。absent 删除 hostTicks 两轨未验。
- fraction 将 limit 中一轮 350 和另一轮 350 都加 1 tick，归因齐，x4=350.001 失败。overlap 取 [0,100)、[80,200)、[200,350) ms，另给有证 [0,10) 基线，应 340 ms。negative 让 U_base>U_full，short 只有 4 对，warm 缺重建冷条件，order 首次 full，分别无效。sizeOK 与 rssOK 取上限，sizeBad 仅多 1 B 旁文件，rssBad 仅轮转窗口多 1 B 映射页。speedTie 取耗时与吞吐相同且波动重叠，不得判优。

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
out=base/"S1-P"
driver=Path("tests/pa1_s1_p_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
api=runpy.run_path(str(driver),run_name="pa1_probe")
run=api["probe"]
rows="""live positive 0 PASS
limit positive 0 PASS
spike positive 0 PASS
noProof negative 2 UNVERIFIED
rank negative 1 FAIL
maximum negative 1 FAIL
slowHost negative 1 FAIL
hostOnly positive 0 PASS
absent negative 2 MEASURE_INVALID
fraction negative 1 FAIL
overlap positive 0 PASS
negative negative 2 MEASURE_INVALID
short negative 2 MEASURE_INVALID
warm negative 2 MEASURE_INVALID
order negative 2 MEASURE_INVALID
sizeOK positive 0 PASS
sizeBad negative 1 FAIL
rssOK positive 0 PASS
rssBad negative 1 FAIL
speedTie negative 2 UNVERIFIED""".splitlines()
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
        and result["method"] in ("DIRECT","SYNTHETIC")
        and (key not in ["live"] or result["method"]=="DIRECT"))
    raw=case/"observation.json"
    with raw.open("x",encoding="utf-8") as f: json.dump(result,f,ensure_ascii=False,allow_nan=False)
    report.append(dict(caseId=key,kind=kind,initial=result["initial"],input=result["input"],
        expected=expected,observed=actual,method=result["method"],outcome="PASS" if ok else "FAIL",
        evidence=[dict(path="evidence/"+raw.relative_to(base).as_posix(),
                       sha256=hashlib.sha256(raw.read_bytes()).hexdigest())]))
    print(key,actual,report[-1]["outcome"])
with (out/"checks.json").open("x",encoding="utf-8") as f: json.dump(report,f,ensure_ascii=False)
api["collect"](out)
if not all(r["outcome"]=="PASS" for r in report): sys.exit(1)
for name in ["benchmark.json"]:
    target=out/name
    if not target.is_file(): stop("DEP_MISSING")
    check_path(target)
    print(name,hashlib.sha256(target.read_bytes()).hexdigest())
    if not json.loads(target.read_bytes()): sys.exit(1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-P acceptance failed ($LASTEXITCODE)" }
```

**C · 对拟签收报告复算**　B 段真实测量结束后运行。分组按原始 ticks 合并重叠区间，以有理数复算两限，重读证据和必需文件。退出 0 仅属必要条件，断言失败退出 1。无归因时按 C08 保持未验。还须逐项核对证据时间窗、完整工作量、去重依据、未漏旁文件及倍率原始轨迹。

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
@'
import hashlib,os,json
from fractions import Fraction as F
from pathlib import Path
if not __debug__: raise SystemExit(2)
root=Path(os.environ["EVIDENCE_ROOT"])
out=root/"S1-P"
def ref(r):
    p=Path(r["path"])
    assert p.parts[0]=="evidence" and ".." not in p.parts and not p.is_absolute()
    f=root.joinpath(*p.parts[1:])
    assert f.is_file() and all(not (getattr(q.lstat(),"st_file_attributes",0)&0x400) for q in (f,*f.parents))
    with f.open("rb") as s: assert hashlib.file_digest(s,"sha256").hexdigest()==r["sha256"]
    return f
def union(spans,side,end):
    last=total=0
    items=[x for x in spans if x["side"]==side]
    if side=="full": assert {"index","boot","bind"}<={x["phase"] for x in items}
    for x in sorted(items,key=lambda v:v["start"]):
        a,b=x["start"],x["end"]
        assert type(a) is type(b) is int and 0<=a<b<=end
        if side=="host": ref(x["matchEvidence"])
        total+=max(0,b-max(a,last))
        last=max(last,b)
    return total
d=json.loads((out/"benchmark.json").read_bytes())
assert d["groups"] and {g["entry"] for g in d["groups"]}=={"dev","mount"}
assert len({g["candidateHash"] for g in d["groups"]})==1
slow=[]
for g in d["groups"]:
    pairs=g["pairs"]
    assert len(pairs)==len({p["pairId"] for p in pairs})==5
    times=[]
    for p in pairs:
        h,f,hz=p["hostTicks"],p["fullTicks"],p["clockHz"]
        assert all(type(v) is int and v>0 for v in (h,f,hz))
        assert p["order"]==["host","full"] and p["candidateHash"]==g["candidateHash"]
        assert p["backgroundState"] and p["environmentHash"]==g["environmentHash"]
        for side in p["order"]: ref(p["coldProof"][side])
        assert all(x["side"] in ("host","full") for x in p["spans"])
        net=union(p["spans"],"full",f)-union(p["spans"],"host",h)
        assert net==p["netTicks"] and net>=0
        k=F(1000*net,hz)
        if k>350: ref(p["spikeEvidence"])
        if 1000*h>650*hz: slow.append([g["entry"],p["pairId"]])
        assert p["hostOptimizationRequired"] is (1000*h>650*hz)
        assert 1000*f<=1000*hz and p["verdictB"]=="PASS"
        times.append((k,p["pairId"]))
    xs=sorted(times,key=lambda v:v[0])
    assert xs[3][0]<=350 and xs[4][0]<=400
    assert g["verdictA"]==g["verdictB"]=="PASS"
    print(g["entry"],"x3 x4 x5",*[str(r[0]) for r in xs[2:]])
if slow:
    issue=json.loads((out/"host-optimization.json").read_bytes())
    assert issue["pairs"]==slow and issue["breakdown"] and issue["retest"]
files=d["requiredFiles"]
assert files and len({r["path"] for r in files})==len(files)
size=sum(ref(r).stat().st_size for r in files)
assert size==d["totalBytes"] and 0<size<=171000000
assert {"title","W1","W2","authors","reload","rotation","day","slots"}<={w["scene"] for w in d["windows"]}
inc=[]
for w in d["windows"]:
    assert w["end"]>w["start"] and w["interval"]>0 and w["samples"]
    ref(w["trace"])
    for s in w["samples"]:
        assert s["fullUniqueBytes"]>0 and s["hostUniqueBytes"]>0
        inc.append(s["fullUniqueBytes"]-s["hostUniqueBytes"])
assert max(inc)==d["maxResidentDeltaBytes"] and max(inc)<=314572800
assert d["workloadMatched"] is True and d["speedVerdict"]=="PASS"
print("P_LIMITS",size,max(inc),slow)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-P independent verification ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S1-P/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S1-P、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为 S1-L、S1-X、S0-F 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S1-P/checks.json` 及实际摘要，全文核对 20 个 ID、逐例断言与证据|
|metrics / artifacts|逐对 T_host、T_full、T_kojo、x3/x4/x5、归因、优化子项、分轨判定、分块和总 B、常驻增量与峰值、吞吐及时延倍率。每项给 name、value、unit、source。artifacts 逐一列 collect 所有实产文件的路径与 SHA-256，另列原始观察、命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 G1 的 benchmark.json、必要子项、全量预算、实物及原始轨迹。S3-P 必须用 S2-C 最终同哈希修复全包重测。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
