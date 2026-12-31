# 《谜向》第六席 · Unity URP 首个可玩接入

本目录是仓库内可重建的 Unity 6 URP 工程（`unity/SixthSeat`），把暗黑未来版（nocturne）`sixth.glb`、`nodes.json` 双机位、真实 netstandard2.1 C# 规则核心与冻结夹具 `initialWorld` 接成可玩场景。**不制作新美术**：Unity 默认运行时资产原样取自 `art/first-level/nocturne/runtime/sixth.glb` 与 `nodes.json`（来源 `art/keepers-nocturne` 5b0f53b，SHA-256 与 `tools/sync_runtime_assets.sh` 预期一致，复制到 StreamingAssets）；**浏览器默认资源 `art/first-level/runtime`、`rule-engine/editor/public/runtime` 与冻结规则夹具 `replay-suite.json` 均未改动**。集成分支 `feat/unity-ui-fog-integration` 在 `f94c2e9` 黑雾布光（`NocturneLighting.cs`、`NocturneMist.shader`、瓷杯暖光、URP 玻璃/Bloom）之上应用了 `adf8549` 的默认收起新 HUD（`HudUI.cs`、`MixiangControlTools.cs`、`Autopilot.cs`、验证脚本与证据），两边同时运行，未改美术设计、规则或数值；选中/注视/异常指示环沿用既有 `three3d-core.js` 的尺寸、颜色与摆放参数。**首关 Demo 整合（本分支 `feat/sixth-seat-demo`）**在提示修订 `1982c1b` 之上合并独立程序合成音频 `5619e31` 与三段实机演出 `8f4854c`（开场、危险入席、安全脱身，原样取自 `art/story-cinematics`），并补充真实输入的音频/音量/同步断言与带声音实机录屏；交付与验收汇总见 `docs/reports/demo-integration-summary.md`。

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
| 点击 3D 杯子 / 诊断面板的六杯列表 | 选中杯子（射线多命中时再次点击在候选间切换） |
| `F` / 底部操作坞「注视选中 (F)」 | 对选中对象提交真实 `Engine.Focus`，产生 `ObserveStarted` 事件与注视环 |
| `C` / 底部操作坞「移开视线 (C)」 | `Engine.Focus(null)` 清除注视 |
| 点击 3D 玻璃钟 / `Space` | 用当前四槽草稿调用真实 `Engine.Ring`；0.45s 内快速双击只开一轮 |
| 底部操作坞「诊断」展开后的「保留第六杯异常 (R)」/「清空保留槽 (Del)」 | 真实 `Engine.RetainEvidence` / `ClearEvidence`（`cup.06` 悬空时可用） |
| `Z` / 底部操作坞「撤销 (Z)」 | `Engine.Backtrack(parent)`，杯/钟立即按目标快照复位，四槽载回该快照生效规则 |
| `Backspace` / 底部操作坞「重开 (退格)」 | 新建 `RuleEngine(initialWorld)` 回 S0，四槽恢复「槽 1 基线 + 其余空」 |
| `1` / `2` 或顶栏「主视角 (1)」/「环视机位 (2)」 | 切换既有 `Hero` / `Survey` 相机 |
| 底部操作坞「规则编辑」展开后的「添加规则 / 清空 / ◀ / ▶」 | 用结构化白名单词条组合规则；敲钟时提交校验与推演 |
| 底部操作坞「规则编辑」/「诊断」或面板「收起 ▴」 | 按需展开/收起四槽规则编辑器与观察诊断面板（默认均收起） |

界面显示：顶栏只显示简洁中文目标进度「目标：让六席全部举杯」+ 六段进度条 + `x/6`（只读 `Snapshot.Goal.Completion` 与 `Goal.SeatStatus` 的 `Resolved` 真值）；底部操作坞常驻选中/注视状态、注视、移开、撤销、重开、规则编辑、诊断入口；底栏提示与诊断面板中的快照、哈希、杯/席 id、原因枚举等英文调试字段统一清洗为中文；展开诊断面板可看六杯中文状态、六席中文进度与清洗后的最近动态。

### 完整剧情试玩入口（本分支新增）

```sh
# 直接试玩（首次自动重建 Builds/SixthSeat.app；默认 1500×900）
sh unity/SixthSeat/tools/play_story.sh
# 指定尺寸：WIDTH=1280 HEIGHT=800 sh unity/SixthSeat/tools/play_story.sh
# 一键复现全部剧情验收（自检 → 重建 Player → 1500×900 全量 → 1280/1024 主线 → 真实 CGEvent 主线）
sh unity/SixthSeat/tools/verify_story.sh
# 无辅助功能权限时跳过真实 CGEvent：MIXIANG_SKIP_REAL_INPUT=1 sh unity/SixthSeat/tools/verify_story.sh
# 只跑真实系统级输入主线（需图形会话与辅助功能权限）：sh unity/SixthSeat/tools/real_input_story.sh
```

新增界面入口（默认全部收起，不遮挡人物/桌面；展开后可用鼠标滚轮滚动左侧面板）：

| 输入 | 作用 |
| --- | --- |
| 底坞「故事」/「手记 ●」/「预演」/「时间线」/「诊断」或面板内五个页签 | 左侧切换：章节叙事+9 步进度+三层提示；十条路线手记；无副作用预演；全部快照回溯/分叉；观察、异常保留槽、灰规/解锁开关、六杯/六席选择与动态 |
| 「故事」页「再看一点（提示 2/3）」 | 逐层显示章节提示，不一次性剧透；「继续探索」保留已达成过的安全结局记录并展开规则编辑 |
| 「手记」页每条路线「再看一点」 | 只有亲手碰过相关机制才解锁第 2 层，已有发现或进入第 2 轮解锁第 3 层；任何一层只给方向不给配方；未解锁点按显示“线索还没到”；新发现/新线索解锁时手记自动展开并标「新发现 / 新线索已解锁」 |
| 手记顶部三口径 | `路线发现 x/10`、`当前 6/6（危险/沙盒/安全）`、`安全脱身：当前/本分支曾达成/未达成` 分开显示；主线安全结局手记为 0/10（不误记 B/H1） |
| 「诊断」页「保留第六杯异常 (R)」/「替换为当前第六杯异常」/「清空保留槽 (Del)」 | 真实 `Engine.RetainEvidence` / `ClearEvidence`；其他无主杯也会出现「保留 第 X 杯 为证据」；保留槽跨回溯保留，证明链需要保留证据 + 并列/跟随/映照三线索 |
| 「诊断」页「裁定开放：灰规 L/N」「实验解锁：不存在者」 | 真实 `activateGray`/`grantUnlocks` 开关；按快照生效、撤销/回溯回载、激活后不可关闭；灰规 G/L/N 以只读文本展示 |
| 「诊断」页席位进度按钮（六席） | 点席位选中为注视目标，再按「注视选中 (F)」提交真实 `Engine.Focus`（B 路线“注视空席”入口） |
| 底坞「规则编辑」四槽 + 六行（主体/触发/条件1/条件2/例外/动作） | 16 主体 / 6 触发 / 22 条件 / 21 动作 / 3 例外的受限白名单；覆盖主线、A–D、H1–H3、X1–X2、W 所需积木；「静默开轮」不产生输入钟响，只触发回合开始与规则连锁（C 路线验证）；非法草稿原子拒绝并显示真实校验信息 |
| 「预演」页「预演敲钟」/「预演静默开轮」 | 与运行共用校验与模拟器，列出轮次/完成度/六席状态/身份/杯主/席位/跟随/映照/证明线索/灰规/合法离席/事件计数/章节阶段差异；不写时间线、不移动快照、不改保留槽/开关，也不记入手记与线索 |
| 「时间线」页快照列表 | 点任意快照回溯（只移动指针、不删除旧分支、章节/手记随该分支历史重算）；从已有子节点的快照继续运行自动生成 `branch:` 分叉；旧分支可再回溯重放 |
| 真实键盘 | 既有 `1/2/F/C/Z/Backspace/Space/R/Delete` 全部保留（`R` 保留第六杯、`Del` 清空保留槽） |

主线手玩路线（均有故事页分层提示；规则词条由真实引擎校验）：首响 5/6 → 保留第六杯异常 → 实验一“杯子属于最近宾客” → 实验二“无主杯归对应席位 + 杯随席主 + 空席跟随输入源” → 实验三“倒影显示所绑定杯的跟随目标” → 证认“保留证据类型=无主 的杯子属于其倒影映照的对象”（证明成立、灰规 G 启用）→ 再开一轮登记为宾客 → 操作者入席其拥有杯子对应的席位（首响 5/6、再响危险 6/6）→ 勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”，写“已入席宾客是保留杯主人 → 成为不存在者”，敲钟得安全结局 6/6（操作者不存在且未入席、灰规 L 签发合法离席）。安全结局后点「继续探索」再开一轮会回到 5/6 的 `free` 阶段，但本分支的结局记录仍保留。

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

