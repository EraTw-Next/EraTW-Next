# 003：规则包在作者端组合，玩家端明确选择

运行中的 N01 只接收已验证的单个 IR66 包。社区规则不能通过媒体目录扫描、游戏内调试或 Agent 授权自动执行。`native` 仍由原存档管理，`none` 不换存档分区。`required` 必须另行审阅、构建并授权；不要从待安装的下载中照抄审批 ID。

## 作者端

每个独立目录仅含 UTF-8 `manifest.json` 和 `rules.erb`。示例：

```json
{"schema":1,"id":"garden.notes","name":"Garden notes","version":"1","kind":"rules","save_binding":"required","requires":{},"conflicts":[],"load_after":[],"capabilities":["rules.command","rules.event","rules.lifecycle"],"entry":{"commands":[{"number":801,"label":"Garden","function":"MOD_GARDEN"}],"events":{"EVENTSHOP":"MOD_SHOP"},"lifecycle":{"EVENTFIRST":"MOD_START"}}}
```

```erb
@MOD_GARDEN
PRINTVL DAY
@MOD_SHOP
PRINTL Garden shop
@MOD_START
PRINTL Garden started
```

在可信源码树运行 `python -B -m tools.n01.rule_profile build`。`--source` 为与底包清单逐字节匹配的本地作者输入根，`--base` 指向原生包，多个 `--package` 一次提交，`--output` 指定全新目录；有变体时重复 `--method-source` 明确选择与原包一致的定义。预检合并同因失败；在临时副本内按硬依赖、可选顺序及 ID 排序后统一转译。菜单指令注册到 `OPTION` 已验证的数字分派点；事件在原处理器前运行。没有唯一锚点、编号冲突、原有绑定变化就拒绝。支持字面输出、局部整数计算、条件及读取 DAY/MONEY；不导入任意 CALL、文件操作、新存档字段或脚本插件。

## 玩家端

在 `tools/run_mounted_trial.py` 原命令后同时提供 `--rule-profile`（组合目录）和 `--approve-rules`（来自独立可信构建的收据 ID）。可与 `--check`、`--list-recovery`、`--recover` 搭配。收据是组合身份，不是作者签名。启动前重核底包、组合内容和原有 CSV，使用独立副本；不提供两个参数即回到底包。切换只在启动时发生，不替换安装文件。

`python -B -m tools.n01.rule_profile migrate` 只允许将指定的原生代复制到全新的玩家目录：`--game`（含 CSV 的目录）、`--base`、`--data-root`、`--generation`、`--output` 和两端 `--from-id`、`--to-id`。规则端还要指定 `--from-profile` 或 `--to-profile`；无组合的一端用基包摘要。两端须为同一基包、相同实际表及相同持久化布局。数据仍是不透明原生槽，导出不是实机读档证明。不同布局、损坏代、已有目标、等待点档和中断会话不自动迁移。包含 `ETNMOD01` 头或尾标记的持久 Mod 槽（包括单边损坏标记）禁止跨规则包复制：模块版本绑定运行包摘要，当前没有经过验证的模块状态迁移器。停用或回退时重新选择原组合及其原数据目录，绝不重写原槽。

## 内置修复：反击行动过滤

作者端 `build` 可单独指定 `--counter-filter`，也可与其他规则一次组合。仅匹配旧版 OPTION 中调试 97 错调缺失料理函数的前像，重接底包已有的过滤器，同时将其选择上界限制在 150 格表的有效下标内。入口仍须原生调试模式；这与 Agent Developer 的授权无关。没有更换原始文件，也不保证全局选项跨独立试玩会话持久化。新版已有不同实现时不适用。热修页仅能预览和恢复当前 COM300 具名单句，不支持热替换 ERB 或规则组合。
