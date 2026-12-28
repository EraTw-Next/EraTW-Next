# EraTW-Next · Phase A 技术契约与施工总则

一个工段一个会话。只读本页、当前工段和所列输入。在同一工作树依次完成 [W1 护栏与清账](W1-guards-and-180files.md) → [W2 核心与等待](W2-core-ir-and-waits.md) → [W3 载入与性能](W3-binary-loader-perf.md) → [W4 全量补链](W4-batch-content-fix.md) → [W5 实机签收](W5-e2e-diff-signoff.md)。
W1 的来源扫描与校验开发可并行。工段名 W1、W2 与实机剧情代号 W1（新开至存读）、W2（完整一天）分开使用。

## 五条铁律

1. **原生行为等效**。固定初态、作者和输入，比较触发或静默、正文、音画时点、选项、等待、随机消耗、状态写回及下次读取。静态可达、同因继承和实际触发分开，结构相似不能代签。
2. **唯一权威**。原生宿主管世界、时间、NO 与运行槽、寄存器、RNG、存读和 Mod 私有量。Godot 呈现并转交输入。禁止第二份世界状态、动态 Eval、核心暗退旧机或 JSON 套壳。
3. **限域施工**。只写当前白名单。先看 `git status -sb` 与现有差分，保留他人修改。R/P/K、B/V/E、输入表、真实档、用户原稿只读。不要提交私有素材、上传游戏数据或改系统保护。
4. **明确失败**。禁止静默吞错、假成功、改测试迎合代码、删断言、降阈值、跳失败样本、用默认作者补洞或给生产代码打临时路径补丁。遇原意不明、源码漂移、权限或接口缺口，指出源行、可复现输入、首个差异和所需裁定，停下受影响部分。
5. **批量收口**。按直接根因聚类，一次实现共享服务，一次遍历消费方，增量只重跑受影响集合。只直接测业务和实际成本，不测报告判定器。完成时只报改动文件、`git diff --stat`、关键命令输出、实测硬数及未通过项。新文件另列。

## 工作根与批处理

- 仓库根 `D:/AI_studio/ERATW-NEXT`。源码行号以 `a96b5c82dd46d52f502f7b3662f1fea35b8b941e` 为定位原点，已恢复编译素材的本地基线为 `3139dee0b1656a72e7c331c316fb28edac88942b`。后续用实际合入差分定位，不猜相邻行。
- `R=eraTW4.981-261127-SHISHASOSEI-ref`，`P=R/ERB/口上・メッセージ関連`，`K=P/個人口上`。`T=tools/n01`，`A=tools/authoring`，`G=integrations/gemuera`。
- `B=.local/kojo-4981-delta/bulk`，`V=B/rev23`，`E=B/finish/host22/host/Scripts/Emuera`。U 号是历史定位。行段一基闭区间，字节区间零基左闭右开。
- 仓库根运行 PowerShell。下列为本机默认值，脚本也使用这两个固定默认目录。用已有本地授权输入，工作目录下为每次生成物留独立版本。不得覆盖上一有效包。

```powershell
$env:INPUT_ROOT = 'D:/AI_studio/ERATW-NEXT-inputs/phase-a'
$env:PA_OUT = 'D:/AI_studio/ERATW-NEXT-work/phase-a'
$env:PA_SOURCE = (Resolve-Path -LiteralPath 'eraTW4.981-261127-SHISHASOSEI-ref').Path
```

- PA_SOURCE 是编译用原件根。W3 准备 PA_GAME（仅同版本 CSV 的隔离目录）、PA_BUNDLE（挂载目录）、PA_NEXT（洁净组合的本地宿主项目）。PA_REF 与 PA_REV23 指向各自获准的原版与历史对照启动入口。后续会话沿用本机实际路径，缺项时仅对应实测未验。

