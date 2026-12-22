# S1-K · 核心求值、调用栈与跨桥拒存

## 元信息头（Metadata）

```json
{
  "id": "S1-K",
  "priority": "P0",
  "requires": [
    "S0-R"
  ],
  "receipts": [
    "EVIDENCE_ROOT/S0-R/receipt.json"
  ],
  "scope": "跨过程选项、文本和局部返回保持原序。混合等待拒存且旧档不动",
  "parallel": "G0 后可与只读 S0-F 并行。核心端口、组合脚本、派发和编译接点由 K 先交付，T/X 后接",
  "spec": "PA-1"
}
```

**PA-1 · Stage 1**　需正式派发。以 01 §1–2 核验基准、既有差分和授权。仅执行本卡，未通过不得解锁下游。预期改动面为 §3 的 12 个仓库新文件、7 个既有文件及本卡独立证据。

## 最小必读上下文清单（Exact Read Set）

- 首读 `docs/phase-a-dev-spec/01-AGENT-CONSTITUTION.md:1–277`，再读 `docs/phase-a-dev-spec/02-ARCH-CONTRACTS.md` 的下列条款。根别名依 C00，原始定位 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e`，实际 base 取派发记录。先按派发差分核对原锚点，禁按附近行猜测。
- 前置回执为 S0-R 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链。执行前核验派发依据和本卡原字节摘要。
- 02 C00、C01:32–218、C02.1–2、C03.1–2、C04.1–3、C05.1、C08.2、C09.1、C10。`INPUT_ROOT/02-routing-354.csv`（D1，C01:38,48,58）。按原字节 SHA-256、完整表头、354 行及 (类型,旧标签) 唯一键核验，行号按逗号拆。按本卡标签结合语义族、归属提案和嵌套类型取证，禁按出现次数授予执行权。
- C01 复算模板另需 INPUT_ROOT 下 `04-files-180.csv`、`04-functions-2595.csv`、`04-unit-candidates.csv`、`04-extra-109.csv`、`04-events-123.csv`。仅按 C01:39–64,125–173 取 D2–6 全表核对原摘要、180/2595/1399/109/123 行、文件ID、函数ID、旧U、额外头位置、跳过CSV行及分层交集。无清账写权。
- 只读 `EVIDENCE_ROOT/S1-K/route-review.json`、派发签认依据、S0-R 回执与 G0 的 V/M/D 继承证据。`T/compiler.py:3375,4318,4498–4504`　`T/kojo_candidate.py:1353–1436,1499–1533`　`T/kojo_parts.py:71–149`　`G/N01Loader.cs:911–958,961–1003`　`G/N01Loader.cs:1219–1230,1240–1308,1328–1335`　`G/N01Instructions.cs:2373–2396,2387–3825`　02 C02.2（作者入口）　`T/compiler.py:182–193,239–255`　`T/compiler.py:73–157,360–399,5061–5082`　`T/terms.py:150–314,1902–2055`　`G/N01Terms.cs:15–25,121–128,204–222,1191–1203,1774–1812`　`E/GameData/Variable/VariableToken.cs:1275,1310–1319`　`G/NativeRandomCheckpoint.cs:8–24`　`G/N01Instructions.cs:73–136,352–413,448–527,652–660,3288–3289`　`E/GameProc/Process.CalledFunction.cs:39–106,186–198`　`E/GameProc/Process.LazyLoading.cs:79–85`　`tools/compose_gemuera.py:241–270,546`　`G/NativeKojo.cs:15–49`　`G/NextBridge.cs:117–180`　`G/ProcessState.Next.cs:14–32,50–63`　`G/N01Terms.cs:475–506`　`G/N01Terms.cs:121–128,204–222,460–468`　`T/terms.py:240–249,287–304`
- 编译入口 `T/compiler.py:4188`，算术 `E/GameData/Expression/OperatorMethod.cs:276–287,665–731,778–789`，实样 `K/038 Koishi [こいし]/古明地恋_试制口上v0.053/自作/M_KOJO_K38_514_关系判定.ERB:1–13,17,22–29`。
- `G/EmueraThread.NextCheckpoint.cs:186–220,224–249,275–284`、`G/Process.NextCheckpoint.cs:52–100`、`G/WaitCheckpointStore.cs:25–32,54–72`、`tools/compose_gemuera.py:420–427,545–556,587–588`、`G/AgentDispatch.cs:164`。

## 文件写权限边界（Write Allowlist / Read-Only Forbidden）

```json
{
  "create": [
    "packages/kojo-core/EraTW.Next.KojoCore.csproj",
    "packages/kojo-core/Contracts.cs",
    "packages/kojo-core/Nodes.cs",
    "packages/kojo-core/Verifier.cs",
    "packages/kojo-core/Execution.cs",
    "packages/kojo-core/Frames.cs",
    "integrations/gemuera/KojoHost/KojoSession.cs",
    "integrations/gemuera/KojoHost/RouteDispatch.cs",
    "integrations/gemuera/N01Compat/CompatDispatch.cs",
    "integrations/gemuera/KojoHost/WaitCapture.cs",
    "tools/n01/kojo_core.py",
    "tests/pa1_s1_k_probe.py"
  ],
  "modify": [
    "tools/n01/compiler.py",
    "tools/compose_gemuera.py",
    "integrations/gemuera/N01Instructions.cs",
    "integrations/gemuera/EmueraThread.NextCheckpoint.cs",
    "integrations/gemuera/Process.NextCheckpoint.cs",
    "integrations/gemuera/ProcessState.Next.cs",
    "integrations/gemuera/WaitCheckpointStore.cs"
  ],
  "evidence": [
    "EVIDENCE_ROOT/S1-K/checks.json",
    "EVIDENCE_ROOT/S1-K/environment.json",
    "EVIDENCE_ROOT/S1-K/changes.diff",
    "EVIDENCE_ROOT/S1-K/receipt.json",
    "EVIDENCE_ROOT/S1-K/blocked.json",
    "EVIDENCE_ROOT/S1-K/logs/{step}.stdout",
    "EVIDENCE_ROOT/S1-K/logs/{step}.stderr",
    "EVIDENCE_ROOT/S1-K/cases/{caseId}/",
    "EVIDENCE_ROOT/S1-K/core-abi.json"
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
    "其他工位证据、派发记录及所有未列入本卡写集的路径",
    "EVIDENCE_ROOT/S1-K/route-review.json",
    "EVIDENCE_ROOT/S1-K/route-review.template.json"
  ]
}
```

- 生效写集取派发授权与上表交集。证据须在仓库外独立物理目录，step 只取 preflight、accept、handoff 或对应的用例 ID。cases 下仅以矩阵 caseId 命名，限该例自造工程、测试输入、输出、响应、原始日志、摘要、observation.json 和必要的临时备份。禁止越根、链接逃逸及改写已有证据。
- 案例目录亦容纳按 ID 隔离的 host/、work/、build/、save/、trace/，分别限授权宿主副本、输入副本、派生编译缓存及二进制、隔离档和观察数据。所有临时输出包括 obj/bin 重定向到本例，原件、上游产物及其他卡证据只读。禁止把缺少的旧文件从归档带回。
- route-review.json 和模板仅由派发者固化。本卡从签认件读，绝无写权。K 只拆出派发入口和现有兼容逻辑，保留 T 的五处等待修改、X 的计数优化和 L 的载入替换。后续只按 core-abi.json 的已验文件、符号及行段交接。

## 冻结输入、输出与接口规格（Frozen Spec）

- C02.1 旧包实用 op/type/builtin 为 196/47/88，D1 全量 210/48/96，各分核心候选与兼容 82/128、26/22、36/60。旧 144 行“六种”文字不授权改表。口上 call 168421、call-method 3373、return-method 2152、continue 1040、local-edge 1029、break 767 按调用目标和副作用逐点复核。静态过程 → Call，传递纯值 → coreCall，循环控制 → 核心边，动态名称、系统和跨宿主旧调用仅限 N01Compat 的已批集合。
- C03.1:270–296 逐字采用 NodeRef、WaitKey、Value、Answer、StackState、CaptureDecision、Step、ServiceResult。`IKojoExecution.Advance(ulong session, NodeRef entry) -> Step`、`Resume(in Answer answer) -> Step`、`IAtomicHost.Invoke(uint capability, ReadOnlySpan<Value> args, ulong invocationId) -> ServiceResult`、`IWaitCaptureGuard.CanCapture(in StackState stack) -> CaptureDecision`。Step.State 0/1/2/3 运行/等待/返回/故障。服务仅 0/1/2 完成/拒绝/故障。值 0/1/2/3 无/I64/Text/Bool。无操作字段取零，空文本保留，布尔只取 0/1。
- C02.2 和 C04.2 的七节点负载如下，NodeRef 一基 (block,node)，(0,0) 仅可空。无隐式后继，模板和表达式必须有完整类型及来源。

|tag|有序负载|执行结果|
|---|---|---|
|1 Say|Template, style, outputFlags, next|按序插值，一次输出，换行/缓冲/提交位 0/1/2，无隐含等待|
|2 Branch|List<(Expr,NodeRef)>, otherwise|首个真守卫命中，SIF 按整语句短路|
|3 Pool|drawSite, List<(groupId,NodeRef)>|合格组按原顺序只抽一次，不按句数加权，空池须有已证静默分支|
|4 Interact|waitId, kind, timing, Template, deadline, defaultValue, options, accepted, retry, expired, refresh|按 optionId 保持同值选项，等待与刷新分离，精确类型见 C04.2:384|
|5 Effect|capability, args, destination, next|0 仅单参 `locals[destination] = eval(args[0])`。读写前值，失败不写不前进，不查 kind 6、不调 IAtomicHost，非零能力逐项授权|
|6 Return|kind, value, disposition|区分无值、数字、文本、方法值，0…3 地文屏蔽位与 255 不适用独立。子帧仅回填一次，根才结束|
|7 Call|target:NodeRef, args:List<Expr>, destination:u32, next:NodeRef|仅静态核心入口，逐参在调用者求值一次，记录返回槽、类型、续点，禁止旧帧和隐式 RESULT(S) 写回|

- kind 1 前缀 tag、flags、sourceCount、sources，入口位在目标。00 普通，01 过程，03 过程或纯值。bit1 必有 bit0。偏移 `4+8*sourceCount` 写 signatureId、localCount 两个 u32 和 localTypes 字节表。签名指 kind 5 role 8，1 基槽 1..arity 对位入参，余槽 1/2/3 分别初始 0/空串/false。递归独立，持久 #DIM 仍绑定宿主。目的 0 仅允许丢弃，Void 必为 0，局部赋值禁 0。目标、位、局部、参数、返回或纯度非法均在发布前 PACK_DECODE。
- Expr 前缀 tag 0..8 依次无值、i64、文本引用、布尔、readBinding、local、operator、pureBinding、`8 coreCall(target:NodeRef,args:List<Expr>)`。8 无目的和续点，非 Void。全可达图含递归环只允许本帧计算、分支、返回、同纯调用、局部赋值和 kind 6 mode=1 纯读。每次现读，不可记忆。禁 Say、Interact、Pool、跨桥、非零 Effect、mode 2…7 含 RAND。不能证明则仅在顺序可证时拆 Call，否则 SPEC_CONFLICT。
- Expr.tag=6 的 operator 1..23 依次为整数加、减、乘、除、余、==、!=、<、≤、>、≥、短路与、短路或、非、负号、?:、按位与、按位或、异或、按位非、左移、算术右移、Text 串接。14/15/20 一元，16 三元，其余二元。6/7 仅同型 I64、Text、Bool → Bool，文本严格按 UTF-8 原字节。16 为 (Bool,T,T) → T，三种 T 只算选中支。17…22 按 64 位二补码，移位数 count & 63，左移截低 64 位，右移扩符号。23 仅 Text × Text → Text。原生溢出与异常顺序不可推定。
- 失败按 C05.1、C10 报原码、source、related、via、cause，运行日志补包摘要、块、事件、偏移、行段与阶段。未进入包的错误用真实入口和原始因果链，禁止编造来源。 测试以进程内端口报告真实 Step.Code、捕获原因或验证拒绝码。

**本卡验收接口**　以下仅为本卡待交付的测试约定。`tests/pa1_s1_k_probe.py` 位于仓库根的 tests 下。实现 `probe(case_id: str, case_dir: Path) -> dict`，由 §8 B 逐例调用。只接收 ID 和独立空目录，不接收预期结果。只在测试侧驱动实际被测边界，返回以下可回查项。禁止读取判定矩阵反填结果，禁止用预制成功响应代替调用。一行含多个变体时逐个留下可定位的初态、实参、结果、原始流和命名断言。漏一个变体即 FAIL。矩阵必须在本卡交付树实际执行，继承材料只能辅助定位。下表原始流由测试侧另行落盘。buildCore 必须 DIRECT。另交 `collect(out: Path) -> None`，仅从本轮已核原始结果独占新建 `core-abi.json`，逐项带来源路径与 SHA-256，禁止用候选自报值替代复算。

|字段|来源与限制|
|---|---|
|initial / input|夹具初态和真实请求或可定位文件，附相关版本、编码、原始字节摘要|
|exit / code|取实际子进程退出码，进程内调用为 null。code 取主诊断码或本卡 §8 指定的可观察状态，不能造新生产错误码|
|observed / assertions|完整实际响应、前后状态、关键数值及证据位置。每条 §8 后果均有命名布尔断言，缺证据不得填 true|
|method|按 01 §5 区分 DIRECT、STATIC、SYNTHETIC、INHERITED。自造和注入场景不得冒充实机|
|原始流|外部子进程用 argv 数组，无 shell 拼接。各例单独保存原始 stdout 及非空 stderr，登记 argv、cwd、exit、原始文件和 SHA-256，禁止回显令牌。Python 启动器告警也属非空 stderr，保留并与业务错误分列|

## 原子化实施步骤（Atomic Checklist）

1. 首项执行 A2，再执行 A1。核实逐类签认覆盖六种调用控制、危险操作和嵌套表达式。将绑定身份、许可、来源与目标分流证据逐点关联，未授权系统操作阻断。
2. 在 T/kojo_core.py 从已解析语义产生 C02 节点、签名和来源，接 T/compiler.py。保留独立 ERB 与 .story 同行为输入。实现显式栈验证器，逐边验型及递归纯度，提供 B 可调用的发布前校验，不写 v1 容器。
3. 在核心项目实现求值与帧。根深 1，Call/coreCall 共计最多 64，压第 65 帧前停止，Step.State=3 CORE_STACK_LIMIT 向根传播，目标执行、回填、成功续点均 0。取消、异常、返回配平，纯调用 CompatDepth=BridgeDepth=0。
4. 组合层引用核心和 N01Compat，核心不反引。独立 RouteDispatch 和 CompatDispatch 保存类型化键、实参作用域和调用计数入口供 X 接续。IAtomicHost 无等待无重入，owner 记录 invocationId 去重、入栈、finally 释放，违规停止并报 BRIDGE_ATOMIC_VIOLATION。合法公共 ERB 等待仍由既有调度器持有父请求。
5. 按 C03.2 读取整条逻辑调用链，计算 BridgeDepth>0 或 ForeignContinuation 或 (CoreDepth>0 且 CompatDepth>0)。按 mixed、未知帧、动态引用、在途或非稳定、原生不支持顺序拒绝。在自动观察、手存、共同捕获和直接捕获的去重/抓屏/建临时文件前检查，提交前再核 epoch。自动仅记一次，手动显示 C03.2:323 原文。
6. 保存合法纯栈各入口、局部值、续点、目的与类型、等待版本、效果和 RNG 游标。冷读隔离复验包、作者、表、所有者和每帧后 owner 一次切换，重发新 WaitKey。验证 K 自有恢复边界，S2-S 仍须做整机跨档验证。
7. 使用已授权的干净宿主副本，在本例 host/ 外用绝对路径调用 `python -B -X utf8 tools/compose_gemuera.py HOST` 和 `dotnet build "HOST/gemuera-c#.csproj" -c Debug`（HOST 为该例 host/，均须 0）。记录宿主、引用闭包与编译产物摘要。先查 `tools/compose_gemuera.py:420–427,545–556,587–588`、`G/AgentDispatch.cs:164` 的生成依赖。缺 DefaultAddon 定义或洁净对照无法构建时保存日志报 DEP_MISSING，禁止恢复旧指令、补空常量、借历史生成树或只编 Player 代验。 在隔离组合中跑端口、原生样本和守卫。core-abi.json 列编译器产出类型、接口签名、源码范围、绑定与能力清单、构建身份和每例轨迹。

## 显式非目标与防偷懒红线（Non-Goals & Anti-Shortcut Traps）

1. 禁全量内联、通用 Builtin、动态 Eval 或热路径退回旧机。
2. 禁用 #FUNCTION、入口位或高频标签替代传递证明，禁缓存值函数结果。
3. 禁尾调用重置深度，禁用顶帧或线程局部值冒充整条链。
4. 禁止跨 VM 序列化、裁剪帧、伪造存档成功或混合拒存后覆盖旧槽。

## 阻塞上报触发器（Stop-and-Escalate Conditions）

1. 未签、漏类、误分或签认漂移按 A2 即停。
2. 目标、原生副作用或溢出顺序无法证明报 SEMANTICS_UNKNOWN，冻结类型无法表达报 SPEC_CONFLICT。
3. 缺 G0、干净宿主或存读授权报 DEP_MISSING 或 AUTH_MISSING。

遇阻按 01 §4 即停。预定反例的拒绝须保留原始响应，产品断言未满足记 FAIL。禁止把授权不足或测试未执行改成 PASS。

## 硬验收命令、对抗反例与完成回执模板（Verification & Handoff Receipt）

**运行环境**　PowerShell 7，工作目录为 REPO。派发者预置绝对路径 INPUT_ROOT、EVIDENCE_ROOT。所有命令使用独立本地副本和已授权的 Python 环境。正式执行先过 A2 再过 A1，实施完成后执行 B。每块按 01 §5 留存完整命令与原始两流。禁止以 A 代替 B。脚本块内不捕获未预期异常。

**A1 · 当前可运行的只读输入自检，不能单独开工**　Python 正向退出 0 并输出 `K_INPUT 354 tags=7 operators=23 depth=64`。内含反例断言，一项不符即 Python 退出 1，检查环境与输入漂移后停工。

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
for key in ["D1","D2","D3","D4","D5","D6"]:
    name,n,h=pins[key]
    p=inputs/name
    assert sha(p.read_bytes())==h
    with p.open(encoding="utf-8-sig",newline="") as f:
        rows=list(csv.DictReader(f,strict=True))
    assert len(rows)==n and key+" "+",".join(rows[0]) in doc
    tables[key]=rows
from collections import Counter
d=tables["D1"]
assert Counter(x["类型"] for x in d)=={"op":210,"type":48,"builtin":96}
assert Counter((x["类型"],x["归属提案"]) for x in d)=={(t,s):n for t,a,b in
    [("op",82,128),("type",26,22),("builtin",36,60)] for s,n in [("核心语义候选",a),("仅兼容侧",b)]}
ops={r["旧标签"]:r for r in d if r["类型"]=="op"}
assert [int(ops[k]["口上出现"]) for k in "call call-method return-method continue local-edge break".split()]==[168421,3373,2152,1040,1029,767]
assert all(ops[k]["归属提案"]=="仅兼容侧" for k in "delete-save do-train gcreate save load init-rand randomize".split())
def eligible(f,pure): return f in ((3,) if pure else (1,3))
assert eligible(1,False) and eligible(3,True) and not any(eligible(f,True) for f in (0,1,2,7,255))
assert (1 << (65&63))==2 and (-8 >> (-1&63))==-1
assert "Text × Text -> Bool" in doc and "CORE_STACK_LIMIT" in doc
print("K_INPUT 354 tags=7 operators=23 depth=64")
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-K inputs failed ($LASTEXITCODE)" }
```

