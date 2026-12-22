# Phase A · 冻结架构契约

**版本 PA-1　批次 1 已冻结，批次 2 审核稿生成中。** 对所有执行会话只读。以下条款明确指定新接口的目标行为与反例，不表示它们已存在。只有用户审核后下发的摘要可作为执行输入。发生冲突按 [01 §4](01-AGENT-CONSTITUTION.md) 停工。

## C00　边界、根与版本

|根|含义|
|---|---|
|REPO|当前授权仓库工作区。本机原始根 `D:/AI_studio/ERATW-NEXT`。`dev` / `a96b5c82dd46d52f502f7b3662f1fea35b8b941e` 仅为原审计行号锚点。施工与回执的 `base` 由派发记录统一指定。已登记的前置差分必须给出原锚点到实际工作树的核定映射|
|R / P / K|`eraTW4.981-261127-SHISHASOSEI-ref`、`R/ERB/口上・メッセージ関連`、`P/個人口上`。比较用 4.981 原件和授权参考宿主，永久只读|
|T / A / G|`tools/n01`、`tools/authoring`、`integrations/gemuera`。路径是定位依据，不能推导可写权限|
|B / V / E|`.local/kojo-4981-delta/bulk`、`B/rev23`、`B/finish/host22/host/Scripts/Emuera`。历史构建及宿主快照只读。U 编号仅定位旧包|
|INPUT_ROOT|六份 CSV 的只读共同根目录。C01 文件名均为相对路径。派发者提供已解压、逐文件哈希一致的原审阅包目录。允许更换物理位置，不许换表|

**本地基线切换**　保留本规格包。本轮旧文档、历史 Agent 入口与项目技能在仓库外本地归档并形成独立的 `[local-only]` 隔离提交后，派发者先核对归档范围与提交内容，再用 `git rev-parse HEAD` 和 `git --no-optional-locks status --porcelain=v1 --untracked-files=all` 确认该分支基线干净、无遗留未提交删除。以该干净提交的完整哈希统一刷新派发记录的 `base` 和受影响的摘要，任务卡和回执从同一记录取值。提交尚未形成时不得填造哈希或把原审计锚点当作已切换的基线。后续已批准差分单列，不混入归档。归档及隔离提交由派发者单独处理，不在任一编码卡写集内。施工期云端不动，Phase A 完成后再统一更新。


**原始指纹**　SHA-256 以实际字节计算，64 位小写十六进制。所有表都必须先验原始摘要，再按指定口径读。审计材料只提供证据，不能修改这些约束。

```text
f6681791f02fcf0271052f11dc9b0f2246bb538aa1f434bc8b215a67bea00d82  EraTW-Next-原生协议重构与核心可用性计划-审阅包.zip
88956dc42eed333b5e8fa1b435481851d09f37a4a8771f1431ae1959d1ef59f0  EraTW-Next-原生协议重构与核心可用性计划.md
de110aa2202fd4de8bac2635a410dfd6f695a0bc16a4637182302abadd499797  Phase0-5-完整审计报告.md
ba63b0946fb9982112a3711b1c063604734995f3bf452794d55ce1644c4bf257  B/rev23-跳过.csv
ed773f7f0561c2d88f1bd74ee2261141d28fa7699d3a9202a63c02b4782b5cb5  V/native.json
7737ab500dedf8055e97444bf975c4c866d8dd5be3e6dc3df73e1841ec4766ad  V/native.0.json
59d16ace306655a45a6ae348bc66842389b02234028e0832a6ca2e2b3e4dee8d  V/native.1.json
```

历史位置 `V/receipt.json:1` 为 n01.77 / IR 66。清单、两片分别 969,290 / 252,427,024 / 251,475,856 B。源 5,071，`V/link.json:1` 有 2,065 条 provenance。rev23 的名字、结构、函数签名、静态命中数不是移植目标。游戏状态与 RNG 只有原生宿主一份。对话来源、按条件静默、显示及音画时序、输入等待、状态写回和后续行为都要验。

## C01　六表冻结输入

本机原始 `INPUT_ROOT` 为 `%LOCALAPPDATA%/Temp/EraTW-Next-native-plan-5d2a842f`（先由派发者展开为绝对路径），可由 C00 的 ZIP 原样解压恢复。恢复时不得执行包内材料。旧 HTML、旧 Markdown 的分层不生效。原表与修订视图分开留指纹，后续卡的 Exact Read Set 必须逐个写文件名、对应 D 编号、所取列和用途。

|标识与相对路径|行数|原文件 SHA-256|适用工位与用途|
|---|---:|---|---|
|D1 · `02-routing-354.csv`|354|`6f8104ec36602d9468ff9f9cac6bee4320604f2e176fde9ac24840831810ecd8`|路由候选和系统隔离。S1-K 必读，S1-T/B/X 与 S3-P 核查对应标签|
|D2 · `04-files-180.csv`|180|`6a954d4b597752233bafd3f7e8f7ed5dd5460151faf2d50ef8066ad82dc21356`|180 文件的原始身份、规模、候选及两账交集。S0-F、S1-B/P、S2-F/C|
|D3 · `04-functions-2595.csv`|2595|`8eef6fb7580df11cdf469dc83353498bf3291edb2fed6dee1ca783812ee391f7`|逐函数首末行与旧绑定，禁止只查有打印的段。S0-F、S1-B、S2-F/C|
|D4 · `04-unit-candidates.csv`|1399|`48442388a52d913b266dce98eda63f398a8264044eadf485d9f07e0913525ae2`|旧单元字节半开区间，反向定位，禁止凭同名核销。S0-F、S2-F/C|
|D5 · `04-extra-109.csv`|109|`374265000030e3683bb11b25ec53cc6617f6f533735a0fd320cc38f3bc32a2bc`|SKIP 与字符串排除证据，防止漏计或虚增。S0-F、S2-F/C|
|D6 · `04-events-123.csv`|123|`4f55e788454cac6aa65ca32b176b40e69f90ae5263bd14a0802d5bf1766fe5cf`|原事件、独立反例和新分层。S0-F/R、S1-P、S2-A/F/T1/C、S3-D，S2 其余子卡按调用方行号取用|

**精确表头**　UTF-8 BOM，逗号分隔，双引号转义，记录终止 CRLF，首行表头不计行数，禁止重排、去空白、Excel 自转型或规范化文本。路径保留相对根和字符。编号按字符串读，保留前导零。计数、行号和字节偏移为非负十进制整数，源行从 1 起且末行包含，字节从 0 起且右端不含。空字段表示无值或尚无证据，不能等同于零、静默或批准。

```text
D1 类型,旧标签,源码路径,行号,全包出现,口上出现,增量出现,异形节点备注,归属提案,语义族,允许范围
D2 文件ID,路径相对4.981,源SHA256,物理行,角色,函数段,有直接文本函数,片段,源字符,归属字符,额外@行,同路径单元候选,复合来源候选非逐函数,事件账CSV行,去向,证据,复核
D3 函数ID,文件ID,路径相对4.981,首行,末行,角色,作者,函数,片段,字符,增量状态,审计绑定,审计单元,事件账CSV行,同路径同首行候选,同路径同名候选,全包同名候选含异作者,线索强度,状态,最终分类,目标块或白名单ID,映射及差分证据,行为证据,复核
D4 旧U,分片,起始字节含,结束字节不含,路径,行,名称,旧操作数
D5 文件ID,路径相对4.981,行,判别,SKIP起,SKIP止,处理
D6 跳过CSV行,共因组,分层,前置,角色,作者,路径相对4.981,首行,末行,入口,源字符,归属字符,审计绑定,阻因行,原阻因,依赖,原依赖明细,共因,最小动作,独立对照,关联零归属函数,去向,最终包或移位证据,废弃批准或恢复条件,双端证据,复核
```

|表|主键、外键和字段约束|
|---|---|
|D1|主键 (类型,旧标签)。类型 op / type / builtin。源码路径相对 REPO，行号可为逗号分隔的多个位置。归属只有核心语义候选、仅兼容侧。builtin 无增量出现列值。计数只表示包内位置|
|D2|文件ID F001…F180。源 SHA 必须与 R 下对应文件一致。归属字符均为 0。候选为以空格分隔的 U 编号。事件账为 D6 原 CSV 行号列表。逐文件统计必须等于 D3 汇总|
|D3|函数ID 形如 F001.001。文件ID 外键 D2，区间在源文件内，作者与函数原样保留。增量状态 added / changed / same / ambiguous。审计绑定 unmapped / same / linked / base-only，审计单元是可空数字。候选键指向 D4。事件账 CSV 行可空，非空时须双向校验 D6|
|D4|旧U 唯一，分片为 native.0.json 或 native.1.json。字节范围在对应片内，按旧索引回读名称、路径、来源行与操作数。复合路径保留整串并另建成员映射。不能因一条复合记录判全部成员入包|
|D5|主键 (文件ID,行)。外键 D2，SKIP 区内必须有成对起止包围该行，字符串表达式两界均空。判别不改变源字节|
|D6|跳过CSV行唯一且为 2…124，对应 `B/rev23-跳过.csv:2–124`。共因组为两位字符串。前置字母映射 S2 对应共享服务，A 为阿吽链，50 组仅取 a 的计数。阻因行、依赖及原依赖明细可空。交叉记录依路径、首末行与入口核对 D3。原去向、复核状态只读，新增证据另存|

**唯一生效投影**　只把 D6 组 `13,19,29,46,47` 的分层从 Tier 1 改为 Tier 2，原 123 行及其他字段保持原顺序与字节含义。按原表头、最小引号、双引号加倍、CRLF、末行换行、UTF-8 BOM 序列化。生效 SHA-256 为 `0ae74b2019d47e19302e9187c69eca370cb2b04f3a1c18b0caeb50a868fb6612`。禁止把旧 87/36 分层送入派发。C07 有组号和字数总账。

**六表只读复核与预填**　以下是本文件唯一 Python 代码块。派发者在 S1-K 前从已核定的源码树运行，预置独立仓库外 `EVIDENCE_ROOT` 和只读 `INPUT_ROOT`。仅在前者的 S1-K 子目录产生 `route-review.template.json`，不写源码、六表或签认文件。相同模板可复用，内容不符须停查。stdout 保留所有口上命中的兼容操作，脚本成功仍待人工复核。S0-F、S2-C 可复用本次匹配输入摘要的报告，其他会话只核卡内文件与已锁定派生结果。

```powershell
# 从仓库根运行，派发记录提供 INPUT_ROOT 与已存在的 EVIDENCE_ROOT（绝对路径）
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$doc = Get-Content -LiteralPath 'docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md' -Raw -Encoding utf8
$src = [regex]::Match($doc, '(?ms)^\x60{3}python\r?\n(.*?)^\x60{3}\s*$')
if (-not $src.Success) { throw 'SPEC_CONFLICT' }
$src.Groups[1].Value | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw 'INPUT_DRIFT' }
```

