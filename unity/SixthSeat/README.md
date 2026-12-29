# 《谜向》第六席 · Unity URP 首个可玩接入

本目录是仓库内可重建的 Unity 6 URP 工程（`unity/SixthSeat`），把暗黑未来版（nocturne）`sixth.glb`、`nodes.json` 双机位、真实 netstandard2.1 C# 规则核心与冻结夹具 `initialWorld` 接成可玩场景。**不制作新美术**：Unity 默认运行时资产原样取自 `art/first-level/nocturne/runtime/sixth.glb` 与 `nodes.json`（来源 `art/keepers-nocturne` 5b0f53b，SHA-256 与 `tools/sync_runtime_assets.sh` 预期一致，复制到 StreamingAssets）；**浏览器默认资源 `art/first-level/runtime`、`rule-engine/editor/public/runtime` 与冻结规则夹具 `replay-suite.json` 均未改动**。灯光/背景沿用既有基础四灯方案，选中/注视/异常指示环沿用既有 `three3d-core.js` 的尺寸、颜色与摆放参数。

- 引擎：Unity `6000.7.1f1`（arm64，Personal）、URP `17.7.0`
- 规则核心：`Assets/Plugins/Mixiang/Mixiang.Rules.dll`（由 `rule-engine/csharp/src/Mixiang.Rules` 的 `netstandard2.1` 目标真实编译；Unity 自带 `System.Text.Json 10.0.0.0` 在运行时统一接管，工程内不放 STJ 8 插件）
- 本目录是独立净化发布分支上的 squash 提交内容，基于已公开 `origin/main`；旧的开发提交不包含在发布历史中

![玩家 6/6 截图](docs/screenshots/player-07-combo-a-second-6of6.png)

## 1. 立即运行

构建脚本默认输出到本目录 `Builds/SixthSeat.app`（`.gitignore` 排除构建产物），也可用 `MIXIANG_BUILD_PATH` 指定仓库外目录：

```sh
sh unity/SixthSeat/tools/build_player.sh                       # 默认 Builds/SixthSeat.app
# 或：MIXIANG_BUILD_PATH=/path/to/SixthSeat.app sh unity/SixthSeat/tools/build_player.sh
open -na "$BUILD_APP"                                          # 默认 1500×900 窗口
# 指定窗口尺寸：open -na "$BUILD_APP" --args -screen-fullscreen 0 -screen-width 1280 -screen-height 800
```

交互操作（键鼠）：

| 输入 | 作用 |
| --- | --- |
| 点击 3D 杯子 / 左侧六杯列表 | 选中杯子（射线多命中时再次点击在候选间切换） |
| `F` / 左栏「注视选中 (F)」 | 对选中对象提交真实 `Engine.Focus`，产生 `ObserveStarted` 事件与注视环 |
| `C` / 「移开视线 (C)」 | `Engine.Focus(null)` 清除注视 |
| 点击 3D 玻璃钟 / `Space` | 用当前四槽草稿调用真实 `Engine.Ring`；0.45s 内快速双击只开一轮 |
| 左栏「保留第六杯异常 (R)」/「清空保留槽 (Del)」 | 真实 `Engine.RetainEvidence` / `ClearEvidence`（`cup.06` 悬空时可用） |
| `Z` / 「撤销 (Z)」 | `Engine.Backtrack(parent)`，杯/钟立即按目标快照复位，四槽载回该快照生效规则 |
| `Backspace` / 「重开」 | 新建 `RuleEngine(initialWorld)` 回 S0，四槽恢复「槽 1 基线 + 其余空」 |
| `1` / `2` 或右上角按钮 | 切换既有 `Hero` / `Survey` 相机 |
| 右侧「规则四槽」的「添加规则 / 清空 / ◀ / ▶」 | 用结构化白名单词条组合规则；敲钟时提交校验与推演 |

界面显示：完成度 `x/6` 只读 `Snapshot.Goal.Completion`；六席 ✓/✗ 只读 `Goal.SeatStatus`；结果哈希只读 `Snapshot.ResultHash`；事件日志来自真实快照/事件。

### 用界面拼出组合 A（两响 5/6 → 6/6）

槽 1 初始已预填基线举杯句（`每当钟响起：已入席的宾客 → 举起 与其席位对应且属于自己的杯子。`）。其余三槽点「添加规则」后，用 ◀ / ▶ 换成：