- **完整剧情逻辑流程（本分支 `feat/unity-sixth-seat-story`）**：`GameController` + `StoryContent` + `Discoveries`（C# 核心）+ `HudUI` 组成完整可玩流程；`StoryAcceptance.cs` 在重建的 macOS Player 中验证 1500×900 全量 **130/0**（主线 10 快照、十条路线、12 项反例、预演/回溯/分叉/继续探索/确定性回放、音效事件，以及提示/报错/撤销/空规则/过滚 13 项修订回归）、1280×800 与 1024×768 主线各 **49/0**；Swift CGEvent 真实系统级输入主线 **47/0**（10 张窗口截图）。详见 `docs/reports/story-acceptance-summary.md`。
- **音效演出事件接口**：`PresentationEvents.cs` 定义 `PresentationCue`、`CueKinds`（`bell.rung`/`cup.raised`/`all.seated.raised`/`observe.started`/`seat.legal.leave`/`evidence.retained`/`preview.run`/`chapter.stage.changed`/`discovery.unlocked`/`hint.unlocked`/`ending.safe`/`completion.dangerous`/`completion.sandbox`/`timeline.*` 等）与 `PresentationCueLog`；`GameController.Cues.OnCue` 广播真实事件顺序，不依赖音频资源，供外部表现层接入。
- **独立程序合成音频模块（`feat/story-audio`，已整合进 `feat/sixth-seat-demo`）**：`Assets/Scripts/Audio/` 只订阅 `Cues.OnCue` 观察真实事件、不消费不改 cue；23 条音色全部运行时程序合成（12s 无缝暗黑环境声、6s 悬空层、玻璃钟、五杯错峰举杯与碰杯、回溯/重开、危险低音簇/安全 D 大三和弦结局等），提供静音/音量（API + `M`、`[`、`]`）、防重复叠音、预演静默无污染、撤销/回溯/重开立即停瞬态并对齐悬空层。未改美术、HUD、演出或既有事件接口；真实播放器最终混合波形实测 **47/0**，短试听 `docs/audio/mixiang-audio-preview.m4a`。详见 §9。整合分支新增仅测试用途的可选参数 `-mixiang-audio-record <wav>`（及 `-mixiang-audio-record-go <信号文件>`）把最终混合输出连续写成 WAV，供带声音实机录屏使用；不传参时行为不变。
- **三段实机演出（`art/story-cinematics` `8f4854c`，已整合进 `feat/sixth-seat-demo`）**：`StoryCinematics.cs` + `InvitationLight.cs` + `Resources/InvitationLens.asset` / `InvitationHaze.shader` / `InvitationInk.shader`（原样取自美术演出分支，未在整合中改动）；独立 URP 相机与镜头只读 `Cues.OnCue`，在普通游玩首进 S0 播放开场 `Opening`（5.6s），危险 6/6 播 `Danger`（5s），安全脱身 6/6 播 `Escape`（6s）；`Esc`/空格跳过、`Z`/退格在原有输入前归还控制，回溯/继续探索/重开取消且不重播，沙盒 6/6 不触发演出。验收见 `docs/story-cinematics/README.md` 与 `docs/reports/cinematic-acceptance-*.txt`；整合分支在 `CinematicAcceptance` 追加 12 项音频同步断言（三段演出各 50 项，三尺寸全过）。
- **黑雾布光（f94c2e9 美术增量，未改动）**：`WorldView.BuildCameras` 后安装 `NocturneLighting`，为 Hero/Survey 双机位开启深度纹理、TAA 与后处理；`Resources/NocturneCrystal.mat`、`NocturneEmission.mat` 与 `NocturneMist.shader` 提供瓷杯暖光、发光/玻璃材质与分层冷雾；场景含三盏方向光、随杯移动的暖色点光、Bloom Volume 和全屏 `Sea mist` 深度雾三角。模型、材质、Shader、灯光参数均保持 `f94c2e9` 原样，未为 UI 集成调整美术。
- **暗黑版资产接入**：运行时最小 GLB 2.0 解析器（`GlbRuntimeLoader.cs`，无第三方 glTF 包），读取 `sixth.glb` 的 31 个网格节点、**284,352 个三角面**（151,753 顶点、141 个子网格/绘制批次）、**42 个材质**与 `Hero`/`Survey` 两台透视相机；glTF 右手坐标镜像到 Unity 左手坐标（`x,y,-z`、四元数 `-x,-y,z,w`、镜像后保持原三角形绕序）。31 个节点名、26 个引擎 ID、杯子/钟/相机位置与旋转均与旧版节点契约一致。
- **URP 渲染**：`PC_RPAsset` + `PC_Renderer`；42 个材质按 glTF PBR 因子在运行时生成 `Universal Render Pipeline/Lit` 材质；两个 BLEND 材质——`Crystal`（桌面/玻璃钟/工牌，alpha 0.38）与暗黑版新增 `Smoked quartz`（第二席面罩，alpha 0.53）——均按既有透明语义（透明队列 3000、ZWrite Off、Cull Off、SrcAlpha/OneMinusSrcAlpha）；其余 40 个为不透明材质。
- **规则核心**：同一 `Mixiang.Rules.dll` 在 Editor 与 Player 进程内实际加载；`ReplayVerifier.VerifyFixture` 在 Unity 进程内跑完 **24,774 项字段比对，0 差异**；夹具原始操作规则（`F.base`/`A.Rn` 等 ID 与标签）直接进引擎得到夹具哈希 `740341b3f4bc…`、`ca0424ff975c…`、`035e3c6ff4b5…`。
- **六杯选取注视（两机位）**：CPU 射线-三角形拾取（`WorldView.HitStackFromScreen`）与 `three3d-core.js` 同语义的多命中解析：碟子忽略、桌面/人物/坐席/工牌实体遮挡、透明玻璃钟后杯子保留为次候选并支持切换；选中后 `Focus` 走真实引擎快照并产生 `ObserveStarted`。Hero 与 Survey 两机位各六杯逐一点击→注视→移开已在播放器自动巡检与真实系统输入中覆盖。
- **点击玻璃钟（两机位）**：命中 `bell.01` 即用当前四槽提交 `Engine.Ring`；有 0.45s 双击节流门（`BellTriggerGate`）；撤销/重开/复位会清空门。Hero 与 Survey 均可真实点击玻璃钟并触发真实举杯。
- **真实事件驱动举杯**：`PoseMath.cs` 对齐 `three3d-core.js`：杯基准姿态取 `nodes.json` 的 `rest + rotationXYZW`，举起 `y+0.385`；`cup.06` 未举起时清倾斜；按真实 `StepTrace` 的 `RaiseSucceeded` 顺序错峰 0.09s、时长 0.62s/0.46s 举杯/落杯；`BellRung` 按事件 `serial` 去重驱动钟摆脉冲。
- **人物动作输入规则接入（`feat/keeper-motion-input`）**：`WorldView` 只保留一条驱动路径（`HandleTransition → Keepers.Transition`、`Reset`、每帧 `Tick` 读取 `SelectedId/FocusId`）；新增 `GameController.SubmitRuleDefs(RuleDef[], reason)` 外部规则桥（同一 `Engine.Ring`/`OnTransition`）与 `KeeperMotion.GetState(index)` 只读诊断。播放器 `-mixiang-keeper-acceptance` 实测见 `docs/reports/keeper-acceptance-report.txt`（45/0），对照动图 `docs/keeper-motion/KeeperChoice.gif`（7.39 MB）；说明见 `docs/keeper-motion/README.md`「输入与规则接入」。未改美术、灯光、场景、规则目录或界面流程。
- **初始第六杯落碟与异常反馈**：S0 时 `cup.06` 落在 `RT_Saucer_06`（`y=1.605`、单位四元数，覆盖 GLB 默认悬浮的 `y=1.99` 倾斜姿态）；首响后无主且未举时按 `round>0 && !owner && !raised` 逻辑悬空（`+0.34` 起伏/轻摆），并显示既有配色的异常环、光柱与「第六杯 · 悬空异常（无主）」标签。
- **四槽结构化组合**：`RuleCatalog.cs` 白名单词条拼装真实 `RuleDef` JSON，交由核心 `DraftValidator` 校验；非法草稿（如未解锁「成为不存在者」、超过条件上限）整次原子拒绝、不写时间线。槽位编辑、清空、添加、撤销后回载、重开重置全部可用；卡片不随文案换行跳动，四槽填满在各支持尺寸都不溢出。
- **撤销 / 重开**：`Undo` 只移动引擎当前快照指针并复位表现（丢弃旧动画）；**撤销/回溯到最初状态 S0 时四槽恢复与“重开”一致的「槽 1 基线举杯句 + 其余空」**，可直接敲钟得到 5/6 基线首响，不再出现故事提示说“槽 1 已放好”却四槽全空、按空格误开 0/6 轮的情况；玩家仍可手动清空全部槽位后敲钟做**主动空规则实验**（生成 0/6 快照，清空/开轮提示会明确说明四槽全空）。`Restart` 新建引擎回 S0 并恢复「槽 1 基线 + 其余空」、清空保留槽与时间线。（注视本身会生成快照，先注视再敲钟后撤销一次会回到注视快照并显示四槽全空，再撤销或重开即可回 S0。）
- **计分**：`完成度 x/6`、六席状态原因（如 `EmptySeatNoLegalLeave`、`NoRaiseRecord`、`Fulfillment`）全部来自引擎 `Goal`；界面只把它们显示为中文进度条与中文原因，不改判定。
- **默认收起与按需展开（本轮 UI 操作逻辑）**：`HudUI.RulesExpanded` / `DiagnosticsExpanded` 默认 `false`，左「观察与诊断」、右「规则四槽」两个开发面板默认不绘制，人物与桌面完整可见；顶栏给出中文目标进度与机位按钮，底部操作坞常驻选中/注视状态、「注视选中 (F)」「移开视线 (C)」「撤销 (Z)」「重开 (退格)」「规则编辑」「诊断」。点「规则编辑」展开四槽面板（原有 `slotN:*` 控件 ID 与行为不变），点「诊断」展开六杯中文列表、保留异常、六席中文进度与清洗后的最近动态；面板内「收起 ▴」或再次点操作坞按钮折叠。只改了 `HudUI` 布局/文字清洗与 `Autopilot` 巡检假设，未改美术、灯光、材质、场景资产或规则/数值。
- **隐藏英文调试信息**：顶栏不再显示 `snap.0000`、分支、结果哈希、`URP` 等字段；诊断面板把 `cup.06`/`seat.06`/`guest.06`/`bell.01` 显示为「第 6 杯 / 第 6 席 / 宾客 1 / 玻璃钟」，把 `EmptySeatNoLegalLeave`/`NoRaiseRecord`/`Fulfillment` 显示为「尚无入席者 / 尚未举杯 / 已举杯归位」，把快照/哈希/校验码从提示与动态中清洗掉（`HudUI.CleanDisplayText`）。`StateJson()`/`PointerTargetsJson()` 等只读探针的原始字段保持完整，供测试交叉核对。
- **防透明区域吞点击**：`HudUI.LeftPanelHitRect` / `RightPanelHitRect` 在 Repaint 只记录实际展开面板的矩形，收起时宽高为 0；`IsPointerOverUi` 只拦截顶栏、底栏、操作坞与当前实际展开面板，`ControlRects` 每帧裁剪隐藏控件。收起状态原左右面板列与舞台中央全部放行给 `WorldView.PickAtScreen`；展开状态面板下方透明区域、面板外舞台放行；四槽填满时槽位按钮全部位于展开面板内且不被操作坞/底栏遮挡（1500×900、1280×800、1024×768 实测）。
- **提示与界面修订（`feat/story-hint-fixes`）**：实验三提示明确“任一倒影 + 触发改为持续生效（无事件）+ 绑定 cup + 所绑定杯对应席为空”，并说明默认“每当钟响起”会占 1 个条件额度；`DraftValidator`（TS/C# 同步）的 `CONDITION_LIMIT` 改为说明“事件触发时最多可再加 1 个条件（当前 N 个条件），可把触发改为持续生效”；安全裁定/危险已入席提示补上“实验解锁：不存在者”与“裁定开放：灰规 L/N”两个开关，`PERMISSION_DENIED` 文案也提示解锁入口；保留/实验一/实验三提示词块名称对齐实际 UI（任一杯子、属于 最近的宾客、诊断页保留第六杯异常）。右侧校验错误区固定 56px 高度并略收紧四槽行高，报错出现/消失不再让按钮位移且四槽填满在三尺寸仍不溢出；左侧五页签滚动内容区按实测高度设置并每帧夹回有效范围，拖过头不再滚出视区发白。只改界面与提示文案（含核心校验文案），未改规则玩法、输入映射、美术或资产。
- **缺字修复（历史）**：错误提示前缀由字体缺失的 `⚠` 改为 ASCII `"[!] "`，非法草稿红字在右栏与底栏均正常显示。
- **真实输入路径**：3D 点击统一经 `HudUI.ProcessCanvasPointer`（先 `IsPointerOverUi` / `IsLogicalPointOverUi` 命中判断，再 `WorldView.PickAtScreen` → `HandlePick`）；注视/清空/保留/撤销/重开/槽位循环/机位切换/展开折叠走按钮、键盘与巡检共用的 `HudUI.Perform*` 入口。快捷键 `1/2/F/C/Z/Backspace/Space/R/Delete` 全部保留。