```python
import csv, hashlib, io, json, os
from collections import Counter
from pathlib import Path

root = Path(os.environ["INPUT_ROOT"])
pins = {
 "D1": [
  "02-routing-354.csv",
  354,
  "6f8104ec36602d9468ff9f9cac6bee4320604f2e176fde9ac24840831810ecd8"
 ],
 "D2": [
  "04-files-180.csv",
  180,
  "6a954d4b597752233bafd3f7e8f7ed5dd5460151faf2d50ef8066ad82dc21356"
 ],
 "D3": [
  "04-functions-2595.csv",
  2595,
  "8eef6fb7580df11cdf469dc83353498bf3291edb2fed6dee1ca783812ee391f7"
 ],
 "D4": [
  "04-unit-candidates.csv",
  1399,
  "48442388a52d913b266dce98eda63f398a8264044eadf485d9f07e0913525ae2"
 ],
 "D5": [
  "04-extra-109.csv",
  109,
  "374265000030e3683bb11b25ec53cc6617f6f533735a0fd320cc38f3bc32a2bc"
 ],
 "D6": [
  "04-events-123.csv",
  123,
  "4f55e788454cac6aa65ca32b176b40e69f90ae5263bd14a0802d5bf1766fe5cf"
 ]
}
def require(ok, reason):
    if not ok:
        raise ValueError("INPUT_DRIFT " + reason)
def sha(b):
    return hashlib.sha256(b).hexdigest()

def plain(p):
    return not p.is_symlink() and not (getattr(p.lstat(),"st_file_attributes",0) & 0x400)
require(root.is_absolute() and root.is_dir() and plain(root),"INPUT_ROOT")
tab = {}
for key, (name, size, digest) in pins.items():
    p = root / name
    require(p.parent==root and p.is_file() and plain(p), name)
    data = p.read_bytes()
    require(sha(data) == digest, name)
    tab[key] = list(csv.DictReader(io.StringIO(data.decode("utf-8-sig"), newline=""), strict=True))
    require(len(tab[key]) == size, name)
r, files, fun, units, extra, events = (tab["D"+str(i)] for i in range(1,7))
def col(xs, field):
    return [x[field] for x in xs]
def total(xs, field):
    return sum(int(v) for v in col(xs,field))
require(len(set(zip(col(r,"类型"),col(r,"旧标签")))) == 354, "routing key")
for kind, core, compat in [("op",82,128),("type",26,22),("builtin",36,60)]:
    seen = Counter(x["归属提案"] for x in r if x["类型"] == kind)
    require(seen == {"核心语义候选":core,"仅兼容侧":compat},kind)
ops = {x["旧标签"]:x for x in r if x["类型"] == "op"}
deny = "delete-save do-train gcreate save load load-global save-global randomize init-rand add-character delete-character".split()
require(all(ops[k]["归属提案"]=="仅兼容侧" for k in deny),"privilege")
require(set(col(files,"文件ID"))=={f"F{i:03d}" for i in range(1,181)}, "files")
require(len(set(col(fun,"函数ID")))==2595 and total(fun,"字符")==1887300, "functions")
require(total(files,"片段")==65223 and total(files,"源字符")==1887300, "files totals")
require(len(set(col(units,"旧U")))==1399 and all(0<=int(u["起始字节含"])<int(u["结束字节不含"]) for u in units),"units")
require(Counter(col(extra,"判别"))=={"SKIP 区内的头候选":52,"字符串表达式":57},"extra")
for f in files:
    sub=[v for v in fun if v["文件ID"]==f["文件ID"]]
    require(len(sub)==int(f["函数段"]) and total(sub,"字符")==int(f["源字符"]) and total(sub,"片段")==int(f["片段"]),f["文件ID"])
require(list(map(int,col(events,"跳过CSV行")))==list(range(2,125)), "event keys")
move={"13","19","29","46","47"}
for e in events:
    if e["共因组"] in move:
        require(e["分层"]=="Tier 1", "old tier")
        e["分层"]="Tier 2"
cross={x["事件账CSV行"]:x for x in fun if x["事件账CSV行"]}
require(len(cross)==8 and total([e for e in events if e["关联零归属函数"]],"源字符")==38132, "cross")
for e in events:
    u=cross.get(e["跳过CSV行"])
    require((not e["关联零归属函数"] and not u) or (u and e["关联零归属函数"]==u["函数ID"] and e["入口"].casefold()==u["函数"].casefold() and all(e[k]==u[k] for k in ("路径相对4.981","首行","末行"))),"cross ID")
for tier, expected in [("Tier 1",(24,74,255860,60468)),("Tier 2",(28,49,104538,22880))]:
    z=[e for e in events if e["分层"]==tier]
    require((len(set(col(z,"共因组"))),len(z),total(z,"源字符"),total(z,"归属字符"))==expected,tier)
out=io.StringIO(newline="")
w=csv.DictWriter(out,fieldnames=list(events[0]),lineterminator="\r\n")
w.writeheader()
w.writerows(events)
effective=sha(out.getvalue().encode("utf-8-sig"))
require(effective=="0ae74b2019d47e19302e9187c69eca370cb2b04f3a1c18b0caeb50a868fb6612","tier digest")
flags=[(x["旧标签"],int(x["口上出现"])) for x in ops.values() if x["归属提案"]=="仅兼容侧" and int(x["口上出现"])>0]
def encoded(obj):
    return json.dumps(obj,sort_keys=True,ensure_ascii=False,separators=(",",":"),allow_nan=False).encode("utf-8")
sources, lines, groups = {}, {}, {}
for x in r:
    path=x["源码路径"]
    if path not in lines:
        p=Path(path)
        require(not p.is_absolute() and ".." not in p.parts and p.is_file() and plain(p),path)
        raw=p.read_bytes()
        sources[path]=sha(raw)
        lines[path]=raw.decode("utf-8-sig").splitlines()
    at=[int(i) for i in x["行号"].split(",")]
    name=x["旧标签"]
    require(all(1<=i<=len(lines[path]) and name in lines[path][i-1] for i in at),path+" "+name)
    key=(x["类型"],x["语义族"],x["归属提案"])
    groups.setdefault(key,[]).append(dict(name=name,source=path,lines=at,sites=int(x["口上出现"])))
require(len(groups)==14 and sum(map(len,groups.values()))==354,"review groups")
review=[]
for (kind,family,side),items in sorted(groups.items()):
    check="核查控制流误剥离及旧系统授权" if side=="仅兼容侧" else "反查宿主越权及嵌套副作用"
    if kind=="op" and family=="调用栈与调试":
        check+="，逐项区分 Call、coreCall、控制归约和兼容边界，见 C02.1"
    review.append(dict(kind=kind,family=family,side=side,check=check,disposition="",items=items))
report=dict(status="STRUCTURE_ONLY",review="PENDING",effective=effective,
            compatBySites=sorted(flags,key=lambda row:(-row[1],row[0])))
template=dict(spec="PA-1",routing_sha256=pins["D1"][2],sources=sources,
              source_tree_sha256=sha(encoded(sources)),script_report_sha256=sha(encoded(report)),
              groups=review,decision="PENDING")
base=Path(os.environ["EVIDENCE_ROOT"])
require(base.is_absolute() and ".." not in base.parts and base.is_dir() and plain(base),"evidence root")
require(not base.is_relative_to(root) and not base.is_relative_to(Path.cwd()),"separate evidence")
folder=base/"S1-K"
folder.mkdir(exist_ok=True)
require(plain(folder) and folder.is_dir(),"S1-K")
dest=folder/"route-review.template.json"
payload=(json.dumps(template,ensure_ascii=False,indent=2)+"\n").encode("utf-8")
try:
    with dest.open("xb") as f:
        f.write(payload)
except FileExistsError:
    require(plain(dest) and dest.is_file() and dest.read_bytes()==payload,"template changed")
import sys
sys.stdout.buffer.write(encoded(report)+b"\n")
```

## C02　核心 IR、路由复核与执行权

### C02.1　S1-K 动工前必须通过两项复核

1. 先执行 C01 脚本。逐行核对 D1 的源码、行号、名称和计数。`G/N01Instructions.cs:2387–3825`、`T/compiler.py:73–157`、`T/terms.py:150–314,1902–2055`、`G/N01Terms.cs:475–506`。全包实用 196/210 操作、47/48 类型、88/96 内建。核心候选和仅兼容侧分别为操作 **82/128**、类型 **26/22**、内建 **36/60**。旧 `Builtin` 容器不得通用转发。仅出现于旧包的稀有标签仍须逐项判断，不靠频次决定去留。D1 有 144 行“允许范围”沿用“六种节点”的历史说明。仅将这条历史数量说明更新为 PA-1 C02.2 / C04.2 的七节点约定。六表原字节、摘要、分层和逐实例证明义务全部保留。
2. 人工逐类核对高危能力与口上控制流。`call` 168,421、`call-method` 3,373、`return-method` 2,152、`continue` 1,040、`local-edge` 1,029、`break` 767 均为静态位置数，不能当作运行热度。按实际选择、重试、公共回调与静默反例裁定。**D1 固定旧标签准入，不决定每个调用点的执行端。** 旧调用指令本身仍仅兼容侧可用。离线按目标和副作用分流，禁止逐条套壳。
   - 静态解析到口上内部核心子过程时，编译为 `Call`。经 C02.2 证明纯的值函数（含符合条件的 `#FUNCTION`）可编译为 `Expr.coreCall`。条件、局部跳转和重试归约到核心控制流。不得要求全量内联，不得因原指令名是 call 而跨桥。
   - 跨宿主、动态名称与旧系统调用归入 `N01Compat`，仅按已授权的目标集合与签名执行。未知或未授权目标阻断。纯核心热路径不创建旧调用帧，校验失败不得回退旧解释器。
3. 反向核查全部核心候选及嵌套值。`delete-save / do-train / gcreate / save / load / init-rand / randomize`、角色重排、底层图形、任意引用写、字符串求值、动态调用栈均无核心执行权。`store` 写当前帧局部槽按 C02.2 走零能力赋值，宿主写只有绑定许可字段才可归约。`if` 的副作用调用必须显式分离，保持短路和求值顺序。跨作用域、权限不明、未知目标阻断。不得用数值 ID 包装任意宿主指令。
4. **只填裁定，不手拼证据。** C01 预填 14 类、354 条定位及口上计数、D1 摘要、按源码相对路径索引的五个文件摘要、其映射摘要与报告摘要。两个对象摘要均取脚本 encoded 的规范 JSON 字节，不含输出末尾 LF。派发方在可信人工审批入口展示模板，复核人只填各组 `disposition` 和总 `decision="APPROVED"`。逐类写明分流理由、实际行为与例外，调用组须覆盖第 2 条六项。发现误分或未决不得签认。无需手工逐项计算摘要。身份和签认依据由派发记录绑定至签认文件的实际 SHA-256，模型、脚本不得代签。
   - 派发方在首处实现写入前提供只读 `EVIDENCE_ROOT/S1-K/route-review.json`。与本次重算模板逐字段比较，仅上述裁定字段可改变。保持分组、条目、顺序、源码和摘要一致，14 个裁定均须有效，总裁定须 APPROVED，双向检查及真实人工签认可核。空白、缺项、仅模板或未签报 `ROUTE_REVIEW_REQUIRED`，误分报 `ROUTE_CLASS_CONFLICT`，源码、行号、哈希或模板结构漂移报 `INPUT_DRIFT`。任一失败即停，禁止改 D1。

### C02.2　七种且仅七种核心节点

拟建 `packages/kojo-core/` 仅依赖类型化端口。宿主组合层 `G/KojoHost/` 引用核心和独立 `G/N01Compat/`，依赖不得反向。C# 核心不可引用 Godot、N01、旧装配器或 ERB 解释器。`T/compiler.py:182–193,239–255` 的作者表面保留低噪 `.story` 与独立 ERB 编辑。作者无需填写类型号、地址、机器索引或来源字段。

**作者入口与 .story**　Mod 和口上在同一独立作者工程中编辑。打开时确认基准、署名、授权、语言及变体，区分只读来源、作者副本、未保存缓冲与预览实例。默认只读，显式批准仅授予独立工程写权。文手可从事件、条件和片段编辑 `.story`，资深作者可直接编辑 ERB 副本，禁止强制换格式。来源转译只生成独立候选，不回写原件。AI 仅能经同一授权服务提出变更，审批遵循 C06。保留动态分支和后续补丁能力，不假定普通包会自动转换 `.kojo` 2.0。

按角色、事件、地图、条件、命令、响应支线或实际回看定位。同名列全候选，以内容代次、原字节 revision、偏移和出处校验。过期重查，未知片段仍可查看并原样保留。可视与源码共用同一文档，仅改能无歧义定位的目标范围。失败显示实际诊断和修复指引，字节验收见 C09.3 的 S3-W。

每个节点有块内 ID、来源和类型化不可变负载。`Ref` 由块号及局部节点号组成，`Expr` 只读当前局部值、已绑定宿主值或经核定的值运算（含 tag 8 纯核心值调用），`Template` 含原样文本与类型化插值。节点内的表达式不能隐藏抽取、外部写入、跨桥重入或等待。字节顺序与标记在 C04。

|标记 / 类型|必需逻辑字段|执行与反例|
|---|---|---|
|1 Say|template, style, outputFlags, next|输出插值、样式、换行或缓冲。等待单独进入 Interact。未选分支不求值，回顾不重放副作用|
|2 Branch|orderedArms[(boolExpr,target)], otherwise|按原顺序只走第一真分支。短路不得读取右侧副作用。SIF 以完整语句为边界，重选跳稳定续点，不重复已付成本|
|3 Pool|drawSite, groups[(groupId,target)]|只对当前有资格的组按原顺序抽一次，组长度不加权。空候选须走已定义静默分支，否则拒编。随机范围或带权变体必须有原行为依据和已批准机制，不得偷换均匀抽取|
|4 Interact|waitId, kind, timing, prompt, deadline, defaultValue, options[(optionId,value,caption,target)], accepted, retry, expired, refresh|等待、选项、整数、文本和计时。身份独立于显示值。重绘不提交选择，超时只被消费一次。原命令不支持时明确拒绝|
|5 Effect|capability, args, destination, next|`capability == 0` 只写本帧局部槽。非零才走获准的类型化能力，受控状态、呈现及随机请求仍由宿主按原时点执行一次。禁止任意 bank、脚本或命令入口|
|6 Return|kind, value, disposition|数字、文本、方法返回、无值分别处理。地文拦截位和正文返回分开。有核心调用者则弹一帧、回填结果并回到调用者续点。根帧才结束本次执行。正常静默是明确结果，异常不能伪造静默。节点自身无后继|
|7 Call|`target:NodeRef, args:List<Expr>, destination:u32, next:NodeRef`|直接调用已链接的核心入口，独立帧传值，可嵌套与合法挂起。只改变核心栈深度，返回后从调用者 next 继续|

**本帧赋值**　`Effect(capability=0)` 必须恰有一个实参，destination 必须是当前帧有效、可写且类型相符的非零局部槽。执行 `locals[destination] = eval(args[0])`，右侧只求值一次并读取写前值。求值失败不改槽，不推进 next。赋值动作本身不查 kind 6、不调用 IAtomicHost、不写宿主寄存器、不跨桥。右侧表达式中的只读绑定仍须独立验权。不得把全局量、借用或持久私有量改称局部槽。

**调用帧**　Call 的 target 必须是 kind 1 中 bit 0 已置的入口，next 是调用者合法续点。两类调用共用以下传参与局部槽规则。按原求值顺序在调用者帧将每个实参求值一次，按签名顺序传值至新帧的局部槽 `1..arity`。槽只属于当次调用，递归不得共用。持久化 `#DIM` 仍走宿主绑定。Call 的调用者保存 next、目的槽和期望返回类型。destination=0 丢弃结果，非零必须为调用者可写且类型相符的槽，Void 只准目的 0。Return 只回填一次，异常不写结果、不跳成功续点。内部返回不得隐式改 RESULT / RESULTS。原语义要求的宿主可观察写回仍走显式获准效果。

**纯核心值函数**　`Expr.tag=8 coreCall` 要求 target 的 bit 0 和 bit 1 同置，返回非 Void。返回值直接交给外层表达式，短路未选支不求值。编译器检查全部可达分支、嵌套表达式、直接与间接被调者，递归环整体验证。仅有 `#FUNCTION` 声明不构成纯性证明。不能证明时禁止发 tag 8。若可保持原时点、短路和副作用顺序，可拆为显式核心 Call 和局部读，否则停报 `SPEC_CONFLICT`。

- 允许本次帧内计算、读写局部槽、Branch、Return 和调用同样经证的纯入口。只允许 `Effect(capability=0)` 赋值。宿主访问限经核准、无副作用的 `kind 6 / mode=1` 只读绑定，含嵌套的 readBinding 与 pureBinding。每次按实际调用时点读，禁止任何跨调用结果缓存、记忆化或把读提前至未选分支。
- 禁止 Say、Interact、Pool、跨桥、动态目标、借用写入和所有非零能力 Effect。禁止 mode 2 局部宿主写、mode 3/4/5/6 状态或服务调用及 mode 7 抽取（含 RAND）。不能借下层函数解禁。
- 原生反例 `K/038 Koishi [こいし]/古明地恋_试制口上v0.053/自作/M_KOJO_K38_514_关系判定.ERB:1–13,17,22–29`。两次调用 `@关系_514(0)`，固定 38 的反発刻印为 0、`CFLAG:38:3100=1`、恋人为真、欲望为 30。由宿主在两次调用间将 `CFLAG:38:清い交際` 从 0 改为 1，期望先 116 后 117，调用者原值 0 不变。另验未选支对绑定读取次数为 0。

**权限边界**　宿主解析 NO 与槽、RESULT / RESULTS、时间、存档、私有量寿命及 RNG。`E/GameData/Variable/VariableToken.cs:1275,1310–1319` 是状态锚点。`G/NativeRandomCheckpoint.cs:8–24` 捕获已有生成器及游标。核心可以保存会话局部值，不能镜像世界。编译时保留可复用的核心子过程和纯值函数，内联只可作为可证等效的局部优化，旧系统场景、引用与不透明控制只在独立兼容块中求值。系统入口校验见 `G/N01Instructions.cs:2534–2551`。出现未登记服务、参数类型或可写范围不明，返回 `CAPABILITY_DENIED`。不得把整册发往兼容侧以绕过一处缺口。