工段内新增命令、选项及 pytest 节点均在该工段实现后运行，给出的 `文件::函数` 对应模块级测试。复用现有 pytest、宿主编译及真实运行入口，隔离副本和构建产物可写入 PA_OUT 或工具既有临时构建目录。缺实际运行条件须写明未测。

## 固定数据与范围

六张原表 D1–D6 和分母 D0 同在 INPUT_ROOT。首个读表程序自动核对原始 SHA-256 和行数，沿用原文件表头，禁止手工派发摘要或重写原表。UTF-8（可带 BOM），CSV 引号与内嵌换行按标准解析。

|表|文件名|数据行|原字节 SHA-256|
|---|---|---:|---|
|D1|`02-routing-354.csv`|354|`6f8104ec36602d9468ff9f9cac6bee4320604f2e176fde9ac24840831810ecd8`|
|D2|`04-files-180.csv`|180|`6a954d4b597752233bafd3f7e8f7ed5dd5460151faf2d50ef8066ad82dc21356`|
|D3|`04-functions-2595.csv`|2595|`8eef6fb7580df11cdf469dc83353498bf3291edb2fed6dee1ca783812ee391f7`|
|D4|`04-unit-candidates.csv`|1399|`48442388a52d913b266dce98eda63f398a8264044eadf485d9f07e0913525ae2`|
|D5|`04-extra-109.csv`|109|`374265000030e3683bb11b25ec53cc6617f6f533735a0fd320cc38f3bc32a2bc`|
|D6|`04-events-123.csv`|123|`4f55e788454cac6aa65ca32b176b40e69f90ae5263bd14a0802d5bf1766fe5cf`|
|D0|`rev23.files.csv`|2601|`cff3407e89af0f75de6ea35c7819e85d2de392e17e7206fd9d065fc3b2edd681`|

- D0 `chars>0 && nativeChars==0` 定义零归属。D1 主键 (类型,旧标签)，行号逐个核源码。op/type/builtin 共 210/48/96，核心候选 82/26/36，兼容 128/22/60。原表 144 处旧节点数量注记按下列七节点解释。标签仅限准入，逐调用点核目标与副作用。
- D2 文件ID F001…F180 关联原路径与原字节摘要。D3 以函数ID 加文件ID、作者、行段定位。D4 按旧U、分片和半开区间反查实际贡献。D5 按文件ID、行、判别与 SKIP 起止核额外头。D6 主键跳过CSV行 2…124，主表给出每个作者、入口、依赖、阻因、修复动作与独立对照。
- 生效投影只在内存把组 `13/19/29/46/47` 从 Tier 1 移至 Tier 2，保持原行序和其他值。按原表头、最小引号、CRLF 含末行、UTF-8 BOM 输出的生效摘要为 `0ae74b2019d47e19302e9187c69eca370cb2b04f3a1c18b0caeb50a868fb6612`。
- 123 事件、66 文件、52 组，源字符 360,398，已归属 83,348。**Tier 1 = 24 组 / 74 事件 / 255,860 字符**，已归属 60,468。**Tier 2 = 28 组 / 49 事件 / 104,538 字符**，已归属 22,880。
- D3、D6 用路径、起止行、入口及双向外键联结。F060 ↔ 46/47，F035 ↔ 73/74/86/87，F012 ↔ 94，F032 ↔ 112。交集 **4 文件、8 段、38,132 字符**全在 Tier 2。来源账与事件账各结各的，汇总去重。

## 核心与桥接 ABI

`packages/kojo-core/` 只能依赖类型化端口，零 Godot、gEmuera、N01、ERB 解释器依赖。`G/KojoHost/` 组合核心与独立 `G/N01Compat/`。内核只持当前执行帧。静态口上互调归 Call 或 coreCall，旧系统、跨宿主与动态名称限已授权的兼容目标。未知目标或越权报 `CAPABILITY_DENIED`。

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

