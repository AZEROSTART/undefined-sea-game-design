# 项目专用：《谜向》第六席 Unity URP（SixthSeat）

仅当任务是操作本仓库的 `unity/SixthSeat` 工程时读本文件。路径均相对仓库根目录；不要把它当作其他 Unity 项目的操作约定。

> **需要配套工程**：本文件描述的是《谜向》第六席的工程专用接入，不是仅安装本技能就自动具备的能力。实际运行需要配套的工程增量：`unity/SixthSeat` 工程（Unity 6000.7.1f1 + URP 17.7.0）、`Packages` 锁定 `com.unity.pipeline 1.2.0` 与 `com.unity.inputsystem 6.7.0`、`activeInputHandler: 2`、`HudUI` 的 Input System 读取/UI 按钮指针路由、`MixiangControlTools` Editor 探针以及 `tools/verify_editor_control.py`。若目标仓库/分支只有 `skills/unity-editor-control` 而没有这些工程文件，只能使用通用操作和脚本，不能按本文件的项目命令与按钮 ID 运行；待干净基线迁移配套工程增量后再按本文验收。

## 工程与已验证接入

- 工程：`unity/SixthSeat`（Unity `6000.7.1f1` arm64、URP `17.7.0`、Mono2x）。
- 已锁定包（`Packages/manifest.json` + `packages-lock.json`）：
  - `com.unity.pipeline: 1.2.0`（官方 Unity CLI 1.4.0 的 Pipeline 包；安装用 `unity pipeline install --project-path <项目> --no-skill --non-interactive --format json`，不改全局/客户端 skill）。
  - `com.unity.inputsystem: 6.7.0`（Unity 内置 6.7.0；为了让 `runtime.simulate_key/pointer` 能驱动真实输入）。
- `ProjectSettings/ProjectSettings.asset` 的 `activeInputHandler: 2`（Both）。项目原先为 0（旧 Input）——这是接入真实模拟输入所需的项目级改动，不是玩法改动；旧的 `UnityEngine.Input` 回退仍保留。
- 正式场景：`Assets/Scenes/SixthSeat.unity`（根对象 `MixiangSixthSeat`，挂 `Bootstrap`）。
- 规则/状态源：`GameController` 持有真实 `Mixiang.Rules.RuleEngine`；`Snapshot.Goal.Completion` 是 x/6 的唯一来源。不要在测试里硬编码或改写结果。

## 输入层适配（HudUI）

`Assets/Scripts/HudUI.cs` 在保留旧 `UnityEngine.Input` 回退的同时读取 Input System：

- 有 `Keyboard.current` 时按键从 Input System 读（`Digit1`/`Digit2`/`F`/`C`/`Z`/`Backspace`/`Space`/`R`/`Delete`），否则回退旧 Input；避免新旧双触发。
- 有 `Mouse.current` 时指针点击从 Input System 读；`IsPointerOverUi` 命中面板时调用 `TryInvokePointerButton` 路由到当前帧记录的 UI 按钮动作，否则走 `WorldView.PickAtScreen` 真实射线拾取。
- IMGUI 自身不接收 Pipeline 模拟指针，所以每个可见按钮通过 `Button(id, label, style, action, options)` 记录**屏幕像素矩形（原点左下）**；`GUILayout.BeginArea` 内 `GetLastRect()` 是 Area 局部坐标，必须加回 Area 原点（`_guiAreaOrigin`）。
- 调试/测试用只读查询：`HudUI.TryGetPointerButtonRect/TryGetPointerButtonCenter`、`GetPointerButtonIds`、`LastHandledPick`、`LastUiAction`、`UiButtonClicks`、`UiFieldClicks`、`RingClickAccepted/Rejected`。
- 按钮稳定 ID：
  - 顶栏：`camera:Hero`、`camera:Survey`
  - 左栏：`focus`、`clearFocus`、`retain`、`clearEvidence`、`select:cup.01`…`select:cup.06`、`undo`、`restart`
  - 右栏每槽 `n=1..4`：`slot{n}:add`、`slot{n}:clear`、`slot{n}:{Subject|Trigger|Cond1|Cond2|Action}:{prev|next}`

## 项目 Editor 控制工具（`MixiangUnity.EditorTools.MixiangControlTools`）