## C03　Core ↔ Compat 混合帧、挂起 ABI 与快照

### C03.1　边界签名

以下为 PA-1 新接口的规范签名。宿主既有 bool 保存入口保留调用约定，由适配层把拒绝原因写入诊断。类型为规范值定义，运行时不得以序列化对象或动态字典替代值传递。

```csharp
public readonly record struct NodeRef(uint Block, uint Node);
public readonly record struct WaitKey(ulong Session, ulong Epoch, ulong Request, ulong Revision);
public readonly record struct Value(byte Kind, long Scalar, string? Text);
public readonly record struct Answer(WaitKey Key, uint OptionId, Value Value, byte Cause);
public readonly record struct StackState(uint CoreDepth, uint CompatDepth, uint BridgeDepth,
    bool ForeignContinuation, bool DynamicOrRef, bool PendingInput, bool AtStableWait);
public readonly record struct CaptureDecision(bool Allowed, string Code);
public readonly record struct Step(byte State, NodeRef Cursor, WaitKey Key, Value Result, string Code);
public readonly record struct ServiceResult(byte State, Value Result, string Code);
public interface IKojoExecution {
    Step Advance(ulong session, NodeRef entry);
    Step Resume(in Answer answer);
}
public interface IAtomicHost {
    ServiceResult Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId);
}
public interface IWaitCaptureGuard {
    CaptureDecision CanCapture(in StackState stack);
}
```

- Value.Kind 为 0 无值、1 Int64、2 文本、3 布尔。文本保留空串，非文本 Text 必为 null，布尔 Scalar 只能为 0 或 1。无值和文本的 Scalar 为 0。Step.State 为 0 运行中、1 等待、2 返回、3 故障。ServiceResult.State 仅含 0 完成、1 拒绝、2 故障，无挂起态。正常 Code 为 `OK`，否则给 C05 的稳定码。未使用的结构字段取零值，真实等待的四元组不得全零。
- Advance 只允许进入已解析入口，运行到等待、返回、故障或已登记调度边界。Resume 只接受当前有效 WaitKey，Cause 取 1 玩家提交、2 原生超时、3 原生取消。OptionId 仅在选项输入非零。按身份与类型校验，重复、旧回调或无权请求报 `INPUT_STALE`，不改值、不抽取。选项非法走原重选，不能伪造有效应答。刷新时钟不调用 Resume。
- IAtomicHost 默认**无等待、无重入**，输入跨度仅在本次调用有效。进入前在同一会话 owner 上 push，计数加一，finally 释放，原调用返回后再 pop。invocationId 会话内唯一，记录正在执行、已提交或失败，重复请求不得重复执行。原子目标意外 WAIT/INPUT 或重入报 `BRIDGE_ATOMIC_VIOLATION`，停止该调用、保留现场，禁止自动重试或假装已经完成。
- 确有原生日常公共 ERB 需要等待或回调的路径保留在**现有兼容调度器**。只能按核准的独立服务身份进入，不能从原子端口返回一个新挂起类型。组合层在服务边界保留进程内宿主控制权与父请求，禁止用第 7 种节点 Call 承载兼容调用。未核准的特殊调用直接升级。不能为了通过快照测试而删掉合法 WAIT 或回调。
- `CoreDepth` 计入同一活动逻辑链的全部核心帧。无帧为 0，根帧为 1，Call 和 coreCall 共用**最大深度 64**。每次实际压帧前检查，进入加一，返回、异常或取消按实际弹出数减回。第 64 层可正常执行，尝试进入第 65 层时不建帧、不执行目标、不写返回槽、不走成功续点，向根传播 `Step.State=3, Code=CORE_STACK_LIMIT` 并记录调用来源和深度。不得截断成默认值、回退旧机、重置计数或用尾调用消除规避上限。验纯递归、两类调用交错和跨块递归的 64/65 边界。
- 纯核心链上 `CompatDepth == 0`、`BridgeDepth == 0`、`ForeignContinuation == false`，核心深度大于 1 本身不构成混合帧。若经旧系统回调进入核心，必须保留真实父链、深度和标志。纯值函数没有等待点。仅 Call 链在 C03.2 其余条件均通过时可以挂起及保存。

### C03.2　硬性拒绝规则

**判定对象是整条活动逻辑调用链，含跨线程投递前保留的父帧。** owner 原子读取会话状态，不可只看当前顶帧或线程局部深度。单纯在宿主取 token、读取 RNG 或向显示端提交文本且没有旧解释器活动帧不算混合帧。真实的桥调用、未完成外层服务或跨引擎回调均保留 mixed 标志至全部退回。进入、异常、取消和正常退出都要配平。不确定深度、未知帧或不一致 epoch 直接拒绝。不得把缺失上下文初始化成“纯核心”。

```text
mixed = BridgeDepth > 0 OR ForeignContinuation OR (CoreDepth > 0 AND CompatDepth > 0)
判定顺序
1  mixed                                              -> false CHECKPOINT_MIXED_STACK
2  计数不可证、帧来源不明或两侧都未识别                -> false CHECKPOINT_UNKNOWN_FRAME
3  DynamicOrRef                                       -> false CHECKPOINT_DYNAMIC_REF
4  PendingInput OR NOT AtStableWait                    -> false CHECKPOINT_NOT_STABLE
5  原生展示、内容版本、来源续点、宿主可捕获性任一未过    -> false CHECKPOINT_UNSUPPORTED
6  仅余可恢复的纯栈且全部旧约束通过                      -> true OK
```

|起始条件与操作|必须观察到的结果|
|---|---|
|core → Call（跨块）→ Call → Interact。调用者槽 1 为 5，子过程槽 1 改为 9，在合法等待点保存后冷读并返回到调用者槽 2|深度 3、兼容与桥深度均 0，允许正常 WaitCheckpoint。保存各核心帧的入口、当前节点或返回续点、局部值、返回目标与类型，以及原有等待、已提交效果及随机状态。恢复按同包校验后只重发当前等待，结果槽 2 为 9、调用者槽 1 仍为 5，前序效果和实参不重跑|
|core → Compat 内部 WAIT 或 INPUT，手动存和自动观察各试一次|两者均拒建 WaitCheckpoint，原因 CHECKPOINT_MIXED_STACK。原子服务违规另报 BRIDGE_ATOMIC_VIOLATION，不让违规服务取得挂起权|
|core → Compat → 公共 ERB → 回调 core，此时顶帧是核心|同样拒绝。重复嵌套、异常退回部分帧、另一线程恢复调度时仍拒绝|
|混合帧已全部退出，纯核心稳定选择或原宿主合法等待|重新判定。合法点保存后续点、局部量、已提交效果、当前选择、选择版本和 RNG。读档重发新 WaitKey，旧按钮失效且不重复提交|
|纯栈但含引用参数、动态私有量、输入已在途、屏幕不可恢复|保留原各项拒绝，不得以“纯栈”绕过宿主保护。状态不变|
|普通游戏档、此前已保存的手动或自动等待档|保存普通档遵循原生合法时机。混合帧拒绝不影响当前会话继续，不修改旧档、previous、滚动槽、成功记录及下一合法等待资格|

**拒绝点**　`G/EmueraThread.NextCheckpoint.cs:186–220,224–249,275–284` 的自动观察、手动保存与共同捕获路径必须同用前置守卫。在去重成功标识、抓屏、序列化、临时文件、轮换和写槽之前检查，提交前再核 epoch。`G/Process.NextCheckpoint.cs:52–100` 同样拦住直接捕获。`G/ProcessState.Next.cs:14–32,50–63`、`G/WaitCheckpointStore.cs:25–32,54–72` 的旧限制不得减少。UI 说明“当前跨引擎调用尚未结束，不能保存等待点。请在返回后的可保存位置重试”。自动观察只记录一次定位诊断，不反复弹框。

**禁止的实现**　不序列化跨 VM 协程、嵌套旧调用帧、闭包、对象指针、临时引用或跨桥恢复句柄。不把桥深度清零后偷存，不假装成功，不把拒存改写成自动新开或回退普通档。恢复必须先在隔离状态校验内容、表版本、作者、Mod 所有者、续点及随机游标，最后由 owner 一次切换。损坏或不兼容拒绝替换原状态。 纯核心等待快照还须逐帧验证入口标志、签名、局部槽布局、下一返回目的和续点。实存帧数必须与 CoreDepth 一致且不超过 64。不可恢复的帧不生成快照，不以裁剪帧数恢复。

## C04　二进制容器 v1

### C04.1　头、目录、块

固定小端，偏移从文件起点 0 起，区间左闭右开。u8/u16/u32/u64 表示无符号定宽整数，i64 为二补码。文本是严格 UTF-8，无 BOM、无隐含 NUL，按字节长解码。禁止自动换行、Unicode 归一化或文化相关排序。结构体无隐式填充。哈希字段为 32 个原始字节。两端均用带溢出检查的无符号加乘，计算范围后才分配。未知版本、标记、非零保留字段一律拒绝。

|结构|偏移及字段，括号内为字节数|
|---|---|
|Header 128 B|0 magic(8) ASCII `ETWKJ001`，8 major u16=1，10 minor u16=0，12 flags u32=0，16 fileBytes u64，24 dirOffset u64=128，32 dirBytes u64，40 sectionCount u32，44 blockCount u32，48 requiredCaps u64，56 dirSha256(32)，88 hostAbiAndTablesSha256(32)，120 reserved(8)=0|
|Section 64 B|0 kind u16，2 flags u16=0，4 count u32，8 offset u64，16 length u64，24 stride u32，28 reserved u32=0，32 sha256(32)。摘要覆盖本区恰好 length 字节|
|Block 64 B|0 id u32，4 kind u16，6 codec u8，7 flags u8=0，8 offset u64，16 stored u32，20 decoded u32，24 depStart u32，28 depCount u32，32 storedSha256(32)。摘要覆盖存储字节，长度检查先于解压|
|Route 32 B|0 domain u32，4 actorNO u32，8 author u32，12 eventClass u32，16 eventKey u32，20 variant u32，24 block u32，28 entry u32。前六项作无符号字典序唯一键。角色槽不写入此键|
|NodeRef 8 B|0 block u32，4 node u32。均为一基。仅可空引用可取 (0,0)，半空非法。引用语义节点，不以指令位置加偏移推算|

**目录唯一布局**　sectionCount=5，dirBytes=320，固定头后紧跟 5 个 Section，kind 按下列顺序各一次。根摘要为这 320 B 的 SHA-256。区段按目录顺序连续存放，随后按 id 递增紧密存放各块，末字节后无尾随数据。零长度区偏移等于下一可用字节。目录项 count×stride 必等于 length。所有 ID 按无符号序，不得复用或同键覆盖。

|kind|stride|记录语义|
|---|---:|---|
|1 BLOCKS|64|blockCount 条 Block。id 连续 1…N，定位用 id−1。不得把旧标签对象或所有正文挂在根目录|
|2 DEPS|4|连续 u32 块号。depStart 为零基记录索引，depCount 为个数。每个切片升序唯一，无自引用。只列当前块解码立即需要的数据，禁止把全部未来分支设为启动依赖|
|3 BOOT|4|按加载顺序的唯一启动块 ID。只含可交互首屏和必要契约。脚本跳转、可选作者、首次访问事件由引用延迟打开|
|4 ROUTE_ROOT|32|每页首条 Route 的前六键，末两字段依次改存页块 ID 和本页 Route 数。叶页不重叠。二分取不大于查询键的最后一页，页内精确匹配，禁止缺作者时改键|
|5 CATALOG|8|按 (catalogKind,page) 排序的 `catalogKind:u16, reserved:u16=0, block:u32`，page 为同类记录的一基次序。1 符号/签名、2 绑定描述、3 来源。冷页按需验证|

实际块种类为 1 核心行为、2 旧系统兼容、3 文本、4 路由叶、5 符号和签名、6 绑定、7 来源。codec=0 原样读，stored=decoded。codec=1 为独立 zlib 封装 DEFLATE 流，无预置字典，完整校验尾部并拒绝多流和尾随字节。实现只能选已批准的本地能力。每块 decoded 在 1…262144 B 内，stored 在 1…262144 B 内，压缩无益就用原样。初始分块以 64–256 KiB 为目标，小末块允许。按显式节点边、组、文本片段和数据页拆超大单元，禁止截字、截事件、强加等待或额外抽取。超界报 `PACK_BOUNDS`。

### C04.2　记录编码

