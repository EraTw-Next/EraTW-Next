# S1-L · 开发与挂载入口统一验包

## 元信息头（Metadata）

```json
{
  "id": "S1-L",
  "priority": "P0",
  "requires": [
    "S1-B"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S1-B/receipt.json"
  ],
  "scope": "同一版本、作者和存档在两入口一致。坏包不回退、旧档不变",
  "parallel": "B 后串行接线。T 的指令与计时入口须先合入。与 X 仅交换 K 的已定接口，可并行",
  "spec": "PA-1"
}
```

**PA-1 · Stage 1**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 2 个仓库新文件、10 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，原始定位 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e`，实际 base 取派发记录。先按派发差分核对原锚点，禁按附近行猜测。
- 前置回执为 S1-B 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C02.2、C03、C04.1–3、C05.1、C08.1/3、C10。无独立语料 CSV，仅读 B 固定的 ABI 与 CSV 清单、`EVIDENCE_ROOT/S1-B/pack-manifest.json`、budget.json、实际 ETWKJ001、可信导入回执、Reader 与冷读轨迹。经 B 核定的 K/T 文件和签名只取接线边界。
- `T/pack.py:244–321,331–359`　`T/kojo_parts.py:71–149,151–200`　`T/kojo_compact.py:20–45`　`tools/run_player.py:167–177,228–235,273–280`　`tools/run_mounted_trial.py:163–185`　`T/launch.py:96–108,335–349,387–424`　`G/NextWorkbench.Startup.cs:14–42,123–155`　`G/N01Loader.cs:911–1003,1042,1219–1230,1308–1335`　`G/N01Loader.cs:1338–1422`　`G/N01Instructions.cs:2534–2551`　`T/kojo_parts.py:71–200`　`G/N01Loader.cs:911–1003,1219–1335`　`tools/run_player.py:228–235,273–280`
- `tools/run_player.py:102–114,162–180,283–288`、`tools/run_mounted_trial.py:108–127,163–204,249–261`、`T/launch.py:34–52,111–172,236–255,273–314,436–482`、`G/NativeN01CheckpointIdentity.cs:16–40`、`G/N01Terms.cs:11–25`、`G/N01CoreActions.cs:9–20`、`G/N01TimedInput.cs:3–30`、`tools/compose_gemuera.py:357–369,420–427,545–556,587–588`、`G/AgentDispatch.cs:164`。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "integrations/gemuera/KojoHost/PackageSession.cs",
    "tests/pa1_s1_l_probe.py"
  ],
  "modify": [
    "tools/run_player.py",
    "tools/run_mounted_trial.py",
    "tools/n01/launch.py",
    "integrations/gemuera/N01Loader.cs",
    "integrations/gemuera/N01Instructions.cs",
    "integrations/gemuera/N01Terms.cs",
    "integrations/gemuera/N01CoreActions.cs",
    "integrations/gemuera/N01TimedInput.cs",
    "integrations/gemuera/NativeN01CheckpointIdentity.cs",
    "integrations/gemuera/NextWorkbench.Startup.cs"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S1-L/checks.json",
    "EVIDENCE_ROOT/S1-L/environment.json",
    "EVIDENCE_ROOT/S1-L/changes.diff",
    "EVIDENCE_ROOT/S1-L/receipt.json",
    "EVIDENCE_ROOT/S1-L/blocked.json",
    "EVIDENCE_ROOT/S1-L/logs/{step}.stdout",
    "EVIDENCE_ROOT/S1-L/logs/{step}.stderr",
    "EVIDENCE_ROOT/S1-L/cases/{caseId}/",
    "EVIDENCE_ROOT/S1-L/entry-manifest.json"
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
- 独占开发、挂载、会话生命周期和宿主接线。沿用 T 的语义、K 的派发端口及 B 的阅读器，不写其实现。不能修改真实挂载包、现有存档和回执。传入实际启动命令的工作区只可为案例 work/ 下的独立构建副本，启动产生的锁、缓存和存档均在证据范围。

## 冻结输入、输出与接口规格（Frozen Spec）

- 复用 C04.3 首次导入与冷开检查，运行载体唯一 ETWKJ001。开发 `python -B -X utf8 tools/run_player.py --game GAME --n01-pack PACK --n01-save-root STORE`。挂载 `python -B -X utf8 tools/run_mounted_trial.py --bundle BUNDLE --data-root DATA --check`，实启只去掉 --check。probe 在独立副本以 argv 传真实绝对路径。GAME 仅 CSV，PACK 是 B 已导入文件，STORE 和 DATA 为各自隔离档，BUNDLE 含匹配宿主、引擎和只读 mount/n01/native.etw。
- 保留 `prepare(game: Path, pack: Path, store: Path, *, kojo_pair_sha256: str | None = None, sound_root: Path | None = None)` 的既有调用边界，会话必须同时绑定 packageSha256、contentRevision、hostAbiAndTablesSha256、sourceManifestSha256、表身份和真实不可变文件。旧双片参数不得启用旧机。候选身份与导入回执交叉核验，不能用路径、合成标题、缓存名或文件大小作身份。
- 零 JSON 指从入口到核心与兼容执行的包、目录、正文、指令、表达式及路由均无 JSON 载荷依赖，禁 JSON DOM、反序列化到旧标签对象或转存临时 JSON。受信回执、既有外围配置、独立媒体元数据及审计报告不承载运行内容。历史输入只供独立离线工具，禁止在启动工作量里读旧文件。
- 成功 --check 退出 0 只说明校验，实际运行须等待可交互且有真实输入结果后正常退出 0。合法 argv 下包错误由现有外层 stderr 保留 Native player could not start 或 Native trial 和稳定码，退出 1。参数错误 2 不算业务拒绝。运行期故障须有可见错误、非成功状态和移交轨迹。失败按 C05.1、C10 报原码、source、related、via、cause，运行日志补包摘要、块、事件、偏移、行段与阶段。未进入包的错误用真实入口和原始因果链，禁止编造来源。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s1_l_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。一行含多个变体时逐个留下可定位的初态、实参、结果、原始流和命名断言。漏一个变体即 FAIL。矩阵必须在本卡交付树实际执行，继承材料只能辅助定位。下表原始流由测试侧另行落盘。dev、mount、cold、hot、identity 必须 DIRECT。另交 `collect(out: Path) -> None`，仅从本轮已核原始结果独占新建 `entry-manifest.json`，逐项带来源路径与 SHA-256，禁止用候选自报值替代复算。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. A2 后核实 B 的两份清单、受信回执和只读句柄可复用性，分别登记两入口的初态、配置、宿主和档位指纹。
2. 删开发、挂载与恢复路径的旧格式探测和整包读取。全部走同一版本选择和入口检查，--check、实际启动、历史列举和恢复不得分流不同摘要。拒绝版本冲突、旧格式和独立更换的文件。
3. 在 T/launch.py 把会话快照中的内容副本换为已导入稳定身份和租约。只允许本轮可写档副本，沿用独占、成功后发布与失败保留链。禁止每开一局 copy/hash 全包。
4. 接 G/N01Loader.LoadN01 到 B 读取器，使用目录和类型化引用绑定宿主、作者、命令、既有系统区段。替换四个消费者的旧 J 载荷依赖，保留 K 的纯度与拒存守卫、T 的刷新和 X 可独立优化的派发界面。
5. 在 NativeN01CheckpointIdentity 消除以 .ir39 标题单独认定内容的路径。按同包、同表与同存档身份隔离复核后切换。不可操作时保留错误，不进入默认新局。提供首读、验证、解码、绑定和第一输入的同钟事件供 P。
6. 使用已授权的干净宿主副本，在本例 host/ 外用绝对路径调用 `python -B -X utf8 tools/compose_gemuera.py HOST` 和 `dotnet build "HOST/gemuera-c#.csproj" -c Debug`（HOST 为该例 host/，均须 0）。记录宿主、引用闭包与编译产物摘要。先查 `tools/compose_gemuera.py:420–427,545–556,587–588`、`G/AgentDispatch.cs:164` 的生成依赖。缺 DefaultAddon 定义或洁净对照无法构建时保存日志报 DEP_MISSING，禁止恢复旧指令、补空常量、借历史生成树或只编 Player 代验。 把开发、挂载、检查、拒绝与恢复的原始日志、包读区间、入口参数、引擎/宿主/表哈希和首屏事件映射固化到 entry-manifest.json。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁只改文件后缀、旧阈值、容量环境变量或在 Python 预展开再交 C#。
2. 禁以 --check、单独 Reader 或 Player 构建取代真实双入口和合法选择。
3. 禁错误时回退旧包、默认作者、原版启动、新档或标记上个成功快照为本次。
4. 禁止重算用户存档并覆盖旧槽，禁止另建世界状态或在计时前预载。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 缺不可变候选、受信引擎、宿主闭包或测试许可时报 DEP_MISSING / AUTH_MISSING。
2. B 记录和实际包、入口或调用端签名漂移报 INPUT_DRIFT。
3. 需要改 v1、公有存档格式、非授权模块或未知兼容规则报 SPEC_CONFLICT。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。正式执行先过 A2 再过 A1，实施完成后执行 B。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A1 · 当前可运行的只读输入自检，不能单独开工**　Python 正向退出 0 并输出 `L_INPUT entries=2 magic=ETWKJ001`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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

import struct
assert "LoadN01" in source(G/"N01Loader.cs")
assert "--n01-pack" in source("tools/run_player.py")
assert all(k in source("tools/run_mounted_trial.py") for k in ("--bundle","--check","--data-root"))
assert "def prepare(" in source(T/"launch.py")
def v1(b): return len(b)>=128 and b[:8]==b"ETWKJ001" and struct.unpack_from("<HH",b,8)==(1,0)
assert v1(b"ETWKJ001"+struct.pack("<HH",1,0)+bytes(116))
assert not v1(b'{"native":1}'+bytes(130)) and not v1(b"ETWKJ001")
assert "PACK_MISSING" in doc and "PACK_DIGEST" in doc
print("L_INPUT entries=2 magic=ETWKJ001")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-L inputs failed ($LASTEXITCODE)" }
```

