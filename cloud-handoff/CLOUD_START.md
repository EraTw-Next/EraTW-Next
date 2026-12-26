# EraTW-Next · Phase A 云端接续（2026-12-27）

这是简报交接件，不是可运行游戏包，也不包含源码、原件、凭据或存档。先读 `dot-briefs/23-c02c3eb-final-boot-leaves.md`（c02c3eb 历史基线，静态枚举不等于冷启动实经），W4 接线依赖见 `dot-briefs/15c-w4-abcd-wiring-order.md`。

## 本地版本

分支 `codex/phase-a-local-only`，未推送。两个 dot 提交已按序摘取，仅增加五个文件，不代表 W4 已启用：

- `5cc5f2e542f11b49744a27f49d80b13962bd00ad` → `675fa28fa5c25afa2abe6d4b71cad6d8f9a3d7cb`：`tools/n01/w4c_sender_closure.py`，`prepare_sender` 在私帧重定位前处理发送者叶。
- `ee49b4ce618c3fb709099d1899029600442e5c4c` → `d330595fce8002be2152a48068eb756eae01265c`：`tools/n01/w4_abcd_facade.py` 的 `prepare_inventory`、`project_command`、`encode_layout`、`publish` 与 `integrations/gemuera/KojoHost/W4AbcdFacade.cs`。四个 Python 入口不替代宿主接线。

**快照区别：** `d330595` 不含本地 S17 的 18 个未提交改动。下列坐标以此 HEAD 为准，括号内为本地恢复后工作树；移植时优先按方法名定位。仅有提交版时不能声称包含 wave69 或后续修复。

## 云端待补的两处 C# 接线

1. **W4C 发送者实参 → 受信根局部槽（15c H08–H10）。** 从 `integrations/gemuera/Process.NextCheckpoint.cs:73` 的 `NextRunKojo` 追到 `integrations/gemuera/KojoHost/KojoSession.cs:350` 的 `Start` 和 `integrations/gemuera/KojoHost/KojoSession.cs:598` 的 `Run`（工作树 357/605）。在 `packages/kojo-core/Execution.cs:121` 的 `Dispatch` 内，根建立点 `packages/kojo-core/Execution.cs:141` 仍用 `Frame.Create(program, entry, [])`。仅真实发送者已选定子项、身份/原件摘要/行/owner/槽型和值数匹配且深度为零时，允许一次性注入有类型的根局部值。栈内保持带参 CALL，普通 Start、Continue/Resume 不注入；不改 v1 签名。未接通前保持 `tools/n01/w4_abcd_facade.py:155` 非空布局不发布，不能用零或空串代替实参。
2. **W4D K59 日常按钮来源（15c H03）。** `integrations/gemuera/KojoHost/PackageSession.cs:316` 的 `ButtonInputAt`，在 `integrations/gemuera/KojoHost/PackageSession.cs:318` 取得 `WaitSource(cursor)` 后、原有七个事件钉点前（工作树 470/472），接 `integrations/gemuera/KojoHost/W4AbcdFacade.cs:7` 的 `W4AbcdFacade.DailyButton(source, fallback)`。只识别日常系 72/458/824 的完整原件钉点，保留其余事件路径。输入仍须经过当前前台等待、WaitKey、代际和选项校验，不能绕过过期输入拒绝。

## 接续门槛

W3 最近实测为 **修复前 wave69**：113334/120658，较 wave68 +12、损失 0，`full=2`、`titleBound=false`，没有 `native.etw`。标题首拒 `SYSTEM_TITLE:115 → EVENTFIRST:30 → USERSHOP:397 → Show_Setting:321 → MACRO_PRESET_SET:823`，位于 `ERB/DLC/实用设置补丁/实用设置.ERB`。另留 K69 动态覆盖、名单共享 REF 与 NF 许可问题。后续 K11 冻结臂、宽帧验证和写入顺序修复仅有定向与增量构建证据，未重新全包。禁止用历史统计替代新快照实测。

先取得对应源码快照和授权的只读输入，继续 W3。仅 `full=0`、分母 120658、无损且生成实包后才进 W4，接线后跑实包 `scan_routes`。W5 尚未启动，未核 `PA_REF`、`PA_BUNDLE`、`PA_REV23` 与 Godot 同构建；不得把缺项标 PASS。禁止推送或改动 dev、前端在途树和只读源。
