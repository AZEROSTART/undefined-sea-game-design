# 《谜向》第一关 · 确定性规则引擎与本地浏览器沙盒（第一至第五阶段）

纯逻辑、零运行时依赖的规则核心 + 本地中文词块规则编辑器 + 第三阶段首关《第六席》可玩逻辑沙盒，对应 `04-rule-engine-and-combination-design.md` 的 §2–§8、§10.1（T01–T19）。规则核心不依赖 Unity、无构建步骤、无第三方依赖；第四阶段在浏览器试玩中接入本地化的 three.js 实时 3D 视图（保留二维降级与高级编辑器，全部判定仍由真实引擎完成）；第五阶段新增独立 C# 规则核心与验证程序（`csharp/`）。

## 当前状态与实测口径（`792fa9d`/`d0c314c` 复验修订后，本地 HEAD 见 `git log -1`，未推送）

- **当前版本与冻结基线**：冻结基准仍是仓库内 v1 跨引擎夹具 `test/fixtures/cross-engine/v1/replay-suite.json`（SHA-256 `63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`）与 `editor/public/runtime/nodes.json`（SHA-256 `93b4fb1a3a11927b75728036de3913586028b0b169e023cd140b09c81a76e26a`），本次未修改；规则核心与跨端章节未改动。
- **TS 回归**：`npm test` **115/115 通过**（92 项既有回归 + `test/discoveries.test.ts` 修订后 23 项：A–D 复核、H1–H3 三响两段式与旧通用骨架/只换入席对象反例、等价解法与已取得发现跨轮保留、X1/X2/W 全部误报反例、B/C/H1/H2 跨轮无关事件与同轮碰巧并存反例、不依赖对象 ID/规则文本、渐进线索与 S0 不泄露、预演/分支/回溯/重置/结局边界、HTTP 集成）；`npm run replay:verify` 为初态 1 项 + 6 案例 / 27 操作，字段级比对 **24,774 项、0 差异**。
- **十条路线发现手记（TS-only，复验修订）**：`src/discoveries.ts` 只读投影当前分支历史，按**真实触发链、绑定对象与有效状态变化**识别 A–D、H1–H3、X1–X2、W（不匹配规则文本/规则 ID/标签/槽位顺序，不按固定对象 ID 判定）：B 要求同一次 focus 输入快照内出现 `ObserveStarted`（目标席在父快照为空）且操作者在同快照内以宾客身份入席该目标席（跨轮先注视、下轮纯规则入席不算）；C 要求同一次输入 trace 数到第 3 次 `BellRung` 之后，绑定到已入席结构宾客的成功 `Become` 在该步 diff 写入 `identity:+<id>:Autonomous`（跨轮三响 + 下轮直接赋自主者、同轮第一响就贴标签都不算）；H1 要求空席倒影先以绑定自身的成功 `Display` 映出操作者再入席（当前或紧邻上一快照的 trace 证据，主线安全结局残留 `reflects=operator` + 通用倒影骨架不算，主动分轮映出再入席仍算）；H2 要求钟以宾客身份入席且同一轮 `roundRingCount ≥ 2`、本轮事件日志有绑定该钟的规则 `BellRung`、且钟的“宾客+入席”在本轮有效成立（上一轮旧额外钟响 / C 后通用钟骨架不算，`RoundStarted`/`RaiseSucceeded` 同次输入等价写法保留）；H3 要求无主空牌先亮操作者名再入席；X1 要求失踪守界员工牌全部显名且其余工牌不显名；X2 只认仍入席的守界员本人；W 只认无主且仍空白的工牌获灰规合法离席（席/杯/钟/倒影、有主牌、显名牌与操作者本人离席都不算）。`deriveDiscoveries` 分开给出路线发现（`discovered` / `activeInCurrent`）、当前 6/6（`currentSix`）与安全脱身（复用未改动的 `evaluateEndingFacts`）；已取得发现在后续换槽/多轮中沿分支保留，回溯到发现前消失，分叉不继承旧分支。线索分三层随探索渐进解锁（开场只给轻提示；碰过相关机制后解锁第 2 层；已有发现或到第 2 轮后解锁第 3 层），任何一层都不给完整配方；未发现的 `title/categoryLabel/observed/meaning` 与未解锁的 `hint2/hint3` 在 `/api/state` 中为 `null`，开场点“再看一点”只显示“线索还没到”。新发现或新线索解锁时手记自动展开并标“新发现/新线索已解锁”。`/api/state` / `/api/run` 返回 `state.discoveries`；浏览器试玩左侧“桌面手记 · 已发现 x/10”不自动填规则；`preview` 不写发现/线索。首关文档扩展章节见 [`../01-first-level-the-sixth-seat.md`](../01-first-level-the-sixth-seat.md) 末尾“十条路线复核与浏览器沙盒‘桌面手记’（验收修订版）”。
- **C# 独立验证**：`rule-engine/csharp/` 的独立 .NET 10 控制台程序（不调用 Node/TS）已用便携 .NET SDK 10.0.405 在 macOS arm64 编译并运行：**37/37 通过**，其 `verify` 对同一冻结夹具同样为 6 案例 / 27 操作 **24,774 项、0 差异**（config 102、structure 39、initialWorld 292、initialState 291、27 步行为 24050）。详见 [`csharp/README.md`](csharp/README.md)。
- **明确边界**：C# 结果是 **.NET 10 控制台**与 **netstandard2.1 独立编译/宿主加载验证**实测，**不是 Unity 运行结果**（本机未安装 Unity，未跑 Editor/EditMode/PlayMode/IL2CPP）；第四阶段浏览器 3D 为此前单独在 Orca 内置浏览器 1440px 桌面视口验证的既有记录，本轮文档核查未重跑浏览器 3D；验证仅限 macOS arm64 上的 Node v26.13.0 与 .NET 10.0.405，不宣称 Windows/Linux/移动端/Unity/IL2CPP 全平台等价。历史阶段数字（如 `d865e49` 当时 60 项、第四阶段收尾时 77 项、`c3ad7df` 前 86 项）仅说明各自当时状态。netstandard2.1 多目标与 5 DLL 闭包、Unity 6 文档核对及待测风险见 [`csharp/README.md`](csharp/README.md) §1.3。

## 工具链与运行方式

TypeScript 规则核心与编辑器使用 **Node 26 原生 TypeScript 类型擦除 + `node:test`**，无构建步骤、无第三方依赖。历史说明：第一至第三阶段本机没有 .NET 工具链，未编译 C#；第五阶段已新增独立 C# 规则核心与验证程序（见 [`csharp/README.md`](csharp/README.md)），使用便携 .NET SDK 10.0.405 在 macOS arm64 控制台实测；Unity 适配与其他平台仍未验证。

实测环境：`node v26.13.0`（`package.json` 声明 `>=23.6`，因为更低版本需要额外 flag）；C# 侧为便携 .NET SDK 10.0.405（`Microsoft.NETCore.App 10.0.16` / osx-arm64），详见 [`csharp/README.md`](csharp/README.md)。

```sh
cd rule-engine   # 从仓库根目录

# 全量测试（T01–T19 + 组合/路径/上限/跨引擎/第五阶段回归）
node --test test/*.test.ts
# 或
npm test

# 可读的路径演示（基线、A–D、C 三种静默对照、最终谎言七轮、回放）
node src/cli.ts demo
# 或
npm run demo

# 第二阶段：启动本地浏览器规则编辑器（只监听 127.0.0.1）
node editor/server.ts --port 4173
# 或
npm run editor
# 浏览器打开入口：http://127.0.0.1:4173/ （默认进入“试玩引导”，右上可切“高级编辑器”）

# 跨引擎可重放夹具：显式生成 + 独立只读重放校验（详见 replay/README.md）
npm run replay:generate
npm run replay:verify
```

当前结果：**115 个测试全部通过**（92 项既有回归 + 修订后 23 项 `test/discoveries.test.ts`）：19 个 T 规格（`test/t01-t19-specs.test.ts`）+ 5 个组合/最终谎言（`test/combinations-final-lie.test.ts`）+ 8 个硬上限/条件/静态 SCC（`test/engine-limits.test.ts`）+ 12 个 befc765 审核回归（`test/audit-regressions.test.ts`）+ 7 个 fef05a9 M1 审核回归（`test/m1-regressions.test.ts`）+ 5 个无副作用预演/因果追踪（`test/preview-trace.test.ts`）+ 4 个 d865e49 F1/F2 回归（`test/f1-f2-regressions.test.ts`）+ 4 个第三阶段章节/回溯/预演不推进（`test/chapter.test.ts`）+ 13 个第四阶段 3D/HTTP 同步（`test/view3d-sync.test.ts`）+ 9 个跨引擎夹具/独立校验（`test/cross-engine-replay.test.ts`）+ 6 个第五阶段 Badge Display/focus/组合 B/灰规优先/subject 空值/initialWorld（`test/phase5-focus-badge-validation.test.ts`）+ 23 个十条路线发现手记（`test/discoveries.test.ts`，含复验跨轮反例、等价解、已取得发现保留与结局/分支边界）。`d0c314c` 时为 110 项（当时 18 项）。

## 跨引擎可重放测试夹具与 C# 移植规格

