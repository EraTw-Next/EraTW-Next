| 合流裁决 · 2026-12-26 22:04 UTC 快照 | 实测结论 |
|---|---|
| #264 主线 M | `origin/codex/phase-a-local-only@0b38263cb88a6544ea6a373981156103c0f83cb0` |
| #265 RC R | `origin/feat/phase-a-rc-prep@8763d2f83c62f609d10ac735208518425f3c2a1c`；末笔只有下面两个测试文件；父提交 R′ 为 `f392dfed899ea7ce57ceffd61d3a6a35b4aa2940`。 |
| #266 前端 F | `origin/feat/frontend-media-shell@58c128740dff254e770c4966bf0836c2f32da8a3` |
| **最新三头不能直接零冲突合入** | **1** 个 Git 标记冲突，另 **1** 个自动合并会制造重复编译项的文件。调换顺序不能消除。以下只读演练不创建合并提交、不改三分支、不代表运行验收。 |
| 重现 | 已同步远端；仓根运行 `python3 -B -m tools.signoff.merge_readiness --mainline origin/codex/phase-a-local-only --frontend origin/feat/frontend-media-shell --prep origin/feat/phase-a-rc-prep`。工具将 merge-tree 对象写到临时目录，不动索引或引用；当前预期退出 1。 |

| 两两 / 累积 merge-tree | 共同祖先 | 两侧改动路径数 | 同改 / 冲突 | 结果 |
|---|---|---:|---:|---|
| M + F | `020b7a9` | 80 / 275 | 0 / 0 | 干净，树 `0b6ed0844f1e36d71b422eaf14f7704d6bf78120`。 |
| F + R | `020b7a9` | 275 / 30 | 0 / 0 | 干净，树 `6af9882bbe5537e772ee7675be558c7ed3e3b48f`。 |
| M + R | `98faebe` | 72 / 21 | 2 / 1 | `Program.cs` 冲突；先合这两条即中断。 |
| (M + F) + R / (F + R) + M | `98faebe` | 347 / 21；296 / 72 | 均 2 / 1 | 同一处 Git 冲突；两个结果的项目文件均含两条 PatternCache 编译指令。 |
| (M + F) + R′ / (M + R′) + F | `98faebe` / `020b7a9` | 347 / 19；93 / 275 | 均 0 / 0 | 排除等价末笔后两条顺序同树 `26c9f77203b66ba13cec508d8efe7ed2930c8dd1`；PatternCache 恰好一条。 |

| 精确冲突坐标 | 根因 | 以后在获准集成枝的解决方式 |
|---|---|---|
| `tests/kojo-core-tests/Program.cs`，M:193–202；R:193–204 | 同一 service-89 用例重写：M 用实际 `NativeSites()` 与绑定号；R 构造合成时钟站点。二者都验证正例，并拒绝即使明确列入许可的错误别名、错行、错操作、错负荷。 | 取 M 的真实站点及全部负例；不要还原旧的松散 service/clock 键。实表：M `integrations/gemuera/N01Compat/CompatDispatch.cs:1915–1937`。 |
| `tests/kojo-core-tests/KojoCoreTests.csproj`，M:21；R:22 | 同一 `Compile Include="…/KojoHost/PatternCache.cs"` 分别插在长 Include 前/后。Git 无冲突标记，自动结果却引入两次。 | 留 M 的单行，不把 PatternCache 并入隔离用的 `ReaderSources`。不要对整个仓库用 ours/theirs。 |
| **推荐顺序** | 先 M 封正式 W3/W4，接 F，再接 R′；两个修复的唯一代码差分即以上两文件，M 已实现 RC 末笔的测试意图。该路线保留 R′ 的全部生产代码，**不会**把 R 末笔标为已合。 | 如必须保留全部 PR 历史，未来可在独立集成枝接完整 R，仅对上述两文件选择 M、复核同一结果树；不改写提案分支。本次未合入任何分支。 |
| 新提交须重算 | 上述无冲突树仅对钉住的三个 SHA 有效，不含未来的 dot/rc-*。 | 再运行表头命令；不能用历史“零冲突”代替本次预演，也不能用文本合流代替正式实包。 |