- Value.Kind 依次为 0 Void、1 I64、2 Text、3 Bool。文本含空串，非文本 Text=null。无值与文本 Scalar=0，布尔只取 0/1。Step.State 0 运行、1 等待、2 返回、3 故障。服务状态 0 完成、1 拒绝、2 故障，不可挂起。正常 Code=OK，空字段置零。
- Advance 从已解析入口运行到等待、返回、故障或调度边界。Resume 只接受当前非全零 WaitKey。Cause 1 玩家、2 真到期、3 原生取消。选项才带非零 OptionId。旧键、重复或越权答复报 `INPUT_STALE`，不写值不抽取。非法选择按原案重试，刷新不调用 Resume。
- IAtomicHost 无等待、无重入，参数跨度仅本次有效。会话 owner 按 invocationId 去重，记录执行、提交或失败，进入前压栈，退出及异常配平。意外 WAIT/INPUT 或重入报 `BRIDGE_ATOMIC_VIOLATION`，不自动重试。合法公共 ERB 等待或回调保留在旧调度器，由组合层保留父请求。
- 根帧深 1，无帧为 0。Call 与 coreCall 共用 **64 层**，跨块与递归同计。压第 65 层前停止，不执行、不回填、不进成功续点，向根返回 `Step.State=3, Code=CORE_STACK_LIMIT`。不得重置或尾调绕限。
- `mixed = BridgeDepth > 0 || ForeignContinuation || (CoreDepth > 0 && CompatDepth > 0)`。检查整条活动链和跨线程保留的父帧。直接宿主读值、取随机、呈现且无旧机活动帧不算跨桥。纯核心调用只增加 CoreDepth。
- **任何混合帧一律拒建 WaitCheckpoint**。依次判 `CHECKPOINT_MIXED_STACK` → 来源或深度不明 `CHECKPOINT_UNKNOWN_FRAME` → 动态私有量或引用 `CHECKPOINT_DYNAMIC_REF` → 输入在途或不稳定 `CHECKPOINT_NOT_STABLE` → 其他原生限制 `CHECKPOINT_UNSUPPORTED`。全部通过才返回 `Allowed=true, Code=OK`。禁序列化跨 VM 协程、旧帧、指针或桥句柄。

## 七节点、表达式与 23 项运算符

节点、Expr、operator 是三个编号空间。节点前缀 `tag:u8, flags:u8, sourceCount:u16, sources:DataRef[sourceCount]`，至少一条来源。接可选入口描述，再接下表负载。控制流均显式。`List<T>` 以 u32 个数开头。

|tag|按写入顺序的负载|行为|
|---|---|---|
|1 Say|`Template, style:u32, outputFlags:u8, next:NodeRef`|style 0 继承，位 0 换行、1 入缓冲、2 提交，其余 0。等待单列|
|2 Branch|`List<(Expr,NodeRef)>, otherwise:NodeRef`|依序首个真守卫，必有 otherwise，未选不求值。SIF 控制完整语句|
|3 Pool|`drawSite:u32, List<(groupId:u32,NodeRef)>`|仅对合格组按原顺序抽一次，组号唯一，组长不加权。空池须先走有依据的静默分支，否则拒编|
|4 Interact|`waitId:u32, kind:u8, timing:u8, Template, deadline:Expr, defaultValue:Expr, List<(optionId:u32,value:Expr,Template,NodeRef)>, accepted:NodeRef, retry:NodeRef, expired:NodeRef, refresh:NodeRef`|身份与值分离，适用边非空。真到期只消费一次|
|5 Effect|`capability:u32, args:List<Expr>, destination:u32, next:NodeRef`|cap=0 为本帧局部赋值。非零仅限已授权能力，目的 0 丢弃结果|
|6 Return|`kind:u8, value:Expr, disposition:u8`|kind 0 无、1 数字、2 文本、3 方法值。disposition 0…3 是独立地文屏蔽位，255 不适用。无后继|
|7 Call|`target:NodeRef, args:List<Expr>, destination:u32, next:NodeRef`|仅静态核心入口，目标与调用者续点非空，不承载兼容调用|

