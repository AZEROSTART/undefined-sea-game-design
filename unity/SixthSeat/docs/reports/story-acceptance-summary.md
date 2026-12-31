# 《谜向》第六席 · Unity 完整剧情逻辑流程验收报告（feat/unity-sixth-seat-story → feat/story-hint-fixes 界面与提示修订）

- 工作树：独立 worktree `sea-story-68`（分支 `feat/story-hint-fixes`，由 `feat/unity-sixth-seat-story` `4f485e5` 新建；未改动其他工作树、其他工程与 bot 目录）
- 构建：Unity `6000.7.1f1` + URP `17.7.0`，macOS arm64 本机 Player（Mono2x，Metal），`MIXIANG_BUILD_RESULT result=Succeeded totalErrors=0 totalWarnings=0`
- 环境：macOS 26.6.2 arm64（Apple M5），屏幕主尺寸 1512×982 pt @2x，辅助功能注入权限 `AXIsProcessTrusted=true`
- 证据边界：`feat/story-hint-fixes` 只改界面、提示文案与校验错误文案（`HudUI.cs`、`StoryContent.cs`、`GameController.cs` 的初态/空槽提示、`chapter.ts`、`rules.ts`、`DraftValidator.cs` 及重建 DLL），并补充验收回归；**未改玩法判定、输入映射、美术、灯光、材质、GLB/节点资产、冻结夹具与 `art/**`**。

## 1. 本轮完成内容

| 模块 | 实现 |
| --- | --- |
| 核心（C#，`rule-engine/csharp/src/Mixiang.Rules`） | `Discoveries.cs` 逐行移植 `discoveries.ts` 十条路线（A–D、H1–H3、X1–X2、W）、三层渐进线索、`discovered/activeInCurrent/currentSix/safeEscapeCurrent/safeEscapeAchieved` 三口径分离；`Engine.Preview` 无副作用预演（与提交共用校验/模拟器，不写时间线/证据槽/分支）；`StepTrace.Diff` 与 `EventLogEntry.SubjectId/TargetId` 因果证据补齐；`Snapshot.InputCommand/InputTargetId` 支持 B 路线“同一次 focus 输入”判定；重建 `Assets/Plugins/Mixiang/Mixiang.Rules.dll`（本分支提示/校验错误文案修订后 SHA-256 `b2c450b4c8c8cce922dea4e620515276c2bd4e8230b22b52efe004699c4b094c`）。既有 `Chapter.Derive` 阶段/里程碑/相位由 Unity `StoryContent.cs` 配上与 `chapter.ts` 对齐的叙事、目标与三层提示文本。 |
| 结构化规则目录（`RuleCatalog.cs`） | 保留既有下标语义，扩展为 **16 主体 / 6 触发 / 22 条件（含 2 个“且”槽）/ 21 动作 / 3 例外**，覆盖章节主线与十条路线所需全部积木（绑定 `seat`/`cup`/`owner`、最近宾客、跟随席主/输入源、倒影显示跟随目标、保留证据类型、灰规主人、绑定席位对应杯等）；只拼装 `RuleDef` 交给真实 `DraftValidator`/`RuleEngine`，不写死任何路线的对象 ID、槽位顺序或结果。 |
| 控制器（`GameController.cs`） | 章节/手记/预演/音效事件状态；灰规 L/N 与“不存在者”解锁开关（按快照生效与回溯回载、激活后不可关闭）；异常证据可保留/替换/清空并跨回溯保留；撤销/重开/任意快照回溯（`JumpToSnapshot`，旧分支保留，从已有子节点的快照继续运行自动生成 `branch:` 分叉）；继续探索；预演字段级差异；新发现/新线索解锁自动展开手记；`PresentationCueLog` 音效演出事件（见 §5）。 |
| 沉浸 HUD（`HudUI.cs`） | 顶栏：标题/章节步进标题/六段进度/`x/6`/“进行中·沙盒 6/6·危险 6/6·安全脱身”徽标/机位；底部操作坞常驻选中/注视状态 + 注视/移开/撤销/重开/故事/手记/预演/时间线/规则编辑/诊断；左侧五页签只读面板（故事、手记、预演、时间线、诊断），右侧四槽结构化编辑器（含“例外”行与“静默开轮”）；默认折叠，保留五人动作、黑雾布光与场景可见性；手记 10 条未发现只显示轻提示/未解锁时显示“线索还没到”；右侧四槽四张填满在 1500×900 / 1280×800 / 1024×768 均不溢出且不被操作坞遮挡。 |
| 验收与试玩工具 | `StoryAcceptance.cs` 播放器验收（`-mixiang-story-acceptance`，`-mixiang-story-scope all|mainline`）；`StateProbe.cs` 只读状态探针（`-mixiang-state-probe`）；`tools/real_input_story.swift` 真实系统级 CGEvent 主线试玩；`tools/verify_story.sh` / `tools/real_input_story.sh` / `tools/play_story.sh`；`Autopilot.cs` 仅同步“手记自动展开”后的命中区测试前置收起。 |