1. Route 叶直接为 count×32 B，页首键须与根一致，末键小于下一根键。核心、兼容、文本及目录数据块采用 `recordCount:u32 + offsets[recordCount+1]:u32 + records`。offsets 相对 records 起点，首项 0，严格递增，末项等于 records 长度。记录 ID 为一基序号。跨块通过 NodeRef 或数据引用 `(block:u32,record:u32)` 定位，必须核对块类型。文本记录直接为非空 UTF-8，空文本用空引用表示。展示空串与不存在的值由外层类型区分。
2. 符号 ID 按类型及 UTF-8 原字节排序分配，0 只用于公共或无值位置。kind 5 记录为 `id:u32, role:u8, byteLength:u32, name:bytes`，role 1 域、2 作者、3 事件类、4 事件键、5 变体、6 绑定名、7 来源路径、8 接口签名、9 格式、10 旧系统字段。actorNO 取原生 NO，公共目标用 0xFFFFFFFF。签名用 ASCII `(T1,T2)->T`，无参 `()->T`，T 只可 Void、I64、Text、Bool，Void 只用于返回。运行端按 ID 与已核定表匹配，禁止按名字反射执行。
3. kind 6 记录为 `id:u32, nameId:u32, signatureId:u32, mode:u8, scope:u8, permission:u16, owner:u32, limit:i64`。mode 1 纯读、2 宿主侧局部写（不得承载核心局部赋值）、3 受控状态、4 原子服务、5 兼容调度边界、6 呈现、7 宿主随机。scope 1 会话、2 当前人物槽、3 绑定角色身份、4 公共、5 既有 Mod 所有者。permission 位 0 读、1 写、2 调用，其他位为零。owner 为核准域内 ID，0 表示宿主公共归属。limit 为接口声明长度或容量上限，0 表示标量。绑定 ID 从 1 起，0 不入表。宿主静态许可表逐项校验，包不得扩权。
4. kind 7 每条来源为 `pathId:u32, sourceSha256:32B, first:u32, last:u32, occurrence:u32, byteStart:u64, byteEnd:u64`，行段一基闭区间，源字节半开区间。拆合时使用有序来源引用列表。每个行为和旧服务入口至少一项来源，生成的公共块保留真实上游，禁止捏造原稿行号。
5. kind 1 每条记录按顺序写 `tag:u8, flags:u8, sourceCount:u16, sources:DataRef[sourceCount]`，紧接可选入口描述，再接下表节点负载。整数沿用 C04.1 小端，无填充。`List<T>` 为 `count:u32` 后跟 count 个 T。`Template` 为 List<Segment>，Segment 1 为 u8=1 加文本引用，2 为 u8=2 加 Expr 及格式符号 u32（0 为原值），3 为 u8=3 加样式绑定 u32。空模板为 0 项。所有可变项须在本记录边界内完全消费。
   - `flags=0x00` 普通节点，无描述。bit 0 标识 Call 合法入口，bit 1 标识 coreCall 合法入口且必须同时置 bit 0。过程互调时 `0x01` 仅可由 Call 调用，`0x03` 两者均可。已有根入口仍由核准路由启动，入口位不授予路由权限。`0x02` 或 bit 2…7 任一非零均为非法。标志标在被调目标上，与调用点自身 tag 无关。kind 2 的 flags 仍须为 0，无入口描述。
   - bit 0 置位时，在记录相对偏移 `4 + 8 × sourceCount` 写 `signatureId:u32, localCount:u32, localTypes:u8[localCount]`，共 `8 + localCount` B。signatureId 非零，必须解析至 kind 5 的 role 8。arity 由签名导出，localCount 包含入参且 ≥ arity。表索引 i−1 对应槽 i，类型码 1 I64、2 Text、3 Bool，禁 Void。前 arity 项逐一与形参同型。余槽起始为对应零值、空串或 false，原生另有初始化时由入口显式执行局部赋值。所有局部读写限 `1..localCount`，0 仅作允许丢弃结果的目的哨兵。需要局部帧的根过程也必须携带描述。不得为持久量分槽。
   - 加载校验须按调用者的局部表和表达式签名逐参推导类型。拒绝非 kind 1 目标、非入口、缺必需位或有非法位、签名无效、描述截断、形参与槽表不符、实参数量或类型不符、返回类型与签名或目的槽不符、bit 1 入口返回 Void，以及纯入口存在 C02.2 禁止的可达操作。**上述任一项均以 `PACK_DECODE` 拒载**，不等分支命中后才报错。整包导入逐边核对，按需装载在发布对应可执行块前验目标与描述，按已校验的同包身份复用校验结果。环路按入口去重，不为冷开全量解码。禁止靠标志位自证纯度。
   - 字节反例用签名 ID 9 指向 `(I64,Text)->I64`。入口 `flags=03` 时描述 `09 00 00 00 03 00 00 00 01 02 03` 表示两参和一个 Bool 局部槽。传 `(7,"A")` 可验两种调用。分别改为 `flags=00` 并移除描述、`02`、`01` 被 coreCall 指向、缺第二参、调换两参、局部表第 2 字节改成 01 或函数内藏 RAND，重算合法包摘要后逐例须 `PACK_DECODE`，效果提交数为 0。
6. Expr 为前缀树，标签 u8。0 无值，1 接 i64，2 接文本引用，3 接 u8 布尔 0/1，4 接 `readBinding:u32 + List<Expr>`，5 接 `local:u32`，6 接 `operator:u8 + List<Expr>`，7 接 `pureBinding:u32 + List<Expr>`，**8 coreCall 接 `target:NodeRef + List<Expr>`**。tag 8 没有 destination 和 next，返回值在当前表达式中消费。按 C02.2 验证目标与传递纯性。操作号只属于 Expr.tag=6，与节点 tag、表达式 tag 分属三个编号空间。
7. operator 固定为 1…23。原 1…16 依次为整数加、减、乘、除、余、等、不等、小于、小于等于、大于、大于等于、短路与、短路或、非、负号、条件选择。14、15、20 一元，16 三元，其余二元。只求实取分支，保留原类型、溢出、错误及副作用时序。不能证明宿主语义时不得自定求值顺序。读和纯函数仅准已核定签名。按记录边界用显式栈解码，表达式记录内部截断、未知编号、元数或类型错误均以 `PACK_DECODE` 拒载，不得截参、转型凑数或转 Eval。
   - operator 6 (`==`) 与 7 (`!=`) 支持 `I64 × I64 -> Bool`、`Text × Text -> Bool`、`Bool × Bool -> Bool`。Text 按 UTF-8 原字节严格判等，不做文化区、大小写或 Unicode 归一化。禁止跨类型隐式比较。
   - operator 16 (`?:`) 为同型多态 `(Bool, T, T) -> T`，T 仅可为 I64、Text 或 Bool。两分支必须同型，仅求值被选分支，直接承接口上内联三元文本与值选择。

|operator|输入 → 返回|64 位二补码或文本语义|
|---|---|---|
|17、18、19|I64 × I64 → I64|依次按位与 `&`、按位或 &#124;、按位异或 `^`。两侧均求值，与逻辑短路及 `^^` 分开|
|20|I64 → I64|按位非 `~`，翻转全部 64 位，`~0 = −1`|
|21|I64 × I64 → I64|左移 `<<`，低位补零、丢弃高位溢出，按低 64 位解释回有符号数|
|22|I64 × I64 → I64|算术右移 `>>`，高位复制符号位|
|23|Text × Text → Text|按左右顺序显式串接，保留空串、换行和原字符。禁止隐式数转文、把 Void 当空串、按文化区格式化或复用整数加法 1|

21、22 的实际移位数为 `n = count & 63`，包括负数及超大 I64 计数。0、64 均移 0 位，65 移 1 位，−1 移 63 位。验 `1 << 63 = −9223372036854775808`、`1 << 64 = 1`、`1 << 65 = 2`、`−2 >> 1 = −1`、`−8 >> −1 = −1`。23 对 `"1" + "2"` 返回 `"12"`，1 对整数 1、2 返回 3，混合实参拒绝。原生锚点 `E/GameData/Expression/OperatorMethod.cs:276–287,665–731,778–789`、`G/N01Terms.cs:465–467,1193`。

|tag|负载顺序与判别|
|---|---|
|1|`Template, style:u32, outputFlags:u8, next:NodeRef`。位 0 换行、1 入缓冲、2 提交缓冲，其余位零。style 0 继承，其他为已绑定样式|
|2|`List<(Expr,NodeRef)>, otherwise:NodeRef`。有序布尔守卫，otherwise 必填|
|3|`drawSite:u32, List<(groupId:u32,NodeRef)>`。非空组序列，组号唯一，所选目标可在另一块|
|4|`waitId:u32, kind:u8, timing:u8, Template, deadline:Expr, defaultValue:Expr, List<(optionId:u32,value:Expr,Template,NodeRef)>, accepted:NodeRef, retry:NodeRef, expired:NodeRef, refresh:NodeRef`。kind 1 确认、2 选项、3 整数、4 文本。timing 0 无、1 真到期、2 仅刷新、3 双时钟。deadline 是以毫秒计的非负时长或无值。双时钟以 deadline 表真到期，刷新频率由已绑定渲染时钟提供。适用分支必须存在，不适用分支才可为空。原选择身份不能由返回整数替代|
|5|`capability:u32, args:List<Expr>, destination:u32, next:NodeRef`。capability=0 为 C02.2 的单参局部赋值，destination 不能为 0。非零能力按绑定检查，目的 0 丢弃结果，持久写只能经许可服务|
|6|`kind:u8, value:Expr, disposition:u8`。kind 0 无值、1 数字、2 文本、3 方法值。disposition 0…3 为原地文屏蔽位，255 表示不适用，不得由返回值推断|
|7|`target:NodeRef, args:List<Expr>, destination:u32, next:NodeRef`。Call 仅允许核心静态入口。按 C02.2 压帧，按 C03 恢复。目标和续点都不得为空，禁止用动态名称、宿主绑定或字节偏移替代|

**kind 2 只给 N01Compat。** 记录前缀与 kind 1 同形，tag 固定 1 表示系统区段，随后 `binding:u32, List<LegacyItem>`。每项为 `opId:u16, source:DataRef, payload:LegacyValue`。ID 采用 D1 对应类型内按原行序从 1 编号，核心候选的旧编码不能因此取得桥执行资格。仅经 C02 明确审过的旧系统区段可承载该段内部不可拆的操作，旧系统内部所需值与控制不得反向暴露到核心。LegacyValue 的 u8 标签 0 空、1 i64、2 文本引用、3 布尔 u8、4 值列表、5 类型记录 `typeId:u16 + List<(fieldId:u32,LegacyValue)>`、6 已绑定目标 u32。fieldId 为签名表核准的 role 10 字段符号，按 ID 递增，字段集合与类型必须精确匹配。仅在兼容层按绑定解释，不接受 JSON 文档、原始代码串、任意文本字段分派或未声明目标。内容表达不了就报 `SPEC_CONFLICT`，不能扩展 wire 后仍称 v1。

### C04.3　摘要、加载、失败退出

- requiredCaps 位 0…5 依次为核心、兼容、按块压缩、计时交互、受控状态、来源索引，其他位为零。位 0 和 5 必须存在，内容使用的其余能力必须声明。hostAbiAndTablesSha256 覆盖按相对 UTF-8 路径字节排序的 ABI 描述、路由冻结指纹、受信宿主能力表与 CSV 清单。每项输入 `pathLen:u32 + pathBytes + sha256:32B`。主机按自己的可信清单重算。不得把调用者随包提交的许可表当权威。
- 离线写入同卷暂存，完整校验后原子发布。固定回执字段 `format="ETWKJ001", fileBytes, packageSha256, headerSha256, dirSha256, hostAbiAndTablesSha256, sourceManifestSha256, contentRevision`。包身份为实际全文件字节摘要。首次导入须验证整包及来源，保存受信回执与不可变版本。开发与运行入口只读同一候选。拒绝另附无信任来源的自报哈希。
- 冷开打开稳定只读句柄，核文件身份、回执、头及目录，核每个访问区、启动块、绑定、版本和能力。页与块必须按父摘要先验存储字节，再限长解码及验引用。换包、文件替换、损坏、错版、歧义或依赖失效均在受影响代码或效果执行前显式拒绝。禁止静默回旧包，不能让尚未校验的分支预写状态。错误至少报包、块、事件、原行、阶段与稳定错误码。
- 按目录和 (域、NO、作者、事件类、键、变体) 二分。大路由分页，启动不读取未访问作者正文。活跃帧、等待与引用租约在用时不可逐出。空闲代码与可重建数据可淘汰，持久值不能随之重置。不得每次启动生成全包副本、预读全部正文或建立全量旧指令对象。关键路径的校验成本计入 C08。
- 旧路径 `T/kojo_parts.py:71–200`、`T/launch.py:96–108,335–349,387–424`、`tools/run_player.py:228–235,273–280`、`tools/run_mounted_trial.py:163–185`、`G/N01Loader.cs:911–1003,1219–1335`。仅供离线导入与实测对照。截断、重复键、越界、摘要错、必需能力未知、冷块损坏、缺文件、损坏回执均独立验拒。合法小包不能替代全量。

## C05　统一诊断与反假绿灯

### C05.1　诊断 ABI

S0-V 提供 `validate_candidate(project, relative_path, after_bytes, expected_revision, mode) -> DiagnosticReport`。S0-D 提供 `report_failure(source, stage, cause, via) -> Diagnostic`。S0-R 提供 `summarize(contract, diagnostics, ledgers, selectors, traces, performance) -> GateReport`。均为新契约，具体文件由卡白名单指定。保存检查本次编辑后的字节与实际依赖。GUI、CLI、MCP、构建共享诊断结果，revision 是被检缓冲的真实摘要。不得把可变客户端字段当作检查结果。

**S0-R 还须交付只读 `tools/gate_helper.py`**，固定子命令 `render --task ID` 和 `verify --receipt PATH`。依 00 §5、01 §5 从冻结文档取 DAG、任务路径、模板和 Schema，计算 01、02、卡与前置回执实际摘要。不得维护第二份可漂移的任务表。输出和退出码以 00 §5 为准。正例核对真实已签输入及两种 checks 表示。反例分别改卡一字节、删前置、伪造报告摘要、传空 stderr 以外的非文件字符串、让聚合报告缺负例，均不得输出通过或放行派发。脚本不写盘、不执行报告内命令、不发审批，工具通过不等于人类审核或产品通过。