- **命令**：`npm run replay:generate` 是唯一显式写入预期的命令（写 `test/fixtures/cross-engine/v1/replay-suite.json`）；`npm run replay:verify` 只读 JSON、从 `initialWorld` 与内嵌规则/操作从零重放并逐字段比对；正常 `npm test` 只读/临时目录比对，不会覆盖预期。
- **覆盖与证据**：v1 夹具含完整 S0 初态 + 6 案例 / 27 操作（敲钟 5/6、组合 A 两响 6/6、组合 C 三响与三组静默对照、回溯恢复/证据保留/分支隔离、最终谎言危险 6/6 与安全结局 6/6），`npm run replay:verify` 字段级比对 24,774 项 0 差异；独立规格 `replay/spec.ts` 核对完整必测案例 ID/唯一性/步数/步序/操作标识、关键配置与容差可信上限（仅杯位姿分量、有限数且 <= 1e-6）；重复生成字节一致；空集/漏案/截断末步/重复替换/放宽容差+改位姿/逐项改配置均失败并定位 JSON 路径。
- **C# 规格与实现**：中文数据映射、确定性/规范化哈希（含 JS JSON 非 ASCII 不转义与 localeCompare/Ordinal 差别）、浮点容差与首个 Unity 验证步骤见 [`replay/README.md`](replay/README.md)；独立 C# 规则核心、当前 .NET 10 控制台实测（37/37 与 24774 项 0 差异）、netstandard2.1 多目标独立编译与 5 DLL 运行时闭包/宿主加载验证（37/37、六案例 24774 项 0 差异）及 Unity/平台边界见 [`csharp/README.md`](csharp/README.md)。`c3ad7df` 的规则核心/夹具结果保持，新增兼容性验证在本地后续提交；冻结夹具 v1 未改，严格区分 Node/TS、C# .NET 控制台/netstandard2.1 独立编译已测与 Unity 尚未实跑。

## 第二阶段：本地浏览器规则编辑器与因果反馈

- **入口与启动**：`cd rule-engine && node editor/server.ts --port 4173`（或 `npm run editor`），打开 `http://127.0.0.1:4173/`。服务只监听 `127.0.0.1`，纯 Node `http` + 原生 TS 引擎 + 静态 `editor/public/{index.html,styles.css,app.js}`；不需要安装依赖或构建。会话保存在服务进程内存中，重启服务回到 S0；页面“重置到 S0”只重置当前会话。
- **真实引擎复用**：`editor/server.ts` 直接 `import` `src/index.ts` 的 `RuleEngine`，新增 `RuleEngine.preview(command)`（与 `submit` 共用校验/输入规范化/`simulateRun`，但不写时间线、不移动当前快照、不改证据槽/分支）。前端没有第二套判定逻辑，所有校验、冲突、循环保护、计分、事件队列均由真实引擎执行。
- **四槽词块编辑**：空槽可“添加规则”（预填基线举杯句）或删除；可复制到空槽（强制至少修改一个字段后才能预演/提交，防止无意义重复）；可逐词块替换触发事件、≤2 个“且”条件、≤1 个例外、主体类型/身份/入席筛选与指定对象 ID、八种动作/极性/目标表达式/身份令牌；“反转”以成对动作极性切换提供。已实际从空槽手工拼出 A、B、C、D 四组规则。
- **合法目标筛选与禁用原因**：对象选择器中 `banquet.01`（宴会/完成度）禁用并给出“受保护”原因；`Become` 身份中 `Operator`/`MissingWarden` 禁用（出生身份/编辑权限不可改），`Nonexistent` 仅勾选“实验解锁：不存在者”或快照已解锁后启用；主体类型中 Banquet 禁用；`Display` 目标只提供对象 / 受控文字令牌并明确提示第一关不支持 Seat；校验错误按规则显示 `code + 中文原因 + path`。
- **只读灰规**：灰规 G/L/N 以只读卡片展示来源说明与激活状态，无编辑/删除/复制/反转/例外入口；G 在证明成立后自动激活，L/N 通过工具栏“裁定开放：灰规 L/N”实验开关只读激活（激活后不可关闭）。
- **草稿 vs 生效**：槽位与顶部显示“草稿·未提交 / 已生效”和与快照一致性；预演结果面板区分“预演有差异（未提交）”与“预演：结果与当前一致”，支持选择预演方式（敲钟运行 / 静默开轮），列出计分、席位和字段差异；只有点“敲钟运行 / 静默开轮”或注视/手动离席/保留异常/回溯等明确操作才改变服务端状态。预演失败（校验未通过/程序保护中止）自动回退显示当前生效快照，不污染时间线和证据槽。
- **六席状态图**：六边形环上的六席卡片显示入席者、对应杯与杯主、已履约/合法离席/未解决原因/冲突阻塞标记、焦点席位高亮与“手动离席”按钮；中心与右侧大号完成度显示 `x/6` 与未解决席位，点击席位或分数跳到该席/计分最近一次变化的追踪步骤。
- **注视与异常保留**：注视目标下拉 + “注视 / 移开视线”提交焦点输入并生成注视开始事件快照；异常保留槽列出当前无主杯候选，支持“保留异常”、已有证据时勾选“确认替换已有证据”后“替换异常”、以及“清空异常”，证据槽跨回溯保留且不改变世界状态。
- **时间线与回溯分叉**：列出全部快照的 ID、分支 ID、轮次、完成度、输入类型、父节点与 ResultHash 前缀；点击“回溯到此”后草稿载入该快照的生效规则；从有子节点的快照继续运行会生成新的 `branch:<分叉根快照ID>`，旧分支保留且可回放。
- **因果追踪（真实事件 ID 与触发实例）**：`StepTrace` 与 `EventLogEntry` 增补 `eventId`（本次运行内真实事件 `serial`，UI 显示为 `E#`）、`TraceFire.fireId/eventId/producedEventIds/outcome/rejectionReason`、`conditionChecks`（逐绑定逐条件/例外真值与中文摘要）、`goalBefore/goal`。UI 步骤列表显示事件与计分变化；详情按“输入/触发事件 E# → 规则绑定与条件真值 → 动作成功/被拒/跳过原因 → 后续事件 E#（可点击跳转）→ 字段差异与计分”展示，不按日志顺序猜测；`test/preview-trace.test.ts` 验证事件 serial 串联、产生关系、冲突 rejected 原因与条件真值。

### 浏览器冒烟记录与截图（Orca 内置浏览器，1440px 桌面视口）

按实际操作顺序记录（本地真实引擎 + 页面控件；复杂嵌套下拉用页面 `change` 事件驱动同一套 UI 处理函数）：

1. **空槽手工 A + 预演不污染**：重置 S0 → 槽 1“添加规则”生成基线规则 → 预演显示 `当前 0/6 → 预演 5/6`，同时 `/api/state` 仍为 `snap.0000`、时间线 1、当前 0/6；点击“敲钟运行”得 `snap.0001` 5/6，再响得 `snap.0002` 6/6，seat.06 自坐且杯归席。
2. **回溯分叉**：回溯 `snap.0001`（草稿载入 A 规则、5/6 且 seat.06 仍自坐）→ 再敲钟生成 `snap.0003`，分支 `branch:snap.0003`；旧分支 `snap.0002` 保留为 `main`，快照列表显示两条 6/6 路径。
3. **空槽手工 C + C 循环 + 删 R2 静默对照**：从空槽配置 R1–R4，预演显示第 2/3 次钟响与 5 名宾客获得 `Autonomous`；提交后 `snap.0001` 5/6、trace 3 个 `E# 钟响` 步骤。静默全规则提交：第 2 轮 5/6，服务端统计 `RaiseSucceeded=20`、`AllSeatedRaised=4`、`BellRung` 消费 3 次且无 `system.ringInput`。回溯 `snap.0001` → 删除槽 2（R2）→ 预演方式选“静默开轮”显示未提交预演追踪（只有 5 次 R4 举杯 + 1 次全员举杯，无钟响）→ 实际点击“静默开轮”生成 `snap.0003`/`branch:snap.0003`，服务端 `RaiseSucceeded=5`、`BellRung=0`、`AllSeatedRaised=1`、5/6。
4. **空槽手工 B + 注视与移开**：配置 B 规则并首响 5/6 → 注视 `seat.01`（已占席）提交 `snap.0002`，操作者未入席、仍 5/6 → 注视 `seat.06` 提交 `snap.0003`，操作者获得 Guest、入席 seat.06、cup.06 归操作者、仍 5/6 → 再敲钟得 6/6 危险完成（seat.06 入席 operator.player、杯主操作者）。点击“移开视线”生成 `snap.0004`（同一分支 `branch:snap.0003`），焦点显示“无”。
5. **空槽手工 D**：从空槽配置 D 规则后首响 5/6（cup.06 成为 Guest、入席 seat.06、杯主杯06），再响 6/6。
6. **持续冲突修复**：从空槽配置两条持久规则 `cup.06 属于 guest.01` 与 `cup.06 属于 guest.02` → 敲钟提交后 `owner:cup.06` 冲突、cup.06 保持无主、两条 fire 均为“被拒 / 同轮互斥：Owner 保留旧值”、锁为空、seat.06 标记冲突未决 → 删除槽 2 → 再敲钟后 cup.06 归 guest.01、冲突清零、fire 变为“成功”、锁生成 1 条。
7. **复制保护与负例**：复制槽 1 到槽 2 后出现“至少修改一个字段”提示，预演面板报 `COPY_REQUIRES_EDIT` 且时间线不变；修改目标后提示消失。把主体改成无类型/身份的通配后预演报 `SUBJECT_SCOPE_REQUIRED`；把席位主体配 `Display` 后报 `INVALID_ACTION_TARGET_TYPE + INVALID_ACTION_SUBJECT_TYPE`（第一关不支持 Seat 显示）；`banquet.01` 选项禁用；`Become` 中 Operator/MissingWarden 禁用、Nonexistent 在勾选实验解锁后启用。
8. **异常保留/清空**：回溯到 `snap.0001` 后保留 cup.06 无主证据，证据槽显示来源快照/对象/类型/现象且时间线长度不变；已有证据时“替换异常”按钮在勾选确认前禁用；点击“清空异常”恢复空槽且历史不变。
9. **因果点击**：基线 `E2 钟响` 的 fire 显示 `E2 → 动作/目标/绑定 → 后续事件 → E3、E8`，点击 `→ E3` 后步骤列表选中“步骤 3 E3 举杯成功”，详情切换为该事件步；冲突步骤显示“被拒原因：同轮互斥：Owner 保留旧值”；C 预演追踪中钟响来源明确为规则 `C.R2`（非 `system.ringInput`）。
10. **浏览器控制台**：冒烟结束时 `No console entries`，无页面脚本错误。