## 2. 主线（S0 → 安全脱身）实测快照哈希

1500×900 播放器 `scope=all`，由 `HudUI.Perform*` 入口 + 画布真实射线点击玻璃钟（`ProcessCanvasPointer`）驱动，真实引擎逐步计算：

| 快照 | 轮 | 完成度 | 章节阶段 | 手记发现 | ResultHash（前 16 位） | 说明 |
| --- | --- | --- | --- | --- | --- | --- |
| snap.0001 | 1 | 5/6 | retain | 0/10 | `03bb9d5896fc9594` | 基线首响；保留 cup.06 无主悬空证据 |
| snap.0002 | 2 | 5/6 | seatMaster | 0/10 | `b7a5988ed8dca641` | 实验一：杯子属于最近宾客 → 并列线索 |
| snap.0003 | 3 | 5/6 | reflection | 0/10 | `9af1cdac440455eb` | 实验二：归对应席 + 跟随席主 + 空席跟随输入源 → 跟随线索 |
| snap.0004 | 4 | 5/6 | proof | 0/10 | `afcd87c832122fc5` | 实验三：倒影显示所绑定杯的跟随目标 → 映照线索 |
| snap.0005 | 5 | 5/6 | registration | 0/10 | `268b9963b7c5b5dc` | 证认：保留杯属于其倒影映照的对象 → 证明名册含操作者，灰规 G 启用 |
| snap.0006 | 6 | 5/6 | danger | 0/10 | `6abe77bd85eae1eb` | 登记：回合开始灰规 G 让操作者成为宾客但未入席 |
| snap.0007 | 7 | 5/6 | dangerSeated | 0/10 | `e2b862d696a9c822` | 操作者入席第六席，尚未举杯 |
| snap.0008 | 8 | 6/6 | dangerSeated | 0/10 | `3f3d910975cb7e17` | **危险 6/6**：`dangerousCompletion=true`、`storyEnding=false`、未达成安全脱身 |
| snap.0009 | 9 | 6/6 | ending | 0/10 | `03f995615f31826f` | **安全结局**：操作者不存在且未入席、灰规 L 签发合法离席、6/6 |
| snap.0010 | 10 | 5/6 | free | 0/10 | `b90250f8e89d8660` | 继续探索：新轮不再满足当前安全结局，但本章节分支保留 `endingAchieved=true` |