**DiagnosticReport JSON Schema · 2020-12**

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "title": "PA-1 DiagnosticReport",
  "type": "object",
  "additionalProperties": false,
  "required": ["spec","revision","syntax_validation","status","writes","diagnostics"],
  "properties": {
    "spec": {"const":"PA-1"},
    "revision": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "syntax_validation": {"enum":["passed","failed","indeterminate","unavailable"]},
    "status": {"enum":["ok","blocked","draft-with-errors","needs-review"]},
    "writes": {"type":"boolean"},
    "diagnostics": {"type":"array","items":{"$ref":"#/$defs/diagnostic"},"minItems":0}
  },
  "$defs": {
    "code": {
      "enum": [
        "expression-symbol",
        "expression-index",
        "unresolved-call",
        "unsupported-transfer",
        "unclosed-if",
        "symbol",
        "branch-shadowed",
        "button-unhandled",
        "dynamic-unproven",
        "DIAGNOSTICS_UNAVAILABLE",
        "REQUIRED_DEPENDENCY",
        "PROJECTION_FAILED",
        "INPUT_DRIFT",
        "DEP_MISSING",
        "SLOT_LOSS",
        "SLOT_CHANGED",
        "SLOT_UNPROVEN",
        "APPROVAL_REQUIRED",
        "APPROVAL_SCOPE",
        "APPROVAL_STALE",
        "APPROVAL_REPLAY",
        "APPROVAL_EXPIRED",
        "AUTH_MISSING",
        "WRITE_CONFLICT",
        "PATH_DENIED",
        "ENCODING_UNREPRESENTABLE",
        "IO_FAILURE",
        "LEDGER_OPEN",
        "AUTHOR_BODY_MISSING",
        "ROUTE_REVIEW_REQUIRED",
        "ROUTE_CLASS_CONFLICT",
        "CAPABILITY_DENIED",
        "CORE_STACK_LIMIT",
        "BRIDGE_ATOMIC_VIOLATION",
        "INPUT_STALE",
        "CHECKPOINT_MIXED_STACK",
        "CHECKPOINT_UNKNOWN_FRAME",
        "CHECKPOINT_DYNAMIC_REF",
        "CHECKPOINT_NOT_STABLE",
        "CHECKPOINT_UNSUPPORTED",
        "PACK_VERSION",
        "PACK_BOUNDS",
        "PACK_DIGEST",
        "PACK_CAPABILITY",
        "PACK_ROUTE",
        "PACK_MISSING",
        "PACK_DECODE",
        "MEASURE_INVALID",
        "SPEC_CONFLICT",
        "SEMANTICS_UNKNOWN"
      ]
    },
    "origin": {
      "type": "object",
      "additionalProperties": false,
      "required": ["path","first","last","actor","author","event"],
      "properties": {
        "path": {"type":"string","pattern":"^(?![A-Za-z]:|/)(?!.*(?:^|/)\\.{1,2}(?:/|$))[^\\\\\\r\\n]+$"},
        "first": {"type":"integer","minimum":1},
        "last": {"type":"integer","minimum":1},
        "actor": {"anyOf":[{"type":"integer","minimum":0},{"type":"null"}]},
        "author": {"anyOf":[{"type":"string","minLength":1},{"type":"null"}]},
        "event": {"anyOf":[{"type":"string","minLength":1},{"type":"null"}]}
      }
    },
    "diagnostic": {
      "type": "object",
      "additionalProperties": false,
      "required": ["code","severity","stage","source","related","via","cause","message","hint"],
      "properties": {
        "code": {"$ref":"#/$defs/code"},
        "severity": {"enum":["error","warning"]},
        "stage": {"enum":["save","inspect","compile","bind","apply","export","build","load","run","checkpoint","audit"]},
        "source": {"$ref":"#/$defs/origin"},
        "related": {"type":"array","items":{"$ref":"#/$defs/origin"},"minItems":0},
        "via": {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["source","code","dependency"],
            "properties": {"source":{"$ref":"#/$defs/origin"},"code":{"$ref":"#/$defs/code"},"dependency":{"type":"string","minLength":1}}
          },
          "minItems": 0
        },
        "cause": {"type":"string","minLength":1},
        "message": {"type":"string","minLength":1},
        "hint": {"type":"string","minLength":1}
      }
    }
  },
  "allOf": [
    {"if":{"properties":{"status":{"const":"blocked"}}},"then":{"properties":{"writes":{"const":false},"diagnostics":{"minItems":1}}}},
    {
      "if": {"properties":{"status":{"const":"ok"}}},
      "then": {"properties":{"syntax_validation":{"const":"passed"},"diagnostics":{"items":{"properties":{"severity":{"const":"warning"}}}}}}
    },
    {"if":{"properties":{"status":{"const":"draft-with-errors"}}},"then":{"properties":{"syntax_validation":{"const":"failed"},"diagnostics":{"minItems":1}}}},
    {"if":{"properties":{"syntax_validation":{"const":"unavailable"}}},"then":{"properties":{"status":{"const":"blocked"},"writes":{"const":false}}}},
    {
      "if": {"properties":{"syntax_validation":{"const":"failed"}}},
      "then": {"properties":{"status":{"enum":["blocked","draft-with-errors"]},"diagnostics":{"contains":{"properties":{"severity":{"const":"error"}}}}}}
    }
  ]
}
```

- 行号一基且 first ≤ last。source 指首个失败位置，related 给出前支、输入或同一错误的其他位置。via 按入口到最近依赖的顺序排列，末项指首次失败依赖，保留异常类型和去敏详情。无依赖时为空数组。文件或包整体错误用真实清单或载入器的位置，禁止伪造原稿行号。运行期额外的包摘要、块 ID、偏移和阶段写入同次原始日志并与诊断关联。
- `passed` 仅说明语法与语义检查通过。确定错误必有 error，返回 failed，构建 blocked。已经合法保存的普通自由草稿可为 draft-with-errors，明确显示错误并禁止发布。忠实迁移对确定错误拒写。不确定的动态目标标 indeterminate / needs-review，不误作确定错误，也不算已证通过。检查基础不可用报 DIAGNOSTICS_UNAVAILABLE。多错误依次按路径 UTF-8 字节、首行、末行、code 排序，不能去掉同因的其他入口。
- 忠实迁移的语法可以 passed 且守恒 blocked，writes=false。写出成功后仍须复读并回报实际 writes。禁止保存后返回 not-performed。原有公共返回外壳保留，新增报告用 `validation` 字段，旧 `syntax_validation` 若存在必须与内层一致。新增报告没有 permission 语义。 C06.2 发布后出现不确定写入时返回 error，诊断为 needs-review 并带 WRITE_CONFLICT 或 IO_FAILURE，禁止返回成功。writes 按已核实的发布事实报告，无法证实成功时填 false 并在 cause 明示 write_uncertain，不能据此断言磁盘未变。冻结期间后续请求一律 blocked、writes=false。
- `T/kojo22_h.py:179–188` 第 182–183 行异常不能再丢弃。首个 Invalid / Unsupported 标 PROJECTION_FAILED，必调缺失标 REQUIRED_DEPENDENCY 或原 unresolved-call。合法 TRY、未选作者、原生静默、未证触发分开。两父同因保留两条 via，异常采集不能把失败项换成空成功。
- GateReport 必填 `contract_ok, diagnostics_ok, files_accounted, events_accounted, selectable_body_holes, unsigned_gaps, missing_segments, tier2_open, behavior, performance_a, performance_b, complete, phase_a, reasons`。前四项和 complete 为布尔值，中间四个缺口字段为非负整数，四个结果字段取 PASS / FAIL / UNVERIFIED，reasons 为诊断码数组。无数据不得填 0 冒充查清。缺计数时拒绝产生成功汇总，输出 LEDGER_OPEN 并列缺失字段。`complete=true` 需所有声明范围含 Tier 2 实际完成。phase_a 按 C07、C08 和 C10 单独判断。未签缺口、真实丢编、缺正文、确定错误均显式红，机器和人可见状态相同。
- 重放 `B/rev23-汇总.json:2–38` 的 `contract_ok=true, complete=false, base=31215, added=80, coverage=31295, total=31418, skips=123` 只能得到未完成。允许只读检查或隔离诊断包作为证据，不得覆盖有效包、发布或报产品通过。

### C05.2　固定十例与误报控制

自造 `demo.story`，UTF-8 LF。每例内容为 `场景 SYSTEM_TITLE\n` 加下列 body 再加 `\n返回 0\n`。除 erased 外初始 body 为 `说 plain`，用自由创作工程隔离测试诊断。erased 在忠实迁移工程初始 body 为 `说 A\n说 B`，不批准删除。旧脚本 `phase35/editor_probe.py:48–72`。以下 JSON 可直接作为夹具数据。

```json
{
  "good": "说 A",
  "unknown": "若式 FLGA:1 == 1\n说 A\n结束",
  "talent": "若式 TALENT:TARGET:NotARealTalent == 1\n说 A\n结束",
  "shadow": "若式 FLAG:1 >= 1\n说 A\n另若式 FLAG:1 >= 2\n说 B\n结束",
  "missing": "按钮 \"[1] A\", 1\n输入整数\n选择 RESULT\n取值 1\n调用 NOWHERE\n结束选择",
  "forward": "按钮 \"[1] A\", 1\n输入整数\n选择 RESULT\n取值 1\n前跳 999\n结束选择",
  "unhandled": "按钮 \"[1] A\", 1\n输入整数\n选择 RESULT\n取值 2\n说 B\n结束选择",
  "syntax": "若式 FLAG:1 == 0\n说 A",
  "badwrite": "赋值 CHARANUM = 7\n说 A",
  "erased": "说 A"
}
```

|case|预期与精确位置|
|---|---|
|good|无错误，保存、检查、服务端构建、真实 CLI 落盘并复读通过|
|unknown / talent|第 2 行分别 expression-symbol、expression-index。另用词表中有效同域索引应通过|
|shadow|第 4 行 branch-shadowed，关联第 2 行。对无副作用同一变量和固定下标求前支区间并集，剩余为空才拒。部分重叠可达支不得拒|
|missing / forward|第 6 行分别 unresolved-call、unsupported-transfer。合法可选 TRY 不误报|
|unhandled|第 2 行 button-unhandled，关联 3–5 行。同一输入结果的值 1 无 CASE、默认或实际重试。完整默认分支应过。动态改写、异次输入不能强判|
|syntax / badwrite|第 2 行分别 unclosed-if、symbol，明确 IF 起点和只读写入对象|
|erased|原第 3 行 SLOT_LOSS。保存前拒、绕开保存直接构建仍拒。原稿、候选、旧包均不变。另获准确范围的一次批准后允许该差异|

旧基线为 10/10 保存未校验、构建拦 6 生成 4，后四份 CLI 实际均曾遇到 WinError 5。新门禁要求 1 个正常、8 个确定错误、1 个未经批准的删行，外加合法兜底、并发、撤销和旁路控制。磁盘失败不得计为语义拦截。只能在有权限的独立临时副本验证，不得改原件或注入路径补丁。

## C06　服务端文本守恒与单次审批

### C06.1　S0-M 硬边界

S0-M 只实现服务端核验、审批核销和必要的最小交互。**CLI 人工审批流或最简文本 diff 确认框任选其一即可**。禁止在 Stage 0 建可视化合并器、多页审批台、图形工作流、账号系统或联网服务。审批只能由可信人工入口触发，MCP、模型和待改文档不能签发或批准自己的变更。

|写入路径|最终写入前必须判定|
|---|---|
|create_document、import_document、apply|核真实来源与当前稿，禁止另起文件名、覆盖导入、换模式或伪造 proposal_id 绕过|
|restore、recover|只允许未核材料进入隔离救援副本。重新写入忠实工程前重验差异，旧批准不能跨版本用|
|create_resource|限制为授权资源类型和目录，拒绝覆盖稿件、符号链接逃逸和内容类型伪装。复核稿件清单未变|
|export、export_mod、build_candidate、build_rule_profile|重算全部实际输入和输出身份。复验已消费许可对应的不可变变更记录，不得重用令牌授权第二次修改。检测任何未授权新增差异，禁止以改发布格式规避|
|CLI、直接服务、编辑器保存|`tools/authoring/__main__.py:12–57,61–68` 存在直达 Workspace 分派，`A/editor_mcp.py:166–223` 部分构建直调翻译层。`A/editor_service.py:71–88,137–182,216–318`、`A/editor_translation.py:131–156,170–192,283–301`、`T/pack.py:244–321,331–359` 均在真实写出边界接同一判定。校验失败不得先写后删|

**固定入口**　新内部服务 `plan_change(project, operation, target, candidate_bytes, expected_revision) -> DiffPlan`、`approve_change(plan_id, review_ref) -> ApprovalRecord`、`commit_change(plan_id, expected_revision) -> DiagnosticReport`。plan_id 只用于定位服务端不可变提案。批准凭据在服务端保存和核销，不把原始令牌交模型。保留原 proposal_id 的一致性校验，不能当授权。CLI 选择路径时的目标命令为 `python -B -X utf8 -m tools.authoring --workspace ROOT --allow-write --approve-plan PLAN_ID`，只在用户可信终端显示固定 diff、目标和前后摘要，明确确认后才核发并绑定本计划。未选择 CLI 时不引入该参数。执行 Agent 不得代用户确认真实差异。

**DiffPlan 规范**　包含 `plan_id, project, operation, target, source_manifest_sha256, before_sha256, after_sha256, diff_sha256, slots, validation`。来源由受信任务登记决定，不能由调用方指定自由稿或删除标识解除。对原件、当前版本、待写版本做三方核对，防止分步小改绕过原件。槽位身份由来源摘要、作者、角色、事件、分支、随机组、输出次序及槽类型组成。比较原文本字节、插值、顺序、重数、换行、颜色与等待。拆分、合并或间接输出必须可回查。空白、相同字数、相同总槽数或默认作者不能充抵删除。

- 规范 JSON 统一为 `json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(",",":"), allow_nan=False).encode("utf-8")` 的字节，无 BOM、无尾换行、无重复键，只用对象、数组、字符串、整数和 null。禁止去空格、改行尾、改编码或 Unicode 归一化。槽 ID 取上述八字段按列出顺序组成的字符串数组的规范 JSON SHA-256，数字标识为无前导零十进制。可缺项用空串，缺身份不能作通配。作者和角色核实际来源。
- 单文件 before / after 取实际原字节 SHA-256。多文件按规范相对路径的 UTF-8 字节升序，对 `[[path,sha256],…]` 取规范 JSON SHA-256，禁止路径重复。新建前态取 ASCII `ABSENT` 的 SHA-256，提交时另验确实不存在。差异不能依赖 GUI 渲染。
- 差异清单是数组，每项 `{"kind":K,"old":O,"new":N}`，K 为 add / delete / replace / move / split / merge。每侧为 `{"path":P,"start":I,"end":J,"slot":S,"bytes":B}`，P 为规范相对路径，I、J 为从 0 开始的原字节半开区间，S 为槽 ID，B 为对应原字节的标准 Base64（保留填充，无换行）。仅 add 的 old、delete 的 new 为 null。槽位置换或重排也须入列，拆合逐边保留重数。按旧路径 UTF-8 字节、旧 start、新路径 UTF-8 字节、新 start 升序，缺侧用空路径和 −1，同键按整项规范 JSON 字节排序。
- `diff_sha256 = SHA256(规范 JSON(排序后的完整差异数组))`。空数组 `[]` 的摘要为 `4f53cda18c2baa0c0354bb5f9a3ecbe5ed12ab4d8e11ba873c2f11161202b945`。slots 为两侧所有受影响槽 ID 的去重升序集合。无法证明映射报 SLOT_UNPROVEN。来源不明或无法重现确切审阅内容必须停工。
- 未获准删行报 SLOT_LOSS，改写、重排、跨支、重复填补报 SLOT_CHANGED。已知差异需人工批准，拒绝原因同时注明 APPROVAL_REQUIRED。必要语义检查与路径限制不能靠令牌豁免。非迁移的普通自由创作保留自主编辑能力，不对无差异操作强制发令牌。

### C06.2　ApprovalRecord JSON Schema · 2020-12

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "title": "PA-1 ApprovalRecord",
  "type": "object",
  "additionalProperties": false,
  "required": [
    "spec",
    "approval_id",
    "token_sha256",
    "project",
    "policy",
    "source_manifest_sha256",
    "operation",
    "target",
    "before_sha256",
    "after_sha256",
    "diff_sha256",
    "slots",
    "reviewer",
    "review_ref",
    "expires_utc",
    "state",
    "consumed_utc"
  ],
  "properties": {
    "spec": {"const":"PA-1"},
    "approval_id": {"type":"string","minLength":1},
    "token_sha256": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "project": {"type":"string","minLength":1},
    "policy": {"const":"faithful"},
    "source_manifest_sha256": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "operation": {"enum":["create_resource","export_mod","create_document","apply","restore","recover","export","build_candidate","import_document","build_rule_profile"]},
    "target": {"type":"string","pattern":"^(?![A-Za-z]:|/)(?!.*(?:^|/)\\.{1,2}(?:/|$))[^\\\\\\r\\n]+$"},
    "before_sha256": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "after_sha256": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "diff_sha256": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "slots": {"type":"array","items":{"type":"string","pattern":"^[a-f0-9]{64}$"},"minItems":1,"uniqueItems":true},
    "reviewer": {"type":"string","minLength":1},
    "review_ref": {"type":"string","pattern":"^[a-f0-9]{64}$"},
    "expires_utc": {"type":"string","format":"date-time","pattern":"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\\.[0-9]+)?Z$"},
    "state": {"enum":["ISSUED","CONSUMED","VOID"]},
    "consumed_utc": {"anyOf":[{"type":"string","format":"date-time","pattern":"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\\.[0-9]+)?Z$"},{"type":"null"}]}
  },
  "allOf": [
    {
      "if": {"properties":{"state":{"const":"CONSUMED"}}},
      "then": {"properties":{"consumed_utc":{"type":"string"}}},
      "else": {"properties":{"consumed_utc":{"type":"null"}}}
    }
  ]
}
```

