# 跨引擎可重放测试夹具与 C# 移植规格（第一关《第六席》，v1 冻结）

本目录把真实 TypeScript 规则引擎的可重放测试固化成**版本化、可读、可字段级比对**的 JSON 夹具，供独立 C# 实现与后续 Unity 适配逐轮对齐。夹具只描述测试输入与真实引擎的逐轮投影，不新增玩法、不改美术，也不引入运行时依赖。当前实测代码版本为 `c3ad7df`（本地提交，未推送）；冻结基准仍是本目录的 v1 夹具与 `../editor/public/runtime/nodes.json`，未修改。

## 1. 交付物与命令

```sh
cd rule-engine   # 从仓库根目录

# 显式生成夹具（唯一会写预期文件的命令；可指定任意 --out 路径）
npm run replay:generate
# 等价于 node replay/generate.ts --out test/fixtures/cross-engine/v1/replay-suite.json

# 独立重放校验（只读 JSON，从 initialWorld + 内嵌规则/操作从零重建引擎；不导入生成器/案例定义）
npm run replay:verify
# 等价于 node replay/verify.ts --file test/fixtures/cross-engine/v1/replay-suite.json

# 只跑跨引擎相关测试
npm run replay:test

# 全量测试（正常测试只读预期，绝不自动覆盖夹具）
npm test
```

| 文件 | 作用 |
| --- | --- |
| `replay/schema.ts` | 夹具 v1 数据形状与常量（`schema=mixiang.cross-engine.replay-suite`，`schemaVersion=1`） |
| `replay/spec.ts` | **独立版本化验收规格 v1**：写死必测案例 ID/顺序/步数/操作签名/预期快照与分支、容差可信上限、poseConstants、limits、eventPriority、vocabulary、灰规基线；不读取被测夹具 JSON |
| `replay/cases.ts` | 复用 `src/scenarios.ts` 的现有规则构造器，列出 6 个案例的操作序列与覆盖标签 |
| `replay/projection.ts` | 只读观察器：把真实引擎快照/事件/章节/杯位姿投影成 `ExpectedState`，不含预期常量 |
| `replay/generate.ts` | 显式生成器；无 `--out` 时拒绝执行；不写时间戳/本机路径 |
| `replay/compare.ts` | 字段级深度比对器，输出 JSON 路径差异；仅杯位姿分量应用浮点容差 |
| `replay/verify.ts` | 独立重放校验器/CLI；先按 `spec.ts` 核对关键配置与必测案例结构，再逐步从 JSON 操作重建并字段级比对（另含 `initialWorld` 全树自洽比较 292 项）；差异时退出码 1 并打印路径、expected、actual |
| `test/cross-engine-replay.test.ts` | 覆盖结构、重放、重复生成一致、篡改定位、容差边界、独立规格结构（空集/删案/截断/重复替换/步序操作标识）、逐项配置篡改、只读/版本拒绝的 9 项正常测试 |
| `test/fixtures/cross-engine/v1/replay-suite.json` | 已提交冻结夹具（可读缩进 JSON，1,407,314 字节，`sha256=63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`） |

> **当前实测状态（代码版本 `c3ad7df`）**：TS `npm test` **92/92**、`npm run replay:verify` **24,774 项 / 0 差异**；独立 C# 程序见 [`../csharp/README.md`](../csharp/README.md)，在同一冻结夹具上 **37/37** 且 `verify` **24,774 项 / 0 差异**（.NET 10 控制台，便携 .NET SDK 10.0.405，macOS arm64）。`initialWorld` 292 项 + `initialState` 291 项 + config 102 + structure 39 + 27 步行为 24050 = 24774。`nodes.json` SHA-256 为 `93b4fb1a3a11927b75728036de3913586028b0b169e023cd140b09c81a76e26a`；Unity 尚未实跑，不宣称全平台等价。

### 为什么正常测试不会覆盖预期