| w3tail 静态交叉核对（#264 为 0b38263） | 已有路径 / 不可重复计数的边界 |
|---|---|
| 三枝来自同一 `250ac4d`，每枝仅新增同名 3 文件 | `tools/n01/w3_tail_15ab.py`、`integrations/gemuera/KojoHost/W3Tail15ab.cs`、`tests/test_w3_tail_15ab.py` 在 M 均不存在：逐路径重叠 **0/3**，不等于零语义重叠。三份不能叠摘；以下不把历史 61/35/31/19 换算成实际解锁。 |
| 私有实参、内建、尾跳 | M `tools/n01/binary_pack.py:1867–1879,4195–4198` 保留 BareActuals 槽位并接 I64 尾跳；`terms.py:908–949,1218–1248,1516–1524` 已有 VARSIZE、模板号及特定常量 MATCH。候选放宽所有表或引用不属已证授权。 |
| 复合写轴、历史阴影 | M `tools/n01/kojo_core.py:770–804` 只合并可证等价轴；`w3_s16_boot_tail14.py:42–84` 是受限写序规则，不能据此放宽任意动态写。M `kojo_candidate.py:1812–1822` 保留旧 ERB 诊断并仅在固定原件根跳过首拒，不能引用到 .story、移动根或未验证数据。 |
| 发送者 | M `tools/n01/w4c_sender_closure.py:69–116,119–159` 已有体位、M:1、CEVENT、系统 COPYCHARA 的窄适配；**有模块不等于生产入口已接**。M `kojo_relink.py:303–323` 只接指定源站点及 try-form/try-form-args，不足以证明 :1244 的 TRY/CATCH；历史两个单叶见 `cloud-handoff/dot-briefs/15b-w4c-sender-blockers.md:57,72–74`。 |

| 旧候选 | 可复用差分与边界 | 裁决（仅建议，未删除引用） |
|---|---|---|
| 4052 · `bfa5ece552f79147dbccd2413325c9c50a4db995` | `w3_tail_15ab.py:193–215` 钉住 K49 原件摘要、:1244 的 COUNTER 实参和 :667/:696 的有限命令集合，可作负例依据；不是开放模板的完整分派。其 C# `:45–60` 自行按 key 做 List.Sort，不证明相同 key 时与 E 完全同序。 | **退役整枝，不摘入**；归档快照留上述证据。优先用 f0d1 的在场作者解析和 E 排序，不把自建排序当既有修复。 |
| d01f · `8be38703fceef009142a49d1afcee74beca06081` | `w3_tail_15ab.py:16–22,117–149,179–215` 的实参、尾跳与旧 ERB 通行目标已覆盖；其逐源摘要/行白名单有迁移原件根的参考价值。候选在 `:243` 明列 :1244 与 QOL_SORT_LIST 未解。 | **退役整枝，不摘入**；若需让仓外原件根享有受限历史豁免，归档中只借 `:179–215` 的身份验证，不改编辑器边界。 |
| f0d1 · `c54da24be25de8829fb1256aa81ecead36337efc` | `w3_tail_15ab.py:174–178,191–204` 只从已选作者/声明签名/存活块找 :1244，歧义拒绝；`W3Tail15ab.cs:45–71` 对 QOL_SORT_LIST:300/302/309 依当前系统帧调用 E 的变量查询和排序，校验私参身份与 REF。 | **保留，唯一优先捡漏枝**。按最新原件回放这两处后逐段移植，不整摘，不把候选的广域动态写、历史豁免或系统方法开放给 kojo-core；这两处是代码差分，不是已实测解阻。 |
| 删除门槛 | **0 枝**能证明逐项等价而无需保留证据；两个可退役的是实现路线，不是声称所有行为均已合入。 | 以后若要删 4052/d01f，先保有可恢复的完整提交/归档引用；本席未删除、改写或合入任一候选。 |
