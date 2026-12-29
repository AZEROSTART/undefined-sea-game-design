# 暗黑未来版（nocturne 5b0f53b）接入 Unity 默认实测报告

- 基线：干净发布提交 `507ca37` → 迁移提交 `13a555c`（`feat/unity-editor-control-clean`）→ 本次集成本地提交
- 目标：把 `art/keepers-nocturne` 5b0f53b 的 `art/first-level/nocturne/runtime/sixth.glb` 与 `nodes.json` 设为 Unity 默认运行时资产；不改浏览器默认资源、不改冻结规则夹具；重建独立 macOS Player 并保留真实截图与证据。
- 结论：**通过**。独立 macOS arm64 Player 构建成功（0 error / 0 warning），播放器自动巡检 1500×900 **60/0**、1280×800 **49/0**、1024×768 **49/0**；Editor 自检 **62/0**、URP 离屏渲染 **13/0**、Editor 控制真实 Input System 实测 **89/0**。

## 1. 接入改动

| 项 | 内容 |
| --- | --- |
| Unity 默认 GLB | `unity/SixthSeat/Assets/StreamingAssets/Mixiang/sixth.glb` ← `art/first-level/nocturne/runtime/sixth.glb`（sha256 `2b1bc9b700e124c75a8c430515c67a4d9b098999e3f9dad9a2efdf8f8717857e`，5,179,860 B） |
| Unity 默认节点 | `unity/SixthSeat/Assets/StreamingAssets/Mixiang/nodes.json` ← `art/first-level/nocturne/runtime/nodes.json`（sha256 `a99e3f9fa9f201d4eaae8bd486e6892a2e344c3f78d506f00892447ce90db3af`，21,978 B） |
| 重建源文件 | 新纳入 `art/first-level/nocturne/runtime/sixth.glb`、`nodes.json`（来自 `art/keepers-nocturne` 5b0f53b），供干净检出时 `tools/sync_runtime_assets.sh` 只读同步 |
| 同步脚本 | `tools/sync_runtime_assets.sh` 改为从 `art/first-level/nocturne/runtime/` 同步并校验上述两个 SHA-256；`replay-suite.json` 仍从原冻结夹具路径同步并校验 `63ed9ceb…` |
| 资产断言 | `SelfTest.cs`、`Autopilot.cs`、`MixiangEditors.cs` 硬编码统计更新为 nocturne：31 网格节点、284,352 三角面、151,753 顶点、42 材质、141 子网格；`SelfTest` 新增 `glb-smoked-quartz-transparent` 校验（`Smoked quartz`：_Surface=1、_ZWrite=0、alpha≈0.53） |
| 文档 | `README.md` 更新暗黑版来源、统计、透明材质说明、输入后端（Both）、验证结果与历史证据说明；新增本报告 |
| 证据 | `docs/reports/editor-selftest-report.txt`、`editor-render-report.txt`、`player-autoplay-report.txt`、`player-autoplay-1280x800.txt`、`player-autoplay-1024x768.txt` 与 `docs/screenshots/` 全部由本次真实运行重新生成；`docs/editor-control/` 由 `tools/verify_editor_control.py` 重新生成（含 `run-summary.json`、10 张截图与脱敏 `evidence/`） |

**未改动的范围（哈希核对一致）**：

- 浏览器默认 `art/first-level/runtime/sixth.glb` / `nodes.json`：`01010c07…692b3a` / `93b4fb1a…6e26a`（未改）
- 浏览器运行时 `rule-engine/editor/public/runtime/sixth.glb` / `nodes.json`：同上（未改）
- 冻结规则夹具 `rule-engine/test/fixtures/cross-engine/v1/replay-suite.json` 与 `Assets/StreamingAssets/Mixiang/replay-suite.json`：`63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`（未改）
- 玩法、规则、场景、玩法测试逻辑未改；只更新资产统计断言与文档/截图证据。

## 2. 重建脚本与产物

```sh
sh unity/SixthSeat/tools/sync_runtime_assets.sh
# synced sixth.glb sha256=2b1bc9b7…17857e
# synced nodes.json sha256=a99e3f9f…db3af
# synced replay-suite.json sha256=63ed9ceb…e03844

cd unity/SixthSeat
sh tools/verify_all.sh
```

- `verify_all.sh` 实测结果：
  - 编辑器进程内自检：`MIXIANG_UNITY_EDITOR_SELFTEST_RESULT PASS passed=62 failed=0`（含 `glb-materials-42`、`glb-triangles-284352`、`glb-smoked-quartz-transparent`、`replay-verifier-ok diffs=0 checked=24774`）
  - 编辑器 URP 离屏出图：`MIXIANG_UNITY_EDITOR_RENDER_RESULT PASS passed=13 failed=0`（5 张 1500×900）
  - 独立 macOS arm64 Player 构建（`Builds/SixthSeat.app`，被 `.gitignore` 排除不入库）：`MIXIANG_BUILD_RESULT result=Succeeded ... totalSize=90593602 totalErrors=0 totalWarnings=0 duration=00:00:27.64`
  - 1500×900 播放器自动巡检：`MIXIANG_UNITY_AUTOPLAY_RESULT PASS passed=60 failed=0`（11 张 `player-*.png`）
  - 1280×800 与 1024×768 自动巡检：各 `PASS passed=49 failed=0`