可查看截图（`d865e49` 阶段采集；F1/F2/F3 修复后的浏览器复验结果见上节文字记录，界面主体布局一致）：

- [`editor/screenshots/01-baseline-5of6.png`](editor/screenshots/01-baseline-5of6.png)：S0 手工添加基线规则并敲钟后的 5/6 全页（四槽词块、只读灰规、六席图、预演差异、计分）。
- [`editor/screenshots/02-causal-trace.png`](editor/screenshots/02-causal-trace.png)：基线 `E2 钟响` 的因果面板：规则/条件、动作成功、`→ E3…E8` 后续事件与计分变化。
- [`editor/screenshots/03-manual-A-6of6.png`](editor/screenshots/03-manual-A-6of6.png)：从空槽手工拼出的组合 A 到达 6/6（seat.06 自坐、杯归席、已履约）。
- [`editor/screenshots/04-backtrack-branches.png`](editor/screenshots/04-backtrack-branches.png)：回溯到第 1 轮后分叉 `branch:snap.0003`，旧分支 `snap.0002 main` 仍保留。
- [`editor/screenshots/05-loop-delete-R2-silent-preview.png`](editor/screenshots/05-loop-delete-R2-silent-preview.png)：C 首轮后删除 R2 的静默开轮无副作用预演：5 次举杯、无钟响、5/6，未写入时间线。
- [`editor/screenshots/06-conflict-rejected.png`](editor/screenshots/06-conflict-rejected.png)：两条持久规则同轮互斥，因果面板显示真实被拒原因与旧值锚点。

## 第四阶段：第六席实时 3D 接入（真实引擎 + 本地资产）

- **启动**：`cd rule-engine && node editor/server.ts --port 4173`（或 `npm run editor`），打开 `http://127.0.0.1:4173/`。服务只监听 `127.0.0.1`；静态资源按 `editor/static-routes.ts` 的精确白名单开放（页面/脚本、`vendor/` 本地 three.js、`runtime/sixth.glb` 与 `runtime/nodes.json`），`/art/...`、目录列表与 `../` 穿越一律 404。`?view3d=0` 可直接以二维降级打开。
- **本地依赖与运行资产**：three.js 0.187.0 的 `three.module.js`、`three.core.js`、`loaders/GLTFLoader.js`、`utils/BufferGeometryUtils.js`、`utils/SkeletonUtils.js`、`LICENSE-three.txt` 作为本地模块放在 `editor/public/vendor/`，不连 CDN/外网；`editor/public/runtime/sixth.glb`（2,074,920 字节）与 `nodes.json` 是 `art/first-level/runtime/` 原文件的字节拷贝（SHA-256 一致：`01010c07…c693a8` / `93b4fb1a…6e26a`），未修改模型或美术源文件。`index.html` 通过本地 import map 把 `three` 指向 `/vendor/three.module.js`。
- **视图与视觉**：Hero/Survey 两台原有透视相机按名称选取，画布容器固定 5∶3（实测 868×521，aspect 1.666）；冷色半球光 + 左上主光 + 背光 + 暖色前补光，深蓝背景；透明 `Crystal` 钟罩 `depthWrite=false`。材质逐网格克隆以支持单对象高亮；选中对象显示金色环 + 自发光脉动 + 顶栏映射说明 + 杯列表选中态；注视目标显示青色旋转环。渲染循环在标签隐藏/阶段不可见时自动暂停，DPR 上限 2。
- **拾取与操作**：点击杯体通过 `Raycaster` 命中材质子网格并上溯 `userData.engineId` 映射到 `cup.01`–`cup.06`，同步选中状态、原有“注视目标”下拉与 3D“注视所选/移开视线”按钮（走既有 `doFocus` → `/api/run focus`）；碟子不派发也不阻挡；桌面/人物/坐席/工牌按真实深度阻挡；透明钟罩后的杯子保留为多命中次候选，重复点击同一点或按“切换命中目标”可切换。点击玻璃钟走既有 `runRing('ring')`（提交草稿并敲钟开轮），不新增判定接口。下方六只杯子按钮同时作为键盘/遮挡/切换目标入口。
- **真实事件驱动动画**：`/api/run` 成功响应原样附带真实 `trace` 与 `eventLog`（不改引擎）；`three3d-core.js` 从真实 `RaiseSucceeded` 顺序安排举杯（错峰 0.09 s、单杯 0.62 s），从 `BellRung` 安排钟响脉冲，依据前后快照派生落杯/停顿。杯位姿严格按 `art/first-level/runtime/README.md`：`rest` + `rotationXYZW`，举起 `y+0.385`；S0 与任何未举起快照中 `cup.06` 均落碟（`rest` 1.605）并清除倾斜（单位四元数），不沿用模型 1.99 悬空姿势；开轮后 `cup.06` 无主且未举起时在落碟基准上叠加 0.34 悬浮 + 0.05 呼吸 + 轻摆，并显示“cup.06 · 无主悬空异常”标签与橙色环/光柱；有主即落碟，再举杯按原始倾斜抬起。动画器仅接收真实提交成功的 `prevSnapshot/nextSnapshot/trace`。
- **预演/撤销/跳转/重开/连续操作**：`/api/preview` 永不调用 3D 同步，预演只更新原二维/面板显示；撤销、时间线回溯、重新开始、连续操作及校验/中止回滚都调用 `resetFromWorld()`：`generation++`、清空所有动画与钟响队列、直接按目标快照复位全部杯位姿/异常权重（旧动画不可能在之后回写）。
- **二维降级与高级编辑器**：3D 激活时隐藏原二维六席环图（保留右侧分数/图例/注视/异常槽）；点“二维降级”、URL `?view3d=0` 或 WebGL/资源异常时自动恢复原二维六席图与全部操作，状态栏说明原因；高级编辑器模式照常可用，3D 面板随 `#panel-table` 迁移并自适应尺寸。
- **同步测试（9 个）**：`test/view3d-sync.test.ts` 覆盖：位姿规范、S0 落碟与基线真实 trace 举 5 杯 + 第六杯悬空、撤销/跳转/连续提交取消过期动画并从快照复位、组合 A 首响落碟与再响 6/6 由真实 `RaiseSucceeded` 抬起 cup.06、落杯动画、`engine.preview` 不污染、碟子忽略/人物桌面遮挡/钟罩多命中切换、静态资源白名单、真实 HTTP 服务 `/api/preview` 不污染与 `/api/run` 返回真实 trace。
- **浏览器实测（Orca 内置浏览器，1440×1000，最终代码）**：
  - Hero 与 Survey 两个机位对六只杯子共 12 次真实坐标点击，全部命中对应 `cup.01`–`cup.06` 且“注视目标”下拉同步；点击杯体后“注视所选/移开视线”使快照 `world.focusId` 在 `cup.03` 与 `null` 间真实变化。
  - 点击玻璃钟（Hero 坐标 867,386）→ 新快照 5/6：真实 `RaiseSucceeded` 驱动杯 1–5 从 1.605 升至 1.99，cup.06 落碟基准 1.605 + 悬空（实测 y≈1.937–1.995 摆动、四元数非单位）、标签可见；Undo 后 snap.0000：generation 增加、活动动画 0、全部杯 y=1.605、cup.06 四元数 `[0,0,0,1]`、异常标签隐藏。连续操作：举杯动画进行中（gen 8、6 个活动动画、cup.01 y=1.95）立即撤销 → gen 9、活动动画 0、全部 1.605，1.5 s 后仍保持复位。
  - 预演不污染：S0 下自动预演显示“当前 0/6 → 预演 5/6”，`/api/state` 仍 `snap.0000`、时间线 1、3D generation 保持 3、cup.06 保持 `[0,1.605,2.02]` 单位四元数。
  - 重新配置组合 A 四条规则后点击玻璃钟：首响 `snap.0001` 5/6，cup.06 有主（seat.06）落碟 y=1.605 单位四元数、无悬空标签；再点玻璃钟 `snap.0002` 6/6，cup.06 由真实 `RaiseSucceeded` 抬起 y=1.99、四元数恢复模型倾斜 `[0.083,0.016,0.193,0.978]`，六杯标签均 raised。时间线跳转 `snap.0001`：六席前五仍举、cup.06 立即回到 1.605 落碟；重新开始回 `snap.0000` 时间线 1、全杯复位。
  - 二维降级：手动切换后 `data-fallback=true`、3D 画布隐藏、原二维六席图显示（6 个席位节点），在降级视图点“敲钟运行”得 5/6 且二维 5 个已履约；再点“恢复三维”成功恢复画布（868×521）、状态栏回到已载入说明、cup.06 悬空标签恢复。`?view3d=0` 新标签页初始即二维降级，点击“恢复三维”同样成功（loadMs 24）。高级编辑器切换后 `#panel-table` 位于 `studio-table-mount`，画布 581×348 正常渲染。
  - 控制台：最终全流程结束时 `No console entries`；网络记录只包含 `127.0.0.1:4173` 的 `/api/*`、`/vendor/*`、`/runtime/*` 与前端脚本，无外部请求。性能（活动标签实测）：120 fps，平均渲染 1.5 ms/帧，draw calls 119，三角面 140,056，DPR 1，模型+清单载入 17 ms；后台标签 rAF 被浏览器节流为 1 fps 时界面如实显示“渲染 x ms/帧（rAF 后台节流 1 fps）”。