- Template 是 `List<Segment>`。段标签 u8，1 加文本引用，2 加 Expr 和格式符号 u32（0 原值），3 加样式绑定 u32。空模板 0 项。Interact.kind 1 确认、2 选择、3 整数、4 文本。timing 0 无、1 真到期、2 仅刷新、3 双时钟。deadline 是非负毫秒或无值，双时钟的 deadline 只表示真到期，刷新来自渲染节拍。
- 被调节点 flags=00 普通、01 过程、03 纯值且可作过程。位 0 准 Call，位 1 准 coreCall 且必有位 0，02 或高位非法。入口位不授予路由权限。需局部帧的根也带描述。
- 位 0 置位时从记录偏移 `4+8×sourceCount` 写 `signatureId:u32, localCount:u32, localTypes:u8[localCount]`。签名非零且为 kind 5 role 8。localCount≥arity。类型表下标 i−1 对应 **1 基槽 i**，只准 1/2/3。前 arity 槽逐项与形参同型，其余初始化 0、空串或 false。
- 调用者按原顺序求实参各一次，传值到新帧 1..arity，递归不共用。持久 #DIM 走宿主。Call 保存 next、目的槽和返回类型。Void 只准目的 0。其余结果可丢弃或写同型可写槽一次。子 Return 弹帧，根才结束。异常不写不前进。不得隐式改 RESULT/RESULTS。
- `Effect(capability=0)` 恰一参，`locals[destination] = eval(args[0])`，目的 1..localCount 且同型可写。右侧按旧值求一次，失败不改槽。赋值本身不查 kind 6、不调 IAtomicHost，右侧读绑定仍验权。
- Expr 前缀树以 u8 标记。0 无值，1 接 i64，2 接文本引用，3 接布尔 u8，4 接 `readBinding:u32 + List<Expr>`，5 接 `local:u32`，6 接 `operator:u8 + List<Expr>`，7 接 `pureBinding:u32 + List<Expr>`，**Expr.tag=8 coreCall** 接 `target:NodeRef + List<Expr>`，直接取非 Void 返回值。
- coreCall 对全部可达分支、嵌套及递归环证明纯度。只准当前帧局部读写、计算、分支、返回、同纯调用和 kind 6 mode=1 宿主纯读。每次现读，禁止跨调用缓存、提前读、Say、Interact、Pool、非零 Effect、mode 2…7、RAND、借用写和跨桥。#FUNCTION 声明本身不够。
- 不能证明纯度时仅在保序和短路可证的条件下拆显式 Call，否则 `SPEC_CONFLICT`。整包导入逐边验入口、参数数量与类型、返回、目的、局部描述、传递纯度。按需载入在发布块前复核或复用同包已验结果。环按入口去重。目标必须为 kind 1，位 1 入口不得返回 Void。无效一律 `PACK_DECODE`。

|operator|输入与行为|
|---|---|
|1–5|I64 加、减、乘、除、余，保持原生溢出、错误与求值顺序|
|6 / 7|`==` 与 `!=` 为同型 I64 × I64、Text × Text、Bool × Bool → Bool。文本严格按 UTF-8 原字节，不归一化、不折叠大小写、不跨型|
|8–11|整数小于、小于等于、大于、大于等于，返回 Bool|
|12–15|12 短路与、13 短路或、14 逻辑非、15 整数负号|
|16|`?:` 为 `(Bool,T,T) → T`，T 取 I64、Text、Bool，两支同型，只求值选中支|
|17–20|64 位二补码按位与、按位或、按位异或、按位非，二元两侧均求值|
|21 / 22|左移丢高位低补零，右移算术扩符。实际位数 `count & 63`，包括负数。0/64→0，65→1，−1→63|
|23|显式 Text × Text → Text，保持空串与换行，禁隐式数转文、Void 当空串|