**本地单写者与三态核销**　可信服务持有审批记录和不可预测的令牌，日志仅记摘要。仅允许 `ISSUED → CONSUMED` 或 `ISSUED → VOID`，两个终态永久不可重用。时间用 RFC 3339 UTC 的 Z 格式，启用 date-time 校验。人工审批须给有限过期时间及不可变签认证据的摘要 review_ref。只有 CONSUMED 有非空 consumed_utc，须早于 expires_utc。无批准不得写入受保护差异。

1. 所有十个 MCP 写工具、CLI、编辑器及直调在同一服务端入口使用本地单写者文件锁。同项目使用同一把跨进程 OS 排他锁，锁文件身份固定，不由调用方挑选。参考 `A/file_lock.py:1–4,16–46`、`A/workspace.py:67–110,116–145`。从检查冻结标记到复读核销结果全程持锁。已有冻结标记或受影响输入被冻结，立即拒绝自动修改、导出或构建，报 `WRITE_CONFLICT`，不得换入口重试。
2. 锁内重读真实原件、当前稿、候选、策略、审批人及记录，重算三方守恒和 C06.1 摘要。逐项核 `project, policy, source_manifest_sha256, operation, target, before_sha256, after_sha256, diff_sha256, slots`，同时核 approval_id、token_sha256、review_ref 及有效期。缺授权 APPROVAL_REQUIRED，越范围 APPROVAL_SCOPE，修订变化 APPROVAL_STALE，过期 APPROVAL_EXPIRED，终态重放 APPROVAL_REPLAY。未认证请求不得改他人的审批记录。只对服务端已识别的本次 ISSUED 许可执行下列核销。
3. 同卷临时文件写全、刷盘、复读候选，替换前复核版本和有效期。以原子替换发布单一目标，多成员产物先组装完整目录或包，再按现有发布边界一次发布。禁止逐文件暴露半成品。锁内复验 after，立即用同卷暂存原子替换审批记录为 CONSUMED，复读两者成功后才返回成功。两个文件各自原子替换，共享同一把锁，不能宣称它们同时原子落盘。已消费的不可变历史仅供后续导出复验，不能再授权差异。
4. **确定未发布**　审批校验失败、暂存失败或替换前中止，且确认目标仍匹配 before 时，保留旧稿，必要时仅在确认未发布且无外改时恢复并复验旧稿。将该许可置 VOID，consumed_utc 为 null，返回原失败码。不得覆盖外部版本。提交前发现外改拒绝本次写入并作废许可。发布结果不可证或重启时发现遗留许可且目标漂移按下一条冻结。
5. **不确定写入**　替换后核销落盘或复读失败、替换抛错且结果不可证、重启发现遗留未核销许可的目标已变化（包括恰等于 after 或两者皆非），必须在锁内冻结目标。沿用 `A/recovery.py:51–90` 的 write_uncertain 证据。持久化轻量标记 `{project,target,approval_id,observed_sha256,reason}`，无法读回时 observed_sha256 为 null。原令牌永久失效，未核销记录强制置 VOID。若落盘后复读失败且人工查明记录已为 CONSUMED，则保持该不可重用终态，禁止逆转。外改或摘要冲突报 `WRITE_CONFLICT`，落盘或读回故障报 `IO_FAILURE`。禁止自动覆盖、补核销、重试或凭 after 推断成功。
6. 冻结标记是目标写禁令，独立于令牌三态。原服务中断后，接管者在接受新写入前持锁核查遗留 ISSUED，确认仍为 before 则 VOID，其余按第 5 条处理。标记或作废落盘失败就拒绝继续服务该目标，不能证明隔离时停止该项目写入口并上报 IO_FAILURE。任何遗留许可均不得复活。只有人工核对原稿、现稿及审批证据、确认旧令牌不可用并手动解冻后，才可按新基线重新提案和签发。禁止增加第四审批态、并发比较交换、WAL 或断电回放。
7. **验收**　正常空保存摘要不变，精确批准改一个字节只变一处，两个写者先后取得锁仅一者成功，另一者重放被拒。覆盖删 B、复制 A 充 B、等字数替换、跨组换序、去等待、伪造 ID、过期、换项目、直接 CLI、恢复后导出。未批准删改 **100% 拒收**。故障注入分别验暂存失败保旧 + VOID、发布成功但核销失败冻结 + IO_FAILURE、重启观察 before / after / 第三版、冻结后换工具与旧令牌重试。解冻前自动写入次数必须为 0，手动解冻后旧令牌仍拒绝。

## C07　双账与分层

### C07.1　S0-F 先追踪，S2-F 只修确证丢编

S0-F 与 S0-M/V/D 并行，冻结 rev23 和本地原件。只允许在卡指定的隔离证据目录写追踪脚本及输出，禁止更改任何仓库文件、原件、已有账本或编译产物。先跑 C01 的身份检查，再按文件 ID、首行、末行、出现序号排序。两次相同输入的结果去除执行时间后须逐字节一致。

|既有底账|只读复核数据|
|---|---|
|分母|沿用 rev23.files.csv 的 `chars > 0 且 nativeChars = 0`，不再加文件大小门槛。180 文件，65,223 个文本片段，1,887,300 个直接文本字符。2,595 段中 687 段有直接文本，1,908 段仍需追踪调用、状态或展示后果|
|头部核验|`T/kojo_delta.py:18,55–79,189–243`。原件有 2,704 行去前导空白后以 @ 开头。另 109 行中 52 行在成对 SKIP 标记内，57 行以 `@"` 开始。逐行见额外 109 行，不作为新增活跃函数，原始材料保留|
|绑定和匹配|2,465 unmapped、77 same、28 linked、25 base-only。按来源剥离 # 后缀，17 文件单路径命中 40 个单元。再拆复合路径，F037 另有 25 个单元提及，162 文件两者都未命中。逐函数先查同址同名 27、同址异名 2、同文件同名异行 1、仅异址同名 921、无同名同址候选 1,644。命中和未命中都不直接决定去向|
|分母边界|原件 1,045,713 段 / 21,409,282 字符，rev23 口上路径全收 1,014,342 / 20,566,856，逐源归属 964,070 / 19,231,494。两种差额 3.9349%、10.1722% 用于发现盲区，不能推算真实删除量|

|必须先查的来源|零归属规模|追踪与独立反例|
|---|---|---|
|F001 · `K/005 Sunny [サニー]/幻想乡最完美的三妖精/THREE_FAIRIES_PLACE_TEXT.ERB:2–34395`|454,194 字符|TFPT_TEXT_SHARED 无直接同名单元。由实际相遇、位置和当前作者追共享发送与去重去向，比较同地、换地和刚见面窗口前后。`T/kojo_fairies.py:60–66,279–291` 是状态及挂接线索，不能拿状态钩证明文本已入包|
|F005 · `K/005 Sunny [サニー]/幻想乡最完美的三妖精/M_KOJO_K5_PLACE_TEXT.ERB:2–6958`，F004 · `K/006 Luna [ルナ]/幻想乡最完美的三妖精/M_KOJO_K6_PLACE_TEXT.ERB:2–7329`，F003 · `K/007 Star [スター]/幻想乡最完美的三妖精/M_KOJO_K7_PLACE_TEXT.ERB:2–7620`|91,390、96,959、104,850。连 F001 共 747,393。该作者零归属 30 文件、224 段、914,873 字符|三人的 TFPT_TEXT_K5、K6、K7 均无直接同名单元。分别换人、换作者和地点，追共用段与角色专属段的选择和静默，防止一份共享输出冲抵三份专属输出|
|F002 · `K/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb:2–5875`|358,920。天空录觉共 30 文件、500 段、615,693 字符|FONT_AA_49 命中 U31015，其包内来源为旧册 `ERB/口上・メッセージ関連/個人口上/【49】さとり(23.11.26)/FONT_AA(通用字符画).erb:2`。查真实调用者、所选图案、空格、字宽、换行、清屏和时点，跨作者同名不能直接认领|
|F007 · `K/049 Satori [さとり]/天空录觉/M_KOJO_K49_イベント.ERB:62–7164,198`，F006 · `K/049 Satori [さとり]/さとり/M_KOJO_K49_イベント.ERB:69–8333`|61,447 与 75,135。K49 各作者合计 42 文件、920 段、760,111 字符|天空录觉 198 行同址异名命中 U65875，只有一个操作。分别切换两作者查事件正文和颜色。F060 第 496 行 K69_CALLKOJO 与 U70215 也仅是异名候选。禁止以颜色函数抵整册|

**复合来源反例。** F037 · `K/049 Satori [さとり]/さとり/M_KOJO_K49_コマンド自動喘ぎ.ERB:4–3076` 有 9 段、5,195 字符。U87351–U87375 共用 9 个路径拼接的来源串，均提及它。必须拆出每段在生成物中的实际贡献，禁止将 25 个单元都归给该文件。1,399 个候选单元已包含这一组。C08 80,943 单元的统计沿用原审计的路径前缀口径，混合单元一直计入全包总数。

**确定性追踪**　核对 C00 原件摘要及 `V/native.json:1`、两片、`V/link.json:1`、`V/coverage.csv:1`。对来源记录分解复合路径和片段后缀，保留原串。先取编译来源、绑定和链接证据，再追真实调用者、内联范围、合并拆分、条件、随机组、顺序、插值、等待与效果。文本指纹只能筛候选。没有直接输出的 1,908 段还须对照调用、状态或静默后果。同名异作者、多个映射竞争、仅有计数相等、找不到调用者或未获行为证据，不足以证明废弃或真丢编。能确定来源去向与已实机通过分开记。

**输出**　`EVIDENCE_ROOT/S0-F/segments.jsonl` 每个来源段一行，固定键 `functionId, fileId, sourceSha256, first, last, status, ranges, targets, mappingEvidence, behaviorEvidence, approvalRef, cause, repairKey, eventRows`。ranges 为源半开字节区间列表，必须覆盖该段全部应处理内容，每段内不同去向按区间逐项记录。targets 为 `(unit,part,begin,end)` 目标列表。多对一复用须反查所有来源。因混合去向而拆区间时，段级状态取未决优先、再真丢编、再映射、再入包，全段获准废弃才取废弃。未决是工作流阻塞，禁止写成最终处置。

|status|S0-F 最低证据|S2-F 和 S2-C 处置|
|---|---|---|
|PACKED 真实入包|可回读的单元范围、明确来源、接入位置与可区分条件|复核新块和真实行为，禁止重译|
|MAPPED 改名外移|改名、内联或拆合的双向映射，每个源槽与重数可追|补齐来源追踪，验证目标效果，禁止机械复制|
|RETIRED 显式废弃|精确源版本、哈希、行段、理由、非活跃依据、影响、用户批准与失效条件|仅按已签范围排除，来源版变更自动失效|
|MISSING 真丢编待修|证实应存在的来源行为、实际发送依据、缺失源范围、排查其他目标的证据及直接原因|唯一准入 S2-F 的修复集合。待修保持红，修后须重新证明 PACKED 或 MAPPED|

**三种关闭终态加一个待修态**。任何未决写 `unresolved.jsonl` 并报 LEDGER_OPEN，不以 MISSING、RETIRED 或延期顶替。部分缺失时只修确证区间，不重编整册。文件清单 `files.jsonl` 按 D2 顺序输出 fileId、四态段数、未决数、全部区间引用和证据哈希。`missing.jsonl` 只收确证缺失区间，保留 repairKey 和 D6 外键，即使为空也交空文件及哈希。S2-F 无缺失时只交空集证明，禁止自找项目扩写。

**封板前语料规模**　`volume.json` 分列 `sourceFiles, segments, directChars, activeBytes, mappedBytes, retiredBytes, missingBytes, unresolvedCount, uniqueSlots, routeKeys, indexBytes, projectedStoredBytes, basis, assumptions`。字符与实际编码字节必须分开。合并相同目标区间后只计一次，未恢复的有效文本和必要状态/索引单列增量，不能从预算消失，不能用文本长度假装压缩结果。列出现包实测、恢复增量估算、上界依据及不确定项。S1-B 正式封板前要求 180 文件、2,595 段全覆盖、未决 0。S1-P 记录实际全基线与含丢编的规模预算，S3-P 必须用修复完成的真实全量包重测。

### C07.2　123 条事件的生效范围

`B/rev23-跳过.csv:2–124` 共有 66 文件、123 个不同事件段，审计绑定 81 unmapped、42 base-only。D6 的原行号、作者、函数、原行段、阻因与独立反例不可改。分层只调整施工范围。

|从 Tier 1 移入 Tier 2|D6 行号|事件数|源字符|已归属字符|
|---|---|---:|---:|---:|
|13 觉双确认重启|24|1|0|0|
|19 婚宴|45、56、58、69、72、75、76|7|8,011|0|
|29 三妖精游泳|62、63、64|3|2,386|0|
|46 映姬 30 ms 动画|109|1|1,478|1,405|
|47 帕露西逐字中断|110|1|3,011|0|
|转移合计|只改上述分层字段|13|14,886|1,405|

|生效分层|组数|事件|源字符|已归属字符|准确组号|
|---|---:|---:|---:|---:|---|
|Tier 1 · Phase A 必做|24|74|255,860|60,468|01 02 03 04 05 06 08 09 12 14 15 17 18 23 24 25 31 35 36 42 44 45 50 51|
|Tier 2 · 增量池|28|49|104,538|22,880|07 10 11 13 16 19 20 21 22 26 27 28 29 30 32 33 34 37 38 39 40 41 43 46 47 48 49 52|
|总计|52|123|360,398|83,348|每条只属于一个组、一层|