- **新截图（绝对路径见交付报告）**：`editor/screenshots/10-three3d-hero-bell-5of6-anomaly.png`、`11-three3d-undo-landing.png`、`12-three3d-retry-6of6.png`、`13-two-d-fallback-5of6.png`、`14-three3d-survey-5of6.png`。
- **未测项**：未在真机移动端触屏/低端 GPU 上实测性能；未逐一验证 WebGL 上下文创建失败（如禁用 GPU）时的自动降级分支（已实现 try/catch 与 `?view3d=0`/手动降级验证）；未做抗锯齿以外的阴影/后处理精调与模型参考图逐像素比对；钟响/举杯动画中途的逐帧截图未单独归档（已记录 JS 采样数值）；透明钟罩恰好遮住杯子的自然重叠点未在浏览器中刻意构造，多命中切换由同步测试覆盖解析与切换逻辑；未测试多个浏览器标签同时操作同一服务会话。

### 验收收尾修订（独立验收报告 `mixiang-accept/report.md` 后）

- **3D 玻璃钟快速双击只算一轮**：`three3d-core.js` 新增 `createBellTriggerGate({cooldownMs: 450})`，`three3d.js` 点击玻璃钟必须过门；`app.js` 的 `runRing()` 增加 `ringInFlight` 在途保护、`aria-busy` 与结构化返回值（`{ ok, submitted, phase }`），`onRing` 直接把真实 Promise 交给点击门。
  - **请求极快返回**：首击成功返回后 450ms 冷却窗口内的第二击被合并（`reason: 'double-click'`），不会二次提交；超过窗口后的主动再敲正常放行。冷却按首击指针时间计算，不从响应时间重新计时。
  - **请求仍在途**：`ringInFlight` 与 `bellGate.busy` 双重拦截，重复 pointerup 只产生一次 `/api/run` 请求；按钮禁用并带 `aria-busy`。
  - **异常后可重试**：网络失败、校验未通过（如 `SUBJECT_SCOPE_REQUIRED`）、规则保护中止或客户端 copy guard 返回 `ok:false` 时立即清除冷却，修复后可立刻再敲。
  - **不拦截撤销/规则连锁钟声**：撤销/跳转/重开/真实输入复位会调用 `bellGate.cancel()`（token 递增使旧请求的迟到收尾失效），冷却期内点击“撤销一步”照常执行；规则自身产生的 `BellRung` 不经过点击门，且 `bellEventTimes()` 按真实事件 `serial` 去重（组合 C 单次输入 3 次真实 `BellRung` → 3 个脉冲，不会重复播放或拦截）。
  - **真实浏览器复验（1440×1000 / 1280×720）**：S0 同步双触发 → 仅 1 次 `/api/run`、时间线 2、当前 `snap.0001` 第 1 轮 5/6；首击响应后 273ms 的第二击（仍在 450ms 冷却内）→ 时间线仍 2、保持 `snap.0001` 第 1 轮 5/6；延迟 400ms 的 `/api/run` 在途时 100ms 后第二击 → `runCalls=1`、仅 `snap.0001` 第 1 轮 5/6；组合 A 双触发 → 仅 `snap.0001` 第 1 轮 5/6、cup.06 落碟 1.605 无悬空；等待后主动再敲 → `snap.0002` 第 2 轮 6/6、cup.06 举起 y=1.99；规则主体改为通配后点钟 → 校验失败不新增快照（仍 `snap.0000` 时间线 1），改回有效主体后立刻再点 → `snap.0001` 5/6；点钟后 195ms 点撤销 → 回 `snap.0000` 0/6，210ms 后再次点钟被接受并生成 `snap.0002` 5/6。
- **二维降级清除残留 3D 性能指标**：`applyFallback(true)`（手动“二维降级”、`?view3d=0`、GLB/模块/WebGL 异常自动降级）会清零 `fps / calls / triangles / points / lines / renderMs / frameCount` 等采样并把 `#view3d-metrics` 改为“3D 已暂停 · 二维降级中（已清除 3D 帧率/绘制指标）”；`?view3d=0` 初始也不再残留“3D 载入中…”。实测手动降级前 `渲染 2.12 ms/帧 · draw calls 117 · 三角面 139,960`，降级后 `metrics.fps/calls/triangles/renderMs` 全 0 且文案不含 `fps/draw calls/三角面/ms`；恢复三维后重新采样。
- **小屏布局与键盘可达**：杯条移到 3D 画布上方；调试指标收进 `<details id="view3d-debug">` 默认折叠（点击 summary 或聚焦后 Enter 切换，保留 `#view3d-metrics`）；3D 舞台用 `max-width: min(100%, max(340px, calc((100vh - 345px) * 5 / 3)))` 保持 5:3 等比居中留边；`max-height:800px` 压紧 header/toolbar/banner/panel 留白，矮屏双列把“撤销/重开/因果”操作条提到面板之前；`max-width:1080px` 单列用 `.play-main { display: contents }` 并排序为“关键操作 → 3D 桌面 → 故事 → 因果 → 四槽规则”。实测（均带提示 banner）：
  - 1366×768：3D 舞台 703×422，操作条 y153–194、杯条 y284–305、舞台 y311–735、舞台内按钮底 726，全部在首屏；真实点击 cup.03 命中、点钟 5/6。
  - 1280×720：3D 舞台 623×374，操作条 y153–194、杯条 y284–305、舞台 y311–687、舞台内按钮底 678，全部在首屏；真实点击 cup.06 命中、点钟 5/6，无横向溢出，console 空。
  - 1024×768 单列：操作条 y153–194 置顶、3D 桌面紧随（舞台 703×422，y315–739），杯条 y288–309、舞台内按钮底 730，均在首屏；故事与四槽规则排在其后；无横向溢出。
  - 键盘：`#view3d-stage` 聚焦后按 `1`–`6` 选中对应杯（实测 `5` → `cup.05`）；Tab 顺序可进入杯条（从 Hero 机位按钮 Tab 4 次到 `cup.02`），Enter/空格选中且 `aria-pressed` 更新，选中后焦点仍留在同一杯按钮（`updateCupStrip()` 原地更新而非重建 DOM），再按 Tab 到下一杯仍可继续。
- **回归测试与截图**：新增 4 项同步测试（点击门极快返回冷却、在途+慢响应、异常重试与撤销取消/过期 token、组合 C 连锁三响与 serial 去重），当时（第四阶段收尾）全套 77/77 通过（历史阶段记录；当前 `c3ad7df` 为 92/92）；新截图 `editor/screenshots/15-three3d-1366x768.png`、`16-three3d-1280x720.png`、`17-three3d-1024x768-single-column.png`、`18-three3d-1280x720-debug-expanded.png`、`19-two-d-fallback-metrics-cleared.png`。
- **本次局限**：450ms 双击窗口是固定体验值，超慢双击（>450ms）仍按两次有意敲钟处理；真实硬件的超快双击/触摸掌击时序未逐一采集；低端 GPU 帧率、真机移动端未复测；时钟响动画中途逐帧截图未单独归档（以状态采样与单测为准）。

## 裁定 d 与文档修订

`source` 的 main `a5df4d0` 中，§6.2/§6.4/§6.5/§6.6 与 §7.4 步骤 4、T17 在组合 C“静默开轮”上冲突：

- 按 §6.2 开轮清空本轮统计，`RoundRingCount` 归 0；
- R4 在回合开始让五名自主宾客举杯，按 §6.5 派发一次“全员举杯”；
- R2 的例外 `RoundRingCount ≥ 3` 此时为假，于是 R2 响钟，R1 举杯，再次全员举杯……直到本轮计数到 3 才停；
- 即静默新轮实际是 **R4 首批 + R1 三批 = 20 次举杯、3 次钟响、5/6**，而不是原文“只由 R4 主动举杯、五次举杯零次钟响”。

协调者裁定采用 **d**：每次开轮清零 `RoundRingCount`，R2 每轮只看本轮计数是否 ≥ 3，所有来源的全员举杯统一派发，静默仅指没有玩家初始敲钟。已同步修订：

- 第四份文档 §6.4（开轮清零与静默定义）、§6.5（全员举杯对所有来源统一派发）、§7.4 步骤 4 与对照说明、T17 行；
- 测试 `T17` 从“首轮结束、五名自主者、5/6”的同一份快照分别静默开轮：
  - 全规则：20 次举杯、3 响、5/6；
  - 仅移除 R2：5 次举杯、0 响、5/6，仍派发一次“全员举杯”；
  - 仅移除 R4：0 次举杯、0 响（新轮清空举杯记录，派生显示 0/6）。

实现没有按 `cup.06`、`seat.06` 等对象 ID 写通关分支：`simulation.ts` / `engine.ts` / `analysis.ts` 只处理通用对象、关系、表达式和提案；场景示例与具体规则在 `scenarios.ts` / `rules.ts` 里按文档构造。

## 目录与模块

