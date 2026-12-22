# S1-T · 按等待意图重绘与到期

## 元信息头（Metadata）

```json
{
  "id": "S1-T",
  "priority": "P0",
  "requires": [
    "S1-K"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S1-K/receipt.json"
  ],
  "scope": "地图闪动时保留焦点和选择。真正到期只消费一次",
  "parallel": "与 X 分文件并行。K 先移交编译及指令入口。T 后由 B 消费意图，L 最后接管计时解码",
  "spec": "PA-1"
}
```

**PA-1 · Stage 1**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 3 个仓库新文件、6 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，原始定位 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e`，实际 base 取派发记录。先按派发差分核对原锚点，禁按附近行猜测。
- 前置回执为 S1-K 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C01、C02.2、C03.1–2、C04.2:384、C05.1、C09.1、C10。`INPUT_ROOT/02-routing-354.csv`（D1，C01:38,48,58）。按原字节 SHA-256、完整表头、354 行及 (类型,旧标签) 唯一键核验，行号按逗号拆。按本卡标签结合语义族、归属提案和嵌套类型取证，禁按出现次数授予执行权。 筛计时输入、分支、跳转和文本结果。`EVIDENCE_ROOT/S1-K/core-abi.json` 的 Interact、Answer、Step、时钟和诊断接点。
- `G/N01Instructions.cs:2261–2308,2677–2684`　`G/N01TimedInput.cs:9–30`　`G/NextWorkbench.ScrollAtlas.cs:12–53,97–147,237–262`　`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:102`　`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:395`　`R/ERB/MOVEMENTS/物件関連/OTHERREGION.ERB:107`　`R/ERB/コマンド関連/COMF/外出系/COMF604 散策する.ERB:94`　`R/ERB/コマンド関連/COMF/日常系/COMF400 移動.ERB:191`
- 上述四文件依次复读 100–111 和 392–413、104–147、91–152、189–202 与 353–356。`T/compiler.py:5253–5260,5317–5318`、`T/timed_input.py:6–32`、`G/NextBridge.cs:98–127,146–156`、`G/EmueraThread.Next.cs:152–166,226`、`tests/test_n01_timed_input.py:11–73`、`G/NextWorkbench.TimedTests.cs:9–37`。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "tools/n01/wait_intent.py",
    "integrations/gemuera/KojoHost/WaitClock.cs",
    "tests/pa1_s1_t_probe.py"
  ],
  "modify": [
    "tools/n01/compiler.py",
    "tools/n01/timed_input.py",
    "integrations/gemuera/N01Instructions.cs",
    "integrations/gemuera/N01TimedInput.cs",
    "integrations/gemuera/NextBridge.cs",
    "integrations/gemuera/NextWorkbench.ScrollAtlas.cs"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S1-T/checks.json",
    "EVIDENCE_ROOT/S1-T/environment.json",
    "EVIDENCE_ROOT/S1-T/changes.diff",
    "EVIDENCE_ROOT/S1-T/receipt.json",
    "EVIDENCE_ROOT/S1-T/blocked.json",
    "EVIDENCE_ROOT/S1-T/logs/{step}.stdout",
    "EVIDENCE_ROOT/S1-T/logs/{step}.stderr",
    "EVIDENCE_ROOT/S1-T/cases/{caseId}/",
    "EVIDENCE_ROOT/S1-T/wait-sites.json"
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
- T 在 K 的已核定编译和执行入口上只改等待意图。旧 U/op/at、返回值和名称只准出现在测试输入、证据和删除定位表。禁止改 K 端口、X 派发或 E 中时钟。

## 冻结输入、输出与接口规格（Frozen Spec）

- C03、C04.2 的 tag 4 顺序为 waitId:u32、kind:u8、timing:u8、Template、deadline/defaultValue 两个 Expr、List<(optionId:u32,value:Expr,caption:Template,target:NodeRef)>、accepted/retry/expired/refresh 四个 NodeRef。kind 1 确认、2 选项、3 整数、4 文本。timing 0 无、1 真到期、2 仅刷新、3 双时钟。仅不适用边可空。deadline 非负毫秒或无值，双时钟仅表示真到期，重绘节拍来自已绑定渲染时钟。
- `IKojoExecution.Resume(in Answer answer) -> Step` 沿用 WaitKey(Session,Epoch,Request,Revision) 与 OptionId。Cause 1 玩家、2 到期、3 原生取消，无刷新 cause。刷新不调用 Resume，不消费选项，不向游戏伪提交默认值，不续延到期。按原案执行清行、重画与后继，RESULT/RESULTS 分开核对原件可见读取。失败按 C05.1、C10 报原码、source、related、via、cause，运行日志补包摘要、块、事件、偏移、行段与阶段。未进入包的错误用真实入口和原始因果链，禁止编造来源。
- C09.1 删除核对表，最后列的偏移全删。首末旧槽 FLUSHTIME 不能覆盖原始表达式。

|旧场景|4.981 的实际计时输入行|rev23 包定位 U / op / at|旧超时返回与猜测偏移|
|---|---|---|---|
|SET_MAINHOME|`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:102`|699 / 84 / 99|99999，+4|
|引っ越し初期位置設定|`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:395`|704 / 47 / 334|1234，+6|
|OTHERREGIONS|`R/ERB/MOVEMENTS/物件関連/OTHERREGION.ERB:107`|726 / 52 / 67|1234，+23|
|COM604|`R/ERB/コマンド関連/COMF/外出系/COMF604 散策する.ERB:94`|4141 / 74 / 86|1234，+42|
|COM400|`R/ERB/コマンド関連/COMF/日常系/COMF400 移動.ERB:191`|4377 / 126 / 147|文本 UPDATE，+6|

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s1_t_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。一行含多个变体时逐个留下可定位的初态、实参、结果、原始流和命名断言。漏一个变体即 FAIL。矩阵必须在本卡交付树实际执行，继承材料只能辅助定位。下表原始流由测试侧另行落盘。另交 `collect(out: Path) -> None`，仅从本轮已核原始结果独占新建 `wait-sites.json`，逐项带来源路径与 SHA-256，禁止用候选自报值替代复算。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 从 K 核定的指令和编译入口复核上表，分别复制原始片段和上下文到案例目录。标出到期值所有读点、重入边、清行、输出、状态变化和有意义的默认提交。
2. 在 wait_intent.py 对有序和旧计时输入沿控制流证明仅刷新、真超时或二者并存，发显式意图和稳定续点。保留 display、提示、默认类型、原表达式求值顺序及 TONEINPUTS。未证时不可把超时吞作刷新。
3. 从 N01Instructions 删除 AtlasRepaintWait 定义、特判调用和滚动分支中的偏移猜测。通用计时读取意图。动画关闭或 QOL 时间停止保留原 INPUT/INPUTS。前四处计算余时，COM400 用完整周期并保留 CASE 后 BREAK 与循环外 FLAG 条件。
4. 由 WaitClock 绑定渲染刷新和独立真实截止时间。NextBridge 维持同请求修订，ScrollAtlas 仅订阅重绘。区分代理 NextDeadline。逐次取消订阅，离开后旧 tick 不得污染新等待。
5. 把提交、到期和取消送交同一 owner，按原生事件顺序一次认领。原生无证的平局次序不得猜。旧回调 INPUT_STALE，不清有效选择。对照读取位置、路线、游戏耗时、行数、焦点与两种结果寄存器。
6. 跑静态删除断言和 B 的逐点变体，输出 wait-sites.json，每点给源哈希、旧定位、变体生成差分、意图、时钟轨迹、选择前后与最终效果。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止迁移地图名、默认数值、槽名、文件名、命令号、偏移或固定指令窗口到编译器、配置和宿主。
2. 禁止强制重发新帧或以滚动 UI 开关改变游戏语义。
3. 禁止将所有 TINPUT(S) 转无期限输入，禁止将真实超时改为刷新或复用代理许可到期。
4. 禁止仅以 5/5 静态命中、提示绘制或改名后未崩溃验收。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. K 交付缺等待身份、可追续点或签名漂移报 DEP_MISSING / INPUT_DRIFT。
2. 实际默认值参与业务且无法拆分，或同 tick 顺序无法证明报 SEMANTICS_UNKNOWN。
3. 需要扩展 timing 或 Cause 才能表达时报 SPEC_CONFLICT。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。正式执行先过 A2 再过 A1，实施完成后执行 B 和后续直接复核。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A1 · 当前可运行的只读输入自检，不能单独开工**　Python 正向退出 0 并输出 `T_INPUT sites=5 aligned=4 period=1`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
root=Path("eraTW4.981-261127-SHISHASOSEI-ref/ERB")
paths=re.findall(r"(?m)^\|[^|]*\|\x60R/ERB/([^\x60]+):(\d+)\x60\|[^|]+ / [^|]+\|",doc)
assert len(paths)==5
for (p,n),v in zip(paths,["99999","1234","1234","1234",'"UPDATE"']):
    line=source(root/p).splitlines()[int(n)-1].strip()
    expr="ANIMATERECOLOREDMAPS"
    if v!='"UPDATE"': expr+=" - (GETMILLISECOND() % ANIMATERECOLOREDMAPS)"
    cmd="TINPUTS" if v=='"UPDATE"' else "TINPUT"
    assert line==f'{cmd} {expr},{v},0,""'
assert 30-71%30==19 and 30-90%30!=0
assert len({(r["类型"],r["旧标签"]) for r in tables["D1"]})==354
print("T_INPUT sites=5 aligned=4 period=1")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-T inputs failed ($LASTEXITCODE)" }
```