- Editor 控制实测（暗黑版默认，`python3 tools/verify_editor_control.py`）：**89/0**，含 Glass Box 编译错误与恢复、Hero/Survey 机位、真实 Input System 指针点击 3D `cup.05`/`cup.06`、点钟 5/6 异常、四槽组合 A 6/6、两级撤销、Console 0 error、MCP 只读探测与 `editor.quit --discard` 清理退出；10 张 1500×900 Game 视图截图位于 `docs/editor-control/screenshots/`。

## 3. 复测覆盖

- **双机位**：Hero 与 Survey 的 `player-*.png`（含 `player-08-survey-6of6.png`、`player-11-survey-bell-5of6.png`）、`editor-05-survey-6of6.png`、`docs/editor-control/screenshots/` 以及自动巡检的逐杯/逐机位点击与注视断言全部通过。
- **杯与钟**：两机位六杯逐一点击/注视、Hero/Survey 点钟 5/6 异常、第六杯落碟/悬空、保留/清空异常、玻璃钟 0.45s 双击门均通过；暗黑版 `cup.05` 在 Hero 仍可被真实指针直接点中（`docs/editor-control/screenshots/02b-select-cup05.png`），第五杯修复保留。
- **四槽与撤销**：真实 UI 点击拼四槽组合 A，两响 5/6 → 6/6（哈希 `386fd55ae8e4…` → `ebbda346a159…`），撤销回 5/6（cup.06 落碟、四槽回载）、再撤销回 S0（四槽空）、重开回 S0 基线，全部通过；规则核心与冻结夹具哈希不变。
- **透明层**：42 材质中 2 个 BLEND——`Crystal`（0.38）与 `Smoked quartz`（0.53，用于第二席 `RT_Guest_02`），均透明队列 3000 / ZWrite Off / Cull Off；两机位真实截图中桌面/玻璃钟/工牌/烟晶面罩混合正常，未发现排序伪影（静态帧目视 + 材质/队列审计；动态机位与全部像素未穷尽）。

## 4. 性能对比摘要（同机 M5 / Unity 6000.7.1f1，试装阶段前后对照）

| 指标 | 默认旧版 | nocturne 新版 | 变化 |
| --- | ---: | ---: | ---: |
| GLB / 三角形 / 材质 / 子网格 | 2.07 MB / 133,936 / 18 / 108 | 5.18 MB / 284,352 / 42 / 141 | ×2.50 / ×2.12 / ×2.33 / +30.6% |
| GLB 加载中位 | 18.49 ms | 37.06 ms | +18.6 ms |
| CPU 拾取均值 Hero / Survey | 0.74 / 0.59 ms | 1.52 / 1.19 ms | 约 ×2；最坏 3.43 ms |
| 60 帧上限下 Play FPS | 58.50 | 58.59 | 上限处无可见下降 |

CPU 拾取最坏 ~3.4 ms、均值 ~1.5 ms/次，远低于 60Hz 单帧 16.7ms 预算；启动加载多 ~19ms。未做完整 GPU/内存 Profiler 基准，batchmode 无 vsync 不限帧采样噪声大未作为结论，目标设备 GPU 余量仍需另行验证。

## 5. 截图与证据索引

- 播放器真实运行截图（本次 nocturne 默认，1500×900）：`docs/screenshots/player-01-s0-initial.png`、`player-02-focus-cup06.png`、`player-03-bell-5of6-anomaly.png`、`player-04-undo-s0.png`、`player-05-combo-a-four-slots-ready.png`、`player-06-combo-a-first-5of6.png`、`player-07-combo-a-second-6of6.png`、`player-08-survey-6of6.png`、`player-09-undo-combo-a-5of6.png`、`player-10-restart-s0.png`、`player-11-survey-bell-5of6.png`
- 编辑器 URP 离屏出图（本次 nocturne 默认）：`docs/screenshots/editor-01-s0-0of6.png` … `editor-05-survey-6of6.png`
- Editor 控制真实 Input System 截图（本次 nocturne 默认）：`docs/editor-control/screenshots/01-s0-initial.png`、`02-select-cup06.png`、`02b-select-cup05.png`、`03-bell-5of6-anomaly.png`、`04-undo-baseline-s0.png`、`05-combo-a-four-slots.png`、`06-combo-a-first-5of6.png`、`07-combo-a-second-6of6.png`、`08-undo-combo-a-5of6.png`、`09-undo-to-s0.png`
- 结构化报告与证据：`docs/reports/player-autoplay*.txt`、`editor-selftest-report.txt`、`editor-render-report.txt`、`docs/editor-control/run-summary.json`、`docs/editor-control/evidence/`
- 历史保留：`docs/reports/editor-play-report.txt`、`real-input-regression.md`、`docs/screenshots/editor-play-*.png`、`real-*.png` 为 507ca37 发布基线（旧版人物）的历史证据，本次未重跑图形 Editor Play / CGEvent。

## 6. 局限

- 未重跑图形 Editor Play 与系统级 CGEvent 回归；暗黑版真实输入验证使用 Editor Play 的 Input System 模拟指针/键盘 + 独立 Player 自动巡检（走 `HudUI.ProcessCanvasPointer` 与 `Perform*` 同一真实输入路径）。
- 透明排序为两机位静态截图 + 材质/队列审计，未覆盖相机/角色动画与全部像素；烟晶面罩属于 `RT_Guest_02` 混合材质 renderer，CPU 拾取按 guest.02 实体遮挡处理（当前两机位不遮挡任何杯/钟中心）。
- 未做目标设备 GPU/内存 Profiler 与 Windows/Linux/IL2CPP 验证。