```text
rule-engine/
  src/
    vocabulary.ts   8 对象 / 8 动作 / 6 条件 / 6 关系 / 5 身份 / 8 参数类型、事件优先级
    types.ts        WorldState、RuleDef AST、Snapshot、StepTrace、InputRecord 等
    canonical.ts    规范化 JSON、SHA-256、ResultHash 基础
    world.ts        S0 初态、六边形环距与冻结位置、最近宾客并列集合、六席完成度派生
    rules.ts        表达式/规则构造器、白名单校验、灰色 G/L/N
    simulation.ts   确定性推演：事件队列、只读步视图、绑定、冲突合并、动作、持久锁、回滚
    analysis.ts     静态“规则→事件→规则”SCC 环预览（仅提示，运行时以哈希+硬上限为准）
    engine.ts       四槽提交、证据保留槽、时间线/分支、回溯、重放
    scenarios.ts    基线、A–D、7.6 最终谎言七轮规则与运行助手
    chapter.ts      第三阶段章节状态、分级提示文本、安全结局事实谓词与黑雾/云海/交叠相位派生
    discoveries.ts  十条路线（A–D、H1–H3、X1–X2、W）只读发现投影：按真实触发链/绑定对象/有效状态变化识别，防跨轮拼接，渐进线索不泄露配方，区分发现 / 6/6 / 安全脱身
    cli.ts          demo
  replay/
    README.md       跨引擎夹具说明与 C# 移植规格（数据映射/确定性/容差/首个 Unity 步骤/已测与未测边界）
    schema.ts       夹具 v1 结构定义
    spec.ts         独立版本化验收规格（必测案例/步序/操作标识/容差上限/关键配置基线）
    cases.ts        6 案例操作序列（复用 scenarios.ts 规则构造器）
    projection.ts   真实引擎状态只读投影
    compare.ts      字段级比对器（JSON 路径 + 杯位姿容差）
    generate.ts     显式生成命令（仅 --out 显式路径）
    verify.ts       独立只读重放校验命令
  test/
    cross-engine-replay.test.ts     跨引擎夹具/独立校验/重复生成/篡改/容差/只读测试
    fixtures/cross-engine/v1/replay-suite.json  版本化可读夹具
    t01-t19-specs.test.ts           T01–T19 逐条映射
    combinations-final-lie.test.ts  A–D 与 7.6 逐步路径证据
    engine-limits.test.ts           32/128 硬上限、规则顺序、事件批排序、条件、静态 SCC 等
    audit-regressions.test.ts       独立审核 befc765 的 B1/B2/B3 与回溯证据回归
    m1-regressions.test.ts          fef05a9 复审 M1：type=Guest 三动作校验/执行/动态身份/负例
    preview-trace.test.ts           无副作用预览、事件 ID/fire/条件真值/被拒原因回归
    f1-f2-regressions.test.ts       d865e49 复审 F1 身份集合语义 / F2 绑定条件真值隔离回归
    chapter.test.ts                 第三阶段章节阶段/安全结局/沙盒区分/预演不推进/回溯重开隔离
    view3d-sync.test.ts             第四阶段 3D 位姿/真实事件动画/原位复位/多命中/白名单/HTTP 集成
    phase5-focus-badge-validation.test.ts 第五阶段 Badge Display/focus/组合B/灰规优先/subject 空值/initialWorld 回归
    discoveries.test.ts             十条路线复核/差异化隐藏解法/误报与跨轮反例/等价解与已取得发现/渐进线索不泄露/预演与分支隔离/结局边界/HTTP 集成（23 项）
  csharp/
    README.md                       独立 C# 规则验证实现、.NET 10 实测与 Unity/平台边界
    src/Mixiang.Rules/              独立 C# 规则核心（只读冻结夹具与 nodes.json）
    tests/Mixiang.Rules.Tests/      零依赖控制台测试套件（37 项）
    tests/Mixiang.Rules.CompatTests/ netstandard2.1 成品加载验证（自定义 ALC，锁文件/资产哈希/TFM 预检，强制 STJ 8.0.6，含负例）
  editor/
    server.ts                       本地 HTTP 服务（127.0.0.1），直接复用 src 真实引擎
    static-routes.ts                静态资源精确白名单（页面/本地 three/GLB/清单）
    public/index.html, styles.css, app.js   中文词块编辑器前端（无构建）
    public/three3d.js               three.js 场景、灯光、两机位、拾取、高亮、渲染循环
    public/three3d-core.js          纯逻辑核心（位姿、动画状态机、多命中解析；Node 测试共用）
    public/vendor/                  本地 three.js 0.187.0 及 GLTFLoader/依赖/许可证
    public/runtime/                 sixth.glb 与 nodes.json（art/first-level/runtime 原样拷贝）
    screenshots/                    浏览器冒烟截图（见上）
```

## 独立审核 `befc765` 的回归修复

报告：仓库外只读审核报告（不纳入仓库）。对应回归测试在 `test/audit-regressions.test.ts`，修复前先跑出 9 个失败（B1/B2/B3、barrel），修复后全绿。

- **B1 持续规则触发锁**：持久规则不再在 `planAction` 后无条件加锁；触发锁键挂在提案来源上，只有提案被实际接受（单值/身份/席位/离席/举杯/响钟写入成功，或灰色优先已裁决）才进入 `triggerLocks`。同级互斥被拒的提案不消耗锁，因此删除冲突规则后同一持久规则能在下一轮生效；冲突稳定存在时复查重试不改变世界，`factChanged=false` 即收敛，不会重试死循环或撞 64 步上限。席位争抢同样适用（条件转假后锁按原规则解除）。
- **B2 branchId**：线性延伸继承父分支；从已有子节点的快照分叉时，以新分叉根快照 ID 生成 `branch:<snapshotId>`（如 `branch:snap.0004`），跨父节点全局唯一且同命令序列重跑确定；快照 ID/parentId 树、`replayTo` 与 ResultHash 不受影响。
- **B3.1 合法 id 主体**：`validateRule` 对 `subject={kind:'id'}` 解析当前世界对象，`bell.01` 的 Ring、`guest.01` 的 Raise/SeatAt、`badge.06` 的 Display 合法令牌均通过；动态能力仍接受 self 身份条件。
- **B3.2 通配主体**：`subject={kind:'type'}` 至少需要 `type` 或正向 `identity`/`alsoIdentity` 之一，否则返回 `SUBJECT_SCOPE_REQUIRED`；§5.3“全部成为全部”不再靠 Or 条件才被拒。
- **B3.3 Belong 主体白名单**：校验与运行时都只允许 Cup/Badge/Reflection；id 主体不再绕过。同步收口 Face 主体为杯/席/宾客/倒影（非 Bell 等），与 §3.2 对齐。
- **B3.4 Display**：仅执行两种已定义语义——倒影显示对象（写 `Reflects`）、工牌显示受控名字令牌（写 `Badge.name`）；席位显示（对象或令牌）因首关没有已定义的可写公开标记，校验明确返回 `INVALID_ACTION_SUBJECT_TYPE`，运行时也不会再把令牌写入非工牌对象。
- **B3.5 API/诊断**：`submit({rules:null})` 或非数组草稿返回 `phase:'validation'`（`INVALID_RULE`）而非 TypeError；`SLOT_LIMIT` 与目标 `TARGET_PROTECTED` 重叠推送去重；barrel `index.ts` 显式导出，`nearestGuests` 保留为 world 查询、表达式构造器导出为 `nearestGuestsExpr`（`rules.ts` 直接导入的原名 `nearestGuests` 仍保留兼容）。
- **回溯证据**：补充回归测试确认分叉使用当前证据槽、历史 `replayTo` 使用各自快照的 `EvidenceAtInput`；换来源证据的分支哈希不同且互不串线；版本不兼容或来源快照缺失在读取时判假，不触发证明/G。

## `fef05a9` 复审 M1 修复

复审报告：仓库外只读审核（不纳入仓库）。对应回归测试 `test/m1-regressions.test.ts`，修复前 7 项中 6 项失败，修复后全绿。

- **类型归一化与运行时匹配**：`selectorGuaranteesIdentity` 把 `subject={kind:'type', type:'Guest'}` 视为宾客筛选（`MISSING_GUEST_CAPABILITY` 不再误报），`Face` 的 `faceGuestOk` 复用同一判断（`INVALID_ACTION_SUBJECT_TYPE` 不再误报）；若显式 `excludeIdentity:'Guest'` 则明确不具宾客能力。运行时 `Raise` 继续走 `isEligibleGuest`、`SeatAt add` 检查当前 Guest 身份/资格、`SeatAt remove` 新增玩家侧 Guest 身份检查（灰色 L 的合法离席签发仍例外，保留不存在者离席能力）、`Face` 继续要求 `Cup/Seat/Reflection` 或当前 Guest 身份，因此撤销 Guest 身份后 `type='Guest'` 不会绕过拒绝（`GuestNotEligible` / `InvalidFaceSubject` / `MissingGuestIdentity`）。
- **实际执行回归**：`Guest Raise cup.01` 首响使 guest.01 履约 seat.01（1/6）；`Guest Face seat.06` 写入五名宾客朝向；`Guest SeatAt seat.06` 在未入席世界让 guest.05 入席 seat.06，`Guest SeatAt remove seat.05` 让 guest.05 离席但不签发合法离席记录；`type=Guest + alsoIdentity=Autonomous` 的举杯在授予自主者后仍按动态身份匹配。
- **负例保留**：错误类型（非 Guest 的 Raise/SeatAt 仍缺宾客能力，Bell/Badge/Operator 的 Face 仍拒绝）、无界通配 `SUBJECT_SCOPE_REQUIRED`、`type=Guest` 的 Belong/Ring/Display 越权仍拒绝；Cup/Seat/Reflection 的 Face 仍可用。
- **文档同步**：第四份文档 §3.2 Display 行与 §3.6 参数约束明确第一关不支持 `Seat` 显示及原因（席位无已定义可写公开标记，避免校验放宽后静默跳过或写脏字段），并在 §3.6 补充 `type='Guest'` 的宾客归一化与运行时身份复核口径。

## 第三阶段：首关《第六席》可玩逻辑沙盒

