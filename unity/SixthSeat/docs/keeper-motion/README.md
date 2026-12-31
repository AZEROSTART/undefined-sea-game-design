# 谜向 · 五席举杯

[主视角实录](Hero.mp4) · [环视机位实录](Survey.mp4) · [主视角 HUD](Hero-HUD.png) · [环视 HUD](Survey-HUD.png)

![五席举杯、停顿与落杯](KeeperMotion.gif)

**玩家选择对照（构建后的 macOS 播放器实机帧，7.39 MB）**：左 A 选择第 2 杯，右 B 选择第 4 杯；依次为点击选杯 → 注视 → 移开视线 → 点击空席第 6 杯。方框与字幕是后期标注，画面本身来自播放器活动相机；两段各 212 帧、1500×900、24 fps，GIF 以 12 fps 输出。验收记录见 [`../reports/keeper-acceptance-report.txt`](../reports/keeper-acceptance-report.txt)。

![选择第 2 杯与第 4 杯时的实时反应对比](KeeperChoice.gif)

两段视频分别来自正式场景的 Unity Play，1500 × 900，24 fps，各 241 帧。两次重开各录一遍，因此呼吸和雾的位置略有差异。录制使用相机 RenderTexture，画面不含 IMGUI，发光亮度与 Game 视图略有差异。上面的两张 HUD 图来自 Game 视图。GIF 裁掉外围空白，把第 6–8 秒的停杯缩短至半秒。

[待机](01-idle.jpg) · [注视第二杯](02-focus.jpg) · [转向空席](03-empty.jpg) · [伸手](04-reach.jpg) · [握杯](05-grip.jpg) · [举杯](06-raise.jpg) · [环视](07-survey.jpg) · [落碟](08-place.jpg) · [收手](09-release.jpg)

## 表现接入

分支基于 `efdadac`。保留原来的 Bootstrap、GameController、HudUI、输入、规则、灯光、场景、GLB 与节点清单。WorldView 加载后持有 `Keepers`，通过既有 HandleTransition、HandleRestart 和 Tick 推进，不增加事件订阅。既有流程无需另外调用举杯。向 OpenCode 提供以下接口。

| 接口或数据 | 用法 |
| --- | --- |
| `GameController.SelectedId` 与 `Current.World.FocusId` | 默认逐帧读取。选择 cup.01…05 时各自偏头。注视对应杯、宾客或座位约 0.43–0.72 秒后收住呼吸、微微回望。清除注视后恢复，仍选中时保留选杯反应。选中或注视 seat.06、cup.06，或出现悬杯异常，会引发错峰不安。 |
| `view.Keepers.SetAttention(selectedId, focusId)` | 可选的表现覆盖，例如指针悬停。两个参数可各自传 null。持续到 FollowController、回溯或重开。不会写入控制器或修改选择环。 |
| `view.Keepers.FollowController()` | 恢复读取选中和注视状态。 |
| `view.Keepers.HoldSeconds` | 提交前设置。默认 3 秒，各人再错开 0–0.34 秒。若剧情需等外部信号落杯，可设为 `float.PositiveInfinity`。 |
| `view.Keepers.ReleaseCups(Time.timeAsDouble)` | 提前落杯，回落后先松手、再收臂。只改变画面。 |

**规则边界**　只有当轮 `RoundStats.RaiseRecords` 中存在对应的 guest、seat、cup 三元组，且该提交有相应 `RaiseSucceeded`，才从静止开始抓杯。按 `PoseMath.RaiseEventCupOrder` 排序，同次提交中的同杯连锁合并。中途再次举杯从可见姿势续接。缺记录的席位不会因历史 Raised 标记而举杯。回溯直接还原记录对应的持杯或落碟姿势。第六杯完全沿用原来的异常和升降采样，递牌手及 badge.06 未加动作。

前五杯仍使用原位与 0.385 升程，WorldView 在更新指示环之前以手部阶段确定实际高度。停顿后自动落杯不清除引擎 Raised、举杯记录或完成度。需要**可见高度**时读 `view.Glb.ObjectsByEngineId[id].transform.localPosition`，单独调用 CupViewAnimator.Sample 得到原有规则姿态采样。现有绑定只覆盖固定五席，未设计跨席换人伸手。