`Assets/Editor/MixiangControlTools.cs` 是 Editor-only 工具，通过 `script eval` 调用，只读为主：

```bash
P=<工程目录>
Q() { unity command --project-path "$P" --json "$@"; }

# Edit Mode：显式打开基线场景（Play 前务必执行）
Q script eval --code 'return MixiangUnity.EditorTools.MixiangControlTools.OpenBaselineScene();'

# Edit Mode：把 Game 视图窗口调整到 1500x900（batchmode 默认窗口很小，否则 UI 面板重叠）
Q script eval --code 'return await MixiangUnity.EditorTools.MixiangControlTools.PrepareControlViewAsync();'

# Play 中：读取真实规则/四槽/杯位姿/UI 计数（返回 JSON 字符串，需再解析）
Q script eval --code 'return MixiangUnity.EditorTools.MixiangControlTools.StateJson();'

# Play 中：读取当前 Game 视图坐标（原点左下）中的 cup.01..06、bell.01 中心与所有可见 UI 按钮矩形
Q script eval --code 'return MixiangUnity.EditorTools.MixiangControlTools.PointerTargetsJson();'
```

`StateJson` 关键字段：`snapshotId/parentId/round/branchId/completion/resultHash/focusId/selectedId/timelineCount/ringCount/focusSubmitCount/undoCount/restartCount`、`slots[]`（`present/label/dirty/subject/trigger/cond1/cond2/action`）、`draftValid/draftIssueCount`、`cups[]`（`raised/owner/ownerLabel/anomaly/phase/lift`）、`seats[]`（`resolved/via/reason/occupant/identities`）、`raiseEvents/raiseRecords`、`evidence*`、`anomalyOn`、`activeCamera`、`uiLastAction/uiButtonClicks/uiFieldClicks/uiRingAccepted/uiRingRejected`、`lastPick*`。`PointerTargetsJson` 的 `screenWidth/Height` 取活动相机像素尺寸；不要用 Editor 脚本里的 `Screen` 当 Game 视图尺寸。

`PrepareControlViewAsync` 会打开 `UnityEditor.GameView` 并调整其窗口尺寸直到 `Handles.GetMainGameViewSize()` 为 1500×900；仅用于 Edit Mode，会改当前 Editor 布局，不写仓库文件。

## 项目验收入口与实测结果

```bash
cd unity/SixthSeat
python3 tools/verify_editor_control.py
# 可选：--unity-cli / --unity-editor 覆盖 CLI/Editor 路径，或设置 UNITY_CLI / UNITY_EDITOR；--out-dir 指定产物目录
```

脚本自动发现已安装的 Unity CLI/Editor，先拒绝目标项目已有实例；然后只启动并持有自己的 batchmode Editor（核对 PID、项目路径、batchmode），写入故意编译错误并恢复、再跑完整 Play 流程，最后清理自己的 Editor。产物默认在 `unity/SixthSeat/docs/editor-control/`（`screenshots/` 与 `evidence/run-summary.json` 等结构化证据；不含本机绝对路径）。

实测流程（真实输入 = `runtime.simulate_pointer` / `runtime.simulate_key`，Input System）：

1. 编译错误样例 `CS0029`：`unity recompile` 退出 6，`console.status.groundTruth.compilationFailed=true`，此时 `editor.playmode.start` 被拒（编译错误）且仍 stopped；删除后 `recompile` 退出 0，Editor 回到 ready，Console 无错误。
2. S0：0/6，`snap.0000`，`slot 1` 基线，cup.06 落碟（lift=0）。
3. 真实指针点击 3D `cup.06` 中心 → `selectedId=cup.06`、`uiLastAction=canvas:cup.06`、`lastPickStatus=pick`（单候选）。
4. `Backspace` 重开 → S0；真实指针点击玻璃钟 `bell.01` → 第 1 轮 **5/6**，`raiseEvents=cup.01..05`，`raiseRecords=5`，cup.06 悬空异常（lift≈0.3x）且 `anomalyOn=true`，seat.06 `EmptySeatNoLegalLeave`。
5. `Z` 撤销 → `snap.0000`、0/6、cup.06 回碟、无异常；按引擎语义，撤销回 S0 时四槽会载回 S0 生效规则（全空），`Backspace` 重开才恢复槽 1 基线。
6. 用真实指针逐个点击右栏 `slot2/3/4:add` 与 `:next` 按钮拼出组合 A（3 次加槽 + 理论最少 28 次字段切换；字段为单向循环，默认值与循环顺序会使实际逐个点击/探路更多，每次点击前重新取按钮矩形）：
   - 槽 2：任一席位 / 持续生效 / 该席位没有入席者 / → 成为 宾客
   - 槽 3：具有宾客身份且未入席的席位 / 持续生效 / → 入席 自己
   - 槽 4：任一杯子 / 持续生效 / 杯子与席位对应（绑定 seat） / → 属于 入席该席位的宾客
   - 槽 1 保持基线举杯句；读回 `draftValid=true`、四槽 `dirty=true`。
