# 命令速查（官方 Unity CLI 1.4.0 + com.unity.pipeline 1.2.0 实测口径）

所有命令都加目标项目，避免误连其他实例：

```bash
P=/path/to/unity-project
U=unity
Q() { "$U" command --project-path "$P" --json "$@"; }
```

`unity command` 的 `--json` 直接输出命令结果（失败时 stderr 给错误，退出码见下）。`script eval` 返回带引号的 JSON 字符串时需再解析一次。

## 连接与状态

```bash
unity --version
unity pipeline editors --json
unity status --project-path "$P" --until-ready --timeout 120
unity status --project-path "$P" --format json
Q editor.status
Q authoring.get_root
Q runtime.status                      # Play 中：IsPlaying / IsFocused / RunInBackground / LoadedLevelName / FrameCount
```

- `unity pipeline editors --json` 的条目有 `projectPath`、`pid`、`hasPipelinePackage`、`pipelineServer.isReachable`、`safeMode`。
- `unity status` 的实例字段：`pid`、`port`、`projectPath`、`version`、`state`、`batchmode`，被阻塞时有 `blockedBy`/`dialogs`。
- 需要启动隔离实例时直接调 Editor 二进制：`<Unity> -batchmode -projectPath "$P" -logFile <log> &`，然后记录并核对 PID。

## 场景、层级、资源与组件

```bash
Q scene.list_open
Q scene.get_hierarchy --include-components true
Q scene.open --path Assets/Scenes/Foo.unity
Q scene.save
Q gameobject.create --name ProbeCube --primitive cube
Q gameobject.rename --target ProbeCube --name ProbeCube_Renamed
Q gameobject.set_transform --target ProbeCube_Renamed --position '[2,1,0]' --rotation '[15,0,0]'
Q gameobject.set_tag --target MainCamera --tag MainCamera
Q component.add --target ProbeCube --type Camera
Q component.get_properties --target ProbeCube --type Transform
Q component get_fields --target ProbeCube --component Transform --detail value
Q component set_field --target ProbeCube --component Transform --field m_LocalPosition --value '{"x":1,"y":2,"z":3}'
Q asset.create_folder --path Assets/Probe
Q asset.delete --asset Assets/Probe/Broken.cs --confirm true
```

优先用 `unity command --project-path "$P" <group>` 查看当前版本确切的命令名与参数（作者命令组包括 `scene.*`、`gameobject.*`、`component.*`、`asset.*`、`script.*`、`package.*`、`settings.*`）。`gameobject.create` 新建的相机默认是 `Untagged`，需要 `Camera.main` 时先 `gameobject.set_tag --target ... --tag MainCamera` 并保存场景。

## 执行 C# 与撤销

```bash
Q script.eval --code 'return UnityEditor.EditorApplication.isPlaying;'
Q script.eval --code 'return "probe";'
Q script eval --file AgentScripts/Probe.cs --timeout 30
Q script recompile --wait
Q recompile --project-path "$P" --timeout 90 --format json
```

- 代码文件放 `Assets/` 外（如 `AgentScripts/`），避免写文件触发导入/重编译；单行查询用 `--code`。
- Editor 场景撤销：

```csharp
// 同一 eval 内读回
UnityEditor.Undo.PerformUndo();
return UnityEditor.Undo.GetCurrentGroupName();
```

- 自行分组（避免新建对象与改名/移动并入同一 Undo 组）：

```csharp
UnityEditor.Undo.IncrementCurrentGroup();
UnityEditor.Undo.SetCurrentGroupName("My Edit");
Undo.RegisterCreatedObjectUndo(obj, "Create");   // 或 RecordObject
UnityEditor.Undo.FlushUndoRecordObjects();
```

- Editor Undo 只用于场景编辑；玩法撤销必须调用游戏自己的规则/快照逻辑。未保存的撤销不改磁盘场景，只有 `scene.save` 才落盘。

## 编译、日志与 Console

