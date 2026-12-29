# 真实系统级输入回归记录（验收修复后）

- 被测程序：本次净化发布构建（`tools/build_player.sh` 产出的 `SixthSeat.app`，macOS arm64 Mono2x，Unity `6000.7.1f1` + URP `17.7.0`；构建产物不入库，路径由 `MIXIANG_BUILD_PATH` 指定）。
- 环境：macOS 26.6.2 arm64（Apple M5，Metal，主屏 1512×982 pt @2x）。
- 输入方式：Swift `CGEvent`（`.cghidEventTap`）系统级鼠标移动/按下/抬起与键盘虚拟键码；`screencapture -R` 系统级内容区截图（1500×900 / 1280×800 / 1024×768 物理像素）。不是 Unity 内部 API 调用，也不是 computer-use 后台合成事件。
- 窗口定位：启动 `open -na <build>/SixthSeat.app --args -screen-fullscreen 0 -screen-width W -screen-height H`，用 `CGWindowList` 读取窗口 frame，AX `kAXRaiseAction` 置前后按「屏幕点 = 窗口内容原点 + 逻辑坐标 × (H/900) / 2」换算点击坐标。
- 按钮坐标来源：`HudUI.ControlRects` 在 OnGUI Repaint 时记录的实际可见控件矩形中心（自动巡检报告 `controls.s0` / `controls.comboA` 行），不再依赖手工估读。
- 截图位于 `../screenshots/real-*.png`（本目录相对路径）。

## 1. 修复验证：Hero 主视角右前杯 cup.05 可真实点击

| 步骤 | 真实输入（1500×900 逻辑坐标） | 实测结果 | 证据 |
| --- | --- | --- | --- |
| 1 | 启动取 S0 初态 | 0/6、snap.0000、槽 1 基线+其余空 | `real-01-hero-cup05-selected` 前状态（见 `real-09-restart-s0.png`） |
| 2 | 鼠标点击 3D 右前杯 `cup.05` 中心 (1027,486) | 左栏显示 `cup.05` / 节点 `RT_Cup_05` / 杯主 `guest.05` / `已落碟`，底部“已选 cup.05 · 按“注视选中 (F)”提交注视”；**不再被右侧面板透明区域吞掉** | `real-01-hero-cup05-selected.png` |
| 3 | 点击「注视选中 (F)」(81,106) | 当前注视 `cup.05（ObserveStarted）`，0/6 不变 | 全流程同批截图（逻辑与自动巡检覆盖） |
| 4 | 同位置重复验证 1280×800 与 1024×768 | 两尺寸 Hero 机位点击 `cup.05` 均选中（1280×800 点 (997,486)，1024×768 点 (878,486)） | `real-08-1280x800-hero-cup05.png`、`real-06-1024x768-hero-cup05.png` |

修复口径（`Assets/Scripts/HudUI.cs`）：
- `LeftPanelHitRect` / `RightPanelHitRect` 改为每次 OnGUI Repaint 用 `GUILayoutUtility.GetLastRect()` 测得的**实际可见面板矩形**；`IsPointerOverUi` 只拦截顶栏、底栏和这两个可见面板矩形。
- 面板/控件内点击仍被拦截并由 IMGUI 控件消费（`ui-hit-area-visible-intercepts-and-transparent-passes-*` 检查：面板内点拦截、同列面板下方透明点放行、顶栏拦截）；面板下方透明区域放行给 3D 画布。
- 面板宽度响应式：左栏 `clamp(logicalW×0.24, 276, 304)`、右栏 `clamp(logicalW×0.28, 360, 420)`；移除会随文案换行的整句预览，使卡片/箭头位置在改词块时稳定，四槽填满在 1024×768 也能完整显示。
- 巡检 3D 点击不再调用旧的 `WorldView.TryClickEngineId` 旁路（已删除），统一改为：对象屏幕投影坐标 → `HudUI.ProcessCanvasPointer`（先 `IsPointerOverUi`）→ `WorldView.PickAtScreen` → `HudUI.HandlePick`；聚焦/撤销/重开/四槽编辑/机位切换均走按钮与快捷键共用的 `HudUI.Perform*` 方法。

## 2. 1500×900 真实输入全流程（Hero + Survey）

