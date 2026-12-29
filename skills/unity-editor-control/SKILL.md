---
name: unity-editor-control
description: 通过官方 Unity CLI 与 com.unity.pipeline 包连接并驱动一个已打开项目的 Unity Editor，完成层级与资源读写、撤销、编译与日志检查、Play 模式、真实输入模拟和 Game 视图截图。适用于需要让 AI 在真实 Unity 工程中操作并验证交互、定位编译或运行时问题；不适用于仅改纯文本、脱离 Unity 的离线编辑或替代正式构建流水线。
---

# Unity Editor 控制（官方 CLI + Pipeline）

用官方 `unity` CLI 连接运行中的 Editor/开发 Player，通过 `com.unity.pipeline` 执行有状态的操作。优先用 `unity command` 的现成命令；没有合适命令时才用 `script eval`，稳定重复的逻辑再沉淀为项目命令或 Editor 工具。

## 不可省略的约束

- **每次调用都锁定目标项目**：显式传 `--project-path <Unity 项目目录>`（或设置 `UNITY_PROJECT_PATH`），并先确认返回实例的 `projectPath` 与 PID 属于该项目。不要猜端口、PID 或实例；不要操作其他项目、审核中的实例或用户未授权的 Editor。
- **先检查 Safe Mode 与阻塞**：首次连接前运行 `unity pipeline editors --json`，目标若 `safeMode` 非空就停止并报告（其 Pipeline 服务器不会正常响应，重试无用）。`unity status` 若显示 `blockedBy.dialog` 或被对话框阻塞，停止并告知用户对话框内容，不要自动点击条款或未知按钮，不运行 `unity terms accept`。
- **不改全局状态**：不写全局 MCP 客户端配置（`unity mcp configure` 需用户明确授权）、不安装全局 skill、不把本机路径/令牌/日志写入仓库。安装项目包用 `unity pipeline install --project-path <项目> --no-skill --non-interactive`，只改目标项目的 `Packages/`。
- **失败安全退出**：只关闭自己启动且 PID 匹配的实例；`--discard` 只用于自己可丢弃的会话，不用 `--force` 骚扰未知实例。退出前停止自己启动的 Play Mode；auto tick 的恢复与 close 顺序见收尾一节（自己启动的 batchmode Editor 保持 auto tick 直到退出，不要先关再 close）。异常路径也要清理自己的进程。
- **隔离工作区与资产防脏**：尽可能在独立 worktree / 临时归档里跑真实 Editor；Unity 首次打开可能自动改写受版本控制的设置资产（实测 URP `UniversalRenderPipelineGlobalSettings.asset` 的 `m_RuntimeSettings.m_List` 被清空）。关闭后检查 `git status`/diff，只恢复与本任务无关的自动改动，再用渲染/截图确认；不要把自动改写混进提交，也不要让多个任务共用一个正在验收的 worktree。
- **不改变玩法或美术来迁就测试**：不要为让脚本通过而改规则、数值、模型或场景资产。输入层与 Editor 测试工具属于集成适配，需与玩法改动分开说明。

本项目实测的 Unity CLI 1.4.0 已知问题：`unity projects create`、`unity open --until-ready`、`unity run` 可能挂起且不启动 Editor；改用 Editor 二进制直接启动 `-batchmode -projectPath <项目> -logFile <日志>`，随后只用带 `--project-path` 的 `status` / `command` / `recompile` / `capture` / `close`。GUI Editor 可能停在 “Unity Editor Software Terms” 对话框，不要代为接受；在无交互环境用 `-batchmode` Editor + Pipeline（Game 视图截图在 batchmode 也可用）。

## 推荐流程

### 1. 连接与确认实例

```bash
UNITY_PROJECT_PATH=/path/to/unity-project
python3 scripts/unity_editor_ctl.py --project-path "$UNITY_PROJECT_PATH" status
# 或直接使用官方 CLI：
unity pipeline editors --json
unity status --project-path "$UNITY_PROJECT_PATH" --until-ready --timeout 120
unity command --project-path "$UNITY_PROJECT_PATH" editor.status
unity command --project-path "$UNITY_PROJECT_PATH" editor set_auto_tick --enabled true   # 仅对用户已运行、你不会关闭的 Editor 需在结束时还原 false
```