**A2 · 写入前强制门禁**　正式派发按物理路径先核授权、全部前置回执的外部固定摘要、实际差分与 01 §1。A1 可单独做文档自检。正式开工必须通过 A2 和 A1。下面的命令依赖 S0-R 交付的只读工具，成功退出 0 打印 `S1-K_DEPS_OK`。前置确有未通过回执为 1，缺失为 2 DEP_MISSING，摘要不合为 2 INPUT_DRIFT。非零即停。工具原始错误码和两流一并保存。 本卡正式开工先验人工签认。派发者在可信入口按 C01 生成未改模板并展示全部 14 类，向只读环境提供签认件外部固定摘要 PA1_ROUTE_REVIEW_SHA256、人工批准依据 PA1_HUMAN_REVIEW_REF 和 INPUT_ROOT。先独立核实签认人、逐类判断及双向反查，环境变量本身不构成授权。缺件、待定、模型自批或身份无法证实立即 2 ROUTE_REVIEW_REQUIRED，误分立即 2 ROUTE_CLASS_CONFLICT，不运行后续步骤。脚本只执行已验 02 中 C01 写入前的纯读取段，比较完整模板。删除第 14 类、任一裁定留空均须拒签，改变 items 顺序或源码后须 2 INPUT_DRIFT。反例仅用外部自造副本。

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
approved=base/"S1-K"/"route-review.json"
if not base.is_absolute() or not approved.is_file(): stop("ROUTE_REVIEW_REQUIRED")
v=read(approved)
if not isinstance(v,dict) or v.get("decision")!="APPROVED": stop("ROUTE_REVIEW_REQUIRED")
groups=v.get("groups")
if not isinstance(groups,list) or len(groups)!=14: stop("ROUTE_REVIEW_REQUIRED")
for group in groups:
    if not isinstance(group,dict): stop("INPUT_DRIFT")
    d=group.get("disposition")
    if not isinstance(d,str) or not d.strip() or d.strip() in ("PENDING","APPROVED"): stop("ROUTE_REVIEW_REQUIRED")