| 槽 | 主体 | 触发 | 条件1 | 条件2 | 动作 |
| --- | --- | --- | --- | --- | --- |
| 1（预填） | 已入席的宾客 | 每当钟响起 | 无 | 无 | 举起 与其席位对应且属于自己的杯子 |
| 2 | 任一席位 | 持续生效（无事件） | 该席位没有入席者 | 无 | 成为 宾客 |
| 3 | 具有宾客身份且未入席的席位 | 持续生效（无事件） | 无 | 无 | 入席 自己 |
| 4 | 任一杯子 | 持续生效（无事件） | 杯子与席位对应（绑定 seat） | 无 | 属于 入席该席位的宾客 |

点玻璃钟 → 首响：`seat.06` 成为 `Guest` 并自坐、`cup.06` 归入席者，完成度 **5/6**（第六杯落碟有主但尚未举杯）；再点玻璃钟 → 第六席真实举杯事件驱动 `cup.06` 升起，完成度 **6/6**。所有判定、事件、哈希均由 `Mixiang.Rules` 计算，界面与规则目录不包含结果硬编码。

## 2. 已实现范围

- **暗黑版资产接入**：运行时最小 GLB 2.0 解析器（`GlbRuntimeLoader.cs`，无第三方 glTF 包），读取 `sixth.glb` 的 31 个网格节点、**284,352 个三角面**（151,753 顶点、141 个子网格/绘制批次）、**42 个材质**与 `Hero`/`Survey` 两台透视相机；glTF 右手坐标镜像到 Unity 左手坐标（`x,y,-z`、四元数 `-x,-y,z,w`、镜像后保持原三角形绕序）。31 个节点名、26 个引擎 ID、杯子/钟/相机位置与旋转均与旧版节点契约一致。
- **URP 渲染**：`PC_RPAsset` + `PC_Renderer`；42 个材质按 glTF PBR 因子在运行时生成 `Universal Render Pipeline/Lit` 材质；两个 BLEND 材质——`Crystal`（桌面/玻璃钟/工牌，alpha 0.38）与暗黑版新增 `Smoked quartz`（第二席面罩，alpha 0.53）——均按既有透明语义（透明队列 3000、ZWrite Off、Cull Off、SrcAlpha/OneMinusSrcAlpha）；其余 40 个为不透明材质。
- **规则核心**：同一 `Mixiang.Rules.dll` 在 Editor 与 Player 进程内实际加载；`ReplayVerifier.VerifyFixture` 在 Unity 进程内跑完 **24,774 项字段比对，0 差异**；夹具原始操作规则（`F.base`/`A.Rn` 等 ID 与标签）直接进引擎得到夹具哈希 `740341b3f4bc…`、`ca0424ff975c…`、`035e3c6ff4b5…`。
- **六杯选取注视（两机位）**：CPU 射线-三角形拾取（`WorldView.HitStackFromScreen`）与 `three3d-core.js` 同语义的多命中解析：碟子忽略、桌面/人物/坐席/工牌实体遮挡、透明玻璃钟后杯子保留为次候选并支持切换；选中后 `Focus` 走真实引擎快照并产生 `ObserveStarted`。Hero 与 Survey 两机位各六杯逐一点击→注视→移开已在播放器自动巡检与真实系统输入中覆盖。
- **点击玻璃钟（两机位）**：命中 `bell.01` 即用当前四槽提交 `Engine.Ring`；有 0.45s 双击节流门（`BellTriggerGate`）；撤销/重开/复位会清空门。Hero 与 Survey 均可真实点击玻璃钟并触发真实举杯。
- **真实事件驱动举杯**：`PoseMath.cs` 对齐 `three3d-core.js`：杯基准姿态取 `nodes.json` 的 `rest + rotationXYZW`，举起 `y+0.385`；`cup.06` 未举起时清倾斜；按真实 `StepTrace` 的 `RaiseSucceeded` 顺序错峰 0.09s、时长 0.62s/0.46s 举杯/落杯；`BellRung` 按事件 `serial` 去重驱动钟摆脉冲。
- **初始第六杯落碟与异常反馈**：S0 时 `cup.06` 落在 `RT_Saucer_06`（`y=1.605`、单位四元数，覆盖 GLB 默认悬浮的 `y=1.99` 倾斜姿态）；首响后无主且未举时按 `round>0 && !owner && !raised` 逻辑悬空（`+0.34` 起伏/轻摆），并显示既有配色的异常环、光柱与「第六杯 · 悬空异常（无主）」标签。
- **四槽结构化组合**：`RuleCatalog.cs` 白名单词条拼装真实 `RuleDef` JSON，交由核心 `DraftValidator` 校验；非法草稿（如未解锁「成为不存在者」、超过条件上限）整次原子拒绝、不写时间线。槽位编辑、清空、添加、撤销后回载、重开重置全部可用；卡片不随文案换行跳动，四槽填满在各支持尺寸都不溢出。
- **撤销 / 重开**：`Undo` 只移动引擎当前快照指针并复位表现（丢弃旧动画）；若目标快照是 S0，按引擎语义四槽草稿载回 S0 生效规则（全空），可点「添加规则」重新填基线；`Restart` 新建引擎回 S0 并恢复「槽 1 基线 + 其余空」、清空保留槽与时间线。（注视本身会生成快照，先注视再敲钟后撤销一次会回到注视快照并显示四槽全空，再撤销或重开即可回 S0。）
- **计分**：`完成度 x/6`、六席状态原因（如 `EmptySeatNoLegalLeave`、`NoRaiseRecord`、`Fulfillment`）全部来自引擎 `Goal`。
- **可见面板命中区（本轮修复）**：`HudUI.LeftPanelHitRect` / `RightPanelHitRect` 在 OnGUI Repaint 时用 `GUILayoutUtility.GetLastRect()` 取实际绘制面板矩形；`IsPointerOverUi` 只拦截顶栏、底栏与这两个可见面板。面板内控件仍由 IMGUI 消费并阻止画布拾取；面板下方透明区域放行给 3D 画布。面板宽度随窗口响应式收窄（左 276–304、右 360–420 逻辑像素），Hero 右前杯 `cup.05` 在 S0 可正常直点；四槽填满时 1500×900、1440×900、1280×800、1600×900 仍不遮挡任何杯/钟中心，1024×768 四槽填满时右前杯在可见面板下方（可用六杯列表或 Survey，Survey 六杯/钟仍可直点）。
- **缺字修复（本轮修复）**：错误提示前缀由字体缺失的 `⚠` 改为 ASCII `"[!] "`，非法草稿红字在右栏与底栏均正常显示。
- **真实输入路径（本轮修复）**：巡检不再使用绕过 UI 的 `TryClickEngineId`（已删除）；3D 点击统一经 `HudUI.ProcessCanvasPointer`（先 `IsPointerOverUi` 可见面板命中判断，再 `WorldView.PickAtScreen` → `HandlePick`）；注视/清空/保留/撤销/重开/槽位循环/机位切换走按钮、键盘与巡检共用的 `HudUI.Perform*` 入口。