- 三口径实测：主线安全结局 `currentSix=true / safeEscapeCurrent=true / safeEscapeAchieved=true / discoveredCount=0`；危险 6/6 `currentSix=true / safeEscapeAchieved=false / dangerousCompletion=true / storyEnding=false`；沙盒 6/6（A/D/H1/H2/H3）`currentSix=true / safeEscapeAchieved=false / storyEnding=false`；W 沙盒 6/6 `sandboxComplete=true / dangerousCompletion=false / safeEscapeAchieved=false`。**主线全程无注视，手记 0/10，不误记 B/H1**。
- 确定性回放：新 `GameController` 从 S0 用相同规则目录/开关重放主线 10 个快照，逐项比对 `snapshotId|round|completion|ResultHash|stage|discoveredCount|evidence` **10/10 完全一致**（见 `player-story-acceptance-1500x900.txt` 的 `deterministic-replay-*` 与 `mainline.snapshotHashes`）。
- 回溯/分叉：`snap.0006` 回溯后章节回退、结局记录消失；从已有子节点的快照继续运行生成 `branch:snap.0011`，旧分支（含 `snap.0009` 安全结局）仍在时间线可重放；再回溯旧分支生成 `branch:snap.0012`。

## 3. 十条路线可达与反例（1500×900 播放器 `scope=all`，130/0）

| 路线 | 真实操作轮次 | 实测结果 |
| --- | --- | --- |
| A 空椅赴宴 | 2 响 | 首响 5/6 记 A 且手记自动展开（新发现徽章）；再响 6/6 沙盒非安全 |
| B 注视登记 | 1 响 + 真实注视空席 + 1 响 | 注视前不记 B；诊断页选第 6 席并提交真实 `Focus(seat.06)` 同快照登记入席 → 记 B；再响危险 6/6 非安全 |
| C 自主觉醒 | 1 响 + 静默开轮 | 一轮连锁 3 响、5 名自主者、5/6 记 C；静默开轮 20 次举杯/3 响仍 5/6，C 保留 |
| D 杯子赴宴 | 2 响 | 首响 5/6 记 D；再响 6/6 沙盒非安全 |
| H1 倒影映名 | 3 响两段式 | 首响 5/6 记 H1（映出操作者并入席）；二响补归属 5/6；三响 6/6 沙盒非安全 |
| H2 钟自鸣 | 3 响两段式 | 首响 5/6 记 H2（钟入席且本轮自鸣 2 次）；二响换归属后本轮仅 1 响仍保留 H2；三响 6/6 沙盒非安全 |
| H3 有名空牌 | 3 响两段式 | 首响 5/6 记 H3（无主牌先亮名再入席）；二响补归属 5/6；三响 6/6 沙盒非安全 |
| X1 顶名 | 1 响 | 五张失踪守界员工牌显操作者名、无主牌保持空白，5/6 记 X1，非 6/6 |
| X2 被宣布不存在 | 未解锁拒绝 + 解锁 1 响 | 未解锁原子拒绝且不写时间线；解锁后 0/6、五人仍占席、记 X2 |
| W 破壁 | 2 响（解锁 + 灰规 L/N） | 首响 5/6 无发现；二响灰规 L 签发无主空白工牌合法离席 → 6/6 记 W；三响回 5/6，W 保留为已发现但当前不可见 |

反例与边界（全部通过）：
- 主线安全结局 0 发现；安全结局后残留 `reflection.06.reflects=operator.player`，继续实验通用倒影骨架两响 6/6 **不误记 H1**；通用钟骨架 6/6 不误记 H2；通用工牌骨架 6/6 不误记 H3。
- B 跨轮：先无反应注视空席、下一轮纯规则让操作者入席 → 不记 B；X2 同开灰规 L/N → 五人被合法送走 5/6、0 发现；已显名无主工牌合法离席只记 H3 不记 W；X1 六张全显名不记 X1。
- C 跨轮：上一轮三响 + 下一轮直接赋自主者 → 不记 C；同一轮第一响前/时就已直接赋自主者再凑满三响 → 不记 C。
- 渐进线索：S0 全部 `hintsUnlocked=1`、未发现条目 `title/categoryLabel/observed/meaning/hint2/hint3` 全为 `null`；通用工牌骨架首响只解锁 H3/X1/W 到第 2 层，二响到第 3 层且仍不泄露标题/观察/含义；S0 点“再看一点”显示“线索还没到”。
- 预演：在最近规则、最终裁定规则两次预演后当前快照、时间线长度、章节、手记、保留槽、发现数均未改变；最终裁定预演给出“若运行将达成安全结局”但当时真实状态仍是危险 6/6。
- 继续探索：安全结局后开新轮（5/6）章节进入 `free`，`endingAchieved=true` 保留；撤销回 `snap.0009` 后恢复 `ending`。

