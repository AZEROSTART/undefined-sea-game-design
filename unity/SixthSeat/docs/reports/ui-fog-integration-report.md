# 第六席新 HUD × 黑雾布光集成实测报告

- 集成分支：`feat/unity-ui-fog-integration`
- 基线：`f94c2e9a8b8e4a7c071a694cf295543116f79300`（`art/sixth-seat-fog-light`，分层冷雾 / 瓷杯暖光 / URP 玻璃布光）
- 应用的 UI 增量：`adf85499bb0d1b24a2fcc1c3f624e25a162565f1`（`feat/unity-ui-controls`，新 HUD 默认收起 + 三尺寸 UI 回归）
- 集成代码提交：`f998f6c9a6c2168a0889291a81da94245e79269d`（本报告的文档/截图/证据在后续提交中）
- 结论：**通过**。新 HUD 与黑雾布光同时运行；Editor 控制三尺寸 **479 / 0**；本机 macOS arm64 Player 构建成功并实测 **1500×900 60 / 0、1280×800 49 / 0、1024×768 49 / 0**。

## 1. 集成范围与边界

- 新工作树独立于 `art/sixth-seat-fog-light`、`feat/unity-ui-controls` 与 `main`，未合并或改写任何原分支。
- 以 `f94c2e9` 为基础无冲突应用 `adf8549` 的 UI 增量：`Assets/Scripts/HudUI.cs`、`Assets/Editor/MixiangControlTools.cs`、`Assets/Scripts/Autopilot.cs`、`tools/verify_editor_control.py`、`README.md` 与 `docs/editor-control/` 证据。
- **美术设计未修改**：相对 `f94c2e9`，`Assets/Scripts/NocturneLighting.cs`、`Assets/Scripts/WorldView.cs`、`Assets/Resources/NocturneCrystal.mat`、`NocturneEmission.mat`、`NocturneMist.shader` 及全部 GLB/StreamingAssets 差异为空；`GameController.cs`、`RuleCatalog.cs`、`Mixiang.Rules.dll` 差异为空。
- 新 HUD：顶栏只显示中文目标进度 `x/6` 与双机位入口；左「观察与诊断」/ 右「规则四槽」默认收起，底部操作坞常驻，按需展开。
- 黑雾布光：`WorldView` 安装 `NocturneLighting`，保留 Hero / Survey 双机位、场景冷雾（全屏深度雾三角 `Sea mist` + `NocturneMist.shader`）、瓷杯暖光、发光/玻璃材质、Bloom Volume。两者在 Editor Play 与独立 Player 中同屏运行，见 §4 截图。

## 2. Editor 控制实测（Input System 真实指针/键盘）

命令：`cd unity/SixthSeat && python3 tools/verify_editor_control.py`

- 结果：`checks=479 failed=0 cleanup_verified=True exit=0`；独立 batchmode Editor（PID 与项目路径双重核对，`editor.quit --discard` 退出后实例消失）；未接触其他运行中的 Editor 实例。
- 覆盖 1500×900、1280×800、1024×768 三尺寸：
  - 新 HUD 默认两面板收起，仅核心入口可见；`UiHitTestJson` 验证收起时原左右面板列/舞台中央/顶栏下方放行，顶栏/底栏/操作坞拦截，展开后仅实际面板拦截、面板下方透明区放行。
  - Hero / Survey 双机位各六杯逐一点击选中 → 操作坞注视 → 移开；操作坞撤销/重开与 `Z`/`Backspace` 快捷键。
  - 四槽用真实指针点击 `slot2/3/4:add` 与字段 ◀/▶，从组合 A 草稿（`draftValid=true`、四槽均脏）敲钟首响 **5/6**、再响 **6/6**（`386fd55ae8e4…` → `ebbda346a159…`），撤销回到 5/6、再撤销回 S0，重开恢复基线。
  - 诊断面板六杯中文列表、保留/清空异常、6/6 中文进度、提示/目标摘要无英文调试字段；每尺寸 Play 中 Console 0 error。
- 结构化证据：`docs/editor-control/run-summary.json`、`docs/editor-control/evidence/`（120 个脱敏文件）、`docs/editor-control/screenshots/`（36 张：3 尺寸 × 12 张）。
- Glass Box：故意写入 `CS0029` 编译错误时 `recompile` 退出 6 且 Play 被拒；删除后恢复编译、Console 清零，均通过。

## 3. 本机 macOS Player 构建与实测

