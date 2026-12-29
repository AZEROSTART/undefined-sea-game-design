# 《谜向》第一关 · 确定性规则引擎（第一阶段）

纯逻辑、零运行时依赖的规则核心，对应 `04-rule-engine-and-combination-design.md` 的 §2–§7、§10.1（T01–T19）。不依赖 Unity，不包含界面、美术或建模。

## 工具链与运行方式

本机没有 `dotnet` / `mono` / `csc` / `msbuild`，因此没有假装提供未编译的 C# 工程，而是使用 **Node 26 原生 TypeScript 类型擦除 + `node:test`**。源码全部是有明确数据结构的 TS，规则、世界状态、快照和哈希均可直接映射到后续 Unity/C# 数据模型。

实测环境：`node v26.13.0`（`package.json` 声明 `>=23.6`，因为更低版本需要额外 flag）。

```sh
cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine

# 全量测试（T01–T19 + 组合/路径/上限测试）
node --test test/*.test.ts
# 或
npm test

# 可读的路径演示（基线、A–D、C 三种静默对照、最终谎言七轮、回放）
node src/cli.ts demo
# 或
npm run demo
```

当前结果：**51 个测试全部通过**（19 个 T 规格 + 13 个组合/最终谎言/硬上限/确定性/条件测试 + 12 个 befc765 审核回归 + 7 个 fef05a9 M1 审核回归）。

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
    cli.ts          demo
  test/
    t01-t19-specs.test.ts           T01–T19 逐条映射
    combinations-final-lie.test.ts  A–D 与 7.6 逐步路径证据
    engine-limits.test.ts           32/128 硬上限、规则顺序、事件批排序、条件、静态 SCC 等
    audit-regressions.test.ts       独立审核 befc765 的 B1/B2/B3 与回溯证据回归
    m1-regressions.test.ts          fef05a9 复审 M1：type=Guest 三动作校验/执行/动态身份/负例