14、15、20 一元，16 三元，其余二元。显式栈限于记录边界，截断、编号、类型、元数错误均拒载。表达式禁止隐藏外部写、抽取、重入或等待。

## ETWKJ001 二进制 v1

固定小端，偏移从文件起点 0 起，区间左闭右开。u8/u16/u32/u64 表示无符号定宽整数，i64 为二补码。文本是严格 UTF-8，无 BOM、无隐含 NUL，按字节长解码。禁止自动换行、Unicode 归一化或文化相关排序。结构体无隐式填充。哈希字段为 32 个原始字节。两端均用带溢出检查的无符号加乘，计算范围后才分配。未知版本、标记、非零保留字段一律拒绝。

|结构|偏移及字段，括号内为字节数|
|---|---|
|Header 128 B|0 magic(8) ASCII `ETWKJ001`，8 major u16=1，10 minor u16=0，12 flags u32=0，16 fileBytes u64，24 dirOffset u64=128，32 dirBytes u64，40 sectionCount u32，44 blockCount u32，48 requiredCaps u64，56 dirSha256(32)，88 hostAbiAndTablesSha256(32)，120 reserved(8)=0|
|Section 64 B|0 kind u16，2 flags u16=0，4 count u32，8 offset u64，16 length u64，24 stride u32，28 reserved u32=0，32 sha256(32)。摘要覆盖本区恰好 length 字节|
|Block 64 B|0 id u32，4 kind u16，6 codec u8，7 flags u8=0，8 offset u64，16 stored u32，20 decoded u32，24 depStart u32，28 depCount u32，32 storedSha256(32)。摘要覆盖存储字节，长度检查先于解压|
|Route 32 B|0 domain u32，4 actorNO u32，8 author u32，12 eventClass u32，16 eventKey u32，20 variant u32，24 block u32，28 entry u32。前六项作无符号字典序唯一键。角色槽不写入此键|
|NodeRef 8 B|0 block u32，4 node u32。均为一基。仅可空引用可取 (0,0)，半空非法。引用语义节点，不以指令位置加偏移推算|

目录 5 项，按下表各一次，紧随头部，占 [128,448)。dirSha256 覆盖这 320 B。按目录次序紧排各区，再按块 ID 递增紧排数据，不留尾字节。空区指向下一可用字节。count×stride=length，ID 不复用，不允许同键覆盖。

|kind|stride|记录语义|
|---|---:|---|
|1 BLOCKS|64|blockCount 条 Block。id 连续 1…N，定位用 id−1。不得把旧标签对象或所有正文挂在根目录|
|2 DEPS|4|连续 u32 块号。depStart 为零基记录索引，depCount 为个数。每个切片升序唯一，无自引用。只列当前块解码立即需要的数据，禁止把全部未来分支设为启动依赖|
|3 BOOT|4|按加载顺序的唯一启动块 ID。只含可交互首屏和必要契约。脚本跳转、可选作者、首次访问事件由引用延迟打开|
|4 ROUTE_ROOT|32|每页首条 Route 的前六键，末两字段依次改存页块 ID 和本页 Route 数。叶页不重叠。二分取不大于查询键的最后一页，页内精确匹配，禁止缺作者时改键|
|5 CATALOG|8|按 (catalogKind,page) 排序的 `catalogKind:u16, reserved:u16=0, block:u32`，page 为同类记录的一基次序。1 符号/签名、2 绑定描述、3 来源。冷页按需验证|

