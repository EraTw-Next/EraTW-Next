# S0-F · 180 文件只读逐段追踪

## 元信息头（Metadata）

```json
{
  "id": "S0-F",
  "priority": "P0",
  "requires": [],
  "receipts": [],
  "scope": "核清 2,595 个函数段的真实去向、缺失范围及封板前规模，仓库写集为空",
  "parallel": "在原始冻结树独立于 M、V、D、R 并行，不读取它们的工作副本",
  "spec": "PA-1"
}
```

**批次 2 审核稿**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 0 个仓库新文件、0 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，实际 `base` 取派发记录中的本地隔离提交。先核干净基线与已批准的前置差分，再将审计行号映射到当前树，禁按附近行猜测。
- 前置回执为空数组，不能添加其他卡的 PASS 依赖。执行前核验派发依据和本卡原字节摘要。
- 02 C00 原始指纹、C01 表头和主外键及生效投影、C07.1 全段、C07.2 交集、C08.3 规模、C09.3 证据分级、C10。S0-F 不生成 S1-K 模板。优先复用派发者的 C01 身份报告，缺报告可用本卡 A 对六表作同源只读校验，并在 trace.py 重核 C01 对应计数与投影。
- `T/kojo_delta.py:18,55–79,189–243`、`K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE_TEXT.ERB:2–34395`、`T/kojo_fairies.py:60–66,279–291`、`K/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_PLACE_TEXT.ERB:2–6958`、`K/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_PLACE_TEXT.ERB:2–7329`、`K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_PLACE_TEXT.ERB:2–7620`、`K/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb:2–5875`、`K/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント.ERB:62–7164,198`、`K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:69–8333`、`K/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB:4–3076`。另查 `K/069 Mamizou [マミゾウ]/マミゾウ別人変身対応版/M_KOJO_K69_1_拡張.ERB:496–497`。其余文件只按 D2 的路径与物理行、D3 的一基闭区间、D5 的额外行定位。调用者扩展以 V 链接、来源映射或直接调用边为限，在 mappingEvidence 逐条记录增读依据。
- `V/receipt.json:1`、`V/native.json:1`、`V/native.0.json:1`、`V/native.1.json:1`、`V/link.json:1`、`V/coverage.csv:1–86339`、`V/dependencies.json:1`、`B/rev23-跳过.csv:2–124`。两个单行大分片按 D4 定位读取，禁止将原件拷入仓库。分母复核原表 `update23/rev23.files.csv:1–2602`，本机只读位置 `C:/Users/derst/AppData/Local/Temp/eratw-audit-05-c19b697/update23/rev23.files.csv`，SHA-256 `cff3407e89af0f75de6ea35c7819e85d2de392e17e7206fd9d065fc3b2edd681`。可用 `PA1_REV23_FILES` 定位派发者提供的同摘要只读副本，环境记录路径和摘要。

