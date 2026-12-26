# feat/phase-a-rc-prep · Linux 接力

代码快照 ba4d1ac，起点 98faebe。只在本分支工作。不要修改主线热文件、前端、原始资源或运行全量封包。
## 现状
- P1–P3 已提交。ZIP 只读实扫 4,491 项，磁盘 833,378,151 B。已接入 --live、观测覆盖检查与六项签收。
- P4 默认自包含，--external-runtime 可选。过滤 .als，复核 PA_GAME，挂载 F002，逐文件 SHA-256。仅 script_payload ≤ 171,000,000 B。
- 实际引擎、运行库、209 CSV、真实媒体和 174 页 F002 配微型 ETWKJ001，迁移后 Play.py --check 成功。未启动正式游戏。
- Windows 范围回归 170 通过，1 项符号链接权限跳过，37 子测试通过。Linux 隔离回归 122 通过，4 项缺外部输入跳过，符号链接通过。
- 主线 d330595、前端 b8a0414、RC ba4d1ac 两种顺序同树，零同改路径与冲突。临时合流副本 70 通过，16 子测试通过。分支变化须重测。
- 正式 native.etw、PA_BUNDLE、PA_REV23 和合格导入宿主仍缺。T_host 0/5，650 ms 判定未知。微型链路只过身份和体积门禁。
## 云端优先级
1. 最新决定尚未实现。将 PA_SOURCE/bad/bad_apple1.txt 至 bad_apple6572.txt 压缩只读打包，计入 script_payload。音视频和 resources.pak 仍属 media_assets。
2. 对齐 tools/signoff/package_rc.py 与 asset_budget_audit.py。复用 tools/n01/character_art.py 帧契约，防缺帧、篡改、重复计费与越界。
3. 对接前端 integrations/gemuera/Frontend/Shell/BadAppleSource.cs。隔离 ERATW_MEDIA_ROOT，保证离线读取首末帧、音频和场景归档。仅提交微型夹具。
4. 加回归覆盖审计、签收、迁移预检和临界字节数。真实输出放仓库外，禁止暂存媒体或 .planning/。
5. 另有主线遗留 tests/test_n01_launch.py:123。原始 ERB 齐全时 test_same_candidate 因 dispatch.try 缺已链接清单而报 PACK_CAPABILITY，98faebe 也复现。仅获准修的 CSV 用例已在 05fbc2a 单独提交，不改其他 W3 用例。
## Linux 仓库根执行
使用 Python 3.12+、pytest、.NET SDK 10 和 .NET 9 目标包及运行时。下面是续跑命令，迁云时未重跑构建。
```sh
python -B -m pytest -q -p no:cacheprovider tests/test_asset_budget_audit.py tests/test_probe_env.py tests/test_benchmark_kojo.py
python -B -m pytest -q -p no:cacheprovider tests/test_phase_a_e2e_unit.py tests/test_live_bridge.py tests/test_run_phase_a_signoff.py
python -B -m pytest -q -p no:cacheprovider tests/test_package_rc.py tests/test_signoff_portability.py tests/test_merge_readiness.py tests/test_n01_launch.py::LaunchTests
python -B -m pytest -q tests/test_package_rc.py::test_delivery_chain_with_real_miniature_etw
python -B -m tools.signoff.run_phase_a_signoff --dry-run
dotnet build tests/kojo-core-tests/KojoCoreTests.csproj -p:CheckReaderIsolation=true
dotnet test tests/kojo-core-tests/KojoCoreTests.csproj --no-restore
```
dry-run 缺实证预期退出 2。合流预演需三条提交均可见，主线封 W3/W4 后先接前端，再合 RC，重跑六门禁。
## Windows 真机补验
- 复核 Win32 JobObject、进程树退出和文件锁。在同版已导入的 Godot 4.7 Mono 宿主测五轮 T_host，记录各轮与 650 ms 比较。
- 正式包独立校验摘要，实跑双入口、W4 路由与 W5 故事往返。现代 UI 显卡实图、场景 GIF、Bad Apple!! 音画与 BGM 需真机核对。