```bash
unity recompile --project-path "$P" --timeout 90 --format json
Q console.status
Q console.get --tail 30 --level error
Q console.get --tail 30 --level warn
Q console.get --tail 30 --since 123 --since-session <session>
Q console.clear
```

`unity recompile` 失败退出码 `6`，`data.errors` 数组带 `type/file/line/column/code/message`；成功返回 `status: completed`、`failed: false`；成功编译触发 domain reload，随后轮询 `editor.status` 到 `ready`。`console.status.groundTruth` 提供 `compilationFailed`、`consoleErrors`、`consoleWarnings`、`ageMs`。

## Play Mode、真实输入与截图

```bash
Q editor.playmode.start
Q editor.status
Q runtime.status
Q editor.playmode.stop

Q runtime.simulate_key --key Space --action press        # 也支持 down / up；Key 名见 Input System（Digit1、Backspace、F、Z…）
Q runtime.simulate_pointer --x 750 --y 350 --action click # move / down / up / click；可选 --button left|right|middle
Q capture.game_view --source screen --width 1500 --height 900 --output-path /abs/out.png
Q capture.game_view --source camera --camera Hero --width 1500 --height 900 --output-path /abs/cam.png
```

- `simulate_*` 只写 Input System，不驱动旧 `UnityEngine.Input` 与 IMGUI；详见 SKILL.md。
- `editor.playmode.start` 自动把 Run In Background 打开直到退出 Play；`editor.status` 的 `playMode` 为 `playing`/`stopped`。
- 截图返回 `{width,height,bytes,source,savedPath,gameViewWidth,gameViewHeight}`；`gameViewWidth/Height` 是 Game 视图渲染目标尺寸，也是 `simulate_pointer` 坐标口径（原点左下）。
- 首次 capture 可能打开 Game 视图并提示用 camera 回退，重复一次再读 `--source screen`。
- 直接 `unity command capture.game_view --output-path` 会覆盖已有文件。优先用安全包装：`python3 scripts/unity_editor_ctl.py --project-path "$P" capture --output-path <新文件>`；它默认拒绝已有文件/符号链接/目录，先写临时目录校验 PNG 再原子无覆盖发布；`--overwrite` 仅允许原子替换普通文件，失败时原件不变。
- Play 中运行时状态可读组件字段：`Q component.get_properties --target <对象> --type <脚本类型>`（public 字段）；纯 C# 数据需项目只读探针或 `script eval`。

## 关闭与清理

```bash
Q editor.quit --discard true            # 自己的可丢弃会话；Pipeline 可达时最快最稳（保持 auto tick 开着）
unity close "$P" --timeout 30 --discard --format json   # 官方关闭；--discard 仅用于自己的会话
Q editor set_auto_tick --enabled false  # 仅用于用户已运行且你不会关闭的 Editor；自己启动的实例直接退出即可
```

auto tick 存在 SessionState、随 Editor 退出消失。自己启动的 batchmode Editor 不要在退出前关 auto tick，否则后台实例可能不再 tick、`unity close` 超时；保持开启直到 `editor.quit --discard true`/`unity close --discard` 完成。

`editor.quit` 若未给 `--discard`/`--save`，有未保存场景会失败；`unity close` 默认 `--if-saved`。只对确定由自己启动且 PID 匹配的实例这样操作，且不用 `--force` 代替诊断。

## CLI 退出码（1.4.0 实测量级）

| 退出码 | 含义 | 处理 |
| --- | --- | --- |
| 0 | 成功 | 读返回并用状态读回交叉验证 |
| 2 | 参数错误 | 改命令行，不原样重试 |
| 6 | 命令已执行但失败 | 读错误（编译错误/运行时异常/InvalidOperation）后修复 |
| 8 | 测试运行有失败 | 看失败用例 |
| 12 | 没有 Editor 响应 | 常见于 domain reload；等 ready 后重试 |
| 13 | 未知命令或找不到 | 用命令组列表确认命令名 |
| 14 | 超时 | 命令可能已在 Editor 中执行；先读回状态，再决定是否重试 |
| 18 | Input System 提示对话框打开 | 需用户处理对话框，不自动接受 |