```

## 独立审核 `befc765` 的回归修复

报告：`/private/var/folders/cw/8r4d8ppn0xnfp24l8nbll3340000gn/T/opencode/audit/report-befc765.md`（仓库外只读审核）。对应回归测试在 `test/audit-regressions.test.ts`，修复前先跑出 9 个失败（B1/B2/B3、barrel），修复后全绿。

- **B1 持续规则触发锁**：持久规则不再在 `planAction` 后无条件加锁；触发锁键挂在提案来源上，只有提案被实际接受（单值/身份/席位/离席/举杯/响钟写入成功，或灰色优先已裁决）才进入 `triggerLocks`。同级互斥被拒的提案不消耗锁，因此删除冲突规则后同一持久规则能在下一轮生效；冲突稳定存在时复查重试不改变世界，`factChanged=false` 即收敛，不会重试死循环或撞 64 步上限。席位争抢同样适用（条件转假后锁按原规则解除）。
- **B2 branchId**：线性延伸继承父分支；从已有子节点的快照分叉时，以新分叉根快照 ID 生成 `branch:<snapshotId>`（如 `branch:snap.0004`），跨父节点全局唯一且同命令序列重跑确定；快照 ID/parentId 树、`replayTo` 与 ResultHash 不受影响。
- **B3.1 合法 id 主体**：`validateRule` 对 `subject={kind:'id'}` 解析当前世界对象，`bell.01` 的 Ring、`guest.01` 的 Raise/SeatAt、`badge.06` 的 Display 合法令牌均通过；动态能力仍接受 self 身份条件。
- **B3.2 通配主体**：`subject={kind:'type'}` 至少需要 `type` 或正向 `identity`/`alsoIdentity` 之一，否则返回 `SUBJECT_SCOPE_REQUIRED`；§5.3“全部成为全部”不再靠 Or 条件才被拒。
- **B3.3 Belong 主体白名单**：校验与运行时都只允许 Cup/Badge/Reflection；id 主体不再绕过。同步收口 Face 主体为杯/席/宾客/倒影（非 Bell 等），与 §3.2 对齐。
- **B3.4 Display**：仅执行两种已定义语义——倒影显示对象（写 `Reflects`）、工牌显示受控名字令牌（写 `Badge.name`）；席位显示（对象或令牌）因首关没有已定义的可写公开标记，校验明确返回 `INVALID_ACTION_SUBJECT_TYPE`，运行时也不会再把令牌写入非工牌对象。
- **B3.5 API/诊断**：`submit({rules:null})` 或非数组草稿返回 `phase:'validation'`（`INVALID_RULE`）而非 TypeError；`SLOT_LIMIT` 与目标 `TARGET_PROTECTED` 重叠推送去重；barrel `index.ts` 显式导出，`nearestGuests` 保留为 world 查询、表达式构造器导出为 `nearestGuestsExpr`（`rules.ts` 直接导入的原名 `nearestGuests` 仍保留兼容）。
- **回溯证据**：补充回归测试确认分叉使用当前证据槽、历史 `replayTo` 使用各自快照的 `EvidenceAtInput`；换来源证据的分支哈希不同且互不串线；版本不兼容或来源快照缺失在读取时判假，不触发证明/G。

## `fef05a9` 复审 M1 修复

复审报告：`/private/var/folders/cw/8r4d8ppn0xnfp24l8nbll3340000gn/T/opencode/audit/report-fef05a9.md`。对应回归测试 `test/m1-regressions.test.ts`，修复前 7 项中 6 项失败，修复后全绿。

- **类型归一化与运行时匹配**：`selectorGuaranteesIdentity` 把 `subject={kind:'type', type:'Guest'}` 视为宾客筛选（`MISSING_GUEST_CAPABILITY` 不再误报），`Face` 的 `faceGuestOk` 复用同一判断（`INVALID_ACTION_SUBJECT_TYPE` 不再误报）；若显式 `excludeIdentity:'Guest'` 则明确不具宾客能力。运行时 `Raise` 继续走 `isEligibleGuest`、`SeatAt add` 检查当前 Guest 身份/资格、`SeatAt remove` 新增玩家侧 Guest 身份检查（灰色 L 的合法离席签发仍例外，保留不存在者离席能力）、`Face` 继续要求 `Cup/Seat/Reflection` 或当前 Guest 身份，因此撤销 Guest 身份后 `type='Guest'` 不会绕过拒绝（`GuestNotEligible` / `InvalidFaceSubject` / `MissingGuestIdentity`）。
- **实际执行回归**：`Guest Raise cup.01` 首响使 guest.01 履约 seat.01（1/6）；`Guest Face seat.06` 写入五名宾客朝向；`Guest SeatAt seat.06` 在未入席世界让 guest.05 入席 seat.06，`Guest SeatAt remove seat.05` 让 guest.05 离席但不签发合法离席记录；`type=Guest + alsoIdentity=Autonomous` 的举杯在授予自主者后仍按动态身份匹配。
- **负例保留**：错误类型（非 Guest 的 Raise/SeatAt 仍缺宾客能力，Bell/Badge/Operator 的 Face 仍拒绝）、无界通配 `SUBJECT_SCOPE_REQUIRED`、`type=Guest` 的 Belong/Ring/Display 越权仍拒绝；Cup/Seat/Reflection 的 Face 仍可用。
- **文档同步**：第四份文档 §3.2 Display 行与 §3.6 参数约束明确第一关不支持 `Seat` 显示及原因（席位无已定义可写公开标记，避免校验放宽后静默跳过或写脏字段），并在 §3.6 补充 `type='Guest'` 的宾客归一化与运行时身份复核口径。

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

1. **不做界面/美术/Unity**：没有 Unity 工程、场景、Timeline、Shader、音频或输入层；`minimal CLI demo` 只打印逻辑结果。
2. **非自然语言解析器**：规则由结构化 AST 构造；未实现中文自然语言 parser，也没有把全部文档中文句式自动抽取为规则。
3. **编辑器交互未做**：复制/反转/替换的 UI 流程、实时受影响对象计数、预演差异、解锁进度 UI 未实现。四槽校验、权限/词表校验、故事解锁令牌（`become:Nonexistent`）与灰规激活已由引擎 API 覆盖。
4. **表现层标签只到逻辑字段**：`PhaseTarget`/`AnomalyLevel`/黑雾/云海权重、双相视觉、延迟倒影的视觉节拍、工牌接取叠印名字（按文档不写 `Name`）属于表现层，未实现；逻辑只保留 `anomalies`、`proofTags`、`focus` 等可映射数据。`输入源` 直接引用 `operator.player`，未另建匿名代理对象。
5. **灰色规则的故事解锁编排**：G 在证明成立后自动启用，L/N 通过裁定轮显式 `activateGray` 启用（测试/场景层），没有章节状态机或 UI 预览。
6. **静态循环预览是近似**：`analysis.ts` 只做事件类型级 SCC 与“是否带例外”提示，不证明例外可达；运行时以状态哈希精确重复与三级硬上限为准。
7. **条件覆盖**：T01–T19 实际用到的条件种类为 Event/Existence/Property/Relation；`Count`、`Streak` 已实现并有基础测试，但首关示例未使用，复杂“遇同类不匹配归零”的连续语义未做大规模验证。
8. **异常保留槽边界**：只支持单个证据槽与 `Ownerless` 类型；版本不兼容/来源缺失在读取时判假（保留入口拒绝悬空来源）；证据替换确认已实现，但证据读取对其他章节类型的扩展未做。
9. **未验证平台**：仅在 macOS + Node v26.13.0 运行；未在 Windows、低版本 Node 或 Unity/C# 运行时验证。C# 数据模型映射是后续工作。
10. **审核遗留（非阻塞）**：`Display Seat` 已同步到第四份文档 §3.2/§3.6：第一关不支持，校验与运行时一致明确拒绝，待后续章节定义席位公开标记；因果可视化仍为步级 `StepTrace`/`EventLog`（未新增 fire→EventId 显式边、逐条件真值明细或相位权重标签）；章节专属证明链/灰规自动启用仍留在核心，后续多章扩展可抽成数据/插件；静态 SCC 仍只是类型级近似。