- **入口**：沿用同一本地服务 `cd rule-engine && node editor/server.ts --port 4173`（或 `npm run editor`），打开 `http://127.0.0.1:4173/`。默认是普通玩家的“试玩引导”模式；工具栏“高级编辑器”保留第二阶段独立完整编辑器（四槽词块、全部因果追踪、时间线、灰规只读）。两种模式共用同一个 `RuleEngine` 会话、同一份草稿/预演/时间线，不会另写判定或复制状态。
- **约 10 分钟引导主线**：S0 新开局自动预填可替换的教程举杯句（文档 §5.4），之后每一步都由玩家亲手改四槽词块，不自动填答案。左侧引导卡按真实快照依次推进：听钟 5/6 → 保留无主杯异常 → 实验一“最近宾客”（并列）→ 实验二“席位/席主/输入源跟随” → 实验三“倒影显示跟随目标” → 证明第六杯主人 → 灰规 G 登记操作者 → 危险入席（先 5/6、再危险 6/6）→ 最终裁定（不存在者 + 灰规 L 合法离席 + N 确认）→ 安全结局 6/6。提示分 1/2/3 层（轻提示 / 方法提示 / 词块提示），玩家自选查看，不自动执行。
- **章节状态纯投影（`src/chapter.ts`）**：`deriveChapterState(engine)` 只从当前快照（goal/proofTags/proofLedger/identities/seatedAt/legalLeaves/activeGrayRules）与当前异常保留槽推导，不匹配规则文本或步骤脚本；`snapshotHistory` 沿 parent 链计算分支里程碑。安全结局 `evaluateEndingFacts` 要求同一快照同时满足：证明主人包含操作者、操作者为 `Nonexistent` 且未入席、灰规 L/N 激活、本轮存在 `gray.L` 为操作者签发且对应席 `via=LegalLeave` 的合法离席记录、完成度 6/6。不同规则文本只要真实状态满足即可达成结局（`test/chapter.test.ts` 用另一条“每当钟响 operator 成为不存在者”规则验证）。其他 6/6（组合 A/D 及危险入席）只标“沙盒 6/6（非安全结局）”，不会跳过剧情或误判安全结局。
- **真实状态驱动的轻量相位**：`deriveChapterState` 同时输出 `presentation`（`phase`: 黑雾/云海/交叠、三色权重百分比、原因列表、保留异常对象 `evidenceHeld`）。未解决/无主杯/冲突/并列提高黑雾；跟随+倒影+证明+被登记为宾客提高云海；自指/跨类身份越界/操作者入席提高交叠；保留异常让对应杯席维持高亮旧相位；安全结局收束到云海。页面用 `body[data-phase]` 与 `.play-root.phase-*`、相位徽章/三色条、席位高亮做轻量 CSS 反馈，不涉及 Shader/建模。相位由当前生效快照计算，预演不改变它。
- **六席圆桌为操作中心**：试玩模式下六席环图在右侧主区域，显示每席入席者、杯主、履约/合法离席/未解决原因、冲突阻塞、保留异常高亮（`evidence-held`）和操作者入席危险高亮（`danger-seat`）；右侧继续保留注视输入、异常保留槽（保留/确认替换/清空）和完成度计分。左侧底部固定“五名守界员 · 断光面罩 · 五张空白工牌；第六张空白工牌递向桌外”的伏笔条，随阶段显示“浮现操作者名（登记中）”/“名字褪去，重新空白”。
- **按需因果与操作**：试玩模式默认收起预演/因果/时间线，按钮“展开因果与预演”按需打开原有 `#panel-preview`、`#panel-trace`、`#panel-timeline`；提供“撤销一步”（回溯到父快照）、“重新开始”（重置到 S0）、“继续实验”（安全结局后保留分支已达成记录并开放自由实验）。结局后继续开新轮/实验进入 `free` 阶段，标题“安全结局已达成 · 继续实验”，不再显示即将达成结局的误导警告；回溯到结局之前或重新开始会按分支/新引擎正确回退/归零，证据槽按文档跨回溯保留。
- **上轮 F7 处理**：第六席空席原因改为更直白的“无人入席，也还没有被允许离席”；手动离席 banner 增加空格；回溯时预演方式重置为敲钟运行；另外保留并纳入第三阶段验证的 F4 复制回改保护、F5 预演在途禁用预览标签、F6 来源触发实例可点击回链。

### 第三阶段可复现试玩步骤（普通玩家）

1. 启动服务打开 `http://127.0.0.1:4173/`（默认“试玩引导”）。新开局槽 1 已预填教程举杯句，点“敲钟运行”→ 5/6，第六席“无人入席，也还没有被允许离席”，进入“悬空的第六杯”。
2. 右侧“异常保留槽”选中 `cup.06 · 无主（悬空）`，点“保留异常”。
3. 槽 2 写“杯子 属于 最近于它的宾客”（持续、主体杯子、动作属于、目标最近宾客）→ 敲钟；第六杯并列但保留。
4. 槽 2 改“若杯子无主，杯子属于对应席位”；槽 3“杯子跟随对应席位的入席者”；槽 4“若对应席没有入席者，杯子跟随 operator.player（输入源）” → 敲钟。
5. 槽 2 改“若杯子对应席为空，该杯的倒影显示该杯的跟随目标”（主体倒影，条件：对应杯子席空，动作显示跟随目标）；清空槽 3/4 → 敲钟。
6. 槽 2 改“若杯子保留证据类型 = 无主，该杯属于其对应倒影的映照对象” → 敲钟；看主人变成操作者、云海与灰规 G 出现。
7. 清空槽 2（或保留）→ 敲钟开新轮：操作者被灰规 G 登记为宾客但未入席。
8. 槽 2 写“若操作者拥有宾客身份，操作者入席其拥有杯子对应的席位” → 敲钟一次入席（5/6，交叠），再敲一次危险 6/6（页面明确标“危险 6/6（沙盒完成，非安全结局）”）。
9. 勾选“实验解锁：不存在者”和“裁定开放：灰规 L/N”；槽 2 改“若已入席宾客是保留杯主人，该宾客成为不存在者” → 敲钟：首声六人举杯、资格否定暂计五，下一步灰规 L 离席并签发合法离席记录、N 确认，稳定安全 6/6。页面显示“安全结局 6/6”、云海与两条留下的灰色规则。
10. 点“继续实验”可自由改规则/开新轮；点“撤销一步”或“回溯到此”会按快照回退章节阶段；点“重新开始”回到 S0。任何草稿编辑只会触发“预演（未提交）”，不推进剧情；只有“敲钟运行 / 静默开轮 / 注视”等真实输入才写入快照。
11. 替代组合：重新开始后可用四槽拼组合 A（空椅成为宾客）或组合 D（杯子赴宴）等，达到 6/6 时页面只标“沙盒 6/6（非安全结局）”，剧情阶段不会被跳过。

### 第三阶段浏览器冒烟与截图（Orca 内置浏览器，1440px）

- **主线实走**：新开局 S0（黑雾 72%，槽 1 预填教程句）→ 敲钟 5/6（悬空第六杯，黑雾 58%）→ 保留 cup.06 异常 → 手工配最近规则（预演显示 tie 与 `proofTag:cup.06:tie`，故事仍停在“最近”，确认预演不推进剧情）→ 提交进入“席位与席主” → 手工配三条归属/跟随/输入源规则 → 提交进入“倒影的预演” → 手工配倒影显示规则（预演显示 `reflects:reflection.06->operator.player`）→ 提交进入“证认”（云海 49%）→ 手工配保留证据证明规则 → 提交进入“世界看见了你”（云海 53%，灰规只读面板出现）→ 清理槽 2 敲钟进入“危险的邀请” → 手工配操作者入席规则，第一次敲钟入席 5/6（交叠 42%），第二次危险 6/6（交叠 48%，警告“危险完成，非安全结局”）→ 勾选实验解锁与裁定灰规，手工配“已入席保留杯主人成为不存在者” → 敲钟后服务端 `goal=6/6`、操作者 `['Guest','Nonexistent','Operator']`、未入席、`legalLeaves=[{seat.06, operator.player, gray.L}]`、灰规 `G/L/N`，UI 进入“安全结局”（云海 74%）并留下两条灰色规则。
- **结局后继续实验**：点击“继续实验”后新开一轮 → 阶段 `free`（标题“安全结局已达成 · 继续实验”，徽章“本分支曾达成安全结局 / 当前 5/6 · 自由实验”）；点击“撤销一步”回到结局快照 → 再撤销到危险 6/6 → 阶段回到 `dangerSeated`、交叠 48%、无安全结局徽章，证明未来结局不会串回旧快照；点击“重新开始” → S0、0/6、黑雾 72%、证据槽空、时间线 1、教程句重新预填。
- **替代组合**：新开局用四槽手工拼组合 D（杯六成为宾客→入席→属于自己→自己举自己）：首响 5/6（黑雾 36%），再响 6/6（交叠 53%）只显示“沙盒 6/6（非安全结局）”并提示可回溯/重开走剧情线，阶段仍停在“悬空的第六杯”，未跳过剧情。
- **模式切换/控制台**：试玩引导 ↔ 高级编辑器切换后各面板挂载正确、无重复 DOM、原有 6 张第二阶段截图的旧功能可用；Orca 浏览器控制台全程无错误。

新增截图（`rule-engine/editor/screenshots/`，直接打开 PNG）：

- [`07-phase3-ending.png`](editor/screenshots/07-phase3-ending.png)：第三阶段安全结局（云海 74%，第六席合法离席、灰规 L 记录、两条灰规原文、空白工牌伏笔）。
- [`08-phase3-alternate-sandbox-overlap.png`](editor/screenshots/08-phase3-alternate-sandbox-overlap.png)：替代组合 D 的沙盒 6/6（交叠 53%，明确“非安全结局”）。
- [`09-phase3-prologue.png`](editor/screenshots/09-phase3-prologue.png)：新开局 S0“试玩引导”（黑雾 72%、六席圆桌、五名守界员空白工牌、教程预填）。