- `generate.ts` 只在 `npm run replay:generate` 或显式 `--out <path>` 时执行；测试只在系统临时目录生成到 `a.json`/`b.json`，与已提交夹具做**字节比对**，从不指向已提交路径。
- `verify.ts` 只调用 `readFileSync`，不写任何文件；测试在调用前后断言夹具 SHA-256 与 mtime 不变，并用 `chmod 444` 只读副本验证可跑通。
- 篡改测试在内存/临时副本改坏 `goal.completion`、`cupPoses.cup.06.basePosition[1]`、`events.dispatched[0].type` 与删除 `ruleState.focusId`，校验器报出精确路径（如 `$.cases[0].steps[0].expect.cupPoses.cup.06.basePosition[1]`）且 CLI 退出码为 1；原夹具不变。
- 独立规格结构校验（`replay/spec.ts`）：`cases=[]`、删整案 `combo-a-6of6`、删 `combo-a-6of6` 或 `danger-and-safe-ending` 末步、删整案 `combo-c-silent-controls`、案例重复/重复替换、改回溯目标等操作标识、改步号或预期快照/分支，全部失败并定位到 `$.cases...`；不允许空集、遗漏、重复替换或截断。
- 独立规格配置校验：容差必须是有限数且 `0 <= 值 <= 独立可信上限`（杯位置/四元数各 `1e-6`），超限/负数/NaN/Infinity/字符串/缺失/多余字段均失败；`poseConstants`、`engineConfig.eventPriority/vocabulary/limits/version/seed/grayRules` 逐项与独立规格比对，任一改动均失败；实测把容差放宽到 `0.01` 并把位姿改 `+0.005` 同时报出容差配置路径与位姿字段路径。

## 2. 夹具结构与覆盖

顶层字段：`schema`、`schemaVersion`、`title`、`generator`、`engineConfig`（version/seed/limits/灰规 G/L/N 完整 AST/词表/事件优先级）、`tolerances`、`poseConstants`、`initialWorld`（完整 S0 世界，可重建）、`initialState`（S0 字段级预期）、`cases`。

每个案例 `cases[]` 含 `id/title/description/covers/steps[]`；每个操作 `steps[]` 显式带：

- `operation`：`ring` / `silentOpen` 必带**满 4 槽的完整规则 JSON**（`null` 显式占位）、`activateGray`、`grantUnlocks`；也支持 `focus`、`manualLeave`、`retainEvidence`、`clearEvidence`、`backtrack`（按快照 ID）。回溯操作的目标快照 ID 固定可重放。
- `expect`（字段级预期）：
  - 身份与索引：`snapshotId/parentId/branchId/round/seed/version/resultHash`；
  - 计分与席位：`goal`（completion、resolvedSeats、六席完整 `seatStatus` 的 resolved/via/reason/blockedBy/guestId/cupId）、`seats.seatedAt`、`seats.occupants`；
  - 计数：`counts.popped`（按 trace 消费的事件数，含玩家输入钟响）、`counts.dispatched`（按 eventLog 派发的事件数）、`traceSteps`、`eventLogEntries`、`raiseRecords`、`legalLeaves`、`anomalies`、`conflicts`、钟 `roundRingCount/totalRingCount`；`worldStats` 另含完整 raiseRecords/legalLeaves/eventCounts/streaks/cumulative；
  - 关系与身份：`relations`（belongs/seatedAt/follows/facing/observes/reflects/corresponds）、`identities`（所有非空身份对象）、`raised`（六杯）、`proof.tags/ledger`、`ruleState`（四槽规则 ID 含 null 占位、`activeGrayRules/triggerLocks/unlocks/focusId`）；
  - 事件顺序：`events.dispatched` 为完整 `EventInstance`（serial/type/sourceRuleId/sourceKind/subjectId/targetId/guestId/seatId/cupId/legal/signerRuleId/members/sourceFireIds）按派发创建顺序；`events.popped` 为按消费顺序的 `{step,serial,type,sourceRuleId}`；`events.trace` 为每步事件、计分、fire 结果/被拒原因、miss 原因摘要；
  - 异常与冲突：`anomalies`、`conflicts` 完整记录；
  - 杯位姿：`cupPoses.cup.01–06` 每杯含 `raised/anomaly/hoverWeight/owner/seatId/occupant/phaseLabel/basePosition[3]/baseQuaternion[4]`；
  - 章节与结局：`chapter`（stageId/stageIndex/steps/milestones/evidenceCupId/proofOwnerId/sandboxComplete/storyEnding/endingAchieved/dangerousCompletion/warnings/endingText/presentation）与 `evidence` 保留槽。