|相对 INPUT_ROOT 的文件|C01 Schema、取列与用途|核对|
|---|---|---|
|`02-routing-354.csv`|D1，仅 C01 身份，类型、旧标签、归属提案|354 键，操作 82/128、类型 26/22、内建 36/60，不改路由|
|`04-files-180.csv`|D2 全列，以文件ID、路径、源SHA256、物理行、事件账CSV行锁原件和聚合|180 唯一、归属字符 0，逐文件核 D3|
|`04-functions-2595.csv`|D3 全列，按函数ID、文件ID、首末行、函数、作者、候选和绑定建来源账|2,595 唯一、字符 1,887,300、片段 65,223|
|`04-unit-candidates.csv`|D4 全八列，旧U、分片、起止字节、路径、行、名称、旧操作数|1,399 个 U，半开区间复读与反向索引|
|`04-extra-109.csv`|D5 全列，文件ID、行、判别及 SKIP 起止|109 唯一，52+57，排除头不排除原材料|
|`04-events-123.csv`|D6 行号、组、层、路径、作者、首末行、入口、独立对照、关联零归属函数|2…124，双向 4 文件 8 段，应用 C01 投影后 74/49|

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [],
  "modify": [],
  "evidence": [
    "EVIDENCE_ROOT/S0-F/checks.json",
    "EVIDENCE_ROOT/S0-F/environment.json",
    "EVIDENCE_ROOT/S0-F/changes.diff",
    "EVIDENCE_ROOT/S0-F/receipt.json",
    "EVIDENCE_ROOT/S0-F/blocked.json",
    "EVIDENCE_ROOT/S0-F/logs/{step}.stdout",
    "EVIDENCE_ROOT/S0-F/logs/{step}.stderr",
    "EVIDENCE_ROOT/S0-F/cases/{caseId}/",
    "EVIDENCE_ROOT/S0-F/trace.py",
    "EVIDENCE_ROOT/S0-F/segments.jsonl",
    "EVIDENCE_ROOT/S0-F/repeat/segments.jsonl",
    "EVIDENCE_ROOT/S0-F/files.jsonl",
    "EVIDENCE_ROOT/S0-F/repeat/files.jsonl",
    "EVIDENCE_ROOT/S0-F/unresolved.jsonl",
    "EVIDENCE_ROOT/S0-F/repeat/unresolved.jsonl",
    "EVIDENCE_ROOT/S0-F/missing.jsonl",
    "EVIDENCE_ROOT/S0-F/repeat/missing.jsonl",
    "EVIDENCE_ROOT/S0-F/volume.json",
    "EVIDENCE_ROOT/S0-F/repeat/volume.json"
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
- **仓库 create=[]、modify=[]**。不能在仓库创建脚本、缓存、索引、日志、测试夹具、临时目录或修正表。仅 `EVIDENCE_ROOT/S0-F/trace.py` 与下列封闭输出可写。repeat 仅第二次确定性验证，cases 只放合成变体与回读观察，禁止改真账来制造反例。禁跑旧构建、导入、发布、实机、源码修补与阶段 2 补链。

## 冻结输入、输出与接口规格（Frozen Spec）

- 按 C07.1 固定文件。`segments.jsonl` 每个来源段一行，键严格为 `functionId,fileId,sourceSha256,first,last,status,ranges,targets,mappingEvidence,behaviorEvidence,approvalRef,cause,repairKey,eventRows`。ranges 按源原字节半开区间切分，逐条给 begin、end、status、对应目标与证据。targets 按 unit、part、begin、end 明确目标，空目标必须解释。每一引用能回到不可变源版本、行和摘要。
- 段级顺序为未决优先，再 MISSING、MAPPED、PACKED。只有全段获准废弃才 RETIRED。未决另记 unresolved.jsonl，含 functionId、缺证区间、候选、冲突、尚需证据。未决不能作为最终态签收。files.jsonl 按 D2 顺序交 fileId、四态段数、未决数、全部范围与证据摘要。missing.jsonl 仅 MISSING 的确证范围、repairKey、直接原因及 D6 外键。两张异常清单无记录也交空文件。
- volume.json 严格按 C07.1 的 sourceFiles、segments、directChars、activeBytes、mappedBytes、retiredBytes、missingBytes、unresolvedCount、uniqueSlots、routeKeys、indexBytes、projectedStoredBytes、basis、assumptions。分列实际编码和压缩实测、恢复增量、上界与不确定性，禁止用字符数直接充 B。原始测量与估算明确分开。
- 新脚本仅在本卡证据根。`trace.py build --out DIR`、`trace.py verify --out DIR` 读派发环境的 REPO 当前目录、INPUT_ROOT 及冻结来源。build 仅输出五个约定文件，verify 不写。0 表示覆盖闭合且无未决，1 表示 LEDGER_OPEN 或已观测的不闭合，2 表示 INPUT_DRIFT、SCOPE_DENIED 或输入无效。测试调用仅在 `trace.py` 的 probe 内通过 `[sys.executable,"-B","-X","utf8","-c",测试入口,caseId,caseDir]` 子进程驱动同一分类函数，按隔离微账返回 0/1/2。测试入口必须为本卡脚本内固定的调用代码，不能执行账本内字符串。stdout 给 JSON 行（操作、计数、状态、摘要），stderr 按码和来源定位。真丢编已确证且列入修复集可通过追踪，缺失产品仍红。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`trace.py` 位于 EVIDENCE_ROOT/S0-F/，另含上列 build 与 verify 入口。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。下表原始流由测试侧另行落盘。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 先核 C00、C01 和原始分母表。只筛 chars>0 且 nativeChars=0，按原始相对路径做集合相等检查，不加文件大小下限。核 180 个源摘要和物理行。D2/D3 累加片段、字符、头和绑定，分别验 687 有文本、1,908 无直接文本，审计绑定 2465/77/28/25。缺一段立即停。
2. 按原始编码逐行定位 2,704 个去前空白 @ 行。核成对 SKIP 包围关系和 57 个 @ 后接双引号的表达式。保留原行、字节与重复出现序号。按文件 ID、首行、末行、出现序号排序，D3 主键不得按函数名折叠。
3. 按旧 U 的数字部分核 native.json.parts 的 first、count、size、sha256 与实际片。读取 D4 所列半开区间，查 tables.sources[unit.source].path，再用 link.provenance 回指。保留原串，分离 # 后缀和复合来源的空格加号空格分隔符。验证单路径 17 文件 40 单元、复合 F037 加 25、162 文件两者均无，核 27/2/1/921/1644 五类候选。索引缺项时按真实链接或内联链继续取证。
4. 对每段追调用者、作者选择、资格、分支、抽组、顺序、插值、等待、样式、写回及下游静默。无文本的段核状态/调用后果。每条目标都反查源的覆盖区间、重数及实际贡献。文本相似只能筛选，不能独立定性。无法区分的路径填未决，不生成授权。
5. PACKED 需真实包位置、来源和可区分的接入条件。MAPPED 需双向改名、外移、内联或拆合证据。RETIRED 需精确版本范围、非活跃依据、影响、理由、人工批准和失效条件。MISSING 需原生应触发、实际发送、缺失范围、排除其他去向和直接根因的证据。未决填 LEDGER_OPEN，部分缺失只列缺失区间。
6. 对照三妖精、K49、F037、F060 的真实样本和下列反例。双向联 D6，F060→46/47，F035→73/74/86/87，F012→94，F032→112。计 4 文件 8 段 38,132 字符，均属 Tier 2，不能跨账相加或因延期删除证据。
7. 按来源区间汇总四态和未决，按实际目标区间去重估算全量。保留原件 21,409,282 字符、路径口径 20,566,856 与逐源 19,231,494 的不同分母。补回所需索引、状态和正文须计入预算。以稳定排序和规范 UTF-8 LF 输出五文件，执行时间只写日志。独立重建第二套后逐字节比较。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁止把无同名当真丢编或把同名、单个钩子、共享发送、颜色回调当已入包。
2. 禁止丢掉 1,908 段、把额外 109 行增成函数、将 F037 提及的 25 个复合单元全归一源。
3. 禁止把未决归 RETIRED、把 Tier 2 延期当授权、直接改 D2/D3 或用历史 87/36 分层。
4. 禁止将未决压成 MISSING 交下游，禁止从语料预算扣掉确证需要恢复的内容。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. D2 源摘要、路径、区间、分片或任一冻结表不符，`INPUT_DRIFT`。
2. 需要仓库写入或越出本卡独立根，`SCOPE_DENIED`。
3. 证据穷尽仍有竞争映射、行为未明或批准缺失，写未决明细并以 `LEDGER_OPEN` 阻断 F0。
4. 真实样本与 Tier 2 玩法无法分离，`SPEC_CONFLICT`。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。先执行 A，实施完成后再执行 B 和后续直接复核。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A · 当前可运行的只读预检**　Python 正向退出 0 并输出 `F_BASE files=180 segments=2595 direct=687 fairies4=747393 K49=760111 composite=25`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
B=Path(".local/kojo-4981-delta/bulk")
inputs=Path(os.environ.get("INPUT_ROOT","C:/Users/derst/AppData/Local/Temp/EraTW-Next-native-plan-5d2a842f"))
import csv, ast
code=re.search(r"(?ms)^\x60{3}python\n(.*?)^\x60{3}$",contract.read_text("utf-8"))[1]
pins=next(ast.literal_eval(n.value) for n in ast.parse(code).body
          if isinstance(n,ast.Assign) and getattr(n.targets[0],"id",None)=="pins")
tables={}
for key,(name,count,h) in pins.items():
    f=inputs/name
    assert sha(f.read_bytes())==h
    with f.open(encoding="utf-8-sig",newline="") as port: tables[key]=list(csv.DictReader(port))
    assert len(tables[key])==count
src=Path("eraTW4.981-261127-SHISHASOSEI-ref")
files={f["文件ID"]:f for f in tables["D2"]}
for f in files.values():
    assert sha((src/f["路径相对4.981"]).read_bytes())==f["源SHA256"]
prior=Path(os.environ.get("PA1_REV23_FILES","C:/Users/derst/AppData/Local/Temp/eratw-audit-05-c19b697/update23/rev23.files.csv"))
assert sha(prior.read_bytes())=="cff3407e89af0f75de6ea35c7819e85d2de392e17e7206fd9d065fc3b2edd681"
with prior.open(encoding="utf-8-sig",newline="") as stream:
    selected=[r["path"] for r in csv.DictReader(stream) if int(r["chars"])>0 and int(r["nativeChars"])==0]
assert len(selected)==180 and set(selected)=={x["路径相对4.981"] for x in files.values()}
seg={f["函数ID"]:f for f in tables["D3"]}
assert len(seg)==2595 and sum(int(x["字符"]) for x in seg.values())==1887300
assert sum(int(x["字符"])>0 for x in seg.values())==687
assert all(not seg[k+".001"]["全包同名候选含异作者"] for k in ("F001","F003","F004","F005"))
assert sum(int(files[k]["源字符"]) for k in ("F001","F003","F004","F005"))==747393
assert sum(int(x["源字符"]) for x in files.values() if x["角色"]=="49")==760111
U={u["旧U"]:u for u in tables["D4"]}
v=B/"rev23"
meta=json.loads((v/"native.json").read_bytes())
def read_unit(k):
    u=U[k]
    lo,hi=int(u["起始字节含"]),int(u["结束字节不含"])
    with (v/u["分片"]).open("rb") as port:
        port.seek(lo)
        obj=json.loads(port.read(hi-lo))
    assert obj["name"]==u["名称"] and len(obj["ops"])==int(u["旧操作数"])
    return obj
aa=read_unit("U31015")
assert aa["name"]=="FONT_AA_49" and meta["tables"]["sources"][aa["source"]]["path"]!=files["F002"]["路径相对4.981"]
assert len(read_unit("U65875")["ops"])==1 and seg["F007.003"]["函数"]!="V22P_COLOR49"
assert read_unit("U70215")["name"]!=seg["F060.006"]["函数"]
assert all(files["F037"]["路径相对4.981"] in U["U"+str(i)]["路径"] for i in range(87351,87376))
print("F_BASE files=180 segments=2595 direct=687 fairies4=747393 K49=760111 composite=25")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S0-F preflight failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 15 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- packed / mapped / retired / missing 用合成微账。两槽 A、B 在 0–1、1–2，分别指向可反读同一输出、改名目标及逆映射、明确仅在该临时夹具有效的签认、应发送 B 且全链证实缺 B。前两类核条件和顺序，retired 不在真账签认，missing 只能列 [1,2) 与直接 repairKey，三关闭态和待修态各一份。微账不能解锁真实 F0。
- shared 仅以 `kojo_fairies.py` 的状态挂接给 F001.001 判 PACKED。exclusive 将同一共享输出同时充抵 F005/F004/F003 的 K5、K6、K7 专属发送。均须 LEDGER_OPEN。真实核查切换同地、异地、刚见面窗口前后、当前作者和角色。F001 454,194，F005/F004/F003 分别 91,390/96,959/104,850，四项 747,393。整作者 30 文件 224 段 914,873 字符。
- aa 以天空录觉 F002.001 的 FONT_AA_49 单靠同名认领 U31015（native.0.json [104502815,105637526)，旧册 23.11.26），须拒。真实追图案、字宽、空格、换行、清屏和调用点。color 只拿 F007.003 第 198 行异名 U65875（V22P_COLOR49，1 操作）覆盖 F007 或另一作者 F006，须拒。两作者正文分别 61,447 / 75,135 字符，天空录觉合计 30 文件 500 段 615,693 字符，K49 合计 42 文件 920 段 760,111 字符。
- composite 把 U87351–U87375 的九路拼接来源全给 F037（仅 9 段 5,195 字符）。foreign 用 F060.006 第 496 行认领 U70215 的 KJ98_ONA。noText 丢一段字符为 0 的 D3 行。unsigned 取消退役批准，overlap 重复认领一字节，join 将 D6 的 94 改成 112。依次只改一项，均 LEDGER_OPEN。digest 在内存副本单改源摘要，必须 INPUT_DRIFT。禁止改真实源文件或六表。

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
out=base/"S0-F"
driver=out/"trace.py"
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
run=runpy.run_path(str(driver),run_name="pa1_probe")["probe"]
rows="""packed positive 0 PACKED
mapped positive 0 MAPPED
retired positive 0 RETIRED
missing positive 0 MISSING
shared negative 1 LEDGER_OPEN
exclusive negative 1 LEDGER_OPEN
aa negative 1 LEDGER_OPEN
color negative 1 LEDGER_OPEN
composite negative 1 LEDGER_OPEN
foreign negative 1 LEDGER_OPEN
noText negative 1 LEDGER_OPEN
unsigned negative 1 LEDGER_OPEN
overlap negative 1 LEDGER_OPEN
join negative 1 LEDGER_OPEN
digest negative 2 INPUT_DRIFT""".splitlines()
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
if ($LASTEXITCODE -ne 0) { throw "S0-F acceptance failed ($LASTEXITCODE)" }
```

**真实冻结输入，必须另跑**　使用同一仓库根，先确保 INPUT_ROOT、EVIDENCE_ROOT 为绝对路径。build 的 DIR 只允许本卡根和 repeat。脚本不得覆盖已存在的输出。两次同输入结果各自验摘要及全体内容，不以 fixtures 代真账。

```powershell
$root = Join-Path $env:EVIDENCE_ROOT 'S0-F'
$trace = Join-Path $root 'trace.py'
$second = Join-Path $root 'repeat'
foreach ($dir in @($root,$second)) {
    python -B -X utf8 $trace build --out $dir
    if ($LASTEXITCODE -ne 0) { throw "build exit $LASTEXITCODE" }
    python -B -X utf8 $trace verify --out $dir
    if ($LASTEXITCODE -ne 0) { throw "verify exit $LASTEXITCODE" }
}
foreach ($name in @('segments.jsonl','files.jsonl','missing.jsonl','unresolved.jsonl','volume.json')) {
    $one = Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $root $name) -ErrorAction Stop
    $two = Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $second $name) -ErrorAction Stop
    if ($one.Hash -ne $two.Hash) { throw "INPUT_DRIFT $name" }
    $one
}
```

两次 build 与 verify 均须 0，五组 SHA 相同，未决 0。任何 1 先保留未决明细停工，不得继续给 F0 签字。模拟负例使用相同分类器的隔离测试子进程，只能在 cases 的独立自造账下验证，微账输入通过测试调用隔离，不给真实验收入口增加跳过全量参数。

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S0-F/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S0-F、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要。仓库差分为空，files 必为 []|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为空数组，不能添加其他卡的 PASS 依赖，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S0-F/checks.json` 及实际摘要，全文核对 15 个 ID、逐例断言与证据|
|metrics / artifacts|180 文件、2,595 段、65,223 片段、1,887,300 字符、四态段数和区间数、未决 0、4/8 交集、估算依据和五组对比哈希。每项给 name、value、unit、source。列原始观察、必要命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。files=[]，交 S1-B/S1-P 的 volume.json，交 S2-F 的 missing.jsonl，交 S2-C 的 files.jsonl、segments.jsonl、unresolved.jsonl，附 trace.py、第二轮结果和所有 SHA-256。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