expected=os.environ.get("PA1_ROUTE_REVIEW_SHA256")
if not expected or not os.environ.get("PA1_HUMAN_REVIEW_REF","").strip(): stop("ROUTE_REVIEW_REQUIRED")
if digest(approved)!=expected: stop("INPUT_DRIFT")
if not os.environ.get("INPUT_ROOT"): stop("DEP_MISSING")
src=re.search(r"(?ms)^\x60{3}python\n(.*?)^\x60{3}$",contract.read_text("utf-8"))[1]
prefix,sep,_=src.partition('base=Path(os.environ["EVIDENCE_ROOT"])')
if not sep: stop("SPEC_CONFLICT")
ctx={}
try: exec(compile(prefix,"C01-readonly","exec"),ctx)
except (ValueError,OSError,KeyError): stop("INPUT_DRIFT")
v["decision"]="PENDING"
for group in groups: group["disposition"]=""
if ctx["encoded"](v)!=ctx["encoded"](ctx["template"]): stop("INPUT_DRIFT")
print("ROUTE_REVIEW_BOUND",digest(approved),len(groups))
if not base.is_absolute() or not base.is_dir(): stop("DEP_MISSING")
if any(p.samefile(Path.cwd()) for p in (base,*base.parents)): stop("SCOPE_DENIED")
deps={"S0-R":[]}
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