| 步骤 | 真实输入 | 实测结果 |
| --- | --- | --- |
| 1 | 3D 点 `cup.05` → 注视按钮 → `Backspace` 重开 | 选中/注视成功；重开回 S0 |
| 2 | 3D 点 `cup.06` (757,553) → 注视按钮 → 3D 点玻璃钟 (596,170) | 首响 5/6、snap.0001、哈希 `03bb9d58…`；前五杯举起、第六杯悬空异常（环/光柱/标签）；与自动巡检/验收基线一致 |
| 3 | 点「保留第六杯异常 (R)」(86,163) | 保留槽显示 `cup.06 · 悬空` |
| 4 | 点「撤销 (Z)」(66,413) | 回到注视快照：0/6、四槽载回全空（真实引擎语义）；`Backspace` 重开回 S0 |
| 5 | 仅用鼠标真实点按拼四槽组合 A：槽2 添加(1428,282)+主体▶(1455,310)+触发◀(1145,334)+条件1▶(1455,360)+动作▶(1455,410)；槽3 添加(1428,448)+主体▶×2(1455,476)+触发◀(1145,500)+动作▶×2(1455,576)；槽4 添加(1428,614)+主体▶×3(1455,642)+触发◀(1145,666)+条件1▶×3(1455,692)+动作▶×3(1455,742) | 槽2 `若该席位没有入席者：任一席位 → 成为 宾客`；槽3 `具有宾客身份且未入席的席位 → 入席 自己`；槽4 `若杯子与席位对应（绑定 seat）：任一杯子 → 属于 入席该席位的宾客`；槽1 保持基线；四槽均“草稿已修改 · 敲钟后生效”，状态仍 0/6、snap.0000 |
| 6 | 3D 点玻璃钟 (596,170) 第 1 响 | 第 1 轮 **5/6**、snap.0001、哈希 `386fd55a…`；`cup.06 已落碟 · 杯主 seat.06` 不悬空；`seat.06 ✗ NoRaiseRecord` |
| 7 | 间隔 >0.6s 再点玻璃钟第 2 响 | 第 2 轮 **6/6**、snap.0002、哈希 `ebbda346a159…`；6 个举杯事件含 `cup.06`，六席 ✓ Fulfillment；与验收报告及 Editor 离屏路径哈希一致 |
| 8 | 点右上 `Survey (2)` (1441,18)，再点 Survey 3D 右前杯 `cup.05` (940,544) | 俯视六杯+玻璃钟同屏可见；点击选中 `cup.05`（节点 `RT_Cup_05`） |
| 9 | 真实按键 `1` 回 Hero，按 `Z` 撤销 | 回 snap.0001：5/6、`cup.06` 落回碟、四槽回载生效规则 |
| 10 | 真实按键 `Backspace` 重开 | 回 S0：0/6、snap.0000、槽 1 基线+其余空、保留槽清空 |

证据：`../screenshots/real-02-combo-a-ready-real-clicks.png`、`../screenshots/real-03-combo-a-6of6.png`、`../screenshots/real-04-survey-cup05-selected.png`、`../screenshots/real-09-restart-s0.png`。

## 3. 多尺寸真实输入

| 尺寸 | Hero 点 `cup.05` | Survey 切换 + 点 `cup.05` | 重开 |
| --- | --- | --- | --- |
| 1280×800 | 选中 `cup.05`（逻辑 (997,486)） | Survey 按钮 (1381,18) 生效，点 (910,544) 选中 `cup.05` | `Backspace` 回 S0 |
| 1024×768 | 选中 `cup.05`（逻辑 (878,486)） | Survey 按钮 (1141,18) 生效，点 (790,544) 选中 `cup.05` | `Backspace` 回 S0 |

证据：`../screenshots/real-08-1280x800-hero-cup05.png`、`../screenshots/real-06-1024x768-hero-cup05.png`、`../screenshots/real-07-1024x768-survey-cup05.png`。

自动巡检（走同一真实输入路径 `ProcessCanvasPointer` + `IsPointerOverUi`）在 1500×900、1600×900、1440×900、1280×800、1024×768 全部通过，每尺寸覆盖 Hero/Survey 两机位六杯逐杯点击+注视、两机位玻璃钟点击、组合 A 两响 6/6、撤销、重开与双击节流：