`scripts/unity_editor_ctl.py` 是通用安全包装（只依赖 Python 3 标准库）：`status` / `wait-ready` / `editors` / `cmd` / `eval` / `play-start` / `play-stop` / `capture` / `close --pid <期望PID>` / `mcp-probe`。它在无实例、加载中、Safe Mode、对话框阻塞、PID 不匹配或 capture 目标不安全时以非零码拒绝，不猜测目标。退出码：`2` 参数或拒绝、`3` 无实例、`4` 未就绪、`5` 阻塞、`6` 命令失败、`14` 超时。`scripts/selftest_editor_ctl.py` 用标准库 unittest 覆盖 capture 的正反例（无需 Editor）。

需要自己启动隔离的 batchmode Editor 时（先确认目标项目无其他实例、无残留锁文件，不删除别人的 `Temp/UnityLockfile`）：

```bash
# 从 `unity editors --json` 的已安装 location 推导 Editor 二进制路径（macOS 在 *.app/Contents/MacOS/Unity）
UNITY="<Unity Editor 可执行文件>"
"$UNITY" -batchmode -projectPath "$UNITY_PROJECT_PATH" -logFile "$LOG" &
# 记录自己启动的 PID，并核对 `unity status --project-path ...` 的 pid 与之一致
```

### 2. 发现命令，不做猜测

```bash
unity command --project-path "$P"                # 命令组
unity command --project-path "$P" <group>        # 组内命令与参数说明
unity command --project-path "$P" --query <词>   # 搜索命令（若 CLI 1.4.0 的 --query 挂起，改用列出命令组）
```

常见命令速查（场景/层级、组件、脚本与撤销、编译与日志、Play/输入/截图）见 [references/commands.md](references/commands.md)。`script eval` 的代码放项目现有目录外的文件（如 `AgentScripts/`）避免触发导入，或使用单行 `--code`；多次重复的 eval 再沉淀为 `[CliGroupCommand]` 项目命令。

### 3. 层级、读写与撤销

- 先读后写：`scene.get_hierarchy --include-components true`、`component.get_properties` / `component get_fields`、`gameobject find`。
- 修改用官方 authoring 命令（`gameobject.*`、`component.set_field`、`component add` 等）；`component.set_field` 对场景对象的修改可撤销但不会自动保存，需要时 `scene.save`。
- Editor Undo 栈用 `Undo.PerformUndo()/PerformRedo()`；若在 `script eval` 中自己分组，显式 `Undo.IncrementCurrentGroup()`、`Undo.SetCurrentGroupName(...)`、`Undo.FlushUndoRecordObjects()`，否则新建对象后的改名/移动可能被并进同一组，一次撤销直接把对象删掉。
- **不要用 Editor Undo 冒充玩法撤销**：游戏内撤销应走游戏自己的规则/快照栈；Editor Undo 只用于场景编辑。撤销后读回实际值，不要只看命令返回成功。

### 4. 编译、日志与恢复

```bash
unity recompile --project-path "$P" --timeout 90 --format json   # 失败退出码 6，errors 带 file/line/column/code/message
unity command --project-path "$P" console.status
unity command --project-path "$P" console.get --tail 30 --level error
unity command --project-path "$P" script recompile --wait           # 新版等价入口
```

- 编译错误时不能进入 Play（会报 `Cannot enter play mode while scripts have compile errors`）；读 `errors` 修复/删除坏文件后再 `recompile`。失败编译通常不断开 Pipeline，成功编译会触发 domain reload，连接短暂断开后轮询 `editor.status` 到 `ready` 再发命令。
- 改脚本后若 Editor 未自动刷新，显式 `unity recompile`；不要依赖 `autoRefresh` 的时机。
- `console.status.groundTruth` 是 Editor 自身的错误/编译状态真值，`console.get` 只读当前保留的条目；修复后的成功编译会把旧编译错误从 Console 清掉。

### 5. Play Mode、真实输入与截图

