# S1-B · 二进制写入、受信导入与按需取块

## 元信息头（Metadata）

```json
{
  "id": "S1-B",
  "priority": "P0",
  "requires": [
    "S1-K",
    "S1-T",
    "S0-F"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S1-K/receipt.json",
    "EVIDENCE_ROOT/S1-T/receipt.json",
    "EVIDENCE_ROOT/S0-F/receipt.json"
  ],
  "scope": "加载目标作者正文时只读必要块，坏包在可见效果前拒载",
  "parallel": "K、T 和 F0 全部通过。可与 X 并行。独占格式及候选写入，L 后接运行入口",
  "spec": "PA-1"
}
```

**PA-1 · Stage 1**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 8 个仓库新文件、5 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，原始定位 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e`，实际 base 取派发记录。先按派发差分核对原锚点，禁按附近行猜测。
- 前置回执为 S1-K、S1-T、S0-F 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C01、C02.1–2、C03、C04.1–3、C05.1、C07.1、C08.3、C10。`INPUT_ROOT/02-routing-354.csv`（D1，C01:38,48,58）。按原字节 SHA-256、完整表头、354 行及 (类型,旧标签) 唯一键核验，行号按逗号拆。按本卡标签结合语义族、归属提案和嵌套类型取证，禁按出现次数授予执行权。 按类型内原行序核 kind 2 ID。`INPUT_ROOT/04-files-180.csv` 与 `INPUT_ROOT/04-functions-2595.csv` 按 C01:39–40,49–50,59–60,146–152 原摘要、表头、文件ID 与函数ID，核源行、槽数和字符和。
- 必验 `EVIDENCE_ROOT/S0-F/volume.json`、同目录 files.jsonl、segments.jsonl、missing.jsonl、unresolved.jsonl 及 repeat/ 下五个同名文件。A2 核回执、两轮原字节和 C07.1:695–697，全量 180 文件、2595 段、1887300 字符、未决 0。按文件ID、段与区间复算覆盖及 MISSING 增量，重复映射只计一次。activeBytes、mappedBytes、retiredBytes、missingBytes 均以实字节计，逐项核 uniqueSlots、routeKeys、indexBytes、projectedStoredBytes、basis、assumptions。估算与实测分列，禁止把修复预测当实包。
- `EVIDENCE_ROOT/S1-K/core-abi.json`、`EVIDENCE_ROOT/S1-T/wait-sites.json` 全部签名、入口、来源、意图与拒绝轨迹。`T/pack.py:79–109,134–321,331–359`、`T/kojo_candidate.py:83–102,1353–1436,1499–1534`、`T/kojo_parts.py:71–200`、`T/kojo_compact.py:20–45`、`A/editor_translation.py:170–192`、`T/rule_pack.py:473–492`、`T/rule_profile.py:35–126`。
- `G/N01Loader.cs:911–1003,1219–1422`、`G/N01Instructions.cs:352–413,448–527`。历史对照 `V/receipt.json:1`、`V/native.json:1`、`V/native.0.json:1`、`V/native.1.json:1` 依 C00 核原字节，仅离线测量。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "tools/n01/binary_pack.py",
    "tools/n01/binary_verify.py",
    "integrations/gemuera/KojoHost/PackageReader.cs",
    "integrations/gemuera/KojoHost/PackageIndex.cs",
    "integrations/gemuera/KojoHost/BlockLease.cs",
    "tests/pa1_binary/Reader.csproj",
    "tests/pa1_binary/Program.cs",
    "tests/pa1_s1_b_probe.py"
  ],
  "modify": [
    "tools/n01/pack.py",
    "tools/n01/kojo_candidate.py",
    "tools/n01/rule_pack.py",
    "tools/n01/rule_profile.py",
    "tools/authoring/editor_translation.py"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S1-B/checks.json",
    "EVIDENCE_ROOT/S1-B/environment.json",
    "EVIDENCE_ROOT/S1-B/changes.diff",
    "EVIDENCE_ROOT/S1-B/receipt.json",
    "EVIDENCE_ROOT/S1-B/blocked.json",
    "EVIDENCE_ROOT/S1-B/logs/{step}.stdout",
    "EVIDENCE_ROOT/S1-B/logs/{step}.stderr",
    "EVIDENCE_ROOT/S1-B/cases/{caseId}/",
    "EVIDENCE_ROOT/S1-B/pack-manifest.json",
    "EVIDENCE_ROOT/S1-B/budget.json"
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
- B 交付写器、受信导入、加载库与跨语言检验程序。运行入口由 L 接管。作者侧仅换已获准构建的编译产物读取，不改政策。规则路径只接已获准的既有构建，不扩展覆盖能力。证据包、损坏副本和回执限各自 cases 下 work/，禁止代替发布。

## 冻结输入、输出与接口规格（Frozen Spec）

- C04 小端定宽、无隐式填充，偏移从文件 0 算，半开范围，所有乘加先验溢出。Header 128 B 按偏移 0/8/10/12/16/24/32/40/44/48/56/88/120 写 ETWKJ001、1、0、0、fileBytes、128、320、5、blockCount、requiredCaps、dirSha256、hostAbiAndTablesSha256、8 个零。Section 64 B 对应 kind/flags/count/offset/length/stride/reserved/sha256。目录 [128,448)，顺序 BLOCKS/DEPS/BOOT/ROUTE_ROOT/CATALOG，stride 64/4/4/32/8，count×stride=length，后续连续无尾随。
- Block 64 B 按偏移 0/4/6/7/8/16/20/24/28/32 写 id、kind、codec、flags、offset、stored、decoded、depStart、depCount、storedSha256。1 基连续 id。两长度各 1..262144 B，codec 0 等长、1 单 zlib 流，禁预置字典、多流和尾随。depStart 零基，依赖升序唯一无自环。启动依赖只给真实首屏。按原语义边与文本段拆，不截断单元。
- C04.2 全部记录均按冻结顺序。kind 1 核心、2 旧系统、3 正文、4 路由叶、5 符号签名、6 绑定、7 来源。除叶页外 recordCount、count+1 个相对 offsets、records，首 0 严增末到边界。严格 UTF-8。叶页 Route 为 8 个 u32，前六 (domain,actorNO,author,eventClass,eventKey,variant) 无符号唯一排序，公共 NO=0xFFFFFFFF，后两 block/entry，根对应页号/条数。目录二分后页内精确匹配。
- C04.3 能力位 0…5，0 和 5 必置。主机重算 ABI 描述、路由指纹、宿主能力与 CSV 清单，按相对路径 UTF-8 排序，逐项 u32 路径长、路径字节、原 SHA-256。首次整体验证，同卷暂存后原子发布不可变版本。受信回执只含 C04.3:394 的 format、fileBytes、packageSha256、headerSha256、dirSha256、hostAbiAndTablesSha256、sourceManifestSha256、contentRevision。
- C10 `python -B -X utf8 -m tools.n01.pack ROOT OUTPUT --drafts --native-rules`，ROOT 是本例 drafts/，OUTPUT 是本例 work/native.etw，成功 0 并复读。失败 2，stderr 保留 `N01: pack failed:` 和原因。测试专用 `dotnet Reader.dll import PACKAGE RECEIPT TRACE` 与 `dotnet Reader.dll open PACKAGE RECEIPT TRACE`，实际绝对路径由 probe 用 argv 传递。0 有效，2 拒绝，TRACE 逐次记录文件身份、请求偏移/长度、实读、块、解码、固定与释放、效果数。失败按 C05.1、C10 报原码、source、related、via、cause，运行日志补包摘要、块、事件、偏移、行段与阶段。未进入包的错误用真实入口和原始因果链，禁止编造来源。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s1_b_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。一行含多个变体时逐个留下可定位的初态、实参、结果、原始流和命名断言。漏一个变体即 FAIL。矩阵必须在本卡交付树实际执行，继承材料只能辅助定位。下表原始流由测试侧另行落盘。full 必须 DIRECT。另交 `collect(out: Path) -> None`，仅从本轮已核原始结果独占新建 `pack-manifest.json`、`budget.json`，逐项带来源路径与 SHA-256，禁止用候选自报值替代复算。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 先跑 A2、A1。按 F0 实账对照 87379 单元（80943 口上、6436 其他）和口上记录 457426675 B，分列当前、待恢复和上界。925 路由点、134891 引用、U6000 旧体 2329611 B，33814 目标仅引用已达 270512 B，实测跨页，不可塞一块。
2. 接 Python 编译产物、规则和作者的真实调用点。按 K 的已验证调用与 T 的等待编码，来源表保留所有拆合引用和版本。按 D1 固定旧 ID，仅允许已审系统区段的 LegacyValue。按 64–256 KiB 目标切块，不足末块允许。
3. 逐区算摘要，自底向上写块、地址、目录、头。验全包、来源、引用、权限和纯度再原子发布，保留上次有效版本。旧 JSON 只允许独立离线对照，候选生成不得依赖旧三文件。
4. C# 阅读器独立解析实际 Python 字节。首次导入逐边校验，运行冷开稳定句柄核身份、受信回执、头、目录和所访问区。按需页先验存储摘要后限长解码，再验引用与入口，按同包已验结果去重环路，发布前阻断错误。
5. 按真实索引找页并按需读取。租约固定活动帧、等待、引用，换作者后只逐出可重建空闲页，持久值独立。记录物理读区间与解码数，索引/预取均不能触碰未访问正文。
6. 用独立 Reader 项目引用真实加载库和 K 验证器，probe 运行 `dotnet build tests/pa1_binary/Reader.csproj -c Debug --artifacts-path BUILD`，BUILD 指向案例 build/，退出 0 后按构建实际路径调用 Reader.dll。以同一母包逐字节变异并交叉拒载。pack-manifest.json 记录包、信任回执、构建和只读源的身份与实际位置。budget.json 列分块字节、依赖闭包、冷块区间、全量旁文件和 F0 差额。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止正文或旧系统塞入 JSON、旧包压缩套壳或运行时构建 JsonDocument。
2. 禁止懒解码但先读全包，禁把可选作者列进 BOOT 和用自报摘要代替可信导入。
3. 禁止删兼容内容、修复 MISSING、漏算字典或缓存换体积。
4. 禁止破坏子字段后放任父摘要先失败，掩盖真实校验盲区。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. F0 不闭合报 LEDGER_OPEN，复核不一致报 INPUT_DRIFT。
2. 来源、绑定或兼容结构无法由 v1 无损承载报 SPEC_CONFLICT。
3. 无受信清单、跨语言构建条件或不可变候选授权报 DEP_MISSING / AUTH_MISSING。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。正式执行先过 A2 再过 A1，实施完成后执行 B。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A1 · 当前可运行的只读输入自检，不能单独开工**　Python 正向退出 0 并输出 `B_INPUT header=128 dir=320 block=64 route=32 files=180 functions=2595`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
for key in ["D1","D2","D3"]:
    name,n,h=pins[key]
    p=inputs/name
    assert sha(p.read_bytes())==h
    with p.open(encoding="utf-8-sig",newline="") as f:
        rows=list(csv.DictReader(f,strict=True))
    assert len(rows)==n and key+" "+",".join(rows[0]) in doc
    tables[key]=rows
import struct
assert [struct.calcsize("<"+s) for s in ("8sHHIQQQIIQ32s32s8s","HHIQQII32s","IHBBQIIII32s","8I","II")]==[128,64,64,32,8]
assert len({(r["类型"],r["旧标签"]) for r in tables["D1"]})==354
assert sum(int(r["源字符"]) for r in tables["D2"])==sum(int(r["字符"]) for r in tables["D3"])==1887300
assert {r["文件ID"] for r in tables["D2"]}=={r["文件ID"] for r in tables["D3"]}
assert 33814*8>262144 and 87379*32==2796128
def within(off,n,end): return 0<=off<=end and 0<=n<=end-off
assert within(448,1,449) and not within((1<<64)-1,2,449)
print("B_INPUT header=128 dir=320 block=64 route=32 files=180 functions=2595")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-B inputs failed ($LASTEXITCODE)" }
```