print("S1-K_DEPS_OK",list(deps))
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-K gate failed ($LASTEXITCODE)" }
```

**B · 本卡交付后验收**　矩阵共 21 例。行格式 `caseId kind exit code`。exit 为 `-` 表示被测对象是进程内服务，按实际响应验收。矩阵不替代以下逐项后果。

- buildCore 验两工程和组合引用图。flow 给真/真两臂、首臂两组各 1/3 句，固定宿主抽第二组，断言只抽一次、未选无读、同值选项按 ID 选择、局部 5 加 4 得 9 且宿主写 0。pureRead 按 C02.2:260 变更清い交際 0→1，连调得 116→117，入参仍 0，未选读 0。
- operators 按号 1…23 各验一次。1…5 取 7、2 得 9/5/14/3/1，6…11 取 1、2 得 假/真/真/真/假/假。6/7 再验 true/false、A/a、预组 é 与 e 加 U+0301、相同空串。12/13 用 false 与、true 或，右支读 0。14 false 得 true，15 7 得 −7。16 对三型各换条件两次，仅命中支加读。17…19 取 6、3 得 2/7/5，20 对 0 得 −1，21 对 1 移 63/64/65 得 I64 最小/1/2，22 对 −2 移 1 与 −8 移 −1 都得 −1，23 对文本 1、2 得 12。badOp 分别注入 24、错误元数、跨型 ==/!=、?: 分支异型、混合拼接，逐件拒绝。
- signature 用 C04.2:363 的 ID 9、03、(7,"A") 验两种调用。badEntry 分别改 00/02/04、01 用于 coreCall、非核心、签名 0、纯 Void。badArgs 分别少参、反序、局部 2 错型、目的越界、局部 0、赋值两参。impure 从环内下层分别注入 Say、Interact、Pool、兼容、mode 2…7。每变体均须发布前拒绝，效果 0。
- depth64/depth65 分别跑自递归、两类交错、跨块三组。64 正常回到 0，65 拒建且不回填。pureSave 按 C03.2:316 深度 3 存读后槽 1=5、槽 2=9，不重跑抽取和效果。stale 重按旧键，值不变。
- mixedWait 分别在桥内 WAIT、INPUT 手动/自动及直接捕获。mixedCallback 经公共 ERB 回调核心，再跨线程及部分退栈，叠加在途输入仍优先 mixed。核档、previous、轮换、成功标志与旧选择均未变。atomic 分别注入 WAIT 和重入。recovered 在完全退桥后合法等待重新可存，同 invocationId 写一次。unknown、borrow、pending、screen 单独置无来源帧、引用实参、在途输入、不可恢复屏幕。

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
out=base/"S1-K"
driver=Path("tests/pa1_s1_k_probe.py")
if not driver.is_file(): stop("DEP_MISSING")
check_path(driver.absolute())
out.mkdir(exist_ok=True)
check_path(out)
if out.samefile(repo): stop("SCOPE_DENIED")
if (out/"checks.json").exists() or (out/"cases").exists(): stop("SCOPE_DENIED")
api=runpy.run_path(str(driver),run_name="pa1_probe")
run=api["probe"]
rows="""buildCore positive 0 built
flow positive - OK
pureRead positive - OK
operators positive - OK
badOp negative - PACK_DECODE
signature positive - OK
badEntry negative - PACK_DECODE
badArgs negative - PACK_DECODE
impure negative - PACK_DECODE
depth64 positive - OK
depth65 negative - CORE_STACK_LIMIT
pureSave positive - OK
stale negative - INPUT_STALE
mixedWait negative - CHECKPOINT_MIXED_STACK
mixedCallback negative - CHECKPOINT_MIXED_STACK
atomic negative - BRIDGE_ATOMIC_VIOLATION
recovered positive - OK
unknown negative - CHECKPOINT_UNKNOWN_FRAME
borrow negative - CHECKPOINT_DYNAMIC_REF
pending negative - CHECKPOINT_NOT_STABLE
screen negative - CHECKPOINT_UNSUPPORTED""".splitlines()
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
        and (key not in ["buildCore"] or result["method"]=="DIRECT"))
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
for name in ["core-abi.json"]:
    target=out/name
    if not target.is_file(): stop("DEP_MISSING")
    check_path(target)
    print(name,hashlib.sha256(target.read_bytes()).hexdigest())
    if not json.loads(target.read_bytes()): sys.exit(1)
'@ | python -B -X utf8 -
if ($LASTEXITCODE -ne 0) { throw "S1-K acceptance failed ($LASTEXITCODE)" }
```