F060 ↔ 46、47，F035 ↔ 73、74、86、87，F012 ↔ 94，F032 ↔ 112。**4 文件、8 段、38,132 字符**按 D3 / D6 源键联结，均属 Tier 2。两账独立计算，不相加。来源处置与特色玩法进度是两列。仅为确证丢编恢复原有内容，不把这 8 条当成重新承接整组 Tier 2 玩法的授权。遇到两者无法拆分必须停工上报，禁止悄悄调级。

**S2-C 开关**　123/123 与 180/180 来源逐项核清。所有必需正文缺口、未签来源差异、真丢编为零。Tier 1 必须有玩家可观察的验收或原本不可达的确证静默。Tier 2 玩法作为公开增量池不阻塞 Phase A，不计入已完成功能，不自动成为废弃白名单。若只有延期记录仍不能签来源账。两作者相同总字数、原登记颜色或默认版本替代不得核销。归属追踪、直接实测和同因继承分别出数。

## C08　性能双轨与分配断言

### C08.1　S1-P / S3-P 同一测量口径

**第一项永远是 T_host。** 同一台机器、系统、硬件、电源模式、编译配置、Godot/.NET 版本、渲染设备、分辨率、首屏资源、记录工具和冷缓存条件。空宿主保留相同启动器、宿主、非口上状态、真实首屏绘制与输入探测，只关闭口上子系统和它引起的工作。先记录对照哈希及差分。无相同口径空宿主、未测、无法证冷、探针或时间轴缺失，返回 MEASURE_INVALID，A 和 B 均 UNVERIFIED。绝不拿旧 6,143 ms 当 T_host。

1. 每端每组固定 5 对独立冷启动。每对先冷启空宿主，再重新建立相同冷条件冷启完整候选。记录每轮命令、环境、启动树、硬件、原始单调时钟频率、起止 ticks 和全部干预。后台干扰记录须含 CPU 争用、磁盘负载、同步与索引任务、实时查杀及测试目录排除状态。仅记录已有或获准的设置，测量不授权改系统保护。不得普通重开冒充冷缓存、用常驻预热器、删慢样本、补快样本或跨组挑五轮。未获实机授权则保留未验。
2. 同一起点为用户启动入口创建第一个进程，终点为真实首屏绘制、必要初始化和第一项可操作输入全部就绪的最晚时刻。完整候选还要求真实索引有效、启动块和状态绑定完成。记录空宿主 T_host、完整 T_full、配对差 T_full−T_host、索引校验、启动块读取解码、状态绑定及第一条口上延迟。多线程时间用同一时钟，片段按区间并集去重，含依赖 I/O 和同步等待。不得把校验移到计时外或把加载挪到首次点击。
3. **硬红线 A**　T_kojo 为相同口径下口上专属的索引校验、启动块读取解码、状态绑定及其必需准备的净用时。用同一计时起点和尺度，先对完整端的这些阶段取区间并集计 ticks 为 U_full，再在空宿主将有一一对应证据的同工作阶段取并集计 U_base。不存在同项时 U_base=0。定义 `netTicks=U_full−U_base`、`T_kojo=1000×netTicks/clockHz`。禁止扣掉整个 T_host 或不相关初始化，纯口上工作没有可扣基线。记录逐段明细。全链配对差用于排查漏记，不能拿并行遮蔽的差值顶替实际分项。差异解释不清或负净值报 MEASURE_INVALID。初始分解 100 + 120 + 130 ms。按以下一组双限判定，均无豁免。
   - 将五个 T_kojo 按原始精度升序排为 x₁…x₅。项目指定的 `P95_PA := x₄`，即排序后第 4 小的观测值。仅当 `x₄ ≤ 350 ms` **且** `x₅ ≤ 400 ms` 才满足数值红线。等价于至少四轮不超过 350 ms，最慢一轮不超过 400 ms。中位数 x₃ 仅供观察。常规最近秩 P95 在五轮中为 x₅，单独标注，禁止混用统计库默认值。
   - 每个超过 350 ms 的样本均须按原 pairId 留存同时间窗 OS 调度或磁盘 I/O 轨迹、时间范围及归因。只有推测、没有证据时不得判 A 通过。任一数值越限直接 FAIL，归因不能抵销。数值均满足但毛刺缺归因则 A 为 UNVERIFIED。无效组保留原始样本与原因，按 MEASURE_INVALID 处理，不得以干扰为名删除有效慢轮。
4. **目标红线 B**　每次 `T_full ≤ 1,000 ms`。不扣 T_host。原规划非口上部分为宿主 400、首屏 200、余量 50 ms。**任一次 T_host > 650 ms 必须单列“Godot/.NET 空宿主启动优化子项”**，即使全链恰好达标。记录进程、引擎初始化、同步资源、绘制和输入分项，给独立复测路径。不得擅自跨卡改引擎。B 未达时单独写明未达及归因，不能据此将已过 A 的容器判失败，也不能替 B 填通过。
5. 每轮记录 `pairId, hostBuild, candidateHash, environmentHash, coldProof, backgroundState, clockHz, hostTicks, fullTicks, spans, netTicks, hostMs, fullMs, kojoMs, firstDialogueMs, spikeEvidence, verdictB, hostOptimizationRequired`。spans 每项给 start、end、phase、thread、关联宿主基线与扣除依据。无毛刺时 spikeEvidence 可空。组报告保存原始顺序、排序后 pairId、x₃、P95_PA、最近秩 P95、最大值、逐轮归因和 verdictA / verdictB。B 任一轮超限即未达。基于原始 ticks 比较，禁止四舍五入过线或以均值替代。

|T_kojo 五轮样本，ms|最高 T_host / T_full，ms|A|B|处理|
|---|---|---|---|---|
|350, 330, 320, 340, 350|650 / 1000|PASS|PASS|x₄=350，无毛刺，650 不触发宿主子项|
|400, 320, 340, 330, 350|500 / 900|PASS|PASS|x₄=350，x₅=400，首轮有 OS 或磁盘归因|
|320, 330, 340, 350, 351|500 / 851|UNVERIFIED|PASS|351 无可核验归因，A 不放行|
|320, 330, 340, 351, 360|500 / 860|FAIL|PASS|x₄=351，即使两次均归因仍否决|
|320, 330, 340, 350, 401|500 / 901|FAIL|PASS|x₅=401，单次越限仍否决|
|300, 305, 310, 315, 320|720 / 1040|PASS|FAIL|单列宿主优化，全链仍未达标|
|280, 285, 290, 295, 300|670 / 970|PASS|PASS|仍须登记宿主优化子项|
|280, 285, 290, 295, 300|未测 / 950|UNVERIFIED|UNVERIFIED|补对照，不签任何轨道|

### C08.2　S1-X 稳态断言

`E/GameData/Function/Creator.Method.cs:2848–2869,3040–3063` 的 STRCOUNT 1,649、REPLACE 218，全包为 1,867 / 43,162，口上 893 / 36,790。第二参数 Literal 1,768，其余 99 是待分类表达式。另查 `E/GameData/Function/Creator.Method.cs:2132–2225,3173–3183` 和 `G/NativeKojo.cs:33–35`，不能把已复用规则计作待修。旧位置不是每秒构造次数。

- 常量模式按内容、选项、文化和超时行为去重，保留错误时机。可证明常量进入有界缓存，动态项单列。记录冷首次构造、命中、逐出和重新进入。不能靠不设上限、每次换实例、把常量标动态或忽略失败模式取得 100%。
- 先用真实非空样本填充缓存，再以相同输入进入命中段，前后取累计计数差。保留构造点及路由键构造、查找、参数准备的分配栈和请求数。至少覆盖命中、未命中、嵌套重入、不同作者同事件、动态模式改变。核心与兼容侧实际走到的路径均计。工作线程不能漏记，未命中和首轮不能混入稳态样本。
- 断言 `constant_requests > 0`、`route_hits > 0`、`constant_hits == constant_requests`、`constant_regex_constructions == 0`、`route_temp_dictionary_allocations == 0`、`route_temp_array_allocations == 0`、`route_concat_key_allocations == 0`。最后三类次数及分配字节数均为 0。只剔除最终必要的输出文本结果对象，不能把临时拼接字符串、装箱数组或转移给其他线程的字典记作输出。报告所有其他分配及其用途。无样本或丢跟踪事件不算通过。

### C08.3　全量包、常驻和对照

独立进程日志 为 .NET 11.0.0 / PowerShell 7.7.0，页缓存未控。清单与两片分别 969,290、252,427,024、251,475,856 B，累计至解析为 19、1,879、5,212 ms，加索引到 6,143 ms。最后一段只有 931 ms，全部删掉仍超过 1 秒五倍。托管堆增 2,259,407,576 B，累计分配 3,278,763,528 B，工作集增 2,218,766,336 B，进程峰值 2,391,404,544 B。旧全量物化工作集增量是 300 MiB 的 7.05 倍，尚未计完整宿主装配。这里只证明旧路径超预算，不能由此推定新代码速度。

|项目|第 1 步，消除已知大项|第 2 步，逐项压测和超限处置|
|---|---|---|
|全量体积|分母为本地 2,556 个口上 ERB 的 171,746,037 B，另有 45 个 ERH 共 48,788 B。分子含全套口上、公共游戏逻辑和兼容块、目录、来源映射、回执、必需字典和旁文件。现有 87,379 单元含 80,943 口上、6,436 其他，口上记录字节和 457,426,675。按用户两处上限取更严的 **171,000,000 B**，相对旧包至少减 **66.13%**|设计目标 130 MB，文本 60、行为和条件 32、系统兼容 20、路由和索引 8、来源和其他 10 MB。原版 50%–80% 对应 85,873,019–137,396,829 B，更小须复查保真。按块输出未压缩、压缩和总字节，再选局部字典、路由共享和编码。超限不得移出兼容逻辑、删文、少装作者或转入必需缓存|
|索引与派发|按 87,379 个键各 32 B 估算 2,796,128 B。925 个动态路由点有 134,891 条引用，按两个 u32 约 1,079,128 B。U6000 旧体 2,329,611 B，单点 33,814 个目标按 8 B 约 270,512 B。路由分页，避免整表展开|先测首次进入未缓存角色、再测反复切作者和跨角色调用的实际读字节、解码、未命中、固定块、淘汰和分配。`G/N01Instructions.cs:352–413,448–527` 的名称格式化改为预绑定键。检查嵌套调用不覆盖外层参数|
|常驻增量 ≤300 MiB|拟分配索引 16、热块和文本 80、核心执行帧 32、兼容装配与持久绑定 80、Regex 16、解码和池 32、其余与余量 44 MiB。含托管、原生、映射驻留页和相关子进程|先按归属查旧标签、永久引用、跨等待固定块和泄漏。再将大路由分页、解码缓冲复用、空闲代码解绑，复测冷开、跨日、双槽和全作者轮转后的平台值。不能靠强制 GC、清工作集、把常驻搬到子进程或丢持久状态过关|

旧包记录数为 3,762,334 操作、3,108,101 类型实例，共 6,870,435。按 171,000,000 B 即使忽略正文与目录，平均也只有 24.89 B。`T/kojo_parts.py:71–149` 原始体积不等于新架构预算。每项预算均须实测，不能用分项估算替代总量。

- 300 MiB = 314,572,800 B。空宿主和同场景同资源的完整运行态配对，进程树合计、共享页去重、原生与托管和映射驻留均纳入。记录相同稳定窗口的绝对值、增量、增长曲线和瞬时峰值。首屏稳定、W1、W2、换作者、读档与长时轮转的稳定窗口最大增量均须 ≤300 MiB。不得强制 GC、清工作集、拆子进程或把口上开销归入空宿主。未记录窗口起止与采样间隔不得宣称常驻达标。
- 对照 4.981、rev23 和最终包的同一有效输入与输出工作量。记录 CPU、分配、GC、调度、条件、格式化、效果和渲染。分列不含玩家等待的 P50/P95、吞吐与含等待的体验时序。核心热路径的处理耗时须低于原引擎且吞吐更高，给倍率和离散程度，波动内不判优。原版缺对应入口时明列，不得删工作量。

## C09　不可删减的原生行为样本

本节冻结反例与原始证据。后续卡须给出独立可执行步骤、实际授权路径和命令。以下位置都不能用来硬编码运行判断。

### C09.1　五处等待

|旧场景|4.981 的实际计时输入行|rev23 包定位 U / op / at|旧超时返回与猜测偏移|
|---|---|---|---|
|SET_MAINHOME|`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:102`|699 / 84 / 99|99999，+4|
|引っ越し初期位置設定|`R/ERB/MOVEMENTS/物件関連/MAP_MANAGE.ERB:395`|704 / 47 / 334|1234，+6|
|OTHERREGIONS|`R/ERB/MOVEMENTS/物件関連/OTHERREGION.ERB:107`|726 / 52 / 67|1234，+23|
|COM604|`R/ERB/コマンド関連/COMF/外出系/COMF604 散策する.ERB:94`|4141 / 74 / 86|1234，+42|
|COM400|`R/ERB/コマンド関連/COMF/日常系/COMF400 移動.ERB:191`|4377 / 126 / 147|文本 UPDATE，+6|

移除 `G/N01Instructions.cs:2261–2308,2677–2684` 的 AtlasRepaintWait 及特别派发。`G/N01TimedInput.cs:9–30` 处理通用计时，`G/NextWorkbench.ScrollAtlas.cs:12–53,97–147,237–262` 只订阅重绘。内容编译按原案数据流确认刷新、真到期和恢复点，禁止把名称或偏移搬到编译器和配置。分别测滚动开关、无输入、及时选择、到期竞争、同返回值的真超时、改名和插行。核对位置、路线、耗时、清行、焦点、等待、RESULT 与 RESULTS。旧 5/5 只说明匹配。

### C09.2　阿吽海外版 300 与派发

`B/rev23-跳过.csv:120–121` 对应一个根因。原件 17–23 行父项第 21 行调用 24–7795 行子项，后者 4,898 条、74,354 字符，另一个作者只有 10 条、133 字符。U81114、U81115 给出海外版标识及颜色，U6000 的 op 162 / 166 有 33,814 / 69 条目标，却未解析到该作者的 300 或配套 00。不得拿同角色默认作者充数。