## 4. 三尺寸与真实系统级输入

| 验证 | 入口 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1500×900 完整剧情 + 十条路线 + 反例 + 回放 + 提示/界面回归 | `-mixiang-story-acceptance -mixiang-story-scope all`（播放器） | **PASS 130 / 0** | `player-story-acceptance-1500x900.txt`；`docs/screenshots/story-*.png`（1500×900 13 张，另两尺寸各 9 张） |
| 1280×800 主线 + 四槽/五页签布局 | `-mixiang-story-acceptance -mixiang-story-scope mainline`（播放器） | **PASS 49 / 0** | `player-story-acceptance-1280x800.txt`；`story-1280x800-*.png`（9 张） |
| 1024×768 主线 + 四槽/五页签布局 | 同上 | **PASS 49 / 0** | `player-story-acceptance-1024x768.txt`；`story-1024x768-*.png`（9 张） |
| 真实系统级 CGEvent 主线（1500×900） | `sh tools/real_input_story.sh`（Swift `.cghidEventTap` 真实鼠标/键盘 + `screencapture` + 只读探针） | **PASS 47 / 0** | `real-input-story-evidence.json`、`real-input-story.log`、`real-story-01..10-*.png` |
| 既有自动巡检回归（最终构建） | `-mixiang-autoplay` 1500×900 / 1280×800 / 1024×768 | **60/0、49/0、49/0** | `player-autoplay-*-story-rerun.txt` |
| 既有五人动作验收（最终构建） | `-mixiang-keeper-acceptance`（含双轨对照帧） | **45 / 0** | `keeper-acceptance-story-rerun.txt` |
| 编辑器进程内自检 | `RunSelfTest`（`-batchmode`） | **62 / 0**（含 24,774 项字段比对 0 差异） | `editor-selftest-report.txt` |

真实系统级输入覆盖：3D 玻璃钟真实鼠标点击（画布射线拾取）、底坞“诊断/规则/预演/手记/故事”真实点击、左侧滚动面板内“保留第六杯异常/灰规 L/N/不存在者解锁/预演敲钟/继续探索/再看一点”真实点击、右侧 4 槽全部词块 ◀▶ 真实点击拼出主线各阶段规则（含 52 个槽位控件的布局校验）、真实键盘 `Backspace` 重开 / `Space` 敲钟 / `Z` 撤销；10 张窗口截图由系统 `screencapture -l` 采集。

布局探针结果（四槽填满 + 例外行，含固定 56px 错误提示区）：
- 1500×900：右侧面板 `(1070,66,420x665)`，52 个 slot 控件全部在面板内且底边 ≤ 操作坞上方，`overflow=false`；
- 1280×800：面板 `(1027,66,403x665)`，`overflow=false`；
- 1024×768：面板 `(830,66,360x665)`，`overflow=false`；左侧文字按面板宽度换行（无横向滚动条/右缘裁切），左右面板底边停在操作坞上方。

### 4.1 `feat/story-hint-fixes` 新增回归断言（1500×900 `scope=all`）