## 3. 工程结构

```
unity/SixthSeat/
├── Assets/
│   ├── Editor/MixiangEditors.cs        # SetupProject / RunSelfTest / RunEditorRenderVerify / BuildPlayer / RunEditorPlaythrough
│   ├── Plugins/Mixiang/Mixiang.Rules.dll  # 真实 netstandard2.1 规则核心（含 Discoveries / Preview / 因果 diff；由脚本可重复重建，无本机路径）
│   ├── Resources/                      # MixiangLit.mat、MixiangIndicator.mat/.shader、NocturneCrystal/Emission.mat、NocturneMist.shader
│   ├── Scenes/SixthSeat.unity          # 仅一个 Bootstrap 入口的轻场景，运行时从 StreamingAssets 构建
│   ├── Scripts/
│   │   ├── GlbRuntimeLoader.cs         # 最小 GLB 解析 + 材质/网格/手性换算
│   │   ├── RuntimeData.cs              # nodes.json 与夹具 initialWorld / EngineConfig 加载
│   │   ├── GameController.cs           # 真实 RuleEngine 封装：四槽/预演/敲钟/静默开轮/注视/保留异常/撤销/回溯分叉/重开/章节/手记/开关/事件
│   │   ├── StoryContent.cs             # 与 chapter.ts 对齐的阶段叙事/目标/三层提示 + Chapter.Derive 视图
│   │   ├── PresentationEvents.cs       # 音效演出事件接口（PresentationCue / CueKinds / PresentationCueLog）
│   │   ├── Audio/                      # 独立程序合成音频模块（feat/story-audio）
│   │   │   ├── MixiangAudioSynth.cs    # 23 条原创程序合成音色（无外部音频资源）
│   │   │   ├── MixiangAudioDirector.cs # 只观察 Cues.OnCue：声部/冷却/防叠音/静音音量/撤销重开对齐
│   │   │   ├── MixiangAudioTap.cs      # AudioListener 上的只读 OnAudioFilterRead 最终混合输出抽头 + WAV 写出
│   │   │   ├── MixiangAudioAnalysis.cs # 验收用波形/频谱/响度统计
│   │   │   └── MixiangAudioAcceptance.cs # 播放器 -mixiang-audio-acceptance 验收（47 项）
│   │   ├── RuleCatalog.cs              # 结构化白名单词条（16 主体/6 触发/22 条件/21 动作/3 例外）与槽位草稿
│   │   ├── StateProbe.cs               # -mixiang-state-probe 只读状态/控件坐标探针（真实系统输入驱动用）
│   │   ├── StoryAcceptance.cs          # 播放器剧情/十条路线/反例/三尺寸/回放验收

│   │   ├── PoseMath.cs                 # 杯位姿、事件顺序提取、CupViewAnimator
│   │   ├── PickLogic.cs                # 多命中解析、玻璃钟节流门
│   │   ├── WorldView.cs                # 相机、模型、指示环、CPU 射线拾取、每帧表现（灯光交由 NocturneLighting）
│   │   ├── KeeperMotion.cs / KeeperRig.cs # 五席待机/选杯/回望/不安与按举杯记录握杯的运行时表现及只读诊断
│   │   ├── NocturneLighting.cs         # 黑雾布光：材质/发光/暖光/方向光/Bloom/全屏深度雾（f94c2e9）
│   │   ├── HudUI.cs                    # IMGUI 功能界面、可见面板命中区、键鼠输入、Perform* 动作入口
│   │   ├── Bootstrap.cs                # 场景入口与自动巡检/人物验收参数（窗口尺寸由启动参数决定）
│   │   ├── Autopilot.cs                # 自动巡检（真实输入路径、双机位/多尺寸/组合 A/撤销重开/截图/报告）
│   │   ├── KeeperAcceptance.cs         # 人物动作输入规则接入的播放器独立验收（45 项 + 可选双轨对照帧）
│   │   └── SelfTest.cs                 # 无画面集成自检（核心回放 + 加载 + 目录 + 控制器 + 动画 + 拾取）
│   ├── Settings/                       # URP 管线/渲染器/全局设置
│   └── StreamingAssets/Mixiang/        # nocturne sixth.glb、nodes.json（源 art/first-level/nocturne/runtime）、冻结夹具 replay-suite.json（哈希校验）
├── Packages/                           # manifest.json + packages-lock.json
├── ProjectSettings/                    # Unity 6000.7.1f1 工程设置（activeInputHandler=2 同时启用旧输入与 Input System）
├── docs/reports/                       # 最终验证报告、剧情验收、真实系统输入证据、音频验收与旧回归复跑
├── docs/screenshots/                   # 播放器/编辑器/Editor Play/真实输入/剧情 story-* 与 real-story-* 截图
├── docs/audio/                         # 音频模块短试听（m4a/wav）、波形图与试听说明
├── tools/                              # 资产同步 / 核心 DLL 可重复构建 / 播放器构建 / verify_all / verify_story / play_story / real_input_story / verify_audio
└── README.md
```

`Library/`、`Logs/`、`Temp/`、`UserSettings/`、`Builds/`、`*.csproj`、`*.sln`、本机报告与 `.app` 均在 `.gitignore` 中排除。

## 4. 验证结果（本机实测）

环境：macOS 26.6.2 arm64、Apple M5（Metal，主屏 1512×982 pt @2x）、Unity `6000.7.1f1`、URP `17.7.0`；.NET SDK 10.0.405（仅用于重建核心 DLL）。