覆盖矩阵（6 案例 / 27 操作 + 初态 1 项）：

| 要求 | 夹具位置 | 关键预期 |
| --- | --- | --- |
| 初态 | `initialState` + `initialWorld` | `snap.0000`、0/6、round 0、`cup.06` 落碟 y=1.605 单位四元数、stage `prologue`、S0 ResultHash `c3477da0…` |
| 敲钟 5/6 | `bell-5of6` 1 步 | 5/6、5 次 RaiseSucceeded + 1 次 AllSeatedRaised、1 次 BellRung（system.ringInput）、seat.06 `EmptySeatNoLegalLeave`、cup.06 无主悬空（基准位姿仍 1.605 + 单位四元数） |
| 组合 A 两响 6/6 | `combo-a-6of6` 2 步 | 5/6 → 6/6、`seat.06` 自坐、`cup.06` 归 `seat.06`、第二响 cup.06 举起 y=1.99 且恢复模型倾斜四元数、保留 `cross.identity:seat.06:Guest` 与 `self.seat:seat.06` 非阻塞异常 |
| 组合 C 三响 | `combo-c-three-rings` 1 步 | 消费 3 次 BellRung（1 输入 + R2 派发 2）、15 次举杯、3 次全员举杯、钟 `roundRingCount=3`、五宾客含 Autonomous、仍 5/6 |
| C 静默对照 | `combo-c-silent-controls` 7 步 | 从同一 `snap.0001` 回溯三次静默开轮：全规则 20 举杯/3 消钟响/4 全员举杯 5/6；删 R2 5 举杯/0 响/1 全员举杯 5/6；删 R4 0 举杯/0 响/0 全员举杯 0/6；分支 `branch:snap.0003`/`branch:snap.0004` |
| 回溯恢复 | `backtrack-recovery` 6 步 | A 首响 5/6 → 保留 cup.06 证据 → 再响 6/6（main）→ 回溯 snap.0001 恢复 5/6 且证据槽仍保留 → 再响生成 `branch:snap.0003` 6/6（同 ResultHash）→ 回溯旧分支 snap.0002 仍为 main 6/6 |
| 危险与安全结局 | `danger-and-safe-ending` 10 步 | 最近并列异常（guest.01/guest.05）→ 席主 → 倒影 → 证明（杯归 operator.player、`proofLedger`、灰规 G 激活）→ 登记（操作者 Guest 未入席）→ 危险首响入席 5/6 → 危险再响 6/6（`dangerousCompletion=true`、`storyEnding=false`、cup.06 举 y=1.99）→ 裁定 6/6 安全结局（operator 身份 `Guest,Nonexistent,Operator`、未入席、`gray.L` 签发合法离席、灰规 G/L/N 激活、`endingAchieved=true`/`storyEnding=true`、raiseRecords=5） |

## 3. C# 移植规格（中文简述；已由独立 C# 实现对照，Unity 尚未实跑）

> 以下 3.1–3.3 是 v1 规格与实现对照说明；实际可编译运行的独立 C# 实现位于 `rule-engine/csharp/`（见 [`csharp/README.md`](../csharp/README.md)），已在 macOS arm64 用便携 .NET SDK 10.0.405 控制台实测 **37/37**、同一夹具 **6 案例 / 27 操作 / 24774 项 0 差异**，不调用 Node/TS。3.4 仍是面向未来 Unity 适配的最小验证步骤，不代表 Unity 已运行。

### 3.1 数据映射