- **实验三触发占条件额度**：`hint-reflection-trigger-quota-error-explains-extra-one-condition` 校验 `CONDITION_LIMIT` 文案含“事件触发时最多可再加 1 个条件（当前 2 个条件）”与“持续生效（无事件）”；`hint-reflection-continuous-trigger-two-conditions-valid` 校验改为持续生效后两条件草稿通过；主线 `mainline-14b` 校验故事实验三提示二/三明确“持续生效（无事件）”与条件额度。
- **安全裁定不存在者解锁**：主线 `mainline-23b` 校验危险已入席裁定提示二/三同时出现“裁定开放：灰规 L/N”和“诊断页…实验解锁：不存在者”；`PERMISSION_DENIED` 文案追加解锁入口提示（TS/C# 同步，TS 新增单测覆盖）。
- **撤销/回溯回初态不误开空轮，同时保留主动空规则实验**：`undo-to-s0-restores-baseline-slot1-and-clears-extra-slots` 校验撤销回 S0 恢复槽 1 基线；`undo-to-s0-space-ring-is-baseline-5of6-not-empty-0of6` 校验此时敲钟得到 5/6 基线首响；`active-empty-rules-cleared-hints-empty-round-still-allowed` 与 `active-empty-rule-experiment-still-opens-0of6-round` 校验玩家主动清空四槽后仍可开 0/6 空规则快照且提示明确。
- **过滚与报错位移**：`rules-validation-error-reserves-fixed-height-no-slot-shift` 校验报错出现前后 `slot1.Subject.left` 与 `slot1.Action.right` 纵坐标不变且 `overflow=false`；`left-panel-overscroll-clamped-{story,notebook,preview,timeline,diagnostics}` 与负向滚动断言校验五页签按实测内容高度滚动、拖到远超底部会被夹回 `LeftMaxScrollY`（截图 `story-ui-error-fixed-height.png`）。
- 三尺寸与真实 CGEvent 主线：`verify_story.sh` 全量复跑 130/0、49/0、49/0、真实输入 47/0、编辑器自检 62/0；TS `npm test` 116/116（新增提示/文案单测）与 `replay:verify` 24,774 项 0 差异。

## 5. 音效演出事件接口（`PresentationEvents.cs`）

`GameController.Cues`（`PresentationCueLog`）是纯逻辑广播，不依赖任何音频资源：外部表现层订阅 `OnCue`，按 `Kind` 分发即可接入真实音效/震动/字幕；`Recent` 与 `CountOf(kind)` 供调试断言。稳定事件名：

`bell.rung`、`cup.raised`、`all.seated.raised`、`observe.started`、`seat.legal.leave`、`evidence.retained`、`evidence.cleared`、`preview.run`、`preview.failed`、`validation.rejected`、`simulation.aborted`、`round.committed`、`chapter.stage.changed`、`discovery.unlocked`、`hint.unlocked`、`ending.safe`、`completion.dangerous`、`completion.sandbox`、`chapter.continue`、`timeline.undo`、`timeline.restart`、`timeline.jump`、`gray.activated`、`unlock.granted`。

```csharp
controller.Cues.OnCue += cue => {
    // cue.Kind / cue.Id / cue.Text / cue.Round / cue.Completion / cue.Sequence
    // 例：cue.Kind == CueKinds.BellRung → 播放钟声；cue.Kind == CueKinds.SafeEndingAchieved → 播放结局演出
};
```

播放器验收已断言：首响广播 `bell.rung×1`、`cup.raised×5`、`all.seated.raised`、`round.committed`、`chapter.stage.changed:retain`；保留异常广播 `evidence.retained`；危险 6/6 广播 `completion.dangerous`；安全结局广播 `seat.legal.leave`、`ending.safe`、`chapter.stage.changed:ending`；预演只广播 `preview.run` 且不产生 `round.committed`；未解锁 X2 广播 `validation.rejected`。

## 6. 试玩入口

```sh
# 1) 直接试玩（首次自动重建 Builds/SixthSeat.app；默认 1500×900）
sh unity/SixthSeat/tools/play_story.sh
#    指定尺寸：WIDTH=1280 HEIGHT=800 sh unity/SixthSeat/tools/play_story.sh

# 2) 一键复现全部剧情验收（自检 → 重建 Player → 1500×900 all → 1280/1024 主线 → 真实 CGEvent 主线）
sh unity/SixthSeat/tools/verify_story.sh
#    无辅助功能权限/仅逻辑验收：MIXIANG_SKIP_REAL_INPUT=1 sh unity/SixthSeat/tools/verify_story.sh

# 3) 只跑真实系统级输入主线（需图形会话与辅助功能权限）
sh unity/SixthSeat/tools/real_input_story.sh

# 4) 既有布局/人物回归（可选）
sh unity/SixthSeat/tools/verify_all.sh
```