## 输入与规则接入（`feat/keeper-motion-input`）

核对结论：`WorldView.HandleTransition` 只调用一次 `Keepers.Transition`，`HandleRestart`/回溯走 `Keepers.Reset`，每帧 `Tick` 只读取 `Controller.SelectedId` 与 `Current.World.FocusId` 及悬杯异常；选择、注视、移开、空席和切换机位本来就有唯一驱动源，**没有新增选择/注视事件订阅，也没有在界面层调用 `SetAttention`**，避免重复驱动。杯 06 始终由既有 `CupViewAnimator` 负责，`KeeperMotion` 只写前五杯的 localPosition，不动 `cup.06` 与 `badge.06`。

| 补充接口 | 作用 |
| --- | --- |
| `GameController.SubmitRuleDefs(RuleDef[] rules, string reason = "external")` | 外部规则输入桥：与 `SubmitRing` 共用同一个 `Engine.Ring`、校验/回滚、`AfterNewSnapshot` 与 `OnTransition` 广播，不修改四槽草稿，不另设表现驱动。用于规则目录无法拼出的真实规则（如“任一宾客 → 举起 cup.01”）：`guest.01` 成功，`guest.02…05` 在 trace 中为 `skipped / NotCorrespondingCup`，本轮只有 1 条举杯记录，`1/6`。 |
| `KeeperMotion.GetState(index)` / `PerformerCount` / `ExternalAttentionActive` | 只读诊断（`Recorded/Raising/Selection/Gaze/Unease/Reach/Lift/CupLift`），供播放器验收读取真实驱动值；不写入状态、不改变行为。固定 5 席，访问第 6 席抛 `ArgumentOutOfRangeException`。 |

输入规则边界：单人规则下仅 `cup.01` 对应第一席抓杯，其余四席保持静止且无记录；若上一轮五人已举杯、下一轮改用单人规则，其余四人从当前姿势放杯回落、仅第一席保持举杯。连续敲钟时已有举杯记录从可见姿势续接并延长停顿；停顿结束自动落杯但保留引擎记录，再响从落碟重新抓杯。举杯中撤销立即按目标快照复位（回 S0 为全落碟/全收手；回上一轮持杯快照为直接还原持杯），重开同帧清零且后续无残留。第六杯只随 `CupViewAnimator` 的异常悬空或组合 A 再响升至 0.385，`badge.06` 世界矩阵全程逐值不变。

播放器独立验收入口（`Bootstrap` 参数，界面默认流程不变）：

```sh
"$BUILD/SixthSeat.app/Contents/MacOS/Mixiang Sixth Seat" -mixiang-keeper-acceptance \
  -mixiang-report docs/reports/keeper-acceptance-report.txt -mixiang-shots <shots> -mixiang-frames <frames> \
  -screen-fullscreen 0 -screen-width 1500 -screen-height 900 -logFile <log>
```

`-mixiang-shots` 写关键状态 HUD 截图（`keeper-*.png`）；`-mixiang-frames` 额外输出两段对照 JPG（`trackA-*` 选第 2 杯、`trackB-*` 选第 4 杯，各 212 帧 1500×900/24 fps），用活动相机 RenderTexture 读回真实渲染帧。

## 动作与绑定

| 席位 | 原姿势与动作 | 呼吸周期 | 伸手 / 抬杯 |
| --- | --- | --- | --- |
| 一 | 机械手从肩侧外展，短促握柄 | 3.90 s | 0.465 / 0.450 s |
| 二 | 手离开太阳穴后绕过脸侧，回望时抬头 | 5.20 s | 0.535 / 0.496 s |
| 三 | 肩线端正，手从膝侧越过桌边 | 4.70 s | 0.540 / 0.477 s |
| 四 | 一手仍抚胸，另一侧缓举，落杯较晚 | 3.43 s | 0.570 / 0.517 s |
| 五 | 保持递牌，空手先抽回再向前够杯 | 4.22 s | 0.614 / 0.485 s |