**修复锚点**　`K/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_日常系コマンド.ERB:17–32,584,675–683,1302,1335–1338,1529,2287,5660`，`K/120 Aunn [あうん]/阿吽海外版/M_KOJO_K120_イベント.ERB:24–34,78–84`，`P/COMMON_KOJO.ERB:14–29,55–68`，`P/KOJO_MESSAGE.ERB:238–277`，`T/kojo22_g.py:38–39,250–269`，`T/kojo_candidate.py:635–659,1036–1059,1112–1119,1353–1436`。

|先后|直接阻断与最小修复|独立判据|
|---|---|---|
|a　状态|`R/CSV/CFLAG.als:301–302`，`R/ERB/イベント関連/妊娠関連/BIRTH.ERB:15–29`，`R/ERB/fromEN/PREGNANCY/Add_PregnancyTypes.ERB:359,407,564–565,584–598`。核对真实计数的写入、清除和加载恢复，按 CFLAG 9171（BirthEventsCount）和 9170（WithChildCount）分别绑定事件次数和当前数量，解决正文 1302、1335、1336、1338。`T/kojo_finish_b.py:48–57,91–93,340–343` 已有 KFB_BIRTHS 线索，`T/kojo_finish_a.py:435–437,466,1149–1150` 有另一角色的适配。先确认实际入包与读写者，禁止把两者混用或另建平行计数。|实际经历前后、数量 1 与多于 1、读档后，选中的句子与数词一致。对话只读不递增，聚合旧档缺值时不以 0 猜测。|
|b　名称与地点|正文 1529 核实衣物名称及嵌套格式调用，2287 核实地点常量，5660 核实范围表达式与边界。查 `T/terms.py:1063–1184,1427–1461` 和 `T/compiler.py:4023–4055,4579–4608`。按合法符号域修复，先判断是名称、方言还是原稿异常。|两套装备得到各自名称。地点范围两端及范围外各进正确分支。不能识别的原稿保留阻塞与定位，不截断输出。|
|c　选择回跳|正文 584、675、683 与 `T/compiler.py:1186–1265,4893–4916`。将选择明确编为本地重选与等待续点，保持跳回前的效果，阻止跨作用域乱跳。|无效输入、重新选择和有效提交分别到正确等待点，已执行的扣除或赋值不重复。|
|d　交付|a–c 闭合后在 `T/kojo_slots.py:220–273,416–427`、`T/kojo_dispatch.py:237–263` 沿用原作者选择和地文判断，编为显式事件键。由完整正文接通父事件，缺失必需依赖时不发布半个入口。|用正常选项选择海外版并执行 COM300。达到 `TFLAG:193 = -3` 或原件相同愤怒条件时出现 30–32 行指定反馈并返回。另走普通分支、默认作者、关闭口上三种对照，核对颜色、等待、地文、返回、下一动作。|

只按原版存在和可触发的同前缀 00 处理，不能造子页。优先检查器的位 0 屏蔽地文，位 1 屏蔽口上，结果 0 两者、1 仅口上、2 仅地文、3 均静默。口上正文返回另影响后续。必须通过正常作者选择进入。原声明 205 条，137 角色，204 个不同角色槽，52 个多槽角色，97/1 双声明。菜单双向核对每个可选槽的正文，不得停用槽来缩分母。

### C09.3　Stage 3 同哈希样本

以修复后相同宿主、完整新包、表、资源、配置与 Mod 组合锁定所有 S3 记录。参考端另锁 4.981 原件和获准引擎，两端不要求字节相同。隔离目录，禁 AI 代答，锁定种子 4981、261127 并在首抽前核对 RNG 算法、全状态、游标和时钟。分支补种子须先登记，全程记录每次上界、抽值、组和下一抽。不得改业务变量、强选结果或拼不同候选证据。旧 V23 槽 0 同进程 37→91→37、V22Smoke 的 14 true / 3 null 不代签。

|来源|换行 / 等待 / 池 / 设色 / 复色|实测反例|
|---|---|---|
|U62094 · `K/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_弾幕勝負.ERB:5–210`|31 / 14 / 10 / 0 / 4|15、29 行条件，132 行三个三行组及 37、70、94、207 行复色。非选组不得求值或提前显示|
|U62140 · `K/033 Suwako [諏訪子]/諏訪子/M_KOJO_K33_日常系コマンド.ERB:23–831`|331 / 207 / 19 / 5 / 2|545 行组长 3、3、2、4、5、3，按六组抽取，不能把 20 行当 20 个候选。55 行 0x705B67、62 和 204 行复色，比较下一抽|
|U63398 · `K/038 Koishi [こいし]/ERATW用古明地恋口上《想起之途》2020 11 11/M_KOJO_K38_弾幕勝負.ERB:126–359`|108 / 89 / 3 / 1 / 0|128 行条件，291、312、332 行各三组三行，354 行 0xFFFFFF。核对下一次输出前颜色是否保持，不能擅补复色|

|实机任务与源码锚点|同初态操作及失败条件|
|---|---|
|S3-1 · W1 黄金闭环。`R/ERB/TITLE.ERB:3–36`、`R/ERB/SYSTEM.ERB:8–38,99–113`、`R/ERB/コマンド関連/USERCOM.ERB:8–42,768–805`、`G/NextWorkbench.TrialAcceptance.cs:63–90`|固定配置、作者及独立运行目录，关闭 AI。首轮从标题正常新开、选择作者并完成角色初始化，禁止拿现成档跳过。移动、选路和途中相遇后查看资料，执行实际会话 300，记录请求、进入的作者、分支、输出、消耗与结算。原生菜单保存，同进程重启和彻底退出重开分别从标题读回。逐项核人物、时刻、地点、上一指令、库存和约定关系字段，未知字段不通过。下列 W1 操作边界同为必验|
|S3-2 · W2 一天因果链。`R/ERB/SHOP関連/SHOP.ERB:8–64`、`R/ERB/イベント関連/EVENTTURNEND.ERB:1–42` 及 S2-H|选两名可交互人物并切换目标，验证有门槛的互动及拒绝，购买并消耗一种物品，跨日程边界，记录主动事件或未触发依据，就寝或日终后核对次日关系与资源。读回昨日独立副本走另一分支。逐步记录可见选择、参与者、谁支付与受益、天气、消耗、随机来源、口上版本、持续状态和原始日志片段号。取消不能跨日，改选不得继承另一分支结果。4.981 确无某项时留存版本排除证据并选择同类有状态操作复验，禁止臆造情节或跳过整链|
|S3-R · 审计 1.3 三段。`T/compiler.py:360–399,5061–5082,5529–5540`、`G/N01Instructions.cs:2482–2511,2868–2881,3810–3815`、`E/GameProc/Function/Instraction.Child.cs:259–337`、`G/NextWorkbench.ScrollPlayback.cs:93–134,210–266`|三段均由合法入口触发，逐池记录进入条件，覆盖 32 池与关联色、换行、等待。比较 PRINTD、PRINTFORMD、HTML 缓冲提交、快进与回顾。只评价实际进入的组，补足未触发用例，不能用静态计数代签|
|S3-I · 莉莉白与地图。`K/018 Lily W [リリーＷ]/莉莉白口上测试版v1.01(23.1.25)/M_KOJO_K18_コマンド.ERB:1298–1916,1316–1332,1556–1558`、`T/compiler.py:4555–4577,4893–4916,5163,5253` 及 C09.1|U57361 的 302 恋人分支有 0–9 十按钮。非法值回到 LIANREN_SHENTI，随后逐项合法选择，观察清行、回显、RESULT、等待、返回和结算次数，再测取消、文字输入、地文四态与五处地图。原两端 335 条、8,461 字符不能替代交互|
|S3-S · 双槽冷读。`G/Process.NextCheckpoint.cs:39–44,52–100`、`G/VariableData.Next.cs:10–37`、`G/NextWorkbench.Checkpoints.cs:361–389,452–486` 及 S2-S|正常操作使 A、B 作者、人物、时间、位置、物品、标志和下一次 RNG 有差别。分别存入，自标题 A→B→A，同进程一次、每步退出再开一次。比较首次缓存读取前后、下一事件、公共函数写后即读。另测等待恢复、动态限制、旧响应、存盘中断、损坏与缺 Mod，核对旧档摘要和 previous|
|S3-D · 多作者与公共回调。`P/COMMON_KOJO.ERB:14–68`、`P/KOJO_MESSAGE.ERB:238–277` 及 S2-A、S2-D、S2-M|旧选择器有 205 条、137 个角色、204 个不同角色槽组合，52 角色多槽，97/1 有两条声明。与实际菜单双向查漏。全部可选槽逐一走切入→真实正文→返回→切出→读回，查正确作者与静默。另查阿吽 a–d、首次与重复、醒睡、公共互调、禁用、作者切换和 Mod 私有状态|
|S3-W · 写手及 MCP。`K/072 Eirin [永琳]/永琳/M_KOJO_K72_イベント.ERB:9924–10051,9934,9942,9944,9949,10038`、`A/fragment_anchor.py:40–62,108–126` 和 S2-W|U70728 原稿 128 行、99 语句、5,760 B，审计中的运行 JSON 是单行 151 操作、19,671 B。以授权副本在纯文本中改一句、条件和池组，执行保存诊断、外改冲突、重定位、明确批准、构建、挂载、自然触发、回顾定位和恢复。单句无须编写类型、偏移或索引。独立副本测试不替换最终主包|
|S3-P · 最终性能与回归。`T/launch.py:335–349,387–424`、`G/N01Loader.cs:911–1003,1219–1335`、`G/NextWorkbench.Startup.cs:14–42,123–155` 及 S1-X|对相同机器、运行配置与内容范围的 4.981 旧引擎、rev23 及最终包分别记录分项。三个版本的不可达路径明列，不用遗漏工作量换速度。按 C08 双轨分列并退回实际失效模块，出现丢文或状态差异退回 S2 及其直接根因|

**W1 操作边界**　旧基准 A 的复验点为 53→22、途中相遇、会话 300，保存前经游戏自带补丁设置开启原有即时存档。4.981 对照独立核定合法路线、存档时点和配置，禁止硬编码相遇者、时间或改变量。提交移动后等待原生事件，遇见他人或要求选路时只保留目标提示，不能先显示已到达。处理完成后从新观察读取位置和对象。区分查看资料与有成本的行动，切主题、回顾、缺背景或立绘不得额外消耗行动。另跑第二条件、不可达出口、重复提交、缺资源和原生显示回退。交付轨迹、截图或录屏、前后状态及原版差异表。仅虚拟机验证不能证明现代界面接通。

**S3-W 字节验收**　旧三例为 UTF-8 BOM / CRLF 偏移 49、UTF-8 / LF 偏移 43、CP932 / CRLF 偏移 43，第三例为 ERB。重做三例，另补 CP932 的 `.story`。空保存 SHA-256 一致，改一个可编码的单字节仅该偏移变化，注释、未知字段、行尾、BOM 和其他文件不变。不可编码拒绝写入。运行包和作者稿分别度量。写手任务记录改动行数、必填系统字段数、诊断重试及实际触发结果。

同局观察原始文本、图声、时间、选择身份、效果、待答与后续值。现代界面允许布局差异，不能漏信息。三段 32 池必须自然触发，比较 PRINTD 与 PRINTFORMD、HTML 缓冲、快进和回顾。正文、当前输入、等待身份或状态不一致即记录首个差异，未获双端实机轨迹不得放行。

## C10　公共入口、回执与最终裁定

|入口|合同|
|---|---|
|作者 CLI，`tools/authoring/__main__.py:12–57,61–90`|`python -B -X utf8 -m tools.authoring --workspace ROOT --allow-write`。向 stdin 传单个 UTF-8 JSON 请求。授权仅限隔离作者工程。保留成功 `ok=true,result` / 退出 0，拒绝 `ok=false,error` / 退出 2。新增报告挂 result.validation 或 error.details.validation。业务拒绝须能读到 C05 的主码与原始因果链|
|打包 CLI，`T/pack.py:331–359`|`python -B -X utf8 -m tools.n01.pack ROOT OUTPUT --drafts --native-rules`。成功 0 且实际读回，失败 2 且 stderr 在 `N01: pack failed:` 后保留稳定错误码和定位。不能用单个出口码判断哪项门禁命中。历史 JSON 仅离线对照，S1-B 后以 C04 为主载体|
|服务端与 MCP，`A/editor_mcp.py:46–95,166–223`|十条写路径与命令行执行同一服务端政策。原传输封装不变。参数校验拒绝不代替携带合法参数的业务反例。GUI 不得单独判通过或覆盖结果|
|来源及性能证据|`EVIDENCE_ROOT/{ID}/` 内固化实际命令、原始 stdout 与非空 stderr（空流按 01 §5）、配置、可回查的逐例输入（可共用聚合报告）、差异、样本原始记录和 SHA-256。不得把真实用户正文、档案、凭据提交到公共仓库。下游只读命名文件，不能以文件存在代替验哈希|
|实机差异记录|每端每一观察点一行 UTF-8 JSONL，字段 `run, side, buildHash, sourceHash, configHash, scenario, seed, rngCursor, seq, event, actorNO, slot, author, visible, audioVisual, wait, options, input, effects, state, next, traceRef`。side 为 REF 或 NEXT。长文本和截图可用哈希与可复查本地引用。按场景、种子、外部输入和可观察节点配对，禁止要求新旧内部帧数或 IR 一致|
|差异判定|核对输入及状态后比较是否触发、静默缘由、内容、音画时点、下一选择、等待身份、效果顺序、随机消耗及读后结果。缺帧、截断、政策外忽略、未证状态、不同包拼接均不算通过。输出首个差异与双方证据。差异工具返回 0 一致、1 有行为差异、2 缺输入或证据无效。此为 S3 新验收工具的目标约定|

**错误定位**　旧签名或必需能力不符 PACK_VERSION / PACK_CAPABILITY，范围 PACK_BOUNDS，散列 PACK_DIGEST，路由 PACK_ROUTE，缺包 PACK_MISSING，非法数据及 C04.2 内部调用入口、标志、实参或签名不符 PACK_DECODE。核心压帧超深属于运行期 CORE_STACK_LIMIT。后续写入 0，不静默选择另一包。发生与 C05 不能对应的新失败域，按 SPEC_CONFLICT 上报，不得自行添加扩展码。

**判定分离**　每卡以 01 §5 交付。护栏正确检出坏材料可通过本卡，坏材料仍红。S0-F 能证明丢编可通过追踪任务，丢编不算已修。S1-P 能分离宿主开销仍须显式报告 B 的成败。A 绝不可豁免，B 未达不能写“全链达标”。任何原件不明、前置不全、越界、未签、未测、故障隐瞒均不得由执行会话自行转为 PASS。