### 第三阶段未验证项与边界

- 浏览器冒烟为 Orca 内置浏览器 1440px 桌面视口手工驱动并记录（复杂嵌套下拉通过页面控件 `change` 事件完成，未直接调用调试 API），未加入 Playwright/Cypress 自动化；未验证移动端/触屏、Firefox/Safari/Edge、Windows 或低版本 Node。
- 当前约 10 分钟引导依赖玩家按词块提示手动组合；未做真实计时试玩与玩家理解度/留存指标测量，提示文案仍可能偏技术。
- 黑雾/云海/交叠为真实状态驱动的轻量 CSS 色块、相位条与高亮，不是正式 Shader/粒子/动画/音频，也不是连续插值 Phase；没有美术资产或 3D 场景。
- 章节状态保存在服务进程内存与时间线中，重启服务回到 S0；未做本地存档/读档、导出导入、跨设备。
- 支持替代规则组合，但只有已定义的安全结局事实谓词；若玩家使用未来新动作/新目标需要扩展章节事实判定；`自由实验` 的“结局已达成”记录按分支历史保留，回溯到结局之前快照不会继承。

## `d865e49` 复审 F1/F2/F3 修复

复审报告：仓库外只读审核（不纳入仓库）。新增 `test/f1-f2-regressions.test.ts`（修复前 4 项全失败，修复后全绿），当时（`d865e49` 阶段）全套 60 项通过（历史记录；当前 `c3ad7df` 为 92/92）。

- **F1 身份集合语义统一**：`PropertyCondition.value` 支持身份令牌数组；`compareValues` 对集合实际值（身份集合）的 `=`/`≠` 按**集合相等/不等**求值（与顺序、重复无关，旧草稿单字符串按单元素集合兼容，空数组表示空集合）；`contains`/`notContains` 保留为单身份“拥有/不拥有”检查。`validateCondition` 收口身份属性的运算符白名单与值类型（拥有/不拥有只接受单令牌；集合 =/≠ 只接受身份令牌或令牌数组；拒绝数值/布尔/未知身份/数组混入 contains）。编辑器将 identity 运算符明确标为“拥有（含）/不拥有（不含）/身份集合 =/身份集合 ≠”，集合运算显示多选身份令牌；句面/条件摘要同步为“拥有身份「…」/身份集合 = {…}”。预演与真实提交共用同一求值。覆盖多身份、集合顺序、单身份/空集合、撤销后动态身份、旧草稿字符串兼容、正反例及非法值校验。
- **F2 条件真值归属与不误称“无条件”**：`simulation.ts` 将已通过条件沿绑定链携带，完整绑定展开后再写入 `conditionChecks`，通过的条件与例外结果都带完整 `binding` 和所属 `fireId`；失败条件保留失败时的部分绑定；被例外排除/持续锁跳过的绑定也保留完整检查记录。UI fire 卡片优先按 `fireId`（回退完整绑定）关联条件真值；只有规则确实没有显式条件/例外时才显示“无条件”，有显式条件却缺记录时显示“条件真值未记录…未求值不能显示为无条件”。已验证 A.R3 的 6 个杯-席绑定每个 fire 都有“主体 对应 变量:seat ✓ 通过”，多条件+例外绑定互不串线。
- **F3 预演状态不再误标“结果一致”**：预演判定同时检查完成度/席位变化、草稿差异、`resultHash`、轮次、事件日志和 trace diff/字段差异；分数不变但轮次/事件/字段实际变化时徽章与摘要显示“预演：分数不变，世界有变化（未提交）… 字段差异 N 项”，只有真正无变化才显示“结果与当前一致”。
- **F4/F5/F6 顺手修复**：复制保护改为比较复制槽与源规则的语义键（改字段再改回原值仍会拦截 `COPY_REQUIRES_EDIT`）；预演在途时立即禁用“预演（未提交）”追踪标签；事件来源触发实例 `sourceFireIds` 改为可点击回链（按步骤定位），fireId 展示为 UI 一致的“步骤 N · 触发#k”（内部 ID 保留在 title 中）。
- **浏览器复验**：F1 在编辑器中切到“身份集合 =”后 `= {宾客}` 不触发（guest.01 实为两身份）、切“身份集合 ≠”触发 face、勾选“宾客+失踪守界员”后 `=` 触发；F2 组合 A 预演步骤 2 的 6 个 A.R3 fire 全部显示条件通过 chip 且无“无条件”，步骤 4 cup.06 同样显示条件；F3 基线提交后自动预演显示“分数不变，世界有变化（未提交）/字段差异 7 项”；F4 复制后改触发再改回仍被 `COPY_REQUIRES_EDIT` 拦截；F5 编辑瞬间“预演（未提交）”标签立即 disabled；F6 点击 E8 的来源触发实例后跳到步骤 2；控制台无错误。
- **F7（第三阶段已处理）**：第六席空席原因改为更直白文案、手动离席 banner 空格、回溯后预演方式重置为敲钟运行；仍保留的编辑器增强（复制到指定空槽、独立受影响数量等）见第三阶段未验证项。

### 核心实现要点

- **可组合规则**：规则是声明式 AST（主体筛选 + 事件触发器 + ≤2 个“且”条件 + ≤1 例外 + 8 类动作），主体、条件和动作目标通过表达式求值（`self`、`bindVar`、`corresponding`、`seatOf`、`occupantOf`、`ownedBy`、`followTarget`、`reflectTarget`、`nearestGuestsExpr` 等）。
- **确定性事件队列**：FIFO；同批事件按“钟响 → 举杯成功 → 全员举杯 → 离席”，再按来源规则 ID、主体 ID、目标 ID 排序；外部输入逐个执行到稳定；消费 `BellRung` 时递增 `RoundRingCount` / `TotalRingCount`。规则求值顺序按稳定规则 ID，不依赖槽位/展示顺序。
- **步骤状态机**：回合开始步只匹配开始事件规则；其余事件步匹配对应事件规则 + 持续规则；空队列才做复查步。每步用同一份只读视图匹配全部规则，再原子合并提案。
- **冲突**：单值属性（主人/跟随/朝向/映照/名字）同轮多值、身份同项增删、争抢同席/一人抢两席按互斥处理，旧值为稳定锚点并记录 `ConflictRecord` 与 `MutualExclusion`；灰色提案优先并记录被拒来源（`GrayOverride`）；换规则后按来源重查。失去宾客身份但仍有占座边生成 `ResidualSeat` 冲突并可恢复身份/回溯修复。
- **循环保护**：规范化状态（对象、关系、触发锁、冲突、异常、计数、队列、复查标记）+ 已见集合检测精确重复；单次输入硬上限 64 步、每条规则每步 32 绑定、队列 128 项；任何超限回滚整个输入，返回 `推演无法收束` 技术性诊断，不写快照、不写异常槽。另附静态 SCC 预览。
- **持久规则触发锁**：按“完整绑定（含解析后的目标）”在条件由假变真时执行一次，初装为空；跨轮保留同 ID 同内容规则的锁，重装/改内容重置；回溯随快照恢复。
- **席位置与计分**：六席各自最多计一次。履约要求当前存在且非不存在者、具有宾客身份且资格无未决冲突、唯一入席、拥有该席对应杯、本轮有该人于该席举起该杯的成功记录；合法离席只认本轮灰色规则签发且席空；离席/换主/失去身份立即清掉相关记录。重复举杯只追加记录/事件，不重复计席。
- **异常保留**：`EvidenceSlot` 保存来源快照、对象、冲突类型、可见现象、版本；保留不改世界、不执行规则；替换需确认；清空不影响历史；历史重放/回放使用快照里记录的 `EvidenceAtInput`，分叉使用当前槽；来源缺失或版本不兼容判假。证明读取还要求同一保留杯沿本分支有 `tie`/`follow`/`reflection` 三项日志。
- **快照与回溯/回放**：快照含文档列出的 ParentId、Round、World（对象/关系/统计/冲突/异常/证明日志/冻结位置）、ActivePlayerRules、ActiveGrayRules、EventLog、ResultHash、GoalState、Version、Seed、Focus、TriggerLocks、Counters、EvidenceAtInput、Unlocks；可回溯任意提交点，从有子节点的快照继续运行会创建新分支（`branch:<分叉根快照ID>`）；`replayTransition` / `replayTo` 按原输入序列与当时证据重放并逐快照比对 ResultHash。
- **因果追踪**：每个快照保存该次运行的 `StepTrace[]`（每步弹出事件/复查、规则触发/跳过/例外/已锁原因、目标并列异常、冲突触碰、派发事件、字段差异、步骤结束完成度、锁增删）与 `EventLog`。

## T01–T19 测试映射

全部位于 `test/t01-t19-specs.test.ts`，测试名前缀即编号：

