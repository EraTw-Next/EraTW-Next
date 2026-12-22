# S1-X · 常量正则复用与派发临时分配归零

## 元信息头（Metadata）

```json
{
  "id": "S1-X",
  "priority": "P0",
  "requires": [
    "S1-K"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S1-K/receipt.json"
  ],
  "scope": "命中时保持命令结果、错误与作者身份，递归不得覆盖外层参数",
  "parallel": "K 先交付派发单元与组合脚本。与 T、B、L 分文件并行，P 统一核对最终组合",
  "spec": "PA-1"
}
```

**PA-1 · Stage 1**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 4 个仓库新文件、3 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，原始定位 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e`，实际 base 取派发记录。先按派发差分核对原锚点，禁按附近行猜测。
- 前置回执为 S1-K 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C01、C02.1–2、C03.1、C04.1–2、C05.1、C08.2–3、C10。`INPUT_ROOT/02-routing-354.csv`（D1，C01:38,48,58）。按原字节 SHA-256、完整表头、354 行及 (类型,旧标签) 唯一键核验，行号按逗号拆。按本卡标签结合语义族、归属提案和嵌套类型取证，禁按出现次数授予执行权。 取 builtin 的 STRCOUNT / REPLACE（都属核心语义候选，兼容样本仅限已核准的系统区段内部使用，不授予单条桥执行权） 与派发、名称、值参数相关行。`EVIDENCE_ROOT/S1-K/core-abi.json` 固定的 RouteDispatch、CompatDispatch、重入与 owner 生命周期及对应行段。
- `G/N01Instructions.cs:352–413,448–527`、`G/N01Terms.cs:475–506,852`、`T/terms.py:327–346`、`E/GameData/Function/Creator.Method.cs:2848–2869,3040–3063,2132–2225,3173–3183`、`G/NativeKojo.cs:33–35`、`tools/compose_gemuera.py:420–449,545–556,587–588`、`G/AgentDispatch.cs:164`。测试触发 `tests/test_n01_wave10_try.py:23,32`、`tests/test_n01_pack.py:2431,2747,2773`。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "integrations/gemuera/KojoHost/PatternCache.cs",
    "integrations/gemuera/KojoHost/RouteCounters.cs",
    "tools/kojo_regex_overlay.py",
    "tests/pa1_s1_x_probe.py"
  ],
  "modify": [
    "integrations/gemuera/KojoHost/RouteDispatch.cs",
    "integrations/gemuera/N01Compat/CompatDispatch.cs",
    "tools/compose_gemuera.py"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S1-X/checks.json",
    "EVIDENCE_ROOT/S1-X/environment.json",
    "EVIDENCE_ROOT/S1-X/changes.diff",
    "EVIDENCE_ROOT/S1-X/receipt.json",
    "EVIDENCE_ROOT/S1-X/blocked.json",
    "EVIDENCE_ROOT/S1-X/logs/{step}.stdout",
    "EVIDENCE_ROOT/S1-X/logs/{step}.stderr",
    "EVIDENCE_ROOT/S1-X/cases/{caseId}/",
    "EVIDENCE_ROOT/S1-X/allocation.json"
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
- 只改 K 移交的两个派发文件和独立组合变换。禁止改 G/N01Instructions.cs、N01Terms.cs、T/compiler.py、原宿主或 E。新 overlay 必须按工具原有 PIN 取受信上游，输出到隔离宿主，变换命中数不符即停。与 T/B/L 只读交换核定接口。

## 冻结输入、输出与接口规格（Frozen Spec）

- C08.2 旧两个构造点在 2861、3054。STRCOUNT 1649，REPLACE 218，合计 1867 / 43162，口上 893 / 36790。第二实参 Literal 1768，余 99 按实际表达式分类。不得将位置数当请求、把已缓存的 NativeKojo 计作节省或将动态误认常量。
- 复用 K 既有类型化派发签名，C03.1 `IAtomicHost.Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId) -> ServiceResult` 的跨度仅本次有效。键保持 C04.1 六个 u32 和同包身份，不按角色槽替代 NO。宿主原生 `GetIntValue(ExpressionMediator exm, IOperandTerm[] arguments)` 和 `GetStrValue(ExpressionMediator exm, IOperandTerm[] arguments)` 的参数顺序和异常保持。非法模式保留原 CodeEE 与第 2 实参详情。
- 本卡探针新交 `judge(sample: dict) -> str`，判定词 PASS / FAIL / UNVERIFIED 仅用于测试报告。allocation.json 含 traceComplete、dropped、steady、cold、miss、dynamic、eviction、reentry、controls。steady 对 core、compat 分列，含原始计数前后值及差量、workers、stacks、otherAllocations。命中稳态须 `constant_requests>0`、`route_hits>0`、`constant_hits==constant_requests`，下表四个差量均为 0。

|构造/分配次数|字节计数|测点|
|---|---|---|
|constant_regex_constructions|记录分配栈|常量 Regex 真实构造点|
|route_temp_dictionary_allocations|route_temp_dictionary_bytes=0|键准备、查找与调用临时字典|
|route_temp_array_allocations|route_temp_array_bytes=0|参数数组、装箱暂存、池未命中分配|
|route_concat_key_allocations|route_concat_key_bytes=0|拼接、格式化或转换生成的临时字符串键|

失败按 C05.1、C10 报原码、source、related、via、cause，运行日志补包摘要、块、事件、偏移、行段与阶段。未进入包的错误用真实入口和原始因果链，禁止编造来源。 只剔除最终必要输出文本结果对象，其他每笔单列用途。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s1_x_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。一行含多个变体时逐个留下可定位的初态、实参、结果、原始流和命名断言。漏一个变体即 FAIL。矩阵必须在本卡交付树实际执行，继承材料只能辅助定位。下表原始流由测试侧另行落盘。steady 必须 DIRECT。另交 `collect(out: Path) -> None`，仅从本轮已核原始结果独占新建 `allocation.json`，逐项带来源路径与 SHA-256，禁止用候选自报值替代复算。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 核 A2 和 A1，按 K 的真实执行入口追两个命令与路由构造点，抓改前相同负载的计数和堆栈，区分装载、冷首访、稳态、动态、逐出、再进入。
2. 在宿主组合步骤只替换两个已核构造点。按模式内容、选项、文化与超时语义分键，建立显式有界、可逐出且生命周期可核的缓存。常量证明随编译事实，动态另列。异常仍在原求值时刻发生，失效条目不能返回上次结果。
3. 在两派发入口预绑定键、复用不可变查找结构，实参按帧租借，重入另取，finally 归还并清引用。等待态自有值不借过期跨度。核对同事件异作者、切包、嵌套与未命中。
4. 用真实构造计数器和全线程不丢事件的分配追踪交叉核，按阶段和请求关联工作线程，记录采样工具、覆盖范围及丢事件数。先用相同非空样本预填，再划定稳态，取累计计数之差，计量自身成本单列。
5. 使用已授权的干净宿主副本，在本例 host/ 外用绝对路径调用 `python -B -X utf8 tools/compose_gemuera.py HOST` 和 `dotnet build "HOST/gemuera-c#.csproj" -c Debug`（HOST 为该例 host/，均须 0）。记录宿主、引用闭包与编译产物摘要。先查 `tools/compose_gemuera.py:420–427,545–556,587–588`、`G/AgentDispatch.cs:164` 的生成依赖。缺 DefaultAddon 定义或洁净对照无法构建时保存日志报 DEP_MISSING，禁止恢复旧指令、补空常量、借历史生成树或只编 Player 代验。 以实机可达的命令、文本输出和异常时序回归，再对计数报告逐字段注入单项非零。保留原始轨迹，最后复算 C。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止用一次冷测、进程总内存差、采样未命中或单线程计数推导 0 B。
2. 禁止无限缓存、换 culture/timeout、吞非法模式、常量改动态或把拼接键计作输出。
3. 禁止全局共享可写参数、按事件漏作者、改名匹配或牺牲短路顺序。
4. 禁为性能改 E、改路由许可或改写合法脚本。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. K 没有交出对应签名和重入边界报 DEP_MISSING，组合源漂移报 INPUT_DRIFT。
2. 无法区分常量、模式文化或原始错误时点报 SEMANTICS_UNKNOWN。
3. 工作线程不可观测、出现追踪丢失或仅能抽样时 MEASURE_INVALID，保留 UNVERIFIED。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。正式执行先过 A2 再过 A1，实施完成后执行 B 和后续直接复核。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A1 · 当前可运行的只读输入自检，不能单独开工**　Python 正向退出 0 并输出 `X_INPUT constructors=2 zero-gates=4`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
for key in ["D1"]:
    name,n,h=pins[key]
    p=inputs/name
    assert sha(p.read_bytes())==h
    with p.open(encoding="utf-8-sig",newline="") as f:
        rows=list(csv.DictReader(f,strict=True))
    assert len(rows)==n and key+" "+",".join(rows[0]) in doc
    tables[key]=rows
d=tables["D1"]
assert len({(r["类型"],r["旧标签"]) for r in d})==354
pairs=[r for r in d if r["类型"]=="builtin" and r["旧标签"].upper() in ("STRCOUNT","REPLACE")]
assert len(pairs)==2
path=Path(".local/kojo-4981-delta/bulk/finish/host22/host/Scripts/Emuera/GameData/Function/Creator.Method.cs")
s=source(path).splitlines()
assert all("new Regex(" in s[n-1] for n in (2861,3054))
def ok(n,h,r,c,events,bytes_):
    return n>0 and h==n and r>0 and c==0 and events==[0]*3 and bytes_==[0]*3
assert ok(10,10,5,0,[0]*3,[0]*3) and not ok(0,0,0,0,[0]*3,[0]*3)
for i in range(4):
    flags=[int(j==i) for j in range(4)]
    assert not ok(10,10,5,flags[0],flags[1:],[0]*3)
assert not ok(10,10,5,0,[0]*3,[0,1,0])
print("X_INPUT constructors=2 zero-gates=4")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-X inputs failed ($LASTEXITCODE)" }
```