| 夹具/引擎概念 | 建议 C# 类型 | 注意点 |
| --- | --- | --- |
| `schema=...`/`schemaVersion` | `string` + `int` | 先校验 `schemaVersion == 1`，不兼容版本直接失败，不做静默字段迁移 |
| `WorldState` | `sealed class WorldState { Dictionary<string, WorldObject> Objects; Relations Relations; RoundStats RoundStats; List<AnomalyRecord> Anomalies; List<ConflictRecord> Conflicts; Dictionary<string, ProofTags> ProofTags; List<string> ProofLedger; Dictionary<string,string?> FrozenSeatPositions; List<string> RingOrder; string? FocusId; }` | 字典统一 `StringComparer.Ordinal`；序列化后按 ordinal 排序键，不依赖 `Dictionary` 枚举顺序；数组顺序有语义（`ringOrder`、`identities`、`raiseRecords`、`corresponds` 值） |
| `RuleDef` / `EntityExpr` / `Condition` / `ActionDef` | 判别联合（`kind` 字段）：`abstract class` + `[JsonDerivedType]`（System.Text.Json）或 Newtonsoft `TypeNameHandling` 之外的自定义 `JsonConverter` 按 `kind` 分发；`Condition.Value` 用 `object?`/自定义 `ConditionValue` 保留 string/number/bool/string[] 四态 | 夹具中 `rules` 是完整 AST（含 `null` 占位槽、`exception` 可空、`trigger` 可空）；`CompareOp`/`ActionKind`/`PropertyName`/`RelationshipKind`/`EventKind`/`IdentityToken`/`TextToken` 用 `enum` + 字符串枚举转换（含中文运算符 `≠ > ≥ < ≤ contains/notContains`，解析时按 UTF-8 原字符映射）；不要用 Unity `JsonUtility`（不支持字典、多态、null 槽与顶层数组） |
| `Snapshot` / `InputRecord` / `EventInstance` / `StepTrace` | C# 对应 DTO；`EventInstance` 需保留全部可选字段（`serial/type/sourceRuleId/sourceKind/subjectId/targetId/guestId/seatId/cupId/legal/signerRuleId/members/sourceFireIds`） | 事件 `serial` 是跨步全局序号；`sourceKind` 区分 `input/rule/system`；`events.popped` 与 `events.dispatched` 分别对应消费顺序与创建/派发顺序 |
| `SeatStatus` / `GoalState` | `SeatStatus { resolved, via ("Fulfillment"\|"LegalLeave"\|null), reason, blockedBy, guestId, cupId }`；`GoalState { completion, resolvedSeats, seatStatus }` | `via` 可为 `null`；`blockedBy` 有序字符串列表精确比对 |
| `AnomalyRecord` / `ConflictRecord` | `record` 或类，`Details` 用 `Dictionary<string, JsonElement>`/`JObject` | 夹具按规范化键排序；`details.candidates` 等数组顺序有语义 |
| 章节 `chapter` | `ChapterState` DTO（`stageId` 字符串枚举、`milestones` 18 个 bool、`presentation` 权重/相位/保留证据） | 剧情/提示中文长文本不进入夹具，只固化逻辑状态与展示相位；C# 侧 UI 文案可独立 |
| 杯位姿 `cupPoses` | `CupPose { bool raised; bool anomaly; double hoverWeight; string? owner/seatId/occupant; string phaseLabel; double[3] basePosition; double[4] baseQuaternion; }` | 位姿基准来自 `editor/public/runtime/nodes.json` 的 `rest`（不是 `position`）；`cup.06` 未举起时四元数强制 `[0,0,0,1]`，举起 y+0.385；其他杯保持各自 `rotationXYZW` |
| 夹具加载 | 外部测试用 `System.Text.Json`（`JsonSerializerOptions` 开启 `PropertyNameCaseInsensitive=false`、`ReadCommentHandling=Disallow`、数字按 `double`/`long` 精确读）；Unity 内可用 `TextAsset` + Newtonsoft.Json（如项目已有） | 夹具文件按字节作为只读测试资产；不要用编辑器脚本重新生成覆盖，生成只在 Node 侧显式执行 |

### 3.2 确定性约束