| 验证 | 命令/入口 | 结果 | 证据 |
| --- | --- | --- | --- |
| 编辑器进程内自检（nocturne 默认） | `RunSelfTest`（`-batchmode`） | **PASS 62 / 0**（含 `glb-materials-42`、`glb-triangles-284352`、`glb-smoked-quartz-transparent`） | `docs/reports/editor-selftest-report.txt` |
| 编辑器 URP 离屏出图（nocturne 默认） | `RunEditorRenderVerify`（`-batchmode`，`SubmitRenderRequest`） | **PASS 13 / 0**，5 张 1500×900 | `docs/reports/editor-render-report.txt`、`docs/screenshots/editor-*.png` |
| 本机独立播放器自动巡检（1500×900，集成分支新 HUD + 黑雾） | 重建 `Builds/SixthSeat.app` 后 `-mixiang-autoplay` | 构建 Succeeded（0 error / 0 warning，92,225,571 B）；**PASS 60 / 0**（含 11 张新界面+黑雾截图） | `docs/reports/player-autoplay-report.txt`、`docs/screenshots/player-*.png` |
| 多尺寸自动巡检（集成分支新 HUD + 黑雾） | 1280×800、1024×768 | 各 **PASS 49 / 0** | `docs/reports/player-autoplay-1280x800.txt`、`player-autoplay-1024x768.txt` |
| 人物动作规则接入独立验收（`feat/keeper-motion-input`） | 重建播放器后 `-mixiang-keeper-acceptance`（1500×900） | **PASS 45 / 0**（选杯/注视/移开/空席/切机位/单人拒绝/连响/举杯中撤销/重开/第六杯隔离） | `docs/reports/keeper-acceptance-report.txt`、`docs/keeper-motion/KeeperChoice.gif`、`docs/screenshots/keeper-*.png` |
| Editor 控制实测（集成分支新 HUD + 黑雾，Input System 真实输入） | `python3 tools/verify_editor_control.py`（Input System 真实指针/键盘；Glass Box 编译恢复，1500×900 / 1280×800 / 1024×768 三尺寸 × 双机位六杯+钟、规则 A 两响 5/6→6/6、撤销/重开、展开折叠、透明区不吞点击、截图） | **479 / 0**，36 张真实尺寸截图（3 尺寸 × 12 张），Editor 清理退出 | `docs/editor-control/run-summary.json`、`docs/editor-control/screenshots/`、`docs/editor-control/evidence/` |
| 图形 Editor Play（507ca37 发布基线历史证据，旧版人物） | `RunEditorPlaythrough`（非批处理 GUI） | **PASS 60 / 0**，11 张 Game 视图截图（691×344） | `docs/reports/editor-play-report.txt`、`docs/screenshots/editor-play-*.png` |
| 真实系统级输入回归（507ca37 发布基线历史证据，旧版人物） | Swift `CGEvent` `.cghidEventTap` + `screencapture` 驱动发布构建 | 1500×900 全流程与 1280×800 / 1024×768 双机位 `cup.05` 点选/重开均通过 | `docs/reports/real-input-regression.md`、`docs/screenshots/real-*.png` |
| **剧情全量验收（本分支，含提示/界面修订）** | `tools/verify_story.sh` → 播放器 `-mixiang-story-acceptance -mixiang-story-scope all`（1500×900） | **PASS 130 / 0**（主线 10 快照、A–D/H1–H3/X1–X2/W、反例、预演、回溯分叉、确定性回放、提示/报错/撤销/空规则/过滚回归；13 张 1500×900 `story-*.png`，另两尺寸各 9 张） | `docs/reports/player-story-acceptance-1500x900.txt`、`docs/reports/story-acceptance-summary.md` |
| **三尺寸主线验收（本分支，含提示/界面修订）** | 播放器 `-mixiang-story-acceptance -mixiang-story-scope mainline`（1280×800 / 1024×768） | 各 **PASS 49 / 0**；四槽填满+例外行 `overflow=false`、52 个控件全在面板内、固定错误区下无位移 | `docs/reports/player-story-acceptance-1280x800.txt`、`player-story-acceptance-1024x768.txt`、`docs/screenshots/story-1280x800-*.png` / `story-1024x768-*.png` |
| **音频播放器验收（整合构建）** | `tools/verify_audio.sh` → `-mixiang-audio-acceptance`（1280×800） | **PASS 47 / 0**：静音/音量=0 输出全零、Volume 0.4 相对 0.8 RMS≈0.5、预演静默无污染、撤销/回溯/重开立即停瞬态并对齐悬空层、真实最终混合波形断言 | `docs/reports/player-audio-acceptance.txt`、`docs/reports/audio-ffmpeg-analysis.txt` |
| **三段演出验收（整合构建，三尺寸）** | `tools/verify_cinematics.sh`（1500×900 30fps 全量）＋ 1280×800 / 1024×768 以 `-mixiang-contact` 5fps 抽检 | 三尺寸各 **PASS 50 / 0**：Opening 5.6s / Danger 5s / Escape 6s 完整播放与恢复、Esc/空格跳过不多响、Z/退格中途取消并执行撤销/重开、Jump 回溯不重播、继续探索取消、沙盒 6/6 不触发演出；追加 12 项音频同步断言 | `docs/reports/cinematic-acceptance-1500x900.txt`、`-1280x800.txt`、`-1024x768.txt`、`docs/story-cinematics/` |
| **真实系统级输入主线（整合构建：提示修订 + 音频 + 三段演出）** | `tools/record_real_demo.sh` → `tools/real_input_story.sh`（Swift CGEvent `.cghidEventTap` + 只读探针 + 窗口录屏 + 连续 WAV 抽头） | **PASS 67 / 0**：真实鼠标 3D 钟/底坞/滚动面板/52 控件、真实键盘 `[`/`]` 音量 ±0.1、`M` 静音/恢复、`Backspace/Space/Z`；开场 5.6s 仅环境声、危险/安全演出与结局音同时起播并完整恢复、预演两次均静默；13 张 `real-story-*.png` | `docs/reports/real-input-story-evidence.json`、`real-input-story.log`、`docs/screenshots/real-story-*.png` |
| **带声音实机录屏（整合构建）** | `tools/record_real_demo.sh`（窗口 `screencapture -v -l` + Player 最终混合输出 WAV → ffmpeg） | **82.50s / 13.55 MB**，H.264 1724×1188 + AAC 160k 48kHz 立体声；Integrated ≈ -27.1 LUFS / True peak ≈ -7.3 dBFS；真实输入 **67/0** | `docs/audio/mixiang-demo-real-input.mp4`、`-poster.png`、`docs/reports/demo-recording-ffmpeg-analysis.txt`、`demo-recording-summary.txt` |
| 前序分支历史复跑（`feat/story-hint-fixes`，非整合构建） | `-mixiang-autoplay` 1500×900 / 1280×800 / 1024×768；`-mixiang-keeper-acceptance`（含双轨帧） | **60/0、49/0、49/0；45/0** | `docs/reports/player-autoplay-*-story-rerun.txt`、`keeper-acceptance-story-rerun.txt` |
| 规则核心 DLL 可重复构建 | `tools/build_core_dll.sh` | 不同目录两次构建 SHA-256 完全一致，产物无本机绝对路径（提示修订后重建 `b2c450b4…`） | 见 §5 |

关键自动巡检断言（1500×900）：

1. 进程内先跑全部 62 项 `SELFTEST`（含核心 24,774 项回放 0 差异、夹具原始哈希、GLB 加载、坐标手性、词表往返、控制器、事件动画、拾取规则）。
2. 把对象包围盒中心投影到当前相机屏幕坐标 → `HudUI.ProcessCanvasPointer`（可见面板命中区检查）→ `WorldView.PickAtScreen` → `HudUI.HandlePick`；**Hero 与 Survey 两机位各自逐杯**完成选中→`PerformFocusSelected`，验证 `FocusId`、`ObserveStarted`、`Observes=operator.player`、父快照与完成度；并验证默认收起时原左右面板列/舞台放行、展开后右面板内点被拦截、面板正下方透明区放行、顶栏与操作坞拦截。
3. Survey 机位点击玻璃钟首响 5/6；重开切回 Hero，点击玻璃钟验证 5 个 `RaiseSucceeded` 事件、0.65s 时错峰举杯（cup.01 已动、cup.05 未动）、稳定后 `cup.01..05` 举高 0.385、`cup.06` 悬空 0.34±起伏、异常指示开启并投影标签。
4. 保留/清空异常；撤销回 S0 验证杯 06 回碟、未倾、无异常；空槽 1 添加基线后再次点钟生成分叉快照 5/6，再撤销。
5. 重开后展开「规则编辑」面板，经 `PerformAddBaselineSlot` / `PerformCycleSlotField` 拼出组合 A；独立第二次控制器运行作为哈希对照。点钟首响：5/6、`seat.06` 身份 `Guest` 且自坐、`cup.06` 归 `seat.06`、举杯记录 5 条、杯 06 落碟不悬空；再点钟：6/6、6 条举杯含 `cup.06`、六杯全举、`seat.06` 以 `Fulfillment` 解决（真实系统输入实测哈希 `386fd55a…` → `ebbda346a159…`）。
6. 切 `Survey` 机位截图；撤销一步回 5/6 并验证 `cup.06` 落回碟、四槽回载；重开回 S0；经真实画布入口连续两次点玻璃钟验证第二次被双击门合并（时间线仍 2 个快照）。
7. **本轮 UI 操作逻辑（Editor 控制脚本，三尺寸各跑完整一遍）**：默认两面板收起且可见控件只有核心入口（不含 `slot*`/`cup.*`）；收起时原左右面板列与舞台中央 `UiHitTestJson` 均为放行，顶栏/底栏/操作坞拦截；真实指针点顶栏机位按钮切 `Hero`/`Survey`，每机位 3D 六杯逐一点击选中 → 操作坞「注视选中」→「移开视线」；主视角点操作坞「撤销」回 S0、「重开」回基线；点「规则编辑」/「诊断」/面板「收起 ▴」验证展开折叠、面板边界、面板下方透明区放行、所有 slot 按钮在展开面板内且不被操作坞/底栏遮挡；诊断六杯列表按钮选中 + 操作坞注视；四槽仍用真实指针逐个点 `slotN:*` 拼组合 A，收起后点玻璃钟两响 5/6→6/6，6/6 展开诊断核对中文进度；`Z` 撤销两步、`Backspace` 重开快捷键；`uiHintText`/`uiGoalSummary` 断言无英文调试字段；每尺寸 Play 中 Console 0 error。三尺寸 1500×900、1280×800、1024×768 各 12 张实拍截图。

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