Play Mode 前先确认打开的是目标场景（重启后 Editor 不保证还打开原场景，空场景会让层级为空、截图全空）：

```bash
unity command --project-path "$P" editor.playmode.start    # 自动临时打开 Run In Background 直到退出 Play
# 轮询 editor.status 到 playMode == "playing"，并用 runtime.status 看 IsPlaying / LoadedLevelName
unity command --project-path "$P" runtime.simulate_key --key Space --action press
unity command --project-path "$P" runtime.simulate_pointer --x 750 --y 350 --action click
unity command --project-path "$P" capture.game_view --source screen --width 1500 --height 900 --output-path /abs/out.png
unity command --project-path "$P" editor.playmode.stop
```

关键事实：

- **Pipeline 只能驱动 Input System，永远不驱动旧 `UnityEngine.Input`**。项目必须安装 `com.unity.inputsystem` 且 Active Input Handling 为 Input System 或 Both；读旧 Input 的玩法无法被 `simulate_*` 测试——要么把输入层迁到 Input System（保留旧输入回退，避免双触发），要么提供项目 Editor 测试钩子并如实说明不是真实输入。**IMGUI（`OnGUI`/`GUILayout`）也不接收 Pipeline 的模拟指针**；若必须点 UI 按钮，需要项目自己把 Input System 指针路由到按钮动作。
- `simulate_*` 是排队事件，下一帧才被应用；`press`/`click` 会按住一个输入更新。玻璃钟/冷却类操作之间要等待节流窗口并等动画稳定后再截图。
- 指针坐标是 Game 视图渲染目标像素（原点左下），不是输出 PNG 的像素。以 `capture.game_view` 返回的 `gameViewWidth`×`gameViewHeight` 为准；PNG 像素到指针坐标：`x = px * gameViewWidth / width`，`y = (height - py) * gameViewHeight / height`。`simulate_pointer` 的 `Hits` 为空通常只是没有 EventSystem/UI Toolkit/物理接收者，事件仍可能到达 Input System。
- **batchmode 的 Game 视图默认窗口可能很小/非目标比例**，而 Editor 脚本中的 `Screen` 可能返回 Editor 主窗口尺寸；在 `MonoBehaviour` 运行时 `Screen` 才对应 Game 视图。先 `capture.game_view` 一次打开/预热视图，再截图；需要可复现 5:3 截图时用项目 Editor 工具准备 Game 视图窗口尺寸（见项目参考，不要直接改玩法 UI 布局来凑合）。
- 截图核对：既看 PNG（打开图片确认 HUD/画面/状态），也读回真实状态（组件字段或项目只读探针），两者交叉验证；`--source camera` 可绕开窗口直接渲染相机（URP 下 `--overlay true` 可叠 overlay UI，但 IMGUI 不一定在内），`--source screen` 才是 Game 视图所见。
- **安全发布截图**：`scripts/unity_editor_ctl.py capture` 默认拒绝覆盖或删除已有目标，拒绝符号链接（含悬空链接）、目录和不安全父路径；它先让 Unity 输出到同目录唯一临时目录，校验非空 PNG 后以不覆盖的硬链接/独占创建发布，失败只清自己的临时目录、原件不变。显式 `--overwrite` 也只允许原子替换普通文件，仍拒绝符号链接/目录。直接 `unity command capture.game_view --output-path` 会覆盖已有文件，优先用新路径或包装脚本。

### 6. 收尾

1. `editor.playmode.stop` 并确认 `playMode == "stopped"`、`sceneDirty` 符合预期；Play 中的运行时修改不会持久化。
2. **auto tick 与 close 顺序**：auto tick 是 Editor SessionState 设置、随进程结束消失。自己启动的 batchmode Editor **保持 auto tick 开启直到退出**，先 `editor.quit --discard true`（Pipeline 可达时最快）或 `unity close <项目> --discard`；**不要先关 auto tick 再让后台 batchmode Editor 处理 `unity close`**，它可能不再 tick 而 30 秒超时。只有对用户已运行、你**不会关闭**的 Editor，或你明确要继续使用的 Editor，才在结束时 `editor set_auto_tick --enabled false` 还原原值。
3. 只关闭自己的实例：核对目标项目与 PID 后执行退出命令；确认进程消失且 `unity status --project-path` 无该实例。`unity close` 失败时不要升级到 `--force` 去碰未知实例，报告并保留现场；只终止已核对命令行含本项目路径的自己启动的 PID。
4. 清理自己创建的临时脚本、截图和测试文件；检查 `git status`/diff，恢复 Unity 首开可能自动改写的无关设置资产，不要把日志、绝对路径、令牌或本机用户名带进仓库。