1. **规范化与结果哈希**：`ResultHash = SHA-256(UTF-8(stableStringify(payload)))`，`stableStringify` 递归按 key 字典序排序、数组保持原顺序、忽略 `undefined`；C# 需实现与 JS `JSON.stringify` 一致的规范 JSON（无空格、整数无小数点；当前哈希载荷只含整数/布尔/字符串，不依赖浮点格式），用 `SHA256.HashData(Encoding.UTF8.GetBytes(...))` 输出小写十六进制。
   - **JS JSON 非 ASCII 转义差别（易错）**：JS `JSON.stringify` 只转义 `"`、`\` 和 U+0000–U+001F 控制字符（`\b\f\n\r\t` 或 `\u00XX`），**不会把中文、`≥/≠/≤` 等非 ASCII 字符转成 `\uXXXX`**，而是直接以字面 UTF-8 字符输出；也不转义 `/`。规则 `label`（中文）参与 `activePlayerRules` 哈希，因此不能直接使用默认转义的序列化器：`System.Text.Json` 默认会把非 ASCII 和 HTML 敏感字符转成 `\uXXXX`，必须配置 `Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping`（并验证 `<>&'` 等字符仍与 JS 一致）；Newtonsoft.Json 使用 `StringEscapeHandling.Default`（不要设 `EscapeNonAscii`）并关闭 HTML 转义。验收要求对含中文的规则/世界载荷做**字节级比对**再算哈希，而不是只比反序列化后的字符串。
   - **localeCompare 与 Ordinal 差别（易错）**：TS 源码中两类排序并存，不能一概用 `Ordinal` 代替：
     - 默认 `Array.prototype.sort()`（无比较器）按 UTF-16 码元序，对应 C# `StringComparer.Ordinal`（当前 v1 的对象 ID、`identities`、`ringOrder` 等全为 ASCII，适用）。
     - 显式 `localeCompare`（`canonical.ts` 的 `raiseRecords/legalLeaves/anomalies/conflicts` 排序，`simulation.ts` 按 `rule.id.localeCompare` 排序，`engine`/测试中同类调用）依赖宿主 ICU locale，**不是**码元序；如 `['a','A','a_b','a-b','a.b']` 在 Node en-US 的 `localeCompare` 顺序与 Ordinal 不同。C# `string.Compare`/`StringComparer.Ordinal` 都不能保证复现 JS `localeCompare`，`CultureInfo` 排序也不等价。对当前 v1 夹具，已核对所有规则 ID、对象 ID、异常/冲突 key 在 Node v26.13.0/en-US 下 `localeCompare` 与 Ordinal 排序结果一致，所以 v1 C# 移植可先按 Ordinal 并通过夹具逐字段验证；但新增含大小写/标点变化或非 ASCII 的 ID 时可能分歧，必须显式仿真 JS `localeCompare`（固定 ICU/排序规则）或升级规格版本并重新冻结基准，不能假设 Ordinal 恒等。
2. **规则槽顺序不影响哈希**：`activePlayerRules` 哈希前过滤 null 并按 `id` 排序；`activeGrayRules`、`triggerLocks`、`unlocks`、`proofLedger` 排序去重后参与哈希。`seed=20261229`、`version=1` 固定；`limits` 固定 `maxSteps=64 / maxBindingsPerRule=32 / maxQueue=128`。
3. **队列与事件批**：同一批事件按优先级排序（`RoundStarted=0, ObserveStarted=0, BellRung=1, RaiseSucceeded=2, AllSeatedRaised=3, Leave=4`），同优先级保持创建顺序；事件 `serial` 单调递增；处理集合枚举前排序（对象 ID、席位环序、绑定集合）；规则按 `id` 排序后执行（当前 v1 ID 集合上与 Ordinal 一致，但规则排序源码使用 `localeCompare`，见上条）。
4. **无隐式环境依赖**：禁止 `DateTime.Now`、随机数、未固定 locale 的大小写/排序/格式化、`HashSet`/`Dictionary` 迭代顺序参与结果；数值计数为非负 32 位整数，溢出触发 `CounterOverflow` 并回滚整个输入；模拟在单次输入内失败时不得提交部分状态（时间线/证据/当前快照不变）。
5. **快照与回溯**：`snapshotSeq` 每次成功提交递增生成 `snap.0001…`；从已有子节点的快照继续提交生成 `branch:<新快照ID>`，否则继承父分支；回溯只改当前快照指针并恢复该快照世界/规则/锁定/当前轮统计；异常保留槽是引擎级跨回溯状态（`retainEvidence` 不产生快照，`evidence` 字段每步都比对）。
6. **逐轮重放**：每个案例必须新建干净引擎，用夹具 `engineConfig` + `initialWorld` 重建 S0，按 `steps[].operation` 顺序调用提交/证据/回溯 API；不得用预计算结果或上一步缓存跳过模拟。