**A2 · 写入前强制门禁**　正式派发按物理路径先核授权、全部前置回执的外部固定摘要、实际差分与 01 §1。A1 可单独做文档自检。正式开工必须通过 A2 和 A1。下面的命令依赖 S0-R 交付的只读工具，成功退出 0 打印 `S1-T_DEPS_OK`。前置确有未通过回执为 1，缺失为 2 DEP_MISSING，摘要不合为 2 INPUT_DRIFT。非零即停。工具原始错误码和两流一并保存。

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

print("S1-T_DEPS_OK",list(deps))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-T gate failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 14 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- A…E 依删除表顺序。每行分别执行原名、改名、插行、改名并插行，滚动开/关各一次。副本把入口改为 QA_WAIT_A…E 并同步调用，标签一致重命名，在输入前插入 7 空行、默认判定前插 11 条可编译且无副作用的独立局部自赋值，核实指令位置实际已变。每组至少 8 条独立轨迹。原件不改。
- refresh 取动画周期 30 ms、当前 71 ms，时间停止关闭。A…D 首拍余 19 ms，E 首拍 30 ms。连续三拍无输入仍可选，清行和重画符合各原案，每拍提交数、抽取、移动、扣费为 0。第 4 拍前选经 4.981 记录的首个合法非刷新项，真实 ID、值和效果逐项相同，消费仅一次。再测周期边界、关闭动画与时间停止，各自保留原行为。
- timeout 为对应点的反向副本，保持原名称或同样改名插行、同默认值和计时输入类型，把默认后继改为计数槽加 1 并返回，移除刷新回边。到期必须有且只有一次 Cause=2，计数 1，实际默认分别 99999/1234/1234/1234/UPDATE，不能被识别为重绘。随后重复旧键必须 INPUT_STALE，矩阵负例取此末次码并同时验前述真到期。
- dual 取刷新 30、真截止 95 ms。30/60/90 只重画，95 到期一次。race 分别先递送 94 的选择再到期、先到期再递交选择，重复者拒绝，首个合法后果恰一次。cancel 先 Cause=3 再投旧 tick 和提交。one 保留 TONEINPUTS 单字符、显示及超时提示。静态断言和实际效果必须同时成立。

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
out=base/"S1-T"
driver=Path("tests/pa1_s1_t_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
api=runpy.run_path(str(driver),run_name="pa1_probe")
run=api["probe"]
rows="""refreshA positive - OK
timeoutA negative - INPUT_STALE
refreshB positive - OK
timeoutB negative - INPUT_STALE
refreshC positive - OK
timeoutC negative - INPUT_STALE
refreshD positive - OK
timeoutD negative - INPUT_STALE
refreshE positive - OK
timeoutE negative - INPUT_STALE
dual positive - OK
race negative - INPUT_STALE
cancel negative - INPUT_STALE
one positive - OK""".splitlines()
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
        and result["method"] in ("DIRECT","SYNTHETIC"))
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
for name in ["wait-sites.json"]:
    target=out/name
    if not target.is_file(): stop("DEP_MISSING")
    check_path(target)
    print(name,hashlib.sha256(target.read_bytes()).hexdigest())
    if not json.loads(target.read_bytes()): sys.exit(1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-T acceptance failed ($LASTEXITCODE)" }
```

**C · 交付树硬断言**　仓库根运行，存在定义、调用或残留文字时 Python 退出 1。另复核变更后的生产代码中不存在等价名称表、偏移与默认值派发。

```powershell
@'
from pathlib import Path
s=Path("integrations/gemuera/N01Instructions.cs").read_text("utf-8-sig")
if not __debug__: raise SystemExit(2)
assert "AtlasRepaintWait" not in s, "AtlasRepaintWait retained"
print("T_REMOVED 0")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-T static rejection ($LASTEXITCODE)" }
python -B -X utf8 -m unittest discover -s tests -p "test_n01_timed_input.py"
if ($LASTEXITCODE -ne 0) { throw "S1-T ordered input regression" }
```

两命令均须 0，测试发现数大于 0 且跳过 0。

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S1-T/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S1-T、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为 S1-K 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S1-T/checks.json` 及实际摘要，全文核对 14 个 ID、逐例断言与证据|
|metrics / artifacts|五点各变体次数、刷新数、真实超时数、二次消费数、旧键拒绝数、位置和耗时差。每项给 name、value、unit、source。artifacts 逐一列 collect 所有实产文件的路径与 SHA-256，另列原始观察、命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 B 与 L 的 wait-sites.json、静态断言和行为轨迹，S3-I 继承场景。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