## 超时与故障恢复

| 现象 | 处理 |
| --- | --- |
| 命令退出 12 / 连接被拒 | 多半是成功编译后的 domain reload；等 `editor.status` 到 `ready` 再重试，不要重复发修改命令。 |
| 命令退出 14 / TIMEOUT | 命令可能仍在 Editor 中执行（`script eval` 超时后可能继续落地）。先读回状态/日志确认是否已生效，再决定是否重试；不要盲重发有副作用的命令。 |
| `editor.status` 显示 `blocked_by_dialog` | 停止操作并报告 `dialog` 内容；不自动接受条款或未知对话框。 |
| Safe Mode | `unity pipeline editors --json` 中目标 `safeMode` 非空，先修复编译错误或人工退出 Safe Mode；重试无效。 |
| Play 拒绝启动 | 看 `console.status` / `console.get --level error`；编译错误先修复；未打开场景先打开并保存目标场景。 |
| 截图空白/过小/面板重叠 | 确认 Play 已加载正确场景；先预热 capture；用项目工具把 Game 视图尺寸设为目标值；不要用 Editor 脚本里的 `Screen` 当 Game 视图尺寸。 |
| 旧输入/IMGUI 无反应 | Pipeline 只能写 Input System；按上文检查包与 Active Input Handling，并确认 UI 路由/输入层适配。 |
| 退出时 `unity close` 超时 | 多半是先前把后台 batchmode Editor 的 auto tick 关了；自己启动的实例全程保持 auto tick，先 `editor.quit --discard true`。仍不行只终止已核对的自己启动的 PID，绝不杀未知进程。 |
| capture 目标冲突/符号链接/失败 | 包装脚本默认拒绝已有文件、符号链接（含悬空）、目录；失败时原件不变。先确认路径为新文件，或显式 `--overwrite` 只替换普通文件；不要用 `unlink` 清目标绕过保护。 |
| 首开 URP/设置资产被自动改写 | Unity 首次导入可能改受版本控制的资产；在独立 worktree/临时归档操作，关闭后检查 diff，恢复无关自动改动并重跑渲染/截图确认。 |

更多真实故障与例子见 [references/troubleshooting.md](references/troubleshooting.md)。

## 可选 MCP

 Pipeline 也提供 `unity mcp --project-path <项目>` 的 MCP stdio 服务器，工具集与 `unity command` 同源。能跑 shell 时优先用 CLI（更直接、可控）；需要 MCP 时只读探测可用 `scripts/unity_editor_ctl.py --project-path "$P" mcp-probe --tools editor_status`，不要擅自执行 `unity mcp configure` 修改客户端配置。详见 [references/optional-mcp.md](references/optional-mcp.md)。

## 项目专用参考

- 本仓库《谜向》第六席 Unity URP 项目的具体路径（相对仓库）、Input System 适配、`MixiangControlTools` 探针、按钮 ID、实测流程与截图位置：读 [references/project-sixthseat.md](references/project-sixthseat.md)。其他项目不要套用该文件里的项目命令与 UI 布局。

## 参考

- [references/commands.md](references/commands.md)：连接、作者命令、撤销、编译日志、Play/输入/截图、关闭命令速查。
- [references/troubleshooting.md](references/troubleshooting.md)：超时、域重载、对话框、空场景、截图尺寸、旧输入与退出清理的真实故障表。
- [references/optional-mcp.md](references/optional-mcp.md)：可选 MCP stdio 使用与只读探测，不写客户端配置。
- [references/project-sixthseat.md](references/project-sixthseat.md)：《谜向》第六席项目专用说明。