### 3.3 浮点容差

- 夹具声明的唯一容差在 `tolerances`：`cupPoses.*.basePosition[0..2]` 与 `baseQuaternion[0..3]` 分量使用**绝对容差 `1e-6`**（用于跨 C#/Unity 序列化与浮点运算的末位差异）。该上限由 `replay/spec.ts` 的独立可信规格 `TRUSTED_TOLERANCE_MAX` 固定（位置/四元数各 `<= 1e-6`）；校验器要求夹具容差为有限非负数且不超过上限，实际比对使用 `min(夹具容差, 可信上限)`，因此把夹具容差改成 `0.01` 既会报配置失败，也不能让 `+0.005` 的位姿差异通过。边界语义为 `|expected - actual| <= tolerance` 通过、`>` 失败。
- 其余全部字段精确比对：字符串、布尔、null、事件顺序、数组长度/顺序、身份集合、席位、计数、`resultHash`、章节枚举与布尔、`anomaly/conflict` 字段均无容差；`basePosition` 之外的世界状态数字也不容差。
- 四元数按夹具 X,Y,Z,W 分量直接比较，不在夹具比对中做符号翻转或归一化；`cup.06` 落碟基准明确为 `[0,0,0,1]`，举起时恢复 `nodes.json` 的 `rotationXYZW`。Unity `Quaternion` 若做坐标手性或符号规范化，应只发生在表现层，不得回写逻辑预期；如未来动画层比较 `q` 与 `-q`，需单独测试并在该层声明，不改变本夹具规则（`baseQuaternion` 分量容差）。
- 当前夹具中浮点仅出现在杯位姿/位姿常量；生成器不做数值四舍五入，JSON 以 JS double 的最短往返十进制保存。

### 3.4 首个 Unity 验证步骤（未来 Unity 适配建议；C# .NET 控制台已完成对应全套验证）

1. **只读加载 + S0 对齐**（Unity 待做；C# 控制台已覆盖同类 S0/`initialState`/哈希核对）：把 `replay-suite.json` 原样放入 Unity 测试资源（不要改写），在 EditMode 测试中反序列化为 C# DTO；校验 `schemaVersion == 1`、`initialWorld` 反序列化成功、`initialState` 字段级比对（尤其 `resultHash == c3477da0a9302feafdbd912aef5bc15d7e72c9ce2b82f770f24ba3ee0a0456c1`、`goal.completion=0`、`cup.06` 基准位姿 `[0,1.605,2.0199…]` + `[0,0,0,1]`）。这一步先验证 JSON 解析器（字典/多态 `kind`/null 槽/中文 `≥`）和规范化哈希。
2. **第一轮真实提交**（Unity 待做；C# 控制台已完成并覆盖全部 27 步）：在干净 C# 引擎上按 `cases[id=bell-5of6].steps[0].operation` 提交基线敲钟；先比对 `goal.completion=5`、`seatStatus.seat.06.reason=EmptySeatNoLegalLeave`、`counts.popped/dispatched`、`events.dispatched` 顺序、`cupPoses.cup.06`（未举起/异常=true/落碟基准），再全字段比对；任何差异立即抛出带路径（如 `$.cases[0].steps[0].expect.events.dispatched[0].type`）的断言。
3. **扩展为全套 6 案例/27 操作**（C# 控制台已全部通过；Unity 待做）：逐案例新建引擎重放，复用同一个字段级比较器与 `1e-6` 位姿容差；之后再把生成器输出作为 C# 测试资产校验（C# 不接受自动覆盖夹具）。这是第一个 Unity 验收门：**S0 + bell-5of6 + combo-a-6of6 逐步全字段通过**，再推进危险/安全结局与分支回溯；C# 控制台侧已越过该门并达到 6 案例/27 操作 24774 项 0 差异。

## 4. 已测与未测

### 已测（TS：Node v26.13.0，真实 TypeScript 引擎）