| ID | 测试名（概览） | 关键断言 |
| --- | --- | --- |
| T01 | 初态完成度 | S0 0/6；基线首响 5/6；seat.01–05 履约；seat.06 `EmptySeatNoLegalLeave`、无主 |
| T02 | 稳定重放 | 最终裁定转移 `simulateFrom` 100 次 ResultHash 全一致；`replayTo` 10 个快照全匹配 |
| T03 | 四槽上限 | 第 5 条 -> `SLOT_LIMIT`；时间线/旧状态不变；4 条合法 |
| T04 | 异常槽非规则 | 保留证据后快照世界/哈希/目标不变；替换需确认；清空不改历史 |
| T05 | 并列最近 | cup.06 最近集合 `[guest.01, guest.05]`，不偷选，`TargetAmbiguous`，主人仍无 |
| T06 | 身份撤销 | 残留占座 `residual:guest.01@seat.01`，4/6，清举杯记录，恢复身份后仍需重新举杯 |
| T07 | 同轮互斥 | 两规则争 cup.06 主人：旧值 null 锚点、双来源冲突、`MutualExclusion`；删一条后修复 |
| T08 | 有界循环 | 3 次钟响、15 次举杯事件、3 次全员举杯；R2 第 3 次例外；五宾客获 `Autonomous` |
| T09 | 无界循环 | 去掉例外：`StepLimitExceeded`（64 步），回滚到 `snap.0000`，无快照/异常/举杯记录 |
| T10 | 自指 | D 首响 5/6：`cross.identity` + `self.owner`；再响 6/6：`self.raise`，无冲突 |
| T11 | 灰色规则冲突 | 灰优先取值，`GrayOverride` 双来源，玩家规则仍在槽，无未决冲突 |
| T12 | 回溯分叉 | 从第 2 轮回溯换规则生成新 branchId；旧叶仍可 `replayTo` 且哈希不变 |
| T13 | 目标保护 | 设 `Banquet -> 6/6` 校验 `TARGET_PROTECTED`，提交被拒，状态不变 |
| T14 | 词表一致 | 8/8/6/6/8 词表计数；全部示例规则通过校验；§5.3 非法示例全拒；文档含所有词条 |
| T15 | 空椅 | A 首响 5/6、再响 6/6；回溯 5/6 且 seat.06 仍自坐；再响哈希与旧结果一致 |
| T16 | 注视 | 看已占席不入席；看空席身份→入席→杯归，次响 6/6；旧注视边清除 |
| T17 | 自主（修订） | 同一 C 首轮快照静默：全规则 20 举杯/3 响/5/6；删 R2 5/0/5/6 + 1 全员举杯；删 R4 0/0 |
| T18 | 裁定 | 危险快照手动离开 5/6 无离席记录；按 L 得 6/6 且 `gray.L` 记录；首声 6 杯暂计 5；两端均可编辑 |
| T19 | 证据 | 清槽后证明不命中：cup.06 主人仍 seat.06，无 proofLedger/G；清槽后历史重放仍匹配 |

## 额外测试映射（`test/combinations-final-lie.test.ts`、`test/engine-limits.test.ts`）

- 组合 A：空椅->成为宾客->自坐->杯归->再响 6/6（含自指/跨类身份提示）。
- 组合 B：注视入席、杯六归操作者、次响危险 6/6；回溯到注视前撤销登记。
- 组合 C：三次钟声/举杯循环与自主身份。
- 组合 D：杯子宾客、自席、自属于自己、自己举起自己，自指提示且 6/6 收敛。
- 7.6 最终谎言七轮：逐轮断言最近并列、席主结构归属/跟随/输入源、倒影映照、证明三项日志+`proofLedger`+G 启用、登记未入席、危险首声 5/6、再响危险 6/6、裁定首声 6 人暂计 5→L 签发离席→N 确认安全 6/6、操作者 `Guest+Nonexistent+Operator` 仍可编辑。
- 默认 32 绑定上限回滚（合成 46 只杯子的世界）；默认 128 队列上限回滚（四条“钟响→响钟”规则在 64 步前被队列上限拦下）。
- 规则槽/展示顺序置换后结果哈希一致；含焦点输入的多步序列 `replayTo` 全快照匹配。
- 同批事件排序：`BellRung` 按来源规则 ID；`RaiseSucceeded` 先于 `AllSeatedRaised`。
- 静态 SCC 预览：C 识别 R1↔R2 且 R2 为例外出口；去掉例外后无声明出口。
- 多次举杯去重：6/6 后连续再响两轮仍 6/6、仅六条记录；条件词表 Count/Streak 可求值。

## 路径逐步证据摘要（运行 `node src/cli.ts demo` 可复核）

| 路径 | 目标 | 关键稳定事实 |
| --- | --- | --- |
| 7.1 基线首响 | 5/6 | 5 条举杯记录；seat.06 空、cup.06 无主 |
| A 首响 / 再响 | 5/6 -> 6/6 | seat.06 获 Guest、自坐、cup.06 归 seat.06；再响 seat.06 举 cup.06 |
| B 首响 / 看已占席 / 看空席 / 次响 | 5 -> 5 -> 5 -> 6/6 | 已占席拒绝；空席后 operator 获 Guest、入 seat.06、cup.06 归 operator；次响 6 人 |
| C 首轮 | 5/6 | 3 次钟响、15 次举杯事件、五宾客获 Autonomous；R2 第三次例外 |
| C 全规则静默 | 5/6 | R4 首批 + R1 三批 = 20 次举杯动作、3 响、4 次全员举杯 |
| C 删 R2 静默 | 5/6 | 5 次举杯、0 响、1 次全员举杯 |
| C 删 R4 静默 | 0/6 | 0 次举杯、0 响（新轮清空记录） |
| C 去例外 | 回滚 | `StepLimitExceeded` 64 步，当前仍 snap.0000，0/6 |
| D 首响 / 再响 | 5/6 -> 6/6 | cup.06 成为 Guest、入 seat.06、属于自己；再响自己举自己，自指提示 |
| 7.6 最近 | 5/6 | cup.06 最近并列 `[guest.01, guest.05]`，不写主人，记 tie |
| 7.6 席主 | 5/6 | cup.06 归 seat.06、跟随 operator.player；记 follow |
| 7.6 倒影 | 5/6 | reflection.06 映照 operator.player；记 reflection |
| 7.6 证明 | 5/6 | cup.06 主人 operator.player；proofLedger=operator；启用 gray.G |
| 7.6 登记 | 5/6 | G 在回合开始让 operator 成为 Guest，仍未入席 |
| 7.6 危险首声 | 5/6 | 首声五人举杯；同步入席 seat.06，尚无本轮举杯记录 |
| 7.6 危险再响 | 6/6 | 六人举杯，seat.06 履约 |
| 7.6 裁定 | 6/6 | 首声六人暂计 5；L 离席签发 `seat.06 <- operator.player / gray.L`；N 确认；seat.06 合法离席，operator 为 `Guest+Nonexistent+Operator` 且未入席 |

## 未覆盖项与已知边界

1. **不做正式美术/Unity 工程**：仓库提供本地浏览器纯逻辑编辑器与第四阶段浏览器 three.js 3D 视图，但不含 Unity 工程、Unity 场景、Timeline、Shader、音频或正式美术；没有部署、账号或多用户协作。
2. **非自然语言解析器**：规则由结构化词块（AST）构造；未实现自由中文文本解析，也没有把全部文档中文句式自动抽取为规则。
3. **编辑器剩余项**：拖拽排序/重排槽位、复制到指定空槽、独立“受影响对象数量”查询、缩放/移动端完整适配、规则命名/导出导入、跨服务重启持久化未做；复制仅放入第一个空槽并强制至少改一个字段；预演面板展示真实 diff 但未单独做“替换某词条预计影响 N 个对象”的专用计数。浏览器冒烟由 Orca 内置浏览器手工驱动记录，未加入独立 Playwright/Cypress 自动化套件，未做 Chrome/Edge/Safari/Firefox 全矩阵回归。
4. **表现层标签只到逻辑字段**：`PhaseTarget`/`AnomalyLevel`/黑雾/云海权重、双相视觉、延迟倒影的视觉节拍、工牌接取叠印的视觉提示属于表现层，未实现或仅在 UI 中做文字/状态提示；引擎逻辑中的受控 `Display` 文字令牌（`Badge.name`，仅 `Blank`/`OperatorName`）已由 TS 与 C# 回归覆盖，按文档不写任意文本；逻辑保留 `anomalies`、`proofTags`、`focus` 等可映射数据。`输入源` 直接引用 `operator.player`，未另建匿名代理对象。
5. **灰色规则的故事解锁编排**：G 在证明成立后自动启用，L/N 通过裁定轮显式 `activateGray` 启用（测试/场景层），没有章节状态机或 UI 预览。
6. **静态循环预览是近似**：`analysis.ts` 只做事件类型级 SCC 与“是否带例外”提示，不证明例外可达；运行时以状态哈希精确重复与三级硬上限为准。
7. **条件覆盖**：T01–T19 实际用到的条件种类为 Event/Existence/Property/Relation；`Count`、`Streak` 已实现并有基础测试，但首关示例未使用，复杂“遇同类不匹配归零”的连续语义未做大规模验证。
8. **异常保留槽边界**：只支持单个证据槽与 `Ownerless` 类型；版本不兼容/来源缺失在读取时判假（保留入口拒绝悬空来源）；证据替换确认已实现，但证据读取对其他章节类型的扩展未做。
9. **未验证平台与实现边界**：TS 仅在 macOS + Node v26.13.0 实测；独立 C# 仅在 macOS arm64 + 便携 .NET SDK 10.0.405（.NET 10 控制台）实测；未在 Windows、Linux、低版本 Node、Unity EditMode/PlayMode、IL2CPP/AOT 或移动端验证，也未验证 Unity JSON 库/坐标手性。C# 控制台已实现规则核心并复跑同一夹具的 6 案例/27 操作，但不等同于 Unity 运行或全平台等价。
10. **审核/阶段遗留（非阻塞）**：`Display Seat` 已同步到第四份文档 §3.2/§3.6：第一关不支持，校验与运行时一致明确拒绝，待后续章节定义席位公开标记；因果追踪已补真实事件 ID、fireId→producedEventIds 显式边、逐条件/例外真值与 fire 成功/被拒原因，但仍未实现黑雾/云海相位权重与专门因果图布局（当前为步骤列表+详情）；章节专属证明链/灰规自动启用仍留在核心，后续多章扩展可抽成数据/插件；静态 SCC 仍只是类型级近似。