> 说明：以下 `player-*.png`、`editor-*.png` 为集成分支（新 HUD + 黑雾布光）重新运行 `tools/verify_all.sh` 生成的真实 Unity/独立 Player 实测截图；`editor-control/` 为集成分支重新运行 `tools/verify_editor_control.py` 的 Editor Pipeline Input System 真实输入截图；`real-*.png` 与 `editor-play-*.png` 是 507ca37 发布基线的历史证据（旧版人物），未在本次集成中重跑图形 Editor/CGEvent，仅作历史保留。

| 播放器（新 HUD + 黑雾，自动巡检） | 说明 |
| --- | --- |
| ![](docs/screenshots/player-01-s0-initial.png) | 开场 S0：新 HUD 默认收起（顶栏目标进度 + 底部操作坞），0/6，黑雾布光与六杯暖光同屏 |
| ![](docs/screenshots/player-02-focus-cup06.png) | 经 `ProcessCanvasPointer` 点击选中 `cup.06` 并注视：`ObserveStarted`、青色注视环 + 金色选中环 |
| ![](docs/screenshots/player-03-bell-5of6-anomaly.png) | 点击玻璃钟首响：5/6、前五杯举起、第六杯悬空异常（环/光柱/标签/保留异常可用） |
| ![](docs/screenshots/player-04-undo-s0.png) | 撤销回 S0：第六杯立即回碟复位、无异常 |
| ![](docs/screenshots/player-05-combo-a-four-slots-ready.png) | 展开「规则编辑」四槽面板并拼好组合 A（草稿待提交，面板与黑雾场景同屏） |
| ![](docs/screenshots/player-06-combo-a-first-5of6.png) | 组合 A 首响：5/6（空席成为宾客、自坐、杯归席上宾客；第六杯有主落碟未举） |
| ![](docs/screenshots/player-07-combo-a-second-6of6.png) | 组合 A 再响：6/6（第六席举杯，`cup.06` 升起 +0.385） |
| ![](docs/screenshots/player-08-survey-6of6.png) | 切到既有 `Survey` 俯视机位：6/6 全杯举起（带新 HUD 与黑雾） |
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

本轮 UI 操作逻辑（Editor Pipeline Input System 真实输入；默认收起、按需展开；三尺寸各有 12 张，命名 `NN-*.png` 为 1500×900，`1280x800-*` / `1024x768-*` 为对应尺寸）：

| 1500×900 | 1280×800 | 1024×768 |
| --- | --- | --- |
| ![](docs/editor-control/screenshots/01-s0-initial.png) | ![](docs/editor-control/screenshots/1280x800-01-s0-initial.png) | ![](docs/editor-control/screenshots/1024x768-01-s0-initial.png) |
| ![](docs/editor-control/screenshots/04b-rules-s0-expanded.png) | ![](docs/editor-control/screenshots/1280x800-04b-rules-s0-expanded.png) | ![](docs/editor-control/screenshots/1024x768-04b-rules-s0-expanded.png) |
| ![](docs/editor-control/screenshots/04c-diagnostics-s0-expanded.png) | ![](docs/editor-control/screenshots/1280x800-04c-diagnostics-s0-expanded.png) | ![](docs/editor-control/screenshots/1024x768-04c-diagnostics-s0-expanded.png) |
| ![](docs/editor-control/screenshots/05-combo-a-four-slots.png) | ![](docs/editor-control/screenshots/1280x800-05-combo-a-four-slots.png) | ![](docs/editor-control/screenshots/1024x768-05-combo-a-four-slots.png) |
| ![](docs/editor-control/screenshots/07-combo-a-second-6of6.png) | ![](docs/editor-control/screenshots/1280x800-07-combo-a-second-6of6.png) | ![](docs/editor-control/screenshots/1024x768-07-combo-a-second-6of6.png) |
| ![](docs/editor-control/screenshots/08-diagnostics-6of6.png) | ![](docs/editor-control/screenshots/1280x800-08-diagnostics-6of6.png) | ![](docs/editor-control/screenshots/1024x768-08-diagnostics-6of6.png) |

说明：以上三列表格为集成分支（新 HUD + 黑雾）在 Editor Play 中默认收起、展开四槽/诊断、组合 A 两响 6/6 的实拍；每尺寸另有 `02-focus-cup06`、`03-bell-5of6-anomaly`、`04-undo-baseline-s0`、`06-combo-a-first-5of6`、`09-undo-combo-a-5of6`、`10-undo-to-s0`。上文 `player-*.png` 与 `editor-*.png` 也已由集成分支重新构建 Player 并运行 `tools/verify_all.sh` 重新生成（新 HUD + 黑雾）。

编辑器侧：

| URP 离屏渲染（批处理 Editor，无 IMGUI，1500×900） | 图形 Editor Play（507ca37 历史证据，旧版人物） |
| --- | --- |
| ![](docs/screenshots/editor-02-5of6-anomaly.png) | ![](docs/screenshots/editor-play-07-combo-a-second-6of6.png) |
| ![](docs/screenshots/editor-04-combo-a-second-6of6.png) | ![](docs/screenshots/editor-play-08-survey-6of6.png) |

其余：`editor-01-s0-0of6.png`、`editor-03-combo-a-first-5of6.png`、`editor-05-survey-6of6.png`；`editor-play-01..11-*.png`（S0 / 注视 / 5/6 异常 / 撤销 / 四槽就绪 / 组合 A 5/6 / 6/6 / Survey / 撤销 5/6 / 重开 / Survey 钟响 5/6）。

### 本分支剧情流程截图（1500×900 播放器/真实系统级输入，均由最终构建生成）

| 主线与手记（播放器验收 `story-*`） | 真实系统级输入（CGEvent `real-story-*`） |
| --- | --- |
| ![](docs/screenshots/story-s0-story-prologue.png) 开场 S0：故事页叙事/目标/分层提示（默认只显示提示一） | ![](docs/screenshots/real-story-01-s0.png) 真实启动 S0：默认折叠沉浸 HUD + 黑雾/五人动作 |
| ![](docs/screenshots/story-mainline-02-preview-nearest.png) 预演（未提交）：字段差异、当前真实状态保持 S0/最近规则 | ![](docs/screenshots/real-story-03-preview-nearest.png) 真实点击预演：无副作用字段差异 |
| ![](docs/screenshots/story-mainline-06-safe-ending.png) 安全结局 6/6：故事页、证明链、灰规 L/N、合法离席 | ![](docs/screenshots/real-story-08-safe-ending.png) 真实鼠标/键盘走到安全结局 6/6 |
| ![](docs/screenshots/story-route-01-A-new-discovery-notebook.png) 路线 A 首响 5/6：手记自动展开「新发现」 | ![](docs/screenshots/real-story-06-danger-notebook-zero-routes.png) 危险 6/6 时手记 0/10（危险≠安全脱身） |
| ![](docs/screenshots/story-replay-01-timeline-fork.png) 时间线回溯与分叉 `branch:snap.0011`，旧分支保留 | ![](docs/screenshots/real-story-09-free-continue.png) 继续探索：新轮 5/6 的 `free` 阶段保留结局记录 |
| ![](docs/screenshots/story-1024x768-mainline-06-safe-ending.png) 1024×768 安全结局（左侧文字正常换行、四槽不溢出） | ![](docs/screenshots/real-story-10-notebook-no-spoilers.png) S0 手记不剧透（标题/观察/含义/二层线索均未显示） |

1500×900 共 13 张（`story-s0-*`、`story-mainline-*`、`story-replay-*`、`story-route-*`、`story-ui-error-fixed-height.png`）；`story-1280x800-*.png` / `story-1024x768-*.png` 各 9 张；合计 31 张 `story-*.png` 见 `docs/screenshots/`。索引与逐项说明见 `docs/reports/story-acceptance-summary.md`。

## 6. 局限与未验证项（如实说明）