- `npm run replay:verify`：初态 1 项 + 6 案例 / 27 操作，字段级比对 **24,774 项、0 差异**（含独立规格配置与案例结构核对，以及 `initialWorld` 全树自洽 292 项、`initialState` 291 项）；案例末快照分别为 `snap.0001 5/6`、`snap.0002 6/6`、`snap.0001 5/6`、`snap.0004 0/6`、`snap.0002 6/6`、`snap.0009 6/6`。冻结夹具未因校验改动，仍为 `sha256=63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`。
- 重复执行 `npm run replay:generate` 到临时路径两次，输出字节完全一致，且与已提交冻结夹具字节一致；夹具不含本机绝对路径/时间戳；公开 SHA-256 见上。
- 篡改预期测试：修改 `goal.completion`、`cupPoses.cup.06.basePosition[1]`、`events.dispatched[0].type`、删除 `ruleState.focusId` 后，校验器/CLI 精确报告路径并退出 1；`5e-7` 位姿偏移通过、`2e-6` 失败、非位姿计数偏移失败；`schemaVersion=2` 被拒绝；只读文件可校验。
- 独立规格复验回归：临时副本实测 `cases=[]`、删 `combo-a-6of6`、删 `combo-a-6of6`/`danger-and-safe-ending` 末步、删 `combo-c-silent-controls`、案例重复替换、改回溯目标、放宽容差 `0.01` + 位姿 `+0.005`、逐项改 `poseConstants`/`eventPriority`/`vocabulary`/`limits`/`version`/`seed`/`grayRules`/`tolerances` 全部失败并定位路径；容差边界 `1e-6` 允许、`1.000001e-6` 拒绝、更紧容差 `5e-7` 的正反例（`4e-7` 通过 / `6e-7` 失败）均通过。
- 正常测试与校验不写夹具：测试前后夹具 SHA-256 与 mtime 不变；`test/cross-engine-replay.test.ts` 9 项通过。
- 全量回归 `npm test`：**92/92 通过**（`c3ad7df` 前为 86 项：原有 77 项 + 跨引擎 9 项；`c3ad7df` 新增 `test/phase5-focus-badge-validation.test.ts` 6 项后为 92 项），未修改玩法/美术，未重新生成/刷新已提交冻结夹具。

### 已测（C#：便携 .NET SDK 10.0.405，macOS arm64 .NET 10 控制台）

- 独立 C# 实现位于 `rule-engine/csharp/`（不调用 Node/TS，只读同一冻结夹具与 `nodes.json`）；运行 `dotnet run --project tests/Mixiang.Rules.Tests/Mixiang.Rules.Tests.csproj -c Release` 实测 **37/37 通过**，其 `verify` 为 **6 案例 / 27 操作 / 24,774 项、0 差异**（config 102、structure 39、initialWorld 292、initialState 291、行为 24050；位姿容差 `1e-6`/`1e-6`）。详见 [`csharp/README.md`](../csharp/README.md)。
- 当前实测代码版本为 `c3ad7df`；冻结基准仍是 v1 夹具与 `nodes.json`（SHA-256 分别如 §1 与上文，本轮文档核查未改夹具、代码或美术）。

### 未测与限制（不代表全平台等价）

- **Unity 尚未实跑**：未在 Unity EditMode/PlayMode 中加载夹具，未验证 Unity 的 JSON 库（Newtonsoft/System.Text.Json/`JsonUtility`）对多态 `kind`、null 规则槽、中文比较符与字典的解析差异；未验证 Unity 坐标系/四元数转换、动画插值逐帧表现与性能。
- **平台边界**：TS 仅在 macOS + Node v26.13.0 实测；C# 仅在 macOS arm64 + 便携 .NET SDK 10.0.405（.NET 10 控制台）实测；未测 Windows/Linux/移动端/IL2CPP/AOT，不宣称全平台等价。
- **浏览器 3D**：第四阶段浏览器 3D 视图为此前单独在 Orca 内置浏览器 1440px 桌面视口验证的既有记录（见 [`rule-engine/README.md`](../README.md)），不是本轮 C#/文档核查的重跑结果，也不代表 Unity 或全平台等价。
- **未覆盖的玩家生成案例**：未验证编辑器中真实玩家操作生成的全部未来案例（v1 覆盖任务指定六类路径 + 初态）；若后续扩展新规则/玩法，应同时升级夹具 `schemaVersion` 或新增版本目录，而不是改动旧预期。