**A2 · 写入前强制门禁**　正式派发按物理路径先核授权、全部前置回执的外部固定摘要、实际差分与 01 §1。A1 可单独做文档自检。正式开工必须通过 A2 和 A1。下面的命令依赖 S0-R 交付的只读工具，成功退出 0 打印 `S1-X_DEPS_OK`。前置确有未通过回执为 1，缺失为 2 DEP_MISSING，摘要不合为 2 INPUT_DRIFT。非零即停。工具原始错误码和两流一并保存。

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
deps={"S1-K":["core-abi.json"]}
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

print("S1-X_DEPS_OK",list(deps))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-X gate failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 15 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- count 以 "aba","a" 得 2，replace 以 "aba","a","X" 得 XbX。分别在两条实际路径验证，保持 STRCOUNT 先取模式、REPLACE 先取原文后取模式。invalid 输入 "["，核 CodeEE 原消息及未选支 0 次构造。dynamic 模式 a→b，计数 2→1，替换 XbX→aXa。evict 读实际容量 N，装 N+1 个不同等价有效键，按实现记录被逐出键，重入触发构造且结果不变。
- steady 两侧各用相同两常量请求和同事件不同作者路由预填，逐侧再跑 10000 轮，每轮各命令一次、各作者一次。保留真实请求、命中、堆栈、工作线程、累计差值，输出不丢。nested 在外参 7 内重入传 11，返回后外参仍 7，两作者正文不同且正确。miss 对不存在的已知路由查找，不得复用上次命中。
- 以下为报告判定器反例，复制真实稳态行并只改指定位。regexLeak 将构造置 1，dictLeak、arrayLeak、keyLeak 依次单项次数置 1，再各验次数 0 但字节 1。partial 减 1 次常量命中。empty 分别令请求或 route_hits 为 0。drop 令 dropped=1 或漏工作线程。禁止以这些注入替代真实稳态。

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
out=base/"S1-X"
driver=Path("tests/pa1_s1_x_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
api=runpy.run_path(str(driver),run_name="pa1_probe")
run=api["probe"]
rows="""count positive - OK
replace positive - OK
invalid negative - CodeEE
dynamic positive - OK
evict positive - OK
steady positive - PASS
nested positive - OK
miss negative - PACK_ROUTE
regexLeak negative - FAIL
dictLeak negative - FAIL
arrayLeak negative - FAIL
keyLeak negative - FAIL
partial negative - FAIL
empty negative - UNVERIFIED
drop negative - UNVERIFIED""".splitlines()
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
        and (key not in ["steady"] or result["method"]=="DIRECT"))
    raw=case/"observation.json"
    with raw.open("x",encoding="utf-8") as f: json.dump(result,f,ensure_ascii=False,allow_nan=False)
    report.append(dict(caseId=key,kind=kind,initial=result["initial"],input=result["input"],
        expected=expected,observed=actual,method=result["method"],outcome="PASS" if ok else "FAIL",
        evidence=[dict(path="evidence/"+raw.relative_to(base).as_posix(),
                       sha256=hashlib.sha256(raw.read_bytes()).hexdigest())]))
    print(key,actual,report[-1]["outcome"])