原始五个角色均为合并网格。Blender 按同版分件源文件标记躯干、头发、脸、衣领、持牌手、衣袖、手掌与各指节。按各席的肩肘腕路径搬运衣袖截面，校正弯肘内侧法线，为每根手指烘焙弯曲。运行时读取约 958 KiB 的 `Assets/Resources/KeeperMotion.bytes`，含颈轴、部件标签、肩权重、八个伸手关键姿势和举起姿势。待机绕颈轴转头，胸肩随呼吸位移，衣摆固定，未缩放整个人物。接触后手掌和手指相对杯柄锁定。CPU 拾取与渲染共用更新后的顶点和边界。

## 验证与复建

- 本分支在构建后的 macOS 独立播放器（`Builds/SixthSeat.app`，窗口 1500×900，Apple M5 Metal）运行 `-mixiang-keeper-acceptance`：**45 项通过 / 0 项失败**，证据 `docs/reports/keeper-acceptance-report.txt`、关键状态截图 `docs/screenshots/keeper-*.png`、对照动图 `KeeperChoice.gif`。覆盖真实画布点击选择不同杯（第 2、5、3、6 杯与 Survey 第 5 杯）、`Engine.Focus` 注视/换目标/移开视线、空席错峰不安、Hero/Survey 切换不重置状态与状态保持、基线首响五人举杯握柄锁定、连响续接不落杯、停顿自动落杯保留记录后再响、举杯中撤销（回 S0 与回上一轮持杯）、重开立即清零与 1 秒后无残留、单人规则只让第一席举杯且其余四人拒绝/无记录（含上一轮已全员举杯时回落）、零记录 48 帧无人举杯、组合 A 第六杯由动画器举起与 `cup.06`/`badge.06` 隔离。
- 同一重建播放器回归既有自动巡检：1500×900 **60/0**、1280×800 **49/0**、1024×768 **49/0**（含双机位六杯逐杯点击/注视、双击门、组合 A 两响 5/6→6/6、撤销/重开），报告 `docs/reports/player-autoplay-*.txt`；Editor 进程内自检 **62/0**（`editor-selftest-report.txt`）。
- 历史（f14c7aa）：Unity 6000.7.1f1，macOS Editor Play，正式场景 SixthSeat。双机位 3,920 项通过，0 项失败。含 482 帧 × 7 个杯钟中心拾取、482 帧递牌工牌矩阵、注视与清除、首响 5 条记录、错峰、升程、落杯保留记录、第六杯悬空。清空唯一举杯槽再响，在 0 条记录下连续检查 48 帧，随后撤销和重开。该分支当时尚未接入单人拒绝的真实玩法事件，本分支已通过 `SubmitRuleDefs` 与播放器验收补齐。
- 另用 Input System 模拟指针点击玻璃钟，读回 5/6、5 条记录、异常开启，Digit2 切至 Survey，双机位 HUD 截图见上。MixiangSelfTest 62 项通过，控制台 0 错误。保留工程已有的 UAL 编译警告。Autopilot 只把错峰探针从 0.30 秒移到握柄后的 0.65 秒，保持最终采样时刻及判定阈值。未重建独立 Player。
- Bake 校验逐个检查 9 个姿势的手臂顶点与桌沿、碟、杯身近似包络，五席最小杯柄间隙 0.000165–0.000337，量化后握柄位移误差至多 0.0001，运行时用同一升程抵消。没有穷举所有三角面接触或任意帧的衣褶自碰撞。
- 重录时从新开的 Play 会话调用 `MixiangUnity.EditorTools.KeeperMotionReview.Start()`。仅用于专门的测试会话，会重开、选杯、注视、敲钟、清槽与撤销，输出到工程 `Logs/motion/take-*`，含双机位 JPG 和 review.txt。
- 已带绑定，正常运行不依赖 Blender。下列重烘焙命令从仓库根目录运行，需本地有 `art/keepers-nocturne` 对应的 5b0f53b 提交及 Blender 5.3.1。烘焙脚本先检查 GLB 哈希，匹配该版本导出器的曲线取样。简化后每人 56 个腿部顶点匹配到同名静止衣摆，未参与上身动作。重复烘焙已逐字节比对。

```sh
cd unity/SixthSeat
mkdir -p Logs/motion
git show 5b0f53b:art/first-level/nocturne/sixth.blend > Logs/motion/sixth.blend
blender --factory-startup -b Logs/motion/sixth.blend --python-exit-code 1 -P ../../art/first-level/nocturne/motion/bake.py
python3 ../../art/first-level/nocturne/motion/verify.py
```