- **平台与后端**：只构建并实测 macOS arm64、Mono2x 本机播放器（Metal）；Windows/Linux、IL2CPP/AOT、WebGL、移动端与手柄均未验证。
- **图形 Editor Play**：在同意同一份 Unity Editor Software Terms（Last updated: November 17, 2026；与验收证据截图的 SHA-256 逐字节一致 `bbc1097b…`）后已在本机通过 `RunEditorPlaythrough` 跑通自动巡检 **60/0** 并正常退出；该次默认 Game 视图为 691×344（逻辑布局 scale=0.382），编辑器窗口与 Game 视图尺寸依赖 Editor 布局；未在图形 Editor 中做真实 CGEvent 鼠标点按（真实输入在独立 Player 中验证）。Unity 自身 QuickSearch 启动索引有一次与游戏代码无关的 `ArgumentOutOfRangeException` 日志。
- **真实输入口径（本分支更新）**：真实系统级鼠标/键盘由 Swift `CGEvent` `.cghidEventTap` 注入并配合 `screencapture`，非人手操作；`feat/story-hint-fixes` 在重建 Player 上以 1500×900 真实点击/按键重跑完整主线（3D 玻璃钟、底坞、滚动面板按钮、四槽全部词块 ◀▶、静默/预演/解锁/灰规/继续探索、`Backspace/Space/Z`）**47/0**；十条路线与反例由播放器验收入口（`HudUI.Perform*`/`ProcessCanvasPointer`，与按钮共用同一入口）在 1500×900 覆盖 130/0，1280×800 / 1024×768 主线入口覆盖各 49/0，未用 CGEvent 逐尺寸逐路线重跑。未覆盖物理鼠标右键/滚轮自动化、输入法文本、长按连发、多显示器 DPI 变化、触控与手柄。
- **多尺寸边界（本轮 UI）**：默认两个开发面板收起后，1500×900、1280×800、1024×768 三尺寸在 Hero/Survey 双机位下六杯与玻璃钟中心均可直接点击（实测选中/敲钟成功），透明区域不再吞点击。展开规则四槽或诊断面板属于按需覆盖，会遮挡其实际矩形下方的场景（例如 1024×768 展开四槽时盖住部分右侧人物），收起即恢复；三尺寸下面板与操作坞/底栏无重叠、槽位按钮均可达。其他尺寸（手机竖屏、超宽屏）或 GUI Editor 窗口自由缩放未验证。
- **本轮复跑范围（整合分支 `feat/sixth-seat-demo` = 提示修订 `1982c1b` + 音频 `5619e31` + 演出 `8f4854c`）**：已在最终整合构建上重跑 `RunSelfTest`（62/0）、重建本机 Player（0 error / 0 warning）、`verify_story.sh`（剧情 1500×900 130/0、1280×800/1024×768 各 49/0，未启用真实输入步骤）、`verify_audio.sh`（音频 47/0 + ffmpeg 复测）、`verify_cinematics.sh`（1500×900 50/0；1280×800 / 1024×768 `-mixiang-contact` 各 50/0）与 `record_real_demo.sh`（真实 CGEvent 主线 67/0 + 带声音录屏）。**本轮未重跑**：`-mixiang-autoplay` 三尺寸、`-mixiang-keeper-acceptance`、`tools/verify_editor_control.py`、图形 Editor Play `RunEditorPlaythrough`、`RunEditorRenderVerify`；它们的既有报告/截图保留为前序分支历史证据。真实输入仍为 Swift `CGEvent` 脚本注入而非人手操作；录屏音频取自 Player 最终混合输出抽头（`AudioListener.OnAudioFilterRead` 只读、送往音频设备前），不是扬声器声学录音；`M`/`[`/`]` 无屏上提示，但已由只读探针与实机录屏音轨验证。
- **GLB 解析边界**：`GlbRuntimeLoader` 只支持 `sixth.glb` 使用的子集（POSITION/NORMAL/uint16 索引、PBR 因子材质、透视相机；不支持贴图、蒙皮、动画、morph、扩展、KHR 材质）。
- **视觉/音频（本分支更新）**：`f94c2e9` 黑雾布光（深度雾、瓷杯暖光、发光/玻璃、Bloom）保持原样；本分支补齐了 9 步章节叙事/分层提示、10 条路线手记、异常证据与证明链展示、灰规/解锁开关、静默开轮、预演、时间线回溯/分叉、继续探索与音效演出事件接口。`feat/story-audio` 已接入独立程序合成音频模块（见 §9），仍未提供 3D 声源/空间音效、混音台分层或外部录音资源；尚未实现云上/黑雾双相 `Phase` 连续混合（只展示 `Chapter.Derive` 相位百分比与原因）、云海天空、局部雾卡、第六椅双版本、开场与结局导演动画、手动离席按钮（引擎与核心支持，UI 未暴露）。
- **四槽词条（本分支更新）**：`RuleCatalog` 为受限白名单（16 主体、6 触发、22 条件、21 动作、3 例外），覆盖第一关主线、A–D、H1–H3、X1–X2、W 及其等价写法所需的积木；不等价于浏览器版全部自由组合/任意布尔条件组合；目录外的规则无法在 Unity UI 拼出，目录内非法草稿仍由真实 `DraftValidator` 原子拒绝并显示校验信息。
- **哈希口径**：播放器用 `u.slotN` 稳定 ID 与目录中文标签，`ResultHash` 与夹具中使用 `F.base`/`A.Rn` ID 的哈希不同；自检已用夹具原始操作规则在 Unity 进程内直接复现夹具哈希，并用独立第二次运行验证播放器路径哈希确定性（真实输入组合 A 6/6 哈希 `ebbda346a159…` 与 Editor 离屏/自动巡检一致）。
- **编辑器/核心源码**：核心源码按 C# 10+ 语法编译到 `netstandard2.1` 托管插件（需 .NET SDK 10 重建，推荐用 `tools/build_core_dll.sh` 获得跨路径可重复、无本机路径的产物）；Unity 脚本只消费核心，不在 Unity 内编译核心源码。`EvidenceInput` 的 `required/init` 成员在 Unity C# 9 中改用反射填充后调用真实 `Engine.RetainEvidence`。
- **性能**：未做完整 GPU/内存基准与 Profiler 采样；CPU 拾取在 284,352 三角面上做包围球剔除后的逐面求交，实测相对旧版 133,936 三角面 CPU 拾取均值约 ×2（约 1.5 ms/次，最坏 ~3.4 ms），自动巡检与真实点击可接受；60 帧上限下 FPS 无可见下降，目标设备 GPU 余量仍需另行 Profiler 复测。
- **条款状态**：Unity Editor Software Terms 的接受状态保存在本机 Unity 偏好中，由当时按原授权点击写入；公开仓库不包含该弹窗截图或任何本机路径。

## 7. 交美术（GPT-6.3 Astra）的工作区、接口与需求

当前技术接入只复用既有模型/材质，并接入 `f94c2e9` 已提交的黑雾布光美术增量（`NocturneLighting` 与 `Resources/Nocturne*`）；本次 UI 集成没有新做或调整美术、灯光、VFX。需要美术深化时可在同一工程内按以下边界交接：

- **工作区**：`unity/SixthSeat`（URP 17.7.0 / Unity 6000.7.1f1）；Unity 当前默认模型与节点源为 `art/first-level/nocturne/runtime/sixth.glb` 与 `nodes.json`（`tools/sync_runtime_assets.sh` 只读同步并校验 SHA-256；浏览器默认源 `art/first-level/runtime` 不变，勿在 Unity 里改源模型）。
- **资源接口**：
  - 导入/材质：`Assets/Scripts/GlbRuntimeLoader.cs` 的 `CreateUnityMaterial(GlbMaterialInfo)` 与 `Assets/Resources/MixiangLit.mat`（URP/Lit 模板）；要换正式 Shader/材质时保持 `WorldView.Load` 的 `Glb.ObjectsByEngineId`、`Glb.MeshByEngineId` 节点索引契约与 `nodes.json` 节点名/id 稳定。
  - 灯光/背景：`Assets/Scripts/NocturneLighting.cs`（已接入 `f94c2e9`：三向光 + 六杯暖色点光 + Trilight 环境色 + Bloom Volume + 全屏 `Sea mist` 深度雾 `Resources/NocturneMist.shader`；相机背景仍为深蓝 `0x06111f`）。
  - 英雄物件/异常/指示：`WorldView.cs::UpdateIndicators`、`UpdateBell`、`Tick`（当前只有功能性环/钟摆/杯位姿）；`Assets/Resources/MixiangIndicator.shader` 仅作选中/注视/异常覆盖指示，不是场景材质。
  - 相机：`GlbRuntimeLoader` 从 GLB 读取 `Hero`/`Survey` 两台相机，`WorldView.SetCamera` 切换；保持「一台权威活动相机 + 5:3 构图留边」约定；UI 面板宽度由 `HudUI` 响应式计算，左侧 276–320、右侧 360–420 逻辑像素。
- **需求清单**：① 黑雾/云上双相共享 URP Shader（全局 `Phase` 连续混合）与 `PhaseDirector` 接线约定；② 局部雾卡、云海天空、暗角与固定曝光补充（当前 `f94c2e9` 已有深度雾与 Bloom）；③ 第六椅/钟/第六杯英雄物件的双相表现与叠相遮罩；④ 杯内星空、花瓣椅边缘、纸鸟/漂浮生物等 VFX；⑤ 进一步光照与材质调校（当前 `f94c2e9` 已有冷雾/瓷杯暖光/URP 玻璃布光，可对照 `art/first-level/nocturne/runtime/Hero.png` 评估）；⑥ 音频分层与钟/杯/异常音效资源（需提供 AudioClip 与 Mixer 约定，代码侧接 `WorldView`/`GameController` 事件）。
- **不要改动**：`GameController.cs` 的快照判定来源、`RuleCatalog.cs` 的规则语义、`Mixiang.Rules.dll`、冻结夹具 `replay-suite.json`、浏览器默认资源 `art/first-level/runtime` 与 `rule-engine/editor/public/runtime`。Unity 默认资产（nocturne runtime）与 `tools/sync_runtime_assets.sh` 的预期哈希必须保持一致；如确需更新 Unity 模型版本，sync 同时更新 `art/first-level/nocturne/runtime`、StreamingAssets 与预期哈希并通知技术侧。