with (out/"checks.json").open("x",encoding="utf-8") as f: json.dump(report,f,ensure_ascii=False)
if not all(r["outcome"]=="PASS" for r in report): sys.exit(1)
api["collect"](out)
for name in ["allocation.json"]:
    target=out/name
    if not target.is_file(): stop("DEP_MISSING")
    check_path(target)
    print(name,hashlib.sha256(target.read_bytes()).hexdigest())
    if not json.loads(target.read_bytes()): sys.exit(1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-X acceptance failed ($LASTEXITCODE)" }
```

**C · 独立复核**　B 后执行。退出 0 仅证明数值通过。任一计数或字节超限、空请求、漏侧或丢事件均不能通过，断言失败退出 1。按原始轨迹复核四类覆盖后方可签收。

```powershell
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
@'
from pathlib import Path
import json,os
if not __debug__: raise SystemExit(2)
d=json.loads((Path(os.environ["EVIDENCE_ROOT"])/"S1-X"/"allocation.json").read_bytes())
assert d["traceComplete"] is True and d["dropped"]==0
assert {x["side"] for x in d["steady"]}=={"core","compat"}
for x in d["steady"]:
    assert x["constant_requests"]>0 and x["route_hits"]>0
    assert x["constant_hits"]==x["constant_requests"]
    assert x["constant_regex_constructions"]==0
    for k in ("route_temp_dictionary","route_temp_array","route_concat_key"):
        assert x[k+"_allocations"]==0 and x[k+"_bytes"]==0
    assert x["stacks"] and x["workers"] and "otherAllocations" in x
print("X_ZERO",len(d["steady"]))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-X counters ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S1-X/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S1-X、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为 S1-K 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S1-X/checks.json` 及实际摘要，全文核对 15 个 ID、逐例断言与证据|
|metrics / artifacts|冷首构造、动态、命中率、四个零计数及三类字节、逐出、重入、其他分配与事件丢失数。每项给 name、value、unit、source。artifacts 逐一列 collect 所有实产文件的路径与 SHA-256，另列原始观察、命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 P 的 allocation.json、原始全线程轨迹、构建和配置哈希，明确缓存边界。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
