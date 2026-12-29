# 故障与恢复（实测记录，按现象查）

| 现象 | 原因/证据 | 恢复方式 |
| --- | --- | --- |
| `unity projects create` / `open --until-ready` / `run` 长时间无输出或挂起，只多出 `unity --internal-auth-broker-serve` | CLI 1.4.0 在这些子命令上未拉起 Editor | 结束**自己的**挂起 CLI 进程；改用 Editor 二进制直接启动 `-batchmode -projectPath <项目> -logFile <日志>`；建项目用 Editor `-createProject`；日常只使用 `status`/`command`/`recompile`/`capture`/`close --project-path` |
| `unity command --query <词>` 挂起（1.4.0 实测） | CLI 查询/搜索路径异常，只留下 auth broker 子进程 | 结束自己的 CLI 与该 auth broker（核对父进程/命令）；改用 `unity command --project-path <P>` 列出组、`unity command --project-path <P> <group>` 列出组内命令 |
| GUI Editor 停在 “Unity Editor Software Terms” 对话框 | `terms status` 为 not-accepted；`status` 返回 `blockedBy.reason: dialog` | 不要点接受、不运行 `unity terms accept`；在无交互环境改用 `-batchmode` Editor + Pipeline。需要 GUI 时请用户本人接受条款后重试 |
| `pipeline editors --json` 中目标 `safeMode` 非空 / Pipeline 无响应 | Editor 带编译错误进入 Safe Mode，其服务器不应答 | 不重试连接；修复编译错误或由用户退出 Safe Mode；`console.status`/日志可辅助，但 Safe Mode 下 CLI 命令通常不可用 |
| 写入错误脚本后 `unity recompile` 退出码 6 | 编译失败，JSON `data.errors` 含 `CSxxxx`、文件、行列；`console.status.groundTruth.compilationFailed=true` | 读 `errors` 修复/删除坏文件再 `recompile`；失败编译一般不断开连接（`codeLoadCount` 不变） |
| 编译错误期间 `editor.playmode.start` 失败 | `Cannot enter play mode while scripts have compile errors. Fix them, then run script recompile.` | 先让 `recompile` 成功并把 `editor.status` 轮询到 `ready`（成功编译触发 domain reload），再进入 Play |
| 成功编译后命令短暂失败/退出 12 | 域重载期间 Pipeline 不响应 | 轮询 `unity status --project-path <P> --format json` 或 `editor.status` 到 `ready`；不要重复发修改命令 |
| `script eval` 超时（退出 14 / TIMEOUT） | 脚本可能仍在 Editor 内继续运行，副作用可能稍后落地 | 先读回状态/日志确认，不盲目重发写操作；后续 eval 给足 `--timeout`，长等待用 `--detach`/`job wait` |
| Play 后层级为空、`LoadedLevelName` 为空/非目标场景、截图全空 | Editor 重启/域重载后不保证打开原场景；Play 了空未命名场景 | 在 Edit Mode 明确 `scene.open --path Assets/Scenes/...` 并读 `scene.get_hierarchy` 确认根节点，再 `editor.playmode.start`；不要随手 `scene.save` 未确认的场景 |
| batchmode 下 Game 视图截图叠层、面板重叠或颜色异常 | 默认 Game 视图窗口很小/竖屏比（实测 642×1062 而 UI 按 1500×900 布局）；Editor 脚本里的 `Screen` 可能是 Editor 主窗口而非 Game 视图；首次 capture 才创建 Game 视图 | 先 `capture.game_view` 预热；在 Edit Mode 用项目工具把 GameView 窗口调整到目标渲染尺寸（读取 `Handles.GetMainGameViewSize()` 或相机 `pixelWidth/Height` 校验，见项目参考）；不要用 Editor 脚本里的 `Screen.width/height` 计算指针坐标，改用 `capture` 返回的 `gameViewWidth/Height` |
| `simulate_pointer` 返回 `Hits: []` 并提示没人接收 | 没有 EventSystem/InputModule/物理接收者；事件仍进入 Input System 鼠标 | 只要项目从 `Mouse.current` 读位置/按键并做自己的射线拾取即可生效；有 uGUI/物理/UI Toolkit 时才需要相应接收器 |
| `simulate_key/pointer` 无反应或报错 | 项目读旧 `UnityEngine.Input`；或未装 `com.unity.inputsystem`；或 Active Input Handling 为 Input Manager | 安装包并把 Active Input Handling 设为 Input System 或 Both（项目级改动，需要负责人同意）；把玩法输入层切到 Input System（可保留旧输入回退但避免双触发）；IMGUI 按钮需项目自行把 Input System 指针路由到按钮动作，Pipeline 无法注入 IMGUI 事件 |
| 自己实现 Input System 点 UI 按钮时坐标准/点错按钮 | `GUILayout.BeginArea` 内 `GUILayoutUtility.GetLastRect()` 是相对该 Area 的局部坐标；未加 Area 原点会整体偏移；不贴右/下边缘时难察觉 | 记录按钮矩形时加回 Area 原点（`area.x + r.x`，`area.y + r.y`），换底左坐标用 `Screen.height - (area.y + r.y + r.height) * scale`；用真实 pointer 点击后读回 `LastUiAction`/按钮计数验证 |
| `simulate_pointer` 点中位置在某一帧后漂移 | 选择/消息文本导致面板行高变化，旧坐标失效 | 每次点击前重新查询当前 UI 按钮矩形/投影坐标，不要缓存整轮坐标 |
| 退出 Play 后对象字段/场景变化没保留 | Play 中运行时修改不持久化 | 需要持久化的设置放在 Edit Mode 修改并 `scene.save` |
| `unity close` 报未保存场景/超时 | 默认 `--if-saved` 遇到未保存场景会拒绝；或后台 batchmode Editor 的 auto tick 被关掉后不再处理退出请求（实测先关 auto tick 再 close 30 秒超时） | 自己启动的 batchmode 实例保持 auto tick 开启，先用 `editor.quit --discard true`（Pipeline 可达时最快），失败再 `unity close <P> --discard`；auto tick 随进程退出消失，无需先关。只有用户已运行且你保留的 Editor 才还原 false；超时后不要用 `--force` 碰未知实例，只终止已核对命令行含本项目路径的自己启动的 PID |
| 关闭后 `unity status` 仍短暂列出旧实例 | CLI 枚举有短暂缓存/滞后 | 以 `unity status --project-path <P>` 无实例 + 进程 PID 消失为准；启动新实例前确认旧 PID 已退出，避免把陈旧记录当作占用 |
| 首次打开新 worktree/归档后 `git status` 多出 URP/全局设置资产改动 | Unity 首次导入可能自动重写某些设置资产（实测 URP `UniversalRenderPipelineGlobalSettings.asset` 的 `m_RuntimeSettings.m_List` 被清空），同目录还会生成 `Library/`、`Logs/`、`UserSettings/` | 在独立 worktree/临时归档中运行并保持与验收中的工作区隔离；关闭后检查 diff，只恢复与本任务无关的自动改写，再重跑渲染/截图/自检确认；不要把自动改写提交，也不要让多个任务共用一个工作区 |
| capture 目标已有文件 / 同名冲突 / 符号链接 / 失败 | 直接 `unity command capture.game_view --output-path` 会覆盖已有文件；旧包装脚本曾 unlink 目标；写入一半失败会破坏原件 | 用 `scripts/unity_editor_ctl.py capture`：默认拒绝已有文件、符号链接（含悬空）和目录，先写同目录唯一临时目录并校验 PNG，再以硬链接/O_EXCL 无覆盖发布；`--overwrite` 只原子替换普通文件，仍拒绝符号链接/目录；任何失败只清自己的临时目录，原件不变。`scripts/selftest_editor_ctl.py` 覆盖这些负例。 |
| 自身启动的 Editor 失联但进程仍在 | 脚本异常/退出流程中断 | 根据保存的 PID 核对 `ps -p <pid> -o command=` 含本项目路径后再终止；绝不按名字批量杀 Unity 进程；确认 `unity status --project-path <P>` 无实例 |

## 失败安全退出检查表

1. 停止自己启动的 Play：`editor.playmode.stop`，确认 `editor.playMode == "stopped"`（如果连接还在）。
2. 删除自己写入的临时探针脚本/资产；不要把编译错误样例留在仓库。
3. 自己启动的 batchmode 实例保持 auto tick 直到退出请求被处理；先 `editor.quit --discard true`（自己的可丢弃会话），失败再 `unity close ... --discard`；不要先关 auto tick。只有用户已有且你保留的 Editor 才在结束时还原 false。
4. 确认自己的 PID 退出、`unity status --project-path <P>` 无实例；只在核对 PID 与命令行后兜底终止自己的进程。
5. 校验 `git status`/diff：不提交日志、临时库、截图之外的本机路径或用户名；不推分支，除非任务明确要求。