命令：`cd unity/SixthSeat && sh tools/verify_all.sh`（`ALL VERIFICATIONS PASSED`，退出码 0）

| 阶段 | 结果 |
| --- | --- |
| 1/5 编辑器进程内自检 | `PASS passed=62 failed=0`（含核心回放 24,774 项 0 差异） |
| 2/5 编辑器 URP 离屏出图 | `PASS passed=13 failed=0`，5 张 1500×900（新黑雾布光） |
| 3/5 构建本机 Player | `result=Succeeded`，`totalErrors=0 totalWarnings=0`，`totalSize=91,202,634`，macOS arm64 Mono2x |
| 4/5 1500×900 播放器自动巡检 | `PASS passed=60 failed=0`，11 张新 HUD + 黑雾截图 |
| 5/5 1280×800 / 1024×768 巡检 | 各 `PASS passed=49 failed=0` |

- 播放器位置（相对集成分支工作树根目录；被 `.gitignore` 排除，不随仓库推送，保留在本机）：`unity/SixthSeat/Builds/SixthSeat.app`
- 可执行文件：`Builds/SixthSeat.app/Contents/MacOS/Mixiang Sixth Seat`（87 MB，ad-hoc 签名，bundle id `local.mixiang.sixthseat`）
- 启动：在集成分支工作树根目录执行 `open -na unity/SixthSeat/Builds/SixthSeat.app`
- 播放器自动巡检同样覆盖：新 HUD 默认收起/展开命中区、双机位六杯与玻璃钟、组合 A 5/6→6/6、撤销/重开、保留异常、双击门，并在 Player 进程内跑完 62 项 SELFTEST。

## 4. 新界面 + 黑雾截图索引

播放器（1500×900，`docs/screenshots/`）：

| 场景 | 文件 |
| --- | --- |
| 开场（新 HUD 默认收起 + 黑雾/暖光） | `docs/screenshots/player-01-s0-initial.png` |
| 敲钟首响 5/6 与第六杯悬空异常 | `docs/screenshots/player-03-bell-5of6-anomaly.png` |
| 展开规则编辑并拼好四槽组合 A | `docs/screenshots/player-05-combo-a-four-slots-ready.png` |
| 俯视 Survey 机位 6/6 全杯举起 | `docs/screenshots/player-08-survey-6of6.png` |
| 俯视 Survey 机位敲钟 5/6 | `docs/screenshots/player-11-survey-bell-5of6.png` |

其余播放器截图：`player-02-focus-cup06.png`、`player-04-undo-s0.png`、`player-06-combo-a-first-5of6.png`、`player-07-combo-a-second-6of6.png`、`player-09-undo-combo-a-5of6.png`、`player-10-restart-s0.png`；编辑器离屏渲染：`editor-01..05-*.png`；Editor 控制三尺寸各 12 张在 `docs/editor-control/screenshots/`（例如 `01-s0-initial.png`、`03-bell-5of6-anomaly.png`、`04b-rules-s0-expanded.png`、`05-combo-a-four-slots.png`、`07-combo-a-second-6of6.png`、`08-diagnostics-6of6.png` 及 `1280x800-*`、`1024x768-*` 对应文件）。

## 5. 隐私与缓存清理

- 文档、证据与报告已复核不含本机绝对路径、用户名、临时目录或令牌；验证脚本的脱敏占位符（`<project>`、`<repo>`、`<raw>`、`~`、`<user>`、`<tmp>`）保留。
- 已恢复 Unity 首开自动改写的 `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`（不混入提交）。
- 提交并推送前清理工程内 `Library/`、`Logs/`、`UserSettings/`、`Temp/`、`Builds/SixthSeat_BackUpThisFolder_ButDontShipItWithYourGame` 及本次产生的临时日志/截图目录；仅保留可直接运行的 `Builds/SixthSeat.app`。

## 6. 未覆盖 / 已知边界

- 未重跑图形 Editor Play 与系统级 CGEvent 回归（保留 `507ca37` 历史证据）；真实输入验证为 Editor Pipeline Input System（`runtime.simulate_pointer/key`）+ 独立 Player 自动巡检。
- 其他平台/后端（Windows/Linux、IL2CPP、WebGL、移动端、手柄）未验证。
- 默认收起时三尺寸双机位六杯+钟均可直点；展开规则/诊断面板属于按需覆盖，会遮挡其实际矩形下方场景（收起即恢复），三尺寸下槽位按钮均在面板内且不被操作坞/底栏遮挡。