- kind 1 核心、2 兼容、3 正文、4 路由叶、5 符号与签名、6 绑定、7 来源。目标 64–256 KiB，允许小末块。stored 和 decoded 均为 1…262144 B。codec 0 原样等长，1 独立 zlib DEFLATE 单流，不用预置字典，验尾，拒多流和尾随。无收益写原样。
- 按语义边、组、文本片段或页拆大单元，不截字符、不新增等待或抽取。叶页为 count×32 B，页首键同根，末键小于下一根键。其余块 `recordCount:u32 + offsets[recordCount+1]:u32 + records`。相对 records 起点，首 0、严格递增、末为记录区长度，每条完整消费。
- DataRef 为 `block:u32,record:u32`，均一基，核对块类型。文本记录直接存非空严格 UTF-8，空文本用空引用，外层类型区分无值。
- kind 5 `id:u32, role:u8, byteLength:u32, name:bytes`。按类型及 UTF-8 原字节排序，0 仅公共或无值。role 1…10 为域、作者、事件类、事件键、变体、绑定名、来源路径、接口签名、格式、旧系统字段。公共 actorNO=0xFFFFFFFF。签名 ASCII `(I64,Text)->I64`、`()->Void`，类型仅 Void/I64/Text/Bool，Void 只作返回。禁按名字反射。
- kind 6 `id:u32, nameId:u32, signatureId:u32, mode:u8, scope:u8, permission:u16, owner:u32, limit:i64`。id 从 1 起。mode 1 纯读、2 宿主局部写、3 受控状态、4 原子服务、5 兼容调度、6 呈现、7 宿主随机。scope 1 会话、2 当前人物槽、3 角色身份、4 公共、5 既有 Mod 所有者。permission 位 0/1/2 读/写/调用，其余零。owner 0 宿主公共，limit 0 标量，否则为授权容量。主机按可信表核对，包不能扩权。
- kind 7 `pathId:u32, sourceSha256:32B, first:u32, last:u32, occurrence:u32, byteStart:u64, byteEnd:u64`。每个行为和旧服务入口保留有序来源，拆合及公共块指真实上游。
- kind 2 只给 N01Compat。前缀同核心但 tag=1、flags=0、无入口描述，接 `binding:u32, List<LegacyItem>`。单项 `opId:u16, source:DataRef, payload:LegacyValue`。操作与类型 ID 按 D1 各类型内原行序从 1 编号，绝不因有 ID 获权。
- LegacyValue 的 u8 标签 0 空、1 i64、2 文本引用、3 布尔 u8、4 值列表、5 `typeId:u16 + List<(fieldId:u32,LegacyValue)>`、6 已绑定目标 u32。字段用 role 10 严格递增，集合及类型匹配。禁止原代码串、动态字段派发、通用 Builtin 和 JSON 文档。仅限已审旧系统内部不可拆的操作，不能表达报 SPEC_CONFLICT，不扩写 v1。
- requiredCaps 位 0…5 为核心、兼容、按块压缩、计时交互、受控状态、来源索引。位 0 和 5 必有，用到的能力必声明，其他位清零。主机对 ABI 描述、路由冻结指纹、可信能力表和 CSV 清单按相对路径 UTF-8 字节排序，逐项连接 `pathLen:u32 + pathBytes + sha256:32B` 后计算 hostAbiAndTablesSha256。
- 离线构建同卷暂存、全验后原子发布。首次导入验全文件与来源，复用已有可信版本存储，仅保存运行所需身份 `format=ETWKJ001, fileBytes, packageSha256, headerSha256, dirSha256, hostAbiAndTablesSha256, sourceManifestSha256, contentRevision`。包身份取完整原字节摘要，禁止采信随包自报许可。
- 冷开稳定只读句柄，验身份、版本、头、目录、访问区、BOOT 与绑定。页和块先比父摘要再限长解码、验引用。路由根与叶二分精确命中。活动帧、等待、引用持有租约，空闲页可逐出，持久状态不随页重置。未访问角色独占正文实读 **0 B**。
- 拒载码 `PACK_MISSING` 缺文件、`PACK_VERSION` 签名/版本不合、`PACK_CAPABILITY` 必需能力不合、`PACK_BOUNDS` 范围溢出、`PACK_DIGEST` 摘要错、`PACK_ROUTE` 路由冲突、`PACK_DECODE` 记录/flags 非法。效果前拒绝，给包、块、偏移、事件、源行和阶段，不换旧包。