手动试玩路线：进入 S0 后按“故事”页提示推进；点“诊断”保留第六杯异常；用“规则编辑”四槽的 ◀▶、添加规则、清空与“例外”行拼规则；点玻璃钟或按 `Space` 运行；“预演”页先看无副作用字段差异；“手记”页看十条路线与逐层线索；“时间线”页回溯任意快照继续分叉；“重开 (退格)”清空到 S0。左侧面板可用鼠标滚轮滚动。

## 7. 未覆盖项与已知边界（如实说明）

- **真实系统级输入范围**：CGEvent 真实鼠标/键盘主线只在 1500×900 自动跑完整主线；1280×800 / 1024×768 的真实输入仅在播放器验收入口（`HudUI.Perform*`/`ProcessCanvasPointer`，与按钮共用同一入口）覆盖，未用 CGEvent 逐尺寸重跑；十条路线与反例由播放器验收入口覆盖，未全部用 CGEvent 手点。
- **滚动条/滚轮**：左侧手记/故事内容超出视口时依赖滚动；自动验收与 CGEvent 主线均未驱动鼠标滚轮滚动到长列表最底端（关键按钮如“再看一点/预演/保留/继续探索”都在首屏或已覆盖）；真实滚轮滚动仅按 Unity IMGUI 标准行为，未做自动化回归。
- **编辑器图形会话 / Input System Editor 控制**：旧的 `tools/verify_editor_control.py`（Editor Play + Pipeline Input System）未针对新五页签/例外行/手记自动展开更新，本轮未重跑；本轮真实输入为独立 Player 的 CGEvent。图形 Editor Play（`RunEditorPlaythrough`）与 `RunEditorRenderVerify` 未在本轮重跑，旧报告保留为历史证据。
- **平台/后端**：仅 macOS arm64 Mono2x（Metal）实测；Windows/Linux、IL2CPP/AOT、WebGL、移动端/触屏、手柄未验证。
- **音频资源**：只提供 `PresentationCueLog` 事件接口，未接入真实音频资源或混音（按“勿做美术”要求）；事件顺序/次数已断言，实际听感未验。
- **美术/演出**：未新增或调整美术、黑雾 Shader、灯光、人物动作、相机；章节相位（黑雾/云海/交叠）只读取 `Chapter.Derive` 并在故事页展示百分比与原因，未做连续混合或结局导演动画。
- **词条范围**：`RuleCatalog` 为 16/6/22/21/3 的受限白名单（对齐网页版第一关所需积木与等价写法），不提供自由文本/任意布尔组合/所有六种条件类型的全组合；超出目录的规则无法在 Unity UI 拼出，但引擎仍按真实 `DraftValidator` 拒绝/判定。
- **多分支显示**：时间线面板列出全部快照（主线/分叉），回溯/分叉由真实引擎生成 `branch:`；未提供分支图形化树状图或删除分支功能（与引擎“只移动指针、保留旧分支”一致）。
- **发现手记识别边界**：与 `discoveries.ts` 相同（B 必须同一次 focus 输入内入席；C 必须同一次输入第 3 响之后写入自主者；H1 Display 需在当前或紧邻父快照；H2 额外钟响需在钟入席同一轮；W 仅认无主且仍空白工牌离席）。这些边界已在反例中验证，不做放宽。
- **性能/可读性**：未做性能基准；1024×768 左侧面板较窄，长段落换行较多，仍完整可读且按钮可点；未适配手机竖屏/超宽屏。
- **隐私**：`docs/reports/real-input-story-evidence.json` 只记录窗口几何与步骤结果，不含本机用户目录；`real-input-story.log` 不含 `$HOME`；Unity 构建产物不入库。