## 3. 工程结构

```
unity/SixthSeat/
├── Assets/
│   ├── Editor/MixiangEditors.cs        # SetupProject / RunSelfTest / RunEditorRenderVerify / BuildPlayer / RunEditorPlaythrough
│   ├── Plugins/Mixiang/Mixiang.Rules.dll  # 真实 netstandard2.1 规则核心（由脚本可重复重建，无本机路径）
│   ├── Resources/                      # MixiangLit.mat（URP/Lit 模板）、MixiangIndicator.mat + .shader（功能指示覆盖材质）
│   ├── Scenes/SixthSeat.unity          # 仅一个 Bootstrap 入口的轻场景，运行时从 StreamingAssets 构建
│   ├── Scripts/
│   │   ├── GlbRuntimeLoader.cs         # 最小 GLB 解析 + 材质/网格/手性换算
│   │   ├── RuntimeData.cs              # nodes.json 与夹具 initialWorld / EngineConfig 加载
│   │   ├── GameController.cs           # 真实 RuleEngine 封装：四槽/敲钟/注视/撤销/重开/保留异常
│   │   ├── RuleCatalog.cs              # 结构化白名单词条与槽位草稿
│   │   ├── PoseMath.cs                 # 杯位姿、事件顺序提取、CupViewAnimator
│   │   ├── PickLogic.cs                # 多命中解析、玻璃钟节流门
│   │   ├── WorldView.cs                # 相机、灯光、模型、指示环、CPU 射线拾取、每帧表现
│   │   ├── HudUI.cs                    # IMGUI 功能界面、可见面板命中区、键鼠输入、Perform* 动作入口
│   │   ├── Bootstrap.cs                # 场景入口与自动巡检参数（窗口尺寸由启动参数决定）
│   │   ├── Autopilot.cs                # 自动巡检（真实输入路径、双机位/多尺寸/组合 A/撤销重开/截图/报告）
│   │   └── SelfTest.cs                 # 无画面集成自检（核心回放 + 加载 + 目录 + 控制器 + 动画 + 拾取）
│   ├── Settings/                       # URP 管线/渲染器/全局设置
│   └── StreamingAssets/Mixiang/        # nocturne sixth.glb、nodes.json（源 art/first-level/nocturne/runtime）、冻结夹具 replay-suite.json（哈希校验）
├── Packages/                           # manifest.json + packages-lock.json
├── ProjectSettings/                    # Unity 6000.7.1f1 工程设置（activeInputHandler=2 同时启用旧输入与 Input System）
├── docs/reports/                       # 最终验证报告与真实输入回归记录
├── docs/screenshots/                   # 播放器/编辑器/Editor Play/真实输入验证截图
├── tools/                              # 资产同步 / 核心 DLL 可重复构建 / 播放器构建 / 一键验证
└── README.md
```