- 1500×900：`player-autoplay-report.txt`（**60/0**，含 11 张截图）
- 1280×800：`player-autoplay-1280x800.txt`（**49/0**）
- 1024×768：`player-autoplay-1024x768.txt`（**49/0**）
- 另在开发测试构建上实跑 1600×900、1440×900（均 **49/0**，日志未随仓库提交）。

## 4. 缺字修复验证

- 原缺陷：非法草稿错误提示的 `⚠`（U+26A0）在动态中文字体中显示为方框。
- 修复：`HudUI` 中两处错误前缀改为 ASCII `"[!] "`，运行时源码不再含 `⚠`。
- 真实输入复现：槽 2 加规则(1428,282) → 主体▶(1455,310) `任一席位` → 触发◀(1145,334) `持续生效` → 动作▶×4(1455,410) `成为 不存在者` → 点玻璃钟(596,170)。结果：红字显示 `[!] 规则草稿未通过校验（规则不进入槽位，不触发世界变化）：PERMISSION_DENIED “不存在者”身份令牌尚未在剧情中开放`，无方框缺字；状态保持 0/6、snap.0000、槽位草稿保留。证据：`../screenshots/real-05-invalid-draft-glyph-fixed.png`。

## 5. 图形 Editor Play 与 Unity 编辑器条款证据

- 非批处理启动 Unity `6000.7.1f1` 的 `RunEditorPlaythrough`，窗口列表出现 `Unity Editor Software Terms`（窗口 640×508 pt）；窗口截图（`screencapture -l`）与验收报告保存的 `dbg_terms_dialog.png` / `16-editor-play-blocked-terms.png` **SHA-256 逐字节一致**（`bbc1097b47560ccd2fea1eac80ebe667cdf9f649b7ee9a9d8d07e0abde6f7786`），即同一 Unity 版本、同一份「Unity Editor Software Terms（Last updated: November 17, 2026）」。
- 确认与前述用户明确授权接受的条款为同一份后，按原授权勾选 “I have read and agree to the Unity Editor Software Terms.” 并点击 “Accept and Continue”（仅在本工作树启动的 Unity 实例内操作）。
- 接受后 Unity Editor 打开工程、加载 `Assets/Scenes/SixthSeat.unity`、进入 Play 并运行与播放器相同的自动巡检：**`MIXIANG_UNITY_AUTOPLAY_RESULT PASS passed=60 failed=0`**，11 张 Game 视图截图（该次默认 Game 视图 691×344，逻辑布局 scale=0.382），日志含 `MIXIANG_AUTOPILOT_START batchMode=False editor=True` 与 `MIXIANG_EDITOR_PLAY_DONE code=0`，Unity Editor 实例正常退出；期间 Unity 自身 QuickSearch 启动索引有一条 `ArgumentOutOfRangeException`，与游戏代码无关。
- 报告与截图：`editor-play-report.txt`、`../screenshots/editor-play-01..11-*.png`。图形 Editor Play 现已验证，不再是“未验证”项。
- 说明：条款接受状态写入本机 Unity 偏好，之后重跑无需再次点击；该截图未随仓库提交，仅在验收证据与本节 SHA-256 中引用。

## 6. 其余自动化验证（最终构建）

- `editor-selftest-report.txt`：**61/0**（包含 `ReplayVerifier` 24,774 项 0 差异、夹具原始操作哈希 `740341b3f4bc`/`ca0424ff975c`/`035e3c6ff4b5`）。
- `editor-render-report.txt`：**13/0**（5 张 1500×900 编辑器 URP 离屏出图）。
- 播放器构建：`MIXIANG_BUILD_RESULT result=Succeeded totalErrors=0 totalWarnings=0`。
- 规则核心 DLL 由源码净化重建：`tools/build_core_dll.sh` 以 `DebugType=none`、`PathMap=<repo>=/src/`、`Deterministic=true`、`ContinuousIntegrationBuild=true`、`IncludeSourceRevisionInInformationalVersion=false` 输出；在仓库 worktree 与另一独立临时副本分别构建得到相同 SHA-256 且不含任何本机路径，替换进工程后 Editor 自检 61/0、夹具哈希不变。