7. 真实指针点钟首响 → 第 1 轮 **5/6**，`seat.06` 身份 `Guest` 且自坐、`cup.06` 归 `seat.06`、cup.06 落碟不悬空（lift=0）、举杯 5 只；截图。
8. 再次真实指针点钟（间隔 > 0.45s 节流门）→ 第 2 轮 **6/6**，6 只举杯含 `cup.06`（lift≈0.385），`seat.06` 以 `Fulfillment` 解决，结果哈希由 `386fd55ae8e4…` 变为 `ebbda346a159…`；截图。
9. `Z` 撤销 → 回第 1 轮 5/6（父子快照 `snap.0001`），cup.06 落回碟、四槽回载且仍有效；再 `Z` → 回 `snap.0000` 0/6、四槽空；`Backspace` 恢复基线。
10. Play 期间 `console.get --level error` 为 0 条、`groundTruth.consoleErrors=0`（允许既有 UAL 静态字段编译警告）；`editor.playmode.stop` 后 stopped；可选 MCP 只读探测 `--tools editor_status` 得到 `unity-mcp 1.4.0`。
11. 退出：保持 auto tick 时 `editor.quit --discard true` 退出自己的 Editor，确认 PID 消失、目标项目无实例。

实测截图（`docs/editor-control/screenshots/`）：`01-s0-initial.png`、`02-select-cup06.png`、`03-bell-5of6-anomaly.png`、`04-undo-baseline-s0.png`、`05-combo-a-four-slots.png`、`06-combo-a-first-5of6.png`、`07-combo-a-second-6of6.png`、`08-undo-combo-a-5of6.png`、`09-undo-to-s0.png`（均为 `capture.game_view --source screen` 1500×900，含真实 HUD 与 3D）。

## 项目注意点与限制

- batchmode Editor 不弹 GUI 条款对话框，但也没有可见窗口；真实截图走 `capture.game_view --source screen`（Game 视图 render target），实测 URP 正常出图。GUI Editor 下的真实屏幕/鼠标仍受本机条款状态限制，未验证。项目验收脚本的截图同样先写临时目录校验 PNG，再以不覆盖方式发布到 `docs/editor-control/screenshots/`；目标已存在/符号链接会失败而不是删除原件。
- 首次在全新 worktree/归档打开该工程时，Unity 可能自动改写 `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`（`m_RuntimeSettings.m_List` 被清空）并生成被忽略的 `Library/`、`Logs/`、`UserSettings/`；在独立 worktree 运行，关闭后检查 diff，只恢复该无关自动改动并重跑真实截图回归确认。
- Play 前必须 `OpenBaselineScene()` 与 `PrepareControlViewAsync()`；后者把 GameView 窗口改到 1500×900，否则 batchmode 默认 642×1062 左右的小窗口会让 HUD 面板重叠/截图异常。
- 玻璃钟点击有 450ms 双点合并门；敲钟后等约 1.6s 再截图/断言稳定 lift。
- 真实的键盘/指针输入都能驱动 HudUI；游戏不使用 `EventSystem`/物理碰撞，`simulate_pointer` 的 `Hits` 为空是预期（事件仍进入 Input System 鼠标，由 HudUI 读 `Mouse.current` 后走 `PickAtScreen`/UI 按钮矩形路由）。
- 没有改玩法规则、数值、场景资产或美术；只改了输入读取/UI 按钮路由、项目级输入后端与包清单、并新增 Editor 控制探针与验证脚本。玩家构建产物未在本次重新构建验证（只做编辑器进程内自检/离屏渲染回归，如需发布构建另跑 `tools/build_player.sh`）。