`Library/`、`Logs/`、`Temp/`、`UserSettings/`、`Builds/`、`*.csproj`、`*.sln`、本机报告与 `.app` 均在 `.gitignore` 中排除。

## 4. 验证结果（本机实测）

环境：macOS 26.6.2 arm64、Apple M5（Metal，主屏 1512×982 pt @2x）、Unity `6000.7.1f1`、URP `17.7.0`；.NET SDK 10.0.405（仅用于重建核心 DLL）。

| 验证 | 命令/入口 | 结果 | 证据 |
| --- | --- | --- | --- |
| 编辑器进程内自检（nocturne 默认） | `RunSelfTest`（`-batchmode`） | **PASS 62 / 0**（含 `glb-materials-42`、`glb-triangles-284352`、`glb-smoked-quartz-transparent`） | `docs/reports/editor-selftest-report.txt` |
| 编辑器 URP 离屏出图（nocturne 默认） | `RunEditorRenderVerify`（`-batchmode`，`SubmitRenderRequest`） | **PASS 13 / 0**，5 张 1500×900 | `docs/reports/editor-render-report.txt`、`docs/screenshots/editor-*.png` |
| 本机独立播放器自动巡检（1500×900，nocturne 默认） | 重建 `Builds/SixthSeat.app` 后 `-mixiang-autoplay` | 构建 Succeeded（0 error / 0 warning，90,593,602 B）；**PASS 60 / 0**（含 11 张截图） | `docs/reports/player-autoplay-report.txt`、`docs/screenshots/player-*.png` |
| 多尺寸自动巡检（nocturne 默认） | 1280×800、1024×768 | 各 **PASS 49 / 0** | `docs/reports/player-autoplay-1280x800.txt`、`player-autoplay-1024x768.txt` |
| Editor 控制实测（nocturne 默认） | `python3 tools/verify_editor_control.py`（Input System 真实指针/键盘，Glass Box 编译恢复、双机位、cup.05/06、点钟 5/6、四槽组合 A 6/6、撤销、截图） | **89 / 0**，10 张 1500×900 截图 | `docs/editor-control/run-summary.json`、`docs/editor-control/screenshots/`、`docs/editor-control/evidence/` |
| 图形 Editor Play（507ca37 发布基线历史证据，旧版人物） | `RunEditorPlaythrough`（非批处理 GUI） | **PASS 60 / 0**，11 张 Game 视图截图（691×344） | `docs/reports/editor-play-report.txt`、`docs/screenshots/editor-play-*.png` |
| 真实系统级输入回归（507ca37 发布基线历史证据，旧版人物） | Swift `CGEvent` `.cghidEventTap` + `screencapture` 驱动发布构建 | 1500×900 全流程与 1280×800 / 1024×768 双机位 `cup.05` 点选/重开均通过 | `docs/reports/real-input-regression.md`、`docs/screenshots/real-*.png` |
| 规则核心 DLL 可重复构建 | `tools/build_core_dll.sh` | 不同目录两次构建 SHA-256 完全一致，产物无本机绝对路径 | 见 §5 |

关键自动巡检断言（1500×900）：