## 8. 验证报告索引

- `docs/reports/story-acceptance-summary.md`：本分支完整剧情流程验收报告（改动边界、主线 10 快照哈希、十条路线与反例、三尺寸与真实系统级输入结果、音效事件接口、试玩入口、未覆盖项）。
- `docs/reports/player-story-acceptance-1500x900.txt`：播放器剧情/十条路线/反例/预演/回溯分叉/回放及提示/界面修订回归全量 **130/0**。
- `docs/reports/player-story-acceptance-1280x800.txt`、`player-story-acceptance-1024x768.txt`：三尺寸主线验收各 **49/0**。
- `docs/reports/real-input-story-evidence.json`、`real-input-story.log`：Swift CGEvent 真实系统级输入主线 **47/0** 的结构化证据与完整日志（截图 `docs/screenshots/real-story-01..10-*.png`）。
- `docs/reports/player-autoplay-*-story-rerun.txt`、`keeper-acceptance-story-rerun.txt`：既有自动巡检（60/0、49/0、49/0）与五人动作验收（45/0）在最终构建上的回归复跑。
- `docs/screenshots/story-*.png`：播放器剧情验收截图（1500×900 13 张、1280×800 9 张、1024×768 9 张，共 31 张；含 `story-ui-error-fixed-height.png` 固定错误区截图）。
- `docs/reports/ui-fog-integration-report.md`：本次集成分支（`f94c2e9` + `adf8549` UI 增量）的改动边界、Editor 三尺寸 479/0、Player 构建与自动巡检结果、新界面+黑雾截图索引与播放器位置。
- `docs/reports/editor-selftest-report.txt`：62 项无画面集成自检（含 `replay-verifier-ok diffs=0 checked=24774`、`fixture-bell-5of6-result-hash`、`fixture-combo-a-result-hashes`）。
- `docs/reports/editor-render-report.txt`：13 项编辑器 URP 离屏出图验证（S0 / 5/6 异常 / 组合 A 5/6 / 6/6 / Survey）。
- `docs/reports/player-autoplay-report.txt`：1500×900 播放器自动巡检 60 项（含进程内 62 项 SELFTEST、双机位六杯+钟真实路径、展开/收起命中区、组合 A 两响 6/6、撤销/重开/保留异常/双击门、11 张新 HUD+黑雾截图）。
- `docs/reports/player-autoplay-1280x800.txt`、`player-autoplay-1024x768.txt`：多尺寸播放器自动巡检各 49 项。
- `docs/reports/keeper-acceptance-report.txt`：重建播放器上的人物动作输入规则接入独立验收 45 项（含真实 `GetState` 数值、杯与工牌 transform 采样）；对照动图 `docs/keeper-motion/KeeperChoice.gif`（7.39 MB < 8 MB），截图 `docs/screenshots/keeper-01..08-*.png`。
- `docs/reports/editor-play-report.txt`：图形 Unity Editor Play 自动巡检 60 项（含 11 张 Game 视图截图）。
- `docs/reports/real-input-regression.md`：507ca37 发布基线真实系统级 CGEvent 输入回归记录、条款证据与修复验证（旧版人物历史证据），截图见 `docs/screenshots/real-*.png`。
- `docs/reports/nocturne-unity-integration-report.md`：本次暗黑版 nocturne（5b0f53b）接入 Unity 默认的改动、哈希、双机位/杯钟/四槽/撤销复测、独立 Player 构建与 Editor 控制实测汇总。
- `docs/editor-control/run-summary.json` 与 `docs/editor-control/evidence/`：本轮 UI 操作逻辑下 Editor 控制 **479 项**实测（含三尺寸双机位六杯、钟、规则 A 两响、撤销重开、展开折叠与命中区探针）的脱敏结构化证据与 36 张截图。

- `docs/reports/player-audio-acceptance.txt`：`feat/story-audio` 播放器音频验收 **47/0**（真实主线事件→音色映射、静音/音量、防重复叠音、预演无污染、撤销/回溯/重开、真实输出 WAV 波形/频谱断言）。
- `docs/reports/audio-ffmpeg-analysis.txt`：用 ffmpeg 独立复测 Player 输出 WAV 的编码/采样率/时长、EBU R128 响度（约 -24.7 LUFS）与真峰值（约 -8.0 dBFS）。
- `docs/reports/audio-story-mainline-regression.txt`：`feat/story-audio` 最终构建上既有播放器剧情主线（1280×800，`-mixiang-story-scope mainline`）回归 **47/0**。
- `docs/audio/mixiang-audio-preview.m4a`（同目录附 `.wav` 与 `*-waveform.png`）：从 Player 最终混合输出截取的 25.16s 短试听；说明见 `docs/audio/README.md`，汇总见 `docs/reports/audio-acceptance-summary.md`。
- `docs/reports/cinematic-acceptance-1500x900.txt`、`-1280x800.txt`、`-1024x768.txt`：整合构建三段演出三尺寸各 **50/0**（含 12 项音频同步断言）。
- `docs/reports/demo-recording-ffmpeg-analysis.txt`、`demo-recording-summary.txt`：带声音实机录屏 82.50s 的流信息、R128/真峰值/astats 与真实输入 67/0 摘要。
- `docs/reports/demo-integration-summary.md`：本次提示修订 + 音频 + 三段演出完整整合的改动边界、验收矩阵、复现命令与交付位置。

## 9. 独立程序合成音频模块（`feat/story-audio`）

### 9.1 改动边界与观察方式

- 新增 `Assets/Scripts/Audio/` 五个文件（合成器、导演、输出抽头、验收分析、播放器验收）与 `tools/verify_audio.sh`；`Bootstrap.cs` 只在正常游玩/`-mixiang-audio-acceptance` 时创建并 `Bind(Controller)`，旧剧情/人物/巡检验收模式不挂载音频；`Packages/manifest.json` 仅启用内置 `com.unity.modules.audio`。
- **未改动** `GameController.cs`、`PresentationEvents.cs`、`HudUI.cs`、`WorldView.cs`、`PoseMath.cs`、`RuleCatalog.cs`、`StoryContent.cs`、`NocturneLighting*`、任何美术/材质/Shader/场景资产或 `Mixiang.Rules.dll`；未新增 HUD 控件、未改既有演出接口。
- `MixiangAudioDirector.Bind` 仅 `Cues.OnCue += HandleCue`（只观察、不修改 `PresentationCue`、不移除其他订阅者、不写引擎/手记/时间线）；异常被音频侧吞掉并计数，不向玩法层抛出。验收实测 `Cues.Count/Recent` 与引擎状态在音频全流程后保持不变。
- 23 条音色全部由 `MixiangAudioSynth` 按确定性公式在内存生成 `AudioClip`：无外部 WAV/OGG、无 Resources/StreamingAssets 音频文件。环境声 `empty-banquet-ambient`（12s 立体声无缝循环，全部正弦频率对齐 1/12Hz、噪声循环稳态滤波）与悬空层 `suspended-sixth-cup`（6s 无缝循环）首尾无接缝；能量主要落在 140–600Hz，笔记本内置扬声器可听。

### 9.2 真实事件 → 音色映射

| 真实 cue（`PresentationCueLog`） | 音频行为 |
| --- | --- |
| （始终）基础环境声 / 当前 `cup.06` 无主悬空（读 `PoseMath.DescribeWorldCup`） | `empty-banquet-ambient` 12s 循环淡入；悬空层 `suspended-sixth-cup` 6s 循环 0.35s 淡入/0.28s 淡出，进入时叠一声 `suspended-swell` |
| `bell.rung` | 单声部玻璃钟 `glass-bell`（3.3s，A5 非谐泛音+早反射）；0.22s 内重复/同快照连锁多响合并，防叠音 |
| `cup.raised` | `porcelain-raise` 按六杯顺序 0.09s 错峰（6 声部池）；同一轮同一杯去重；杯号不同音高微差 |
| `all.seated.raised` | `toast-all-seated` 玻璃碰杯 + D 大三和弦垫底（2.1s） |
| `ending.safe` / `completion.dangerous` / `completion.sandbox` | 单声部结局轨：`ending-safe-d-major`（5.8s，D 大三和弦+上行玻璃风铃）/ `ending-danger-cluster`（5.2s，D–Eb–Ab 低音簇+小二度玻璃裂响）/ `ending-sandbox-unresolved`（3.5s，挂留五度） |
| `timeline.undo` / `timeline.jump` / `timeline.restart` | **先立即停掉所有瞬态与结局声部**、清空防叠冷却，再分别播 `timeline-undo`（下行玻璃回卷）/ `timeline-jump`（两音回溯）/ `timeline-restart`（低闷响+下行两音）；悬空层立刻按目标快照对齐 |
| `preview.run` / `preview.failed` | **静默**：只累加 `IgnoredPreviewCueCount`，不建声部、不改冷却/悬空/结局/环境状态 |
| `chapter.stage.changed`（非 ending） | 克制的 `stage-swell` 低垫音；`ending` 阶段由结局轨承担，避免叠响 |
| `observe.started` / `evidence.retained` / `evidence.cleared` / `discovery.unlocked` / `hint.unlocked` / `chapter.continue` / `gray.activated` / `unlock.granted` / `seat.legal.leave` / `validation.rejected` / `simulation.aborted` | 分别对应轻量提示音（`observe-tick`、`evidence-retain`、`evidence-clear`、`discovery-chime`、`hint-tick`、`continue-breath`、`rule-chime`、`legal-leave-air`、`draft-deny`、`simulation-warn`），均有时间/轮次门限防连点叠音 |
| `round.committed` | 只记录，不发声（不额外叠提示音） |