**完成回执模板**　唯一文件 `EVIDENCE_ROOT/S1-K/receipt.json`，按 01 §5 Schema 填下表全部字段。引用按 repo/、inputs/、evidence/ 三根记录相对路径与实际 SHA-256。

|字段组|本卡必填实值|
|---|---|
|spec / task / status / scope|PA-1、S1-K、PASS 或 FAIL 或 BLOCKED 或 UNVERIFIED、实测边界与未运行范围|
|base / commit / diff / summary / files|实际基准、实际提交或 null、changes.diff 原件与哈希、变更及因果摘要、逐文件变更类型与前后摘要|
|pins / inputs / predecessors / candidate|01、02、整卡与最终派发文本四摘要，输入引用，前置为 S0-R 各一次。逐一核派发固定 SHA-256、PASS、已核定差分和继承链，候选清单或无候选的说明与 null|
|environment / commands / checks|environment.json、精确 cwd/argv/exit、logs 下原始 stdout 与 stderr，真空 stderr 可为 null 或空串。checks 直接引用 `evidence/S1-K/checks.json` 及实际摘要，全文核对 21 个 ID、逐例断言与证据|
|metrics / artifacts|七节点、23 操作、跨桥和旧机回退数、深度峰值、拒存前写数、重放效果、RNG 消耗和审批摘要。每项给 name、value、unit、source。artifacts 逐一列 collect 所有实产文件的路径与 SHA-256，另列原始观察、命令日志和产物摘要|
|exceptions / rollback / next|列异常与影响，无则 []。说明隔离副本如何退回，不覆盖用户既有工作。交 T、X、B 只读 core-abi.json、签认依据、组合构建与逐例证据。|

另报 receipt.json 实际 SHA-256。命令成功不自动授权下一卡。