1. 进程内先跑全部 61 项 `SELFTEST`（含核心 24,774 项回放 0 差异、夹具原始哈希、GLB 加载、坐标手性、词表往返、控制器、事件动画、拾取规则）。
2. 把对象包围盒中心投影到当前相机屏幕坐标 → `HudUI.ProcessCanvasPointer`（可见面板命中区检查）→ `WorldView.PickAtScreen` → `HudUI.HandlePick`；**Hero 与 Survey 两机位各自逐杯**完成选中→`PerformFocusSelected`，验证 `FocusId`、`ObserveStarted`、`Observes=operator.player`、父快照与完成度；并验证右面板内点被拦截、面板正下方透明区放行、顶栏拦截。
3. Survey 机位点击玻璃钟首响 5/6；重开切回 Hero，点击玻璃钟验证 5 个 `RaiseSucceeded` 事件、0.30s 时错峰举杯（cup.01 已动、cup.05 未动）、稳定后 `cup.01..05` 举高 0.385、`cup.06` 悬空 0.34±起伏、异常指示开启并投影标签。
4. 保留/清空异常；撤销回 S0 验证杯 06 回碟、未倾、无异常；空槽 1 添加基线后再次点钟生成分叉快照 5/6，再撤销。
5. 重开后经 `PerformAddBaselineSlot` / `PerformCycleSlotField` 拼出组合 A；独立第二次控制器运行作为哈希对照。点钟首响：5/6、`seat.06` 身份 `Guest` 且自坐、`cup.06` 归 `seat.06`、举杯记录 5 条、杯 06 落碟不悬空；再点钟：6/6、6 条举杯含 `cup.06`、六杯全举、`seat.06` 以 `Fulfillment` 解决（真实系统输入实测哈希 `386fd55a…` → `ebbda346a159…`）。
6. 切 `Survey` 机位截图；撤销一步回 5/6 并验证 `cup.06` 落回碟、四槽回载；重开回 S0；经真实画布入口连续两次点玻璃钟验证第二次被双击门合并（时间线仍 2 个快照）。

可复现命令：

```sh
cd unity/SixthSeat
sh tools/verify_all.sh               # 一键重跑 selftest / editor 离屏 / 构建 / 1500x900+1280x800+1024x768 播放器巡检并更新 docs
# 图形 Editor Play（需图形会话且已同意对应 Unity 条款；输出到 docs/reports 与 docs/screenshots）：
UNITY=/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -projectPath "$PWD" -executeMethod MixiangUnity.EditorTools.MixiangEditors.RunEditorPlaythrough \
  -mixiang-autoplay -mixiang-report "$PWD/docs/reports/editor-play-report.txt" \
  -mixiang-shots "$PWD/docs/screenshots" -mixiang-shot-prefix editor-play- -mixiang-timeout 150 \
  -logFile "${TMPDIR:-/tmp}/mixiang-editor-play.log"
```

### 重建步骤（从干净检出）

1. 同步 nocturne 运行时资源（只复制并校验 SHA-256，不改模型；浏览器默认与冻结夹具不动）：
   ```sh
   sh unity/SixthSeat/tools/sync_runtime_assets.sh
   ```
2. 可选：从核心源码重建 `Mixiang.Rules.dll`（`netstandard2.1`）。需要 .NET SDK 10 在 `PATH` 或 `DOTNET=/path/to/dotnet`；首次还原需 NuGet 可取到 `System.Text.Json 8.0.6` 闭包。提交内已带可重复构建产物，直接构建 Unity 工程时可跳过：
   ```sh
   sh unity/SixthSeat/tools/build_core_dll.sh
   ```
   脚本参数：`-p:DebugType=none`（不写 PDB 路径）、`-p:PathMap=<仓库绝对路径>/=/src/`（源码路径映射为 `/src/...`）、`-p:Deterministic=true`、`-p:ContinuousIntegrationBuild=true`、`-p:IncludeSourceRevisionInInformationalVersion=false`（不写 git 提交号）、输出到临时目录（不依赖 `bin/obj` 旧残留）；实测在仓库 worktree 与另一独立临时副本分别构建均得到 SHA-256 `07d3438d2bd59bddd6a3fc94943d0632835088c5bdf81a371307758c12d9eb4e`，`strings` 检查不含任何本机绝对路径或 `.pdb`，替换后进行为自检 61/0、夹具哈希一致。
3. 用 Unity `6000.7.1f1` 打开 `unity/SixthSeat`（首次导入会生成 `Library/`，URP 17.7.0 为 Unity 内置包，无需第三方 glTF 包）；菜单 `Mixiang/Setup Project` 可重新生成材质模板、场景与 Build Settings；随后 `Mixiang/Build macOS Player` 或 `sh unity/SixthSeat/tools/build_player.sh`。
4. 验证：`sh unity/SixthSeat/tools/verify_all.sh`。

## 5. 截图

> 说明：以下 `player-*.png`、`editor-*.png` 为本次 nocturne 默认资产的真实 Unity/独立 Player 实测截图；`editor-control/` 为 Editor Pipeline Input System 真实输入截图；`real-*.png` 与 `editor-play-*.png` 是 507ca37 发布基线的历史证据（旧版人物），未在本次暗黑版接入中重跑图形 Editor/CGEvent，仅作历史保留。