**A2 · 写入前强制门禁**　正式派发按物理路径先核授权、全部前置回执的外部固定摘要、实际差分与 01 §1。A1 可单独做文档自检。正式开工必须通过 A2 和 A1。下面的命令依赖 S0-R 交付的只读工具，成功退出 0 打印 `S1-L_DEPS_OK`。前置确有未通过回执为 1，缺失为 2 DEP_MISSING，摘要不合为 2 INPUT_DRIFT。非零即停。工具原始错误码和两流一并保存。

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
deps={"S1-B":["pack-manifest.json","budget.json"]}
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

print("S1-L_DEPS_OK",list(deps))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-L gate failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 15 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- 以 B 的 full 同一物理版本建立开发和挂载两个独立目录。移除旧三件 JSON 的依赖并在读取跟踪中封禁旧路径。check 仅检查，dev 和 mount 经两条真实命令进入同一首屏。以同表、同种子、同作者、独立档，选择 B 已记录的首个可交互项，记录 WaitKey、OptionId、文本、反馈、RNG 和状态。对照业务字段一致，跨会话键不串用。identity 同包重进并列出本轮隔离快照，恢复到独立新目录，旧档哈希不动。
- cold 连续两次新进程从已导入版本进入首屏，核启动树总 I/O，未访问角色正文读 0 B、全包复制 0 B、旧 JSON 内容打开 0、JsonElement 指令实例 0。hot 首访冷作者再切回，读块集合与 B 的查询一致。以实际调用轨迹和编译后依赖核零，不能只 grep。
- 以下每行各在开发、挂载 --check、挂载启动执行独立副本。missing 移除候选。legacy 提供只含旧 JSON 的候选并用合法参数直指旧载体。receipt 破坏已登记包摘要一位。version 提供 major=2 并更新隔离外层指纹。cap 置 requiredCaps bit63。bounds 用 127 B 截断。table 修改 CSV 一字节使可信表 ABI 不匹配。swapped 锁后换另一个有效版本，模拟句柄身份不一致。分别保证目标校验是唯一首错，若 OS 拒绝替换，用受控身份源注入不一致并另记 OS 保护证据。错误后旧候选、存档、previous、轮换与成功记录不变，旧 JSON 即使并存也不能启用。
- route 在已挂载的会话请求不存在的作者键，已有另一个作者同事件。取运行端拒绝码，不得改键、提交游戏效果。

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
out=base/"S1-L"
driver=Path("tests/pa1_s1_l_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
api=runpy.run_path(str(driver),run_name="pa1_probe")
run=api["probe"]
rows="""check positive 0 verified
dev positive 0 interactive
mount positive 0 interactive
identity positive 0 restored
cold positive 0 cold-zero
hot positive 0 exact-route
missing negative 1 PACK_MISSING
legacy negative 1 PACK_VERSION
receipt negative 1 PACK_DIGEST
version negative 1 PACK_VERSION
cap negative 1 PACK_CAPABILITY
bounds negative 1 PACK_BOUNDS
table negative 1 PACK_VERSION
swapped negative 1 PACK_DIGEST
route negative - PACK_ROUTE""".splitlines()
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
        and (key not in ["dev","mount","cold","hot","identity"] or result["method"]=="DIRECT"))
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
for name in ["entry-manifest.json"]:
    target=out/name
    if not target.is_file(): stop("DEP_MISSING")
    check_path(target)
    print(name,hashlib.sha256(target.read_bytes()).hexdigest())
    if not json.loads(target.read_bytes()): sys.exit(1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-L acceptance failed ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S1-L/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S1-L、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为 S1-B 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S1-L/checks.json` 及实际摘要，全文核对 15 个 ID、逐例断言与证据|
|metrics / artifacts|双入口包与表身份、首屏交互、完整副本字节、冷读字节、旧内容访问数、拒绝前后槽位差异。每项给 name、value、unit、source。artifacts 逐一列 collect 所有实产文件的路径与 SHA-256，另列原始观察、命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 P 的 entry-manifest.json、可复现实机启动参数与只读包位置，标明计时事件。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