**A2 · 写入前强制门禁**　正式派发按物理路径先核授权、全部前置回执的外部固定摘要、实际差分与 01 §1。A1 可单独做文档自检。正式开工必须通过 A2 和 A1。下面的命令依赖 S0-R 交付的只读工具，成功退出 0 打印 `S1-B_DEPS_OK`。前置确有未通过回执为 1，缺失为 2 DEP_MISSING，摘要不合为 2 INPUT_DRIFT。非零即停。工具原始错误码和两流一并保存。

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
deps={"S1-K":["core-abi.json"],"S1-T":["wait-sites.json"],"S0-F":["segments.jsonl","files.jsonl","missing.jsonl","unresolved.jsonl","volume.json"]}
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
print("S1-B_DEPS_OK",list(deps))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-B gate failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 22 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- draft 用 C05.2 good 的两句 A、B 连同已核依赖按 C10 真实打包，复读文本及行。badDraft 用 C05.2 talent 第 2 行，旧包不变。cross 用 Python 实产、C# import、open 两次，含 ID 9 的 (I64,Text)->I64、flags 03、描述 `09 00 00 00 03 00 00 00 01 02 03` 和两个不同 NO 的独占冷正文。full 用授权独立全量副本与 F0 核对，全部 kind、raw/zlib、跨页和来源往返。候选仅诊断身份，不产生内容获准发布信号。
- lazy 在整包导入后关闭进程，重开先只到首屏，再访问第一个 NO，换作者、等待、逐出、恢复。全过程第二个 NO 的独占代码和文本块读区间交集 **0 B**、读请求 0、解压 0、对象 0。固定块不得被逐出。另起进程首次访问第二个 NO，应观察实读 >0 和其真实文本。对同一可信版本冷热轨迹分表。
- 以下从 cross 的有效原样块文件逐个复制，保留精确旧值、修改偏移和新值。结构测试在隔离导入夹具重算受影响块、区、目录、头和测试用外层摘要，不能改受信 ABI 或伪造生产审批。摘要反例只保留被测层摘要错误。两端均核首错，以下退出码取 Reader，副作用及发布 0。
- truncate 截到 127 B。overflow 将首 Section+8 写成 0xfffffffffffffff0。oversize 将首块 +20 写 262145。digest 翻转目录摘要偏移 56 一位。cap 将 u64@48 置入 bit63。version 把 major@8 改 2。abi 翻转 @88 并保持主机许可表不变。duplicate 在同叶复制首条前 24 B 到次条。codec 在 zlib 尾追加一字节并调整长度和偏移。missing 传不存在的文件，receipt 仅改受信回执中的 packageSha256 一位。
- flags 在三个独立样本中分别置 Header+12、首 Section+2、首 Block+7 的最低位为 1。再把 kind 2 记录 flags 置 01，kind 1 核心记录 +1 改为 02、04、80 各一次。entry 分别设 00 去描述、coreCall 指向 01、位置 `4+8×sourceCount+9` 改为 01、描述截断、少第二参、两参互换、纯函数中藏 RAND。voidRef 将 Call.next 改 (1,0)。unknownOp 将 Expr.tag=6 后一字节设 24。legacy 将 kind 2 有效负载换成 UTF-8 JSON 并包 zlib。每变体单独拒绝。
- coldCorrupt 在已验证隔离读取器的冷块实读边界注入一位翻转，保留 storedSha256。启动和访问首角色不触碰它。请求坏块时在解码前 PACK_DIGEST。不得靠真实篡改已锁定文件绕过身份检查。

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
out=base/"S1-B"
driver=Path("tests/pa1_s1_b_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
api=runpy.run_path(str(driver),run_name="pa1_probe")
run=api["probe"]
rows="""draft positive 0 generated
badDraft negative 2 expression-index
cross positive 0 verified
full positive 0 verified
lazy positive 0 cold-zero
truncate negative 2 PACK_BOUNDS
overflow negative 2 PACK_BOUNDS
oversize negative 2 PACK_BOUNDS
digest negative 2 PACK_DIGEST
cap negative 2 PACK_CAPABILITY
version negative 2 PACK_VERSION
abi negative 2 PACK_VERSION
duplicate negative 2 PACK_ROUTE
codec negative 2 PACK_DECODE
missing negative 2 PACK_MISSING
receipt negative 2 PACK_DIGEST
flags negative 2 PACK_DECODE
entry negative 2 PACK_DECODE
voidRef negative 2 PACK_DECODE
unknownOp negative 2 PACK_DECODE
legacy negative 2 PACK_DECODE
coldCorrupt negative 2 PACK_DIGEST""".splitlines()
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
        and (key not in ["full"] or result["method"]=="DIRECT"))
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
for name in ["pack-manifest.json","budget.json"]:
    target=out/name
    if not target.is_file(): stop("DEP_MISSING")
    check_path(target)
    print(name,hashlib.sha256(target.read_bytes()).hexdigest())
    if not json.loads(target.read_bytes()): sys.exit(1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-B acceptance failed ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S1-B/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S1-B、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为 S1-K、S1-T、S0-F 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S1-B/checks.json` 及实际摘要，全文核对 22 个 ID、逐例断言与证据|
|metrics / artifacts|全量和恢复预算、各 kind 原始/存储/传输 B、最大块、首次访问与未访问读 B、解码及拒绝前效果数。每项给 name、value、unit、source。artifacts 逐一列 collect 所有实产文件的路径与 SHA-256，另列原始观察、命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 L 的 pack-manifest.json、budget.json、不可变文件、受信回执和 Reader 证据。P 经 L 继承。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