| 播放器（含 UI，自动巡检；nocturne 默认） | 说明 |
| --- | --- |
| ![](docs/screenshots/player-01-s0-initial.png) | S0 初态：0/6，第六杯已落碟清倾斜；右栏收窄后 Hero 右前杯 `cup.05` 完全露出可见面板 |
| ![](docs/screenshots/player-02-focus-cup06.png) | 经 `ProcessCanvasPointer` 点击选中 `cup.06` 并注视：`ObserveStarted`、青色注视环 + 金色选中环 |
| ![](docs/screenshots/player-03-bell-5of6-anomaly.png) | 点击玻璃钟首响：5/6、前五杯举起、第六杯悬空异常（环/光柱/标签/保留异常可用） |
| ![](docs/screenshots/player-04-undo-s0.png) | 撤销回 S0：第六杯立即回碟复位、无异常 |
| ![](docs/screenshots/player-05-combo-a-four-slots-ready.png) | 四槽拼好组合 A（草稿待提交，卡片不随文案换行跳动） |
| ![](docs/screenshots/player-06-combo-a-first-5of6.png) | 组合 A 首响：5/6（空席成为宾客、自坐、杯归席上宾客；第六杯有主落碟未举） |
| ![](docs/screenshots/player-07-combo-a-second-6of6.png) | 组合 A 再响：6/6（第六席举杯，`cup.06` 升起 +0.385） |
| ![](docs/screenshots/player-08-survey-6of6.png) | 切到既有 `Survey` 机位：6/6 全杯举起 |
| ![](docs/screenshots/player-09-undo-combo-a-5of6.png) | 6/6 撤销一步回 5/6：`cup.06` 落回碟、四槽回载生效规则 |
| ![](docs/screenshots/player-10-restart-s0.png) | 重开回 S0：槽 1 基线 + 其余空、保留槽清空 |
| ![](docs/screenshots/player-11-survey-bell-5of6.png) | Survey 机位点击玻璃钟首响：俯视 5/6 与第六杯悬空异常 |
| ![](docs/screenshots/real-01-hero-cup05-selected.png) | **507ca37 基线历史截图（旧版人物）**：真实系统级鼠标点 Hero 右前杯 `cup.05` (1027,486)：选中成功（修复前被透明 UI 命中区吞掉） |
| ![](docs/screenshots/real-02-combo-a-ready-real-clicks.png) | **真实系统级鼠标**逐项点 ◀/▶/添加规则拼好四槽组合 A |
| ![](docs/screenshots/real-03-combo-a-6of6.png) | 真实点击玻璃钟两响：5/6 `386fd55a…` → **6/6 `ebbda346a159…`** |
| ![](docs/screenshots/real-04-survey-cup05-selected.png) | 真实点击 Survey 按钮并俯视点选 `cup.05` |
| ![](docs/screenshots/real-05-invalid-draft-glyph-fixed.png) | 非法草稿被真实 `DraftValidator` 拒绝，`[!]` 红字无缺字方框 |
| ![](docs/screenshots/real-06-1024x768-hero-cup05.png) | 1024×768 真实点击 Hero `cup.05` 选中（四槽布局在窄窗完整显示） |
| ![](docs/screenshots/real-07-1024x768-survey-cup05.png) | 1024×768 真实切换 Survey 并点选 `cup.05` |
| ![](docs/screenshots/real-08-1280x800-hero-cup05.png) | 1280×800 真实点击 Hero `cup.05` 选中 |
| ![](docs/screenshots/real-09-restart-s0.png) | 真实按键 `Backspace` 重开回 S0 |

编辑器侧：

| URP 离屏渲染（批处理 Editor，无 IMGUI，1500×900） | 图形 Editor Play（实际 Unity Editor Play 模式，Game 视图 691×344） |
| --- | --- |
| ![](docs/screenshots/editor-02-5of6-anomaly.png) | ![](docs/screenshots/editor-play-07-combo-a-second-6of6.png) |
| ![](docs/screenshots/editor-04-combo-a-second-6of6.png) | ![](docs/screenshots/editor-play-08-survey-6of6.png) |

其余：`editor-01-s0-0of6.png`、`editor-03-combo-a-first-5of6.png`、`editor-05-survey-6of6.png`；`editor-play-01..11-*.png`（S0 / 注视 / 5/6 异常 / 撤销 / 四槽就绪 / 组合 A 5/6 / 6/6 / Survey / 撤销 5/6 / 重开 / Survey 钟响 5/6）。

## 6. 局限与未验证项（如实说明）