### 9.3 静音 / 音量与防呆

- 默认 `Muted=false`、`Volume=0.8`；正常游玩中 `M` 切换静音，`[` / `]` 每次 ±0.1，并持久化到 `PlayerPrefs`（`mixiang.audio.muted` / `mixiang.audio.volume`）。代码接口：`SetMuted(bool, persist)`、`ToggleMute`、`SetVolume(float, persist)`、`StepVolume`、`ResetSettings`。静音/音量=0 时所有声部输出增益为 0，实测 Player 输出为数字零（RMS -180dBFS 下限），取消静音/恢复音量立即还原；不停止/重排时间线，后续声音不会补播。
- **防重复叠音**：玻璃钟单声部（0.22s 防叠窗口 + 25ms 淡出切声部，实测 `maxConcurrentBellVoices=1`；8 连发只接受 1、抑制 7）；每杯每轮举杯去重（8 连发只接受 1、抑制 7）；碰杯/结局按轮次去重；结局轨独占单声部；`Bind` 幂等（重复 Bind 不新增 Source/Listener/订阅，`SourceCount` 仍 18、Listener 1、订阅 1）；同一 `Sequence` 重投递直接丢弃。
- **预演无污染**：预演只 `IgnoredPreviewCueCount++`，`AcceptedVoiceCount` 不变、无新声部、悬空/结局/时间线/章节均不变；实测 S0 预演与“从 snap.0007 预演到安全结局”的采集 RMS/峰值与前后稳态环境声一致（误差 < 16%），无钟/举杯/结局声。
- **撤销 / 回溯 / 重开正确**：`Undo`/`JumpToSnapshot`/`Restart` 同一入口 `StopAllTransientVoices()` + `ResetTransientState()`；正在播放的危险结局 0.65s 时撤销 → `EndingActive=null`、`EndingCancelledByUndoCount=1`、9 个瞬态声部停止、立即切回 undo 声；从 5/6 撤销回 S0 → 悬空层立即失活并在 0.28s 内淡出，稳态回到基础环境声；回溯到 snap.0006 → 悬空层与目标快照一致；重开回到 S0 → 结局/悬空/瞬态清零、冷却清空（重开后立刻敲钟仍被接受），2s 内只剩环境声。

### 9.4 实测（真实 Player 最终混合输出）

`sh unity/SixthSeat/tools/verify_audio.sh` 在独立路径 `Logs/audio-verify/` 构建并运行 Player，通过挂在 `AudioListener` 同一物体上的 `MixiangAudioTap.OnAudioFilterRead`（只读、不改 data）采集**送往音频设备的最终混合 PCM**（48kHz 立体声），逐段写 WAV 并做波形/频谱/时长断言；再用 ffmpeg 独立解码复测：

- 编辑器自检 **62/0**（既有规则/剧情/表现回归不变）；音频验收 **47/0**（`docs/reports/player-audio-acceptance.txt`）；既有播放器剧情主线回归 **47/0**（`-mixiang-story-scope mainline`，`docs/reports/audio-story-mainline-regression.txt`）。
- 基础环境声：RMS ≈ **-30.9 dBFS**、峰值 ≈ **-20.0 dBFS**、无削波、DC ≈ 0、质心 ≈ 131Hz（低中频暗色，可在内置扬声器发声）。
- 钟+五杯+碰杯：RMS ≈ -27.9 dBFS、峰值 ≈ -10.5 dBFS、起音相对触发延迟 0.001s（采集标记处）；250–4000Hz 频段能量为环境声的约 2.6 倍。
- 悬空层：叠加后 RMS ≈ -29.2 dBFS、250–1000Hz 频段能量为环境声的约 2.3 倍、质心 ≈ 234Hz，与基础环境声可区分。
- 危险结局：RMS ≈ -25.3 dBFS、峰值 ≈ -8.0 dBFS、250Hz 以下能量占比 ≈ 83%、质心 ≈ 203Hz；安全结局：RMS ≈ **-23.3 dBFS**、峰值 ≈ -10.5 dBFS、质心 ≈ **322Hz**、250–4000Hz 能量约为危险结局的 2.0 倍，二者听感/频谱明确区分，全部 `clipped=0`。
- 静音：RMS/峰值均到 **-180dBFS**（全零）；Volume 0.4 相对 0.8 RMS 比 ≈ 0.47–0.53（目标 0.5）；Volume 0 全零。
- ffmpeg 独立复测短试听：时长 **25.16s**、AAC 160k / 48kHz / 立体声；Integrated loudness ≈ **-24.7 LUFS**、True peak ≈ **-8.0 dBFS**（可听但克制，无过载）；详见 `docs/reports/audio-ffmpeg-analysis.txt`。
- 短试听 `docs/audio/mixiang-audio-preview.m4a`（同目录附无损 `.wav` 与 1400×360 波形图）完全由上述 Player 真实输出片段按“环境声 → 钟/五杯/碰杯 → 悬空 → 回溯 → 撤销 → 危险结局 → 安全结局 → 重开”拼接，分段说明见 `docs/audio/README.md`。

### 9.5 如实说明的边界

- 波形来自 Player 的 `AudioListener.OnAudioFilterRead` 最终混合总线（引擎送往音频设备前的真实 PCM），不是扬声器声学录音/麦克风采集；未测量具体房间/设备频响。macOS 本机 Player 实测，Windows/Linux/移动端与 Editor Play 混音未验证。
- 普通游玩模式新增 1 个 `AudioListener` 与 18 个 2D `AudioSource`，不涉及 3D 空间化、混响区、AudioMixer 分组或按章节连续改变的相位音景；`[`/`]`/`M` 快捷键未加屏上提示（按“勿改 HUD”要求）。
- 旧剧情/人物/巡检验收模式不挂载音频（无 `AudioListener`），因此它们的既有报告/截图行为不变；`feat/sixth-seat-demo` 整合构建上已重跑完整剧情全量（1500×900 130/0、另两尺寸各 49/0）、音频验收 47/0、演出验收三尺寸各 50/0 与真实 CGEvent 主线 67/0；`feat/story-audio` 原分支的报告仍保留为历史证据。
- 仅验证 macOS 本机窗口模式（默认 1500×900，另测 1280×800 / 1024×768）；无音频权限/无声卡环境会让播放器无回调（验收的 `tap.CallbackCount > 0` 会失败，以此暴露未真正出声）。带声音实机录屏见 `docs/audio/mixiang-demo-real-input.mp4`（82.50s；画面为窗口实拍，声音为同一局 Player 最终混合输出，ffmpeg 复测 Integrated ≈ -27.1 LUFS / True peak ≈ -7.3 dBFS）。

## 10. 首关 Demo 整合分支（`feat/sixth-seat-demo`）交付

- 组成：`1982c1b`（提示/界面修订与撤销回 S0 恢复基线）＋ `5619e31`（独立程序合成音频模块）＋ `8f4854c`（`art/story-cinematics` 开场/危险入席/安全脱身三段演出），基于 `origin/main` `169196b`；合并提交 `f460906`、`2775f3a`，随后仅追加测试/证据提交。未改任何美术、材质、Shader、场景资产（演出资源原样合并自 `art/story-cinematics`），未改规则核心或玩法判定。
- 可玩程序（本机保留、按 `.gitignore` 不入库）：`unity/SixthSeat/Builds/SixthSeat.app`（macOS arm64）。直接运行：`open -na "unity/SixthSeat/Builds/SixthSeat.app" --args -screen-fullscreen 0 -screen-width 1500 -screen-height 900`，或 `sh unity/SixthSeat/tools/play_story.sh`（首次缺构建时会重建）。
- 带声音实机录屏：`docs/audio/mixiang-demo-real-input.mp4`（82.50s，H.264 1724×1188 + AAC 160k 48kHz 立体声，13.55 MB）与封面 `mixiang-demo-real-input-poster.png`；同一局真实输入 **67/0**，含三段演出与结局音/钟声/举杯/预演静默/撤销/静音与音量键。
- 复现：`sh unity/SixthSeat/tools/verify_story.sh`（可加 `MIXIANG_SKIP_REAL_INPUT=1`）、`sh unity/SixthSeat/tools/verify_audio.sh`、`sh unity/SixthSeat/tools/verify_cinematics.sh`、`sh unity/SixthSeat/tools/record_real_demo.sh`；整合验收汇总见 `docs/reports/demo-integration-summary.md`。