## 四条性能红线

|项|放行事实|
|---|---|
|体积|全量 ≤171 MB，即 **171,000,000 B**。口上、公共逻辑、兼容、目录、来源、字典、运行身份与必需旁文件全计。分母 2,556 ERB 共 171,746,037 B，另 45 ERH 共 48,788 B。目标原 ERB 50%–80%，设计点 130 MB，更小先查保真|
|冷启动|同机同配置，开发和挂载各 5 对冷开，每对先测 T_host 再重新冷开测 T_full。A 要求 T_kojo ≤350 ms，五轮按原精度升序 **x4 ≤350 ms 且 x5 ≤400 ms**，任一越限否决。每个 >350 ms 样本均须有 OS 或磁盘归因，缺证据不通过|
|常驻|完整端减同场景空宿主，进程树共享页去重，含托管、原生、映射驻留和子进程。任一稳定窗口最大增量 **≤300 MiB = 314,572,800 B**。另报峰值。禁强制 GC、清工作集或搬到子进程|
|热路|常量 Regex 有界复用，非空稳态命中率 100%，新构造 0。路由临时字典、数组、字符串拼键各 0 次、0 B。只扣最终必需文本对象。实测核心旧机回退与字符串二次解释均 0|

- 同一单调时钟记录用户入口首进程至真实首屏已绘制、初始化完成且可操作的最晚时刻。完整端还须完成索引、启动块与绑定。空宿主仅关闭口上及其引起的工作。每对记录两端冷条件、后台竞争、频率和 ticks，禁止预热、丢轮、补快轮或用首次点击藏加载。
- 完整端索引校验、启动块 I/O 与解码、绑定及其准备和同步等待取区间并集 U_full。空宿主只扣有对应依据的同工作并集 U_base，无则 0。`T_kojo = 1000 × (U_full − U_base) / clockHz`。不扣整个 T_host，配对总差仅排查漏项。负值、无法证冷或缺对照报 `MEASURE_INVALID`，双轨未验。
- B 按每次 `T_full ≤ 1,000 ms` 如实判定，任一超时 B=FAIL。任何 `T_host > 650 ms` 都单列 Godot/.NET 空宿主优化，给分项、归因、复测入口。仅当每个 B 失败轮自身都满足此条件且证实宿主原因，其余指标通过时，**B 不阻断容器验收**。同轮 T_host ≤650 ms 却超时仍否决。不得把 B 失败写成首屏达标。
- W3 测当前同可达事件和五个窗口。W5 用修复后的同一全量包重测八个窗口。延迟和吞吐只比较同工作量，核心处理耗时须低于原引擎且吞吐更高，波动区间内不判优。

## Phase B 冻结墙

以下范围一律不在五工段内开发、计入完成或作为 Phase A 的先决条件。重新启动须另行明确范围。

|冻结范围|另行启动所需条件|
|---|---|
|AI 联网导演、外发预算、跨日分支记忆|离线输入与存档分支稳定，明确外发范围、用户许可、成本上限|
|Windows 无 SDK 安装器、净机验证、升级与发行回退|统一载入、存档方向与版本兼容有证据|
|版权法务清单及正式再分发|发布范围、候选与材料来源明确，可逐项核使用权|
|第三方规则包单事件覆盖|内置多作者与既有 Mod 隔离通过，另定覆盖粒度、顺序、冲突和撤销|
|社区投稿、运维、第二维护者交接|作者格式、可复现构建、诊断与恢复流程稳定，有实际需求|
|W5 所列 Tier 2 特色玩法|逐组另行排期。来源保全与真丢编修复仍属 Phase A，延期不能充当废弃批准|