- **平台与后端**：只构建并实测 macOS arm64、Mono2x 本机播放器（Metal）；Windows/Linux、IL2CPP/AOT、WebGL、移动端与手柄均未验证。
- **图形 Editor Play**：在同意同一份 Unity Editor Software Terms（Last updated: November 17, 2026；与验收证据截图的 SHA-256 逐字节一致 `bbc1097b…`）后已在本机通过 `RunEditorPlaythrough` 跑通自动巡检 **60/0** 并正常退出；该次默认 Game 视图为 691×344（逻辑布局 scale=0.382），编辑器窗口与 Game 视图尺寸依赖 Editor 布局；未在图形 Editor 中做真实 CGEvent 鼠标点按（真实输入在独立 Player 中验证）。Unity 自身 QuickSearch 启动索引有一次与游戏代码无关的 `ArgumentOutOfRangeException` 日志。
- **真实输入口径**：真实系统级鼠标/键盘由 Swift `CGEvent` `.cghidEventTap` 注入并配合系统截屏，非人手操作；覆盖 1500×900 全流程与 1280×800、1024×768 的 Hero/Survey `cup.05` 点选、机位切换、重开与非法草稿提示。未覆盖物理鼠标右键/滚轮、输入法文本、长按连发、多显示器 DPI 变化、触控与手柄。
- **多尺寸边界**：1500×900、1440×900、1600×900、1280×800 在四槽填满时六杯中心与玻璃钟均在可见面板外；1024×768（4:3）在 S0/短面板时两机位六杯+钟均可直点，四槽填满时 Hero 右前杯 `cup.05` 位于可见右面板下方（按设计被控件拦截，可用六杯列表或 Survey 点选，Survey 仍可直点全部六杯与钟）。更窄（手机竖屏）或超宽屏未验证。
- **GLB 解析边界**：`GlbRuntimeLoader` 只支持 `sixth.glb` 使用的子集（POSITION/NORMAL/uint16 索引、PBR 因子材质、透视相机；不支持贴图、蒙皮、动画、morph、扩展、KHR 材质）。
- **视觉/音频**：未实现黑雾/云上双相 Shader、深度雾、云海、第六椅双版本、后处理 Volume、音量/音乐分层/空间音效、开场与结局导演、完整 10 条发现手记/证明链 UI、静默开轮按钮、灰规/解锁勾选与手动离席按钮。规则核心本身支持这些操作，UI 仅暴露首版所需入口。
- **四槽词条**：`RuleCatalog` 为受限白名单（8 主体、5 触发、5 条件、8 动作），可拼出组合 A 及若干变体，不等价于浏览器版全部词条编辑器组合；未发现规则组合的结果仍由真实引擎给出（非法草稿显示 `DraftValidator` 诊断码）。
- **哈希口径**：播放器用 `u.slotN` 稳定 ID 与目录中文标签，`ResultHash` 与夹具中使用 `F.base`/`A.Rn` ID 的哈希不同；自检已用夹具原始操作规则在 Unity 进程内直接复现夹具哈希，并用独立第二次运行验证播放器路径哈希确定性（真实输入组合 A 6/6 哈希 `ebbda346a159…` 与 Editor 离屏/自动巡检一致）。
- **编辑器/核心源码**：核心源码按 C# 10+ 语法编译到 `netstandard2.1` 托管插件（需 .NET SDK 10 重建，推荐用 `tools/build_core_dll.sh` 获得跨路径可重复、无本机路径的产物）；Unity 脚本只消费核心，不在 Unity 内编译核心源码。`EvidenceInput` 的 `required/init` 成员在 Unity C# 9 中改用反射填充后调用真实 `Engine.RetainEvidence`。
- **性能**：未做完整 GPU/内存基准与 Profiler 采样；CPU 拾取在 284,352 三角面上做包围球剔除后的逐面求交，实测相对旧版 133,936 三角面 CPU 拾取均值约 ×2（约 1.5 ms/次，最坏 ~3.4 ms），自动巡检与真实点击可接受；60 帧上限下 FPS 无可见下降，目标设备 GPU 余量仍需另行 Profiler 复测。
- **条款状态**：Unity Editor Software Terms 的接受状态保存在本机 Unity 偏好中，由本次按原授权点击写入；公开仓库不包含该弹窗截图或任何本机路径。

## 7. 交美术（GPT-6.3 Astra）的工作区、接口与需求

当前技术接入只复用既有模型/材质与既有基础灯位，没有新做或调整美术、灯光、VFX。需要美术深化时可在同一工程内按以下边界交接：

- **工作区**：`unity/SixthSeat`（URP 17.7.0 / Unity 6000.7.1f1）；Unity 当前默认模型与节点源为 `art/first-level/nocturne/runtime/sixth.glb` 与 `nodes.json`（`tools/sync_runtime_assets.sh` 只读同步并校验 SHA-256；浏览器默认源 `art/first-level/runtime` 不变，勿在 Unity 里改源模型）。
- **资源接口**：
  - 导入/材质：`Assets/Scripts/GlbRuntimeLoader.cs` 的 `CreateUnityMaterial(GlbMaterialInfo)` 与 `Assets/Resources/MixiangLit.mat`（URP/Lit 模板）；要换正式 Shader/材质时保持 `WorldView.Load` 的 `Glb.ObjectsByEngineId`、`Glb.MeshByEngineId` 节点索引契约与 `nodes.json` 节点名/id 稳定。
  - 灯光/背景：`Assets/Scripts/WorldView.cs::BuildLightRig`（当前 Key/Back/Warm 方向光 + Trilight 环境色 + 深蓝背景 `0x06111f`）。
  - 英雄物件/异常/指示：`WorldView.cs::UpdateIndicators`、`UpdateBell`、`Tick`（当前只有功能性环/钟摆/杯位姿）；`Assets/Resources/MixiangIndicator.shader` 仅作选中/注视/异常覆盖指示，不是场景材质。
  - 相机：`GlbRuntimeLoader` 从 GLB 读取 `Hero`/`Survey` 两台相机，`WorldView.SetCamera` 切换；保持「一台权威活动相机 + 5:3 构图留边」约定；UI 面板宽度由 `HudUI` 响应式计算，左侧 276–304、右侧 360–420 逻辑像素。
- **需求清单**：① 黑雾/云上双相共享 URP Shader（全局 `Phase` 连续混合）与 `PhaseDirector` 接线约定；② 深度雾/局部雾卡、云海天空、轻 Bloom/暗角 Volume 与固定曝光；③ 第六椅/钟/第六杯英雄物件的双相表现与叠相遮罩；④ 杯内星空、花瓣椅边缘、纸鸟/漂浮生物等 VFX；⑤ 正式光照与材质调校（当前 URP/Lit 直接换算 glTF 因子 + 既有四灯，画面对比 `art/first-level/nocturne/runtime/Hero.png` 偏亮/偏饱和属可预期差异）；⑥ 音频分层与钟/杯/异常音效资源（需提供 AudioClip 与 Mixer 约定，代码侧接 `WorldView`/`GameController` 事件）。
- **不要改动**：`GameController.cs` 的快照判定来源、`RuleCatalog.cs` 的规则语义、`Mixiang.Rules.dll`、冻结夹具 `replay-suite.json`、浏览器默认资源 `art/first-level/runtime` 与 `rule-engine/editor/public/runtime`。Unity 默认资产（nocturne runtime）与 `tools/sync_runtime_assets.sh` 的预期哈希必须保持一致；如确需更新 Unity 模型版本，sync 同时更新 `art/first-level/nocturne/runtime`、StreamingAssets 与预期哈希并通知技术侧。

## 8. 验证报告索引

- `docs/reports/editor-selftest-report.txt`：61 项无画面集成自检（含 `replay-verifier-ok diffs=0 checked=24774`、`fixture-bell-5of6-result-hash`、`fixture-combo-a-result-hashes`）。
- `docs/reports/editor-render-report.txt`：13 项编辑器 URP 离屏出图验证（S0 / 5/6 异常 / 组合 A 5/6 / 6/6 / Survey）。
- `docs/reports/player-autoplay-report.txt`：1500×900 播放器自动巡检 60 项（含进程内 61 项 SELFTEST、双机位六杯+钟真实路径、组合 A 两响 6/6、撤销/重开/保留异常/双击门、11 张截图）。
- `docs/reports/player-autoplay-1280x800.txt`、`player-autoplay-1024x768.txt`：多尺寸播放器自动巡检各 49 项。
- `docs/reports/editor-play-report.txt`：图形 Unity Editor Play 自动巡检 60 项（含 11 张 Game 视图截图）。
- `docs/reports/real-input-regression.md`：507ca37 发布基线真实系统级 CGEvent 输入回归记录、条款证据与修复验证（旧版人物历史证据），截图见 `docs/screenshots/real-*.png`。
- `docs/reports/nocturne-unity-integration-report.md`：本次暗黑版 nocturne（5b0f53b）接入 Unity 默认的改动、哈希、双机位/杯钟/四槽/撤销复测、独立 Player 构建与 Editor 控制实测汇总。
- `docs/editor-control/run-summary.json` 与 `docs/editor-control/evidence/`：暗黑版默认下 Editor 控制 89 项实测的脱敏结构化证据与 10 张截图。
