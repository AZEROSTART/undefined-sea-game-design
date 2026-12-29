# 《谜向》独立 C# 规则验证（S0 + `bell-5of6` + 组合 A 两响 + 组合 C 三响/静默对照 + v1 完整性检查）

本目录是独立于 TypeScript 引擎的纯 C# 规则核心与验证程序，用于回答“同一份冻结夹具，能否由 C# 从输入独立推演出同样的状态、计分、事件顺序、杯位姿与 ResultHash”。它只读冻结 JSON（`../test/fixtures/cross-engine/v1/replay-suite.json` 与 `../editor/public/runtime/nodes.json`），不包含任何预期代算或按案例写死；所有预期仅用于最后的字段级比对，C# 运行时不调用 Node/TS。

> **运行边界**：这里是 **.NET 10 控制台程序** 的实测结果，**不是 Unity 运行结果**。本机没有安装 Unity，未启动 Unity Editor、未运行 EditMode/PlayMode 测试，也未验证 Unity 的 `JsonUtility`/Newtonsoft/坐标手性差异。

## 1. 可复现环境与命令

### 1.1 本机实测环境

- macOS 26.6.2（arm64）；项目基线 `f3ea0ee`（复用已核验便携 SDK，不安装软件）。
- SDK：`/private/tmp/mixiang-dotnet-sdk.GI89oi/dotnet/dotnet`（SDK 10.0.405 / `Microsoft.NETCore.App 10.0.16` / osx-arm64）。
- 已核验 SHA-512：
  `4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543`
- 禁用遥测且不写系统：`DOTNET_CLI_TELEMETRY_OPTOUT=1`、`DOTNET_NOLOGO=1`、`DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`、`DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false`、`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`、`DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1`；独立 `DOTNET_CLI_HOME` / `NUGET_PACKAGES`；未安装/sudo/改 shell 配置。项目零 NuGet 依赖。

### 1.2 实跑命令

```sh
export DOTNET_ROOT=/private/tmp/mixiang-dotnet-sdk.GI89oi/dotnet
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
export DOTNET_CLI_HOME=/private/tmp/mixiang-dotnet-sdk.GI89oi/home
export NUGET_PACKAGES=/private/tmp/mixiang-dotnet-sdk.GI89oi/nuget

cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine/csharp
/private/tmp/mixiang-dotnet-sdk.GI89oi/dotnet/dotnet run \
  --project tests/Mixiang.Rules.Tests/Mixiang.Rules.Tests.csproj -c Release

# 原 TS 回归（只读，不生成/覆盖夹具）：
cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine
node --version          # v26.13.0
npm test                # 86 passed, 0 failed
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项字段级比对，0 差异
```

- 测试程序支持可选参数 `--fixture <path> --manifest <path>`；默认从当前目录/程序目录向上查找仓库内的冻结夹具与 `nodes.json`。
- 退出码：全部测试通过返回 0，任一失败返回 1；每条差异打印精确 JSON 路径、expected、actual。
- `bin/`、`obj/` 已在 `.gitignore` 排除；校验器只读，不写夹具与 `nodes.json`。

## 2. 本轮实测结果

```text
PASS  canonical_json_matches_js_stringify_escaping
PASS  fixture_is_frozen_and_verifier_does_not_write
PASS  verify_s0_bell_and_combo_a_full_field_match
PASS  verify_all_cases_structure_and_covered_behavior_layers
PASS  s0_hash_goal_pose_and_chapter
PASS  bell_first_ring_state_scoring_events_poses_hash
PASS  combo_a_two_rings_state_scoring_events_poses_hash
PASS  combo_a_input_variants_recompute_independently
PASS  residual_seat_conflict_anomaly_scoring_chapter_and_recovery
PASS  mixed_case_rule_id_locale_order_and_identity_conflict_variants
PASS  draft_validation_rejects_invalid_supported_actions_atomically
PASS  combo_c_three_rings_and_silent_controls_field_aligned
PASS  combo_c_valid_variants_slot_order_and_label
PASS  combo_c_remove_exception_step_limit_atomic_rollback
PASS  covered_combo_c_behavior_gate_and_uncovered_cases_structure_only
PASS  legal_variants_tolerance_note_tighter_and_metadata
PASS  negative_tampered_expected_goal_fails_with_path
PASS  negative_tampered_event_order_fails_with_path
PASS  negative_tampered_hash_and_seat_reason_fails_with_path
PASS  negative_tampered_pose_and_tolerance_boundary
PASS  negative_relaxed_tolerance_rejected_by_independent_spec
PASS  negative_input_rule_change_localizes_differences
PASS  negative_chinese_label_change_changes_result_hash
PASS  negative_schema_version_and_s0_tamper_rejected
PASS  negative_structure_gate_rejects_missing_duplicate_reorder_truncate_append_replace
PASS  negative_config_drift_vocabulary_grayrules_extra_tolerance_and_note
PASS  negative_combo_a_behavior_tamper_and_rule_change
PASS  negative_boolean_diff_reports_value_not_type
PASS  uncovered_cases_and_operations_are_explicit

tests: 29 passed, 0 failed, 29 total
verify: ok=True checked=11931 (config=102, structure=39, initial=291, bell-5of6=542, combo-a-6of6=1843, combo-c-three-rings=1310, combo-c-silent-controls=7804) diffs=0 tolerances=(1E-06, 1E-06)
note: 验证分层：全部 6 个必测案例执行独立 v1 结构校验（顺序/步数/步序/操作签名/快照/分支）；行为重放与字段比对覆盖已实现案例 bell-5of6、combo-a-6of6、combo-c-three-rings、combo-c-silent-controls。
note: 未实现行为验证的案例（backtrack-recovery、danger-and-safe-ending）只校验结构，不声称其玩法/预期已通过 C# 验证；Unity 运行未覆盖。
```

字段计数口径为比较器实际计入的标量叶节点数（数组/对象容器本身不计；缺失/多余键另计 1）：

| 分项 | 计数 | 说明 |
| --- | ---: | --- |
| config | 102 | `engineConfig`（version/seed/limits/eventPriority/vocabulary/grayRules）、`poseConstants`、`tolerances` 独立可信规格核对 |
| structure | 39 | 6 案例槽位 + 6 个 steps 数组检查 + 27 个步骤记录（1+2+1+7+6+10） |
| initial | 291 | S0 `initialState` 全字段（`Projector.ProjectState`）比对，0 差异 |
| bell-5of6 | 542 | 1 步完整投影，0 差异 |
| combo-a-6of6 | 1843 | 首响 887 + 再响 956，0 差异 |
| combo-c-three-rings | 1310 | 1 步完整投影（三响/15 举杯/3 全员举杯/5 条持续锁），0 差异 |
| combo-c-silent-controls | 7804 | 7 步（首响 + 3 次回溯 + 3 次静默开轮）完整投影，0 差异 |
| **合计** | **11931** | 102+39+291+542+1843+1310+7804=11931；与 TS 的 24774 项计数口径不同（覆盖范围与初始世界全树比较不同），但已覆盖部分逐字段 0 差异 |

## 3. 本轮修复与新增（组合 C、ResidualSeat、草稿校验、排序）

### 3.1 `ResidualSeat` 残留席位冲突/异常、计分与章节权重修复

- **问题复现**：`A-R1-remove-Guest-step2`（第 1 响组合 A 基线，第 2 响把 `A.R1` 改为“有 `Guest` 身份的席位移除 `Guest`”）在 TS 中失去宾客身份但仍有占座边的 `seat.06` 会产生 `ResidualSeat` 冲突与阻断异常；修复前 C# 遗漏该路径，导致 `seat.06` 报 `GuestNotEligible`、anomalies=2/conflicts=0、哈希与章节权重偏离。
- **修复**：`Engine.ApplyProposals` 在清理失效举杯记录（6b）之后加入步骤 7：先移除上一轮派生 `ResidualSeat` 冲突，再按 `seatedAt` 排序扫描仍存在且已不含 `Guest` 身份的入席者，生成与 TS 同形的 `residual:<guest>@<seat>` 冲突（`type=ResidualSeat/property=Identity/oldValue=seatId/values=[SeatedWithoutGuest, system.qualification]/gray=false`）与阻断异常（`blocking=true/details.guestId,seatId`）。`WorldQueries.IsEligibleGuest` 同步补上 TS 的 `identity:<id>:Guest|Nonexistent` 未决冲突资格检查。
- **回归结果**（`residual_seat_conflict_anomaly_scoring_chapter_and_recovery`）：
  - 移除 `seat.06` 的 `Guest` 身份后：`resultHash=ce4291e56295bcc95122ebfcd0f716f31e71f7935226115a88ff485934d81bb7`（与 TS 独立推演一致），完成度 5/6，`seat.06.reason=BlockedByConflict`、`blockedBy=["residual:seat.06@seat.06"]`，anomalies=3、conflicts=1、raiseRecords=5，章节 `stageId=retain`、权重 `47/25/28`（`mist/cloud/overlap`）、phase=`mist`。
  - 恢复身份回归（`T06.revoke → T06.restore → 再响`）：三响哈希 `a53ed6c3…` / `713045cd…` / `5b2abab7…` 均与 TS 一致；撤销后 `seat.01` 被 `residual:guest.01@seat.01` 阻断且 4/6（权重 78/22/0），恢复 `Guest` 后冲突清零（异常历史保留 1 条）、`seat.01` 回到 `NoRaiseRecord` 4/6（权重 72/28/0），再响 `Fulfillment` 5/6。
  - `A-identity-add-remove-conflict` 与 `A-identity-conflict-uppercase` 的同轮身份增删互斥也随修复对齐：`seat.06` 被 `identity:seat.06:Guest` 阻断，anomalies=3、conflicts=1，权重 50/24/26。

### 3.2 已支持动作/词表的草稿校验

- 新增 `DraftValidator`（`src/Mixiang.Rules/DraftValidator.cs`），按 TS `validateRule`/`validateDraft` 同层规则实现提交前静态门禁：四槽数组与 `SLOT_LIMIT`、重复 `DUPLICATE_RULE_ID`、`ownerKind`、`GRAY_RULE_NOT_EDITABLE`、主体/触发器/条件/例外/目标表达式/绑定过滤/词表白名单、条件上限 `CONDITION_LIMIT`、单层例外 `NESTED_EXCEPTION`/`EXCEPTION_LIMIT`/`EVENT_MUST_BE_TRIGGER`/`UNSUPPORTED_LOGIC`、动作参数与极性、保护目标 `TARGET_PROTECTED`、身份能力 `MISSING_GUEST_CAPABILITY`、出生/权限身份 `PROTECTED_IDENTITY`、`Nonexistent` 解锁 `PERMISSION_DENIED`、玩家规则非法 `signLegalLeave`（`PERMISSION_DENIED` + `INVALID_RULE`）等。校验覆盖动作词表全部动作的参数规则；运行时仍只执行 Ring/Raise/Become/SeatAt/Belong。
- `RuleEngine.Ring` 与 `RuleEngine.SilentOpen` 在创建快照/推进序号之前以 `base.world + 有效 unlocks` 校验原始规则 AST；失败抛出 `RuleValidationException`（保留 `Code/Message/RuleId/Path`），不写时间线、不移动当前快照、不消耗 `snap.NNNN` 序号。`ReplayVerifier` 在解析草稿前先校验原始 JSON，校验失败报在 `steps[i].operation`。
- 回归（`draft_validation_rejects_invalid_supported_actions_atomically`）核对 30+ 合法/非法草稿的 `code@path#ruleId` 顺序与 TS 完全一致：如 `F.base` 改主体 `MissingWarden`/`Autonomous` 举杯或入席 → `MISSING_GUEST_CAPABILITY@action`；`Become Operator/MissingWarden` → `PROTECTED_IDENTITY@action.identity`；无解锁 `Become Nonexistent` → `PERMISSION_DENIED@action.identity`（显式解锁后通过）；`Become 6/6` → `TARGET_PROTECTED@action.identity`；玩家 `SeatAt remove signLegalLeave=true` → `PERMISSION_DENIED@action.signLegalLeave`（add 还报 `INVALID_RULE`）；`Raise polarity=remove` → `INVALID_POLARITY`；主体 `banquet.01`、目标 `banquet.01`、未知对象、通配主体、缺目标/空目标、条件超限、`Or` 条件、嵌套例外、null trigger/type/seated/identity、数值 polarity、重复 ID、第 5 槽、Follow/Display 非法目标或主体均按 TS 拒绝。覆盖案例的全部合法夹具规则通过校验；校验失败后合法敲钟仍生成 `snap.0001` 且哈希为 `740341b3…`。

### 3.3 混合大小写规则 ID 排序对照

- 新增 `JsCollation`（`src/Mixiang.Rules/Collation.cs`）：对照 Node v26.13.0 / en-US 默认 `localeCompare` 的 ICU 主权重→三级权重顺序，ASCII 标点/数字/字母按同一主权重分档（字母忽略大小写共享主权重，三级权重小写先于大写），用于 TS 使用 `localeCompare` 的全部位置：`computeResultHash` 的 `activePlayerRules` 排序、`orderedRules` 规则执行顺序、`compareEvents` 同批事件排序、`normalizeWorld` 的 raiseRecords/legalLeaves/anomalies/conflicts 排序、identity/席位提案排序、冲突 values 排序与 ring/raise 提案排序；TS 默认 `.sort()`（码元序）位置继续使用 `StringComparer.Ordinal`。
- 回归（`mixed_case_rule_id_locale_order_and_identity_conflict_variants`）：
  - 24 个混合大小写/标点 ID 的排序结果与 Node `localeCompare` 固定向量一致（`a < A < A_1 < a_b < A-1 < a-b < A.1 < A.addG < a.b < A.R1 < A.R10 < A.R2 < A.R3 < A.R4 < A.rmG < A10 < A2 < b.x < B.x < C.R1..C.R4 < F.base`）；`A.addG < A.R4`、`A.R10 < A.R2`、小写先于大写等边界均断言。
  - `A.addG/A.rmG` 同轮增删 `Guest` 变体：`resultHash=73e1c080d2e10bb733a4f7a9c0c0a70a69000bc37bd101fb8bc0246013f2d626`（与 TS 一致），BellRung 步 fires 顺序为 `A.addG(rejected) → A.R4×6(accepted) → A.rmG(rejected)`，首条举杯事件 `sourceFireIds=["S1.E2.A.R4.1"]`，阻断键 `identity:seat.06:Guest`，权重 50/24/26。
  - 大写 `A.R1/A.R2` 对照哈希 `b463ee157ea8d290173e1d5f66788b9488e982e9c1bfb3d3fb173a876ebcdae7`（与 TS 一致），行为相同但哈希随 ID 变化。
- **边界**：`JsCollation` 针对 ASCII 标识符实现并对照 Node 向量与变体全字段验证；非 ASCII 字符按码点排在 ASCII 之后作为确定性回退，不声称仿真完整 ICU 多语言排序规则（当前 v1 与变体 ID 均为 ASCII）。

### 3.4 组合 C 三响、静默开轮三对照、持续身份/计数与超限原子回滚

- 新增 `RuleEngine.SilentOpen`（静默开轮：重置本轮统计与钟本轮计数，仅入队 `RoundStarted` 并置 `needsReview=true`，不产生输入 `BellRung`）与 `RuleEngine.Backtrack`（移动当前指针、保留旧分支/旧子节点，不新增快照）。`ReplayVerifier` 行为层支持 `ring/silentOpen/backtrack` 操作，`TrustedSpec.CoveredCaseIds` 扩为 `bell-5of6、combo-a-6of6、combo-c-three-rings、combo-c-silent-controls`。
- 组合 C 两案例已从冻结夹具 `operation.rules` 独立推演并逐字段比对：`combo-c-three-rings` 1 步 1310 叶、`combo-c-silent-controls` 7 步 7804 叶均 0 差异。
- 回归（`combo_c_three_rings_and_silent_controls_field_aligned`）显式验证：
  - 三响：`snap.0001`、round=1、5/6、`resultHash=51bfc169a2dd881b50427f802f12505b6630dffe806df92ab0a45b0ff3d92592`；消费/派发钟响 3/2（加输入共 3）、举杯 15/15、全员举杯 3/3，trace 23、eventLog 42；五名宾客获得 `Autonomous` 且 `C.R3` 持久锁 5 条，异常 0、冲突 0，章节权重 58/42/0。
  - 静默全规则：`snap.0002`、round=2、5/6、哈希 `603691061f532d92639f7ec2574b152371f7518cd28152e2c95a54155ed46847`；举杯 **20**、钟响 **3**、全员举杯 4、计分 **5**；本轮钟响计数 3、累计 6（`totalRingCount` 跨轮保留），trace 29、eventLog 55，持续身份与 5 条 C.R3 锁保留。
  - 静默删 R2：`snap.0003`、`branch:snap.0003`、round=2、5/6、哈希 `a9c601660e168e99b9c0f6d68ebb0bc7d77d63cbb7443ede1b4d8153c7aea2af`；举杯 **5**、钟响 **0**、全员举杯 1、计分 **5**；本轮钟响 0、累计 3，C.R3 条件不成立后锁清空，持续身份 `Autonomous` 保留。
  - 静默删 R4：`snap.0004`、`branch:snap.0004`、round=2、0/6、哈希 `9defd268756c25f1f733016c5e31d77815562436e5b44d33cd6236744d3bac7c`；举杯 **0**、钟响 **0**、全员举杯 0、计分 **0**；trace 2、eventLog 1（仅 RoundStarted）、本轮钟响 0、累计 3、权重 72/28/0，持续身份仍在世界状态中保留。
  - 三次回溯到 `snap.0001` 不删旧分支，`snap.0002 main` 与 `snap.0003/branch:snap.0003`、`snap.0004/branch:snap.0004` 共存。
- 合法变体（`combo_c_valid_variants_slot_order_and_label`）：组合 C 四槽逆序安装仍得到与规范顺序相同的哈希 `51bfc169…`、5/6 与 5 条锁；只改 `C.R1` 中文 label 不改变计分/三响/15 次举杯但改变哈希；静默全规则逆序槽位仍得到 `snap.0002` 与哈希 `60369106…`、20 次举杯。
- 去例外超限原子回滚（`combo_c_remove_exception_step_limit_atomic_rollback`）：去掉 `C.R2` 的 `roundRingCount ≥ 3` 例外后 `Ring` 抛出 `SimulationAbortException(Code=StepLimitExceeded, Steps=64)`，提示“已回滚整个输入”；当前仍 `snap.0000`、时间线仅 1 个快照、轮次/计分/举杯记录/钟响计数/事件统计/异常/冲突全为 0；随后合法敲钟生成 `snap.0001` 且哈希 `740341b3…`，证明回滚原子且未消耗快照序号。

### 3.5 验证分层与未支持案例

- 全部 6 个必测案例执行独立 v1 结构校验（顺序/步数/步序/操作签名/快照/分支）；行为重放与逐字段比对覆盖 `bell-5of6`、`combo-a-6of6`、`combo-c-three-rings`、`combo-c-silent-controls` 4 个案例；`backtrack-recovery` 与 `danger-and-safe-ending` **只做结构校验**，不重放/比较其 play 预期，输出 `note` 明确区分。
- 回归（`covered_combo_c_behavior_gate_and_uncovered_cases_structure_only`）验证：篡改 `combo-c-three-rings` 完成度或 `combo-c-silent-controls` 哈希会失败并定位；篡改 `backtrack-recovery`/`danger-and-safe-ending` 的行为预期字段不会假称通过行为验证（仍只按结构层处理并保留明确 note）。

## 4. 实现内容（纯 C# 可复用逻辑）

| 文件 | 职责 |
| --- | --- |
| `src/Mixiang.Rules/CanonicalJson.cs` | 对齐 JS `JSON.stringify`/`stableStringify` 的规范 JSON 与 SHA-256：对象键 Ordinal 递归排序、数组保序、仅转义 `"`/`\`/控制字符、非 ASCII 中文与 `≥≠≤` 字面 UTF-8。 |
| `src/Mixiang.Rules/Collation.cs` | `JsCollation`：Node `localeCompare` 的 ASCII 主/三级权重确定性对照（标点/数字/字母分档、字母忽略大小写共享主权重、小写先于大写）。 |
| `src/Mixiang.Rules/DraftValidator.cs` | 草稿校验（TS `validateDraft`/`validateRule` 对照）与 `ValidationIssue`/`RuleValidationException`。 |
| `src/Mixiang.Rules/WorldState.cs` | 世界状态、关系、轮次统计、异常/冲突、证明日志、规范化与 `ToHashJson`；规范化中的 `localeCompare` 键排序已改用 `JsCollation`。 |
| `src/Mixiang.Rules/Rules.cs` | 规则 AST 解析、实体解析、条件求值（`Existence`/`Property`/`Count`/`Relation` 含未绑定变量通用展开/`Streak`）、`Belong` 的 `CorrespondsTo` 反向绑定展开、绑定过滤器。 |
| `src/Mixiang.Rules/Core.cs` | 事件、trace、快照、`computeGoal`（六席履约/合法离席/未解决原因）、`IsEligibleGuest` 身份冲突资格、锚点/最近宾客/冻结位置。 |
| `src/Mixiang.Rules/Engine.cs` | 引擎与事件循环：`Ring`/`SilentOpen`/`Backtrack` 提交前草稿校验、事件优先级批量排序（`JsCollation`）、**持久规则**（每步与 review 求值、有效绑定、触发锁 `rule.id\|stable(env)\|targetKey`、`AlreadyTriggered`）、规则重装锁保留、动作计划 `Become`/`SeatAt`/`Belong`/`Raise`/`Ring`、`ResidualSeat` 冲突/阻断异常与 6b 失效举杯清理、原子提交、步数/绑定/队列上限与精确状态循环保护、ResultHash。 |
| `src/Mixiang.Rules/Poses.cs` | 只读加载 `nodes.json` 的 `rest`/`rotationXYZW`；杯基准位姿（举起 `y+0.385`、`cup.06` 未举起去倾斜单位四元数、无主悬空只在开轮后成立）。 |
| `src/Mixiang.Rules/Chapter.cs` | 章节里程碑/阶段/提示权重/表现相位/警告/原因派生（由真实快照事实与历史推导）。 |
| `src/Mixiang.Rules/Projection.cs` | 把快照投影为夹具 `ExpectedState` 形状（只读观察，不含预期常量）。 |
| `src/Mixiang.Rules/Compare.cs` | 字段级深度比对器：数组顺序、对象键集合、字符串/布尔/null/整数精确比对；仅 `cupPoses.cup.NN.basePosition/baseQuaternion[N]` 使用 `\|expected-actual\| <= 1e-6`；布尔差异按值比较并输出 JSON 路径。 |
| `src/Mixiang.Rules/Verifier.cs` | 独立 v1 规格（`REQUIRED_CASES`、`TRUSTED_VOCABULARY`、`TRUSTED_GRAY_RULES`、配置常量与容差上限）、配置/容差漂移校验、全案例结构校验、行为层支持 `ring/silentOpen/backtrack` 并覆盖 4 个已移植案例。 |
| `tests/Mixiang.Rules.Tests/Program.cs` | 零依赖控制台测试套件（29 项，含组合 C/静默三对照/ResidualSeat/草稿校验/混合大小写排序/合法变体/超限回滚/负例）。 |

确定性要点：所有字典使用 `StringComparer.Ordinal`；仅 TS 使用 `localeCompare` 的排序位点改用 `JsCollation`（其余 TS 默认 `.sort()` 保持码元序）；事件 `serial` 单次输入内单调递增；同批事件按 `RoundStarted=0/ObserveStarted=0/BellRung=1/RaiseSucceeded=2/AllSeatedRaised=3/Leave=4` 排序并稳定排序；`sum/round` 用 JS 风格 `floor(x+0.5)`；不使用时间、随机数、环境 locale 或哈希集合迭代顺序。

## 5. 未覆盖项与已知边界

1. **结构已验、行为未实现的案例/操作**：`backtrack-recovery`、`danger-and-safe-ending` 仅由独立 v1 结构校验检查（顺序/步数/签名/快照/分支），其玩法行为预期未在 C# 中重放验证；`focus`、`manualLeave`、`retainEvidence`、`clearEvidence`、`activateGray`/`grantUnlocks` 运行时未实现（遇到时显式报未覆盖/抛 `*_NOT_COVERED` 或校验拒绝），`silentOpen`/`backtrack` 仅覆盖组合 C 所需路径与语义（回溯不恢复证据槽，因为证据槽 API 仍返回 null）。
2. **未覆盖规则能力**：灰色规则 G/L/N 运行时激活/`autoActivateOnProof`/证据槽/证明链/`proofLedger`；动作 `Follow`/`Face`/`Display` 运行时执行（草稿校验已按词表覆盖这些动作的静态参数规则）；`Raise` 的 `remove` 极性（校验会先拒绝）；`nearestGuests` 目标并列 `TargetAmbiguous` 与最近宾客并列记录；目标并列/多目标动作。当前遇到未覆盖动作/操作/灰规会显式抛 `*_NOT_COVERED` 或报验证差异，而不是假装通过。
3. **条件覆盖**：`Relation` 绑定展开已由 `combo-a-6of6` 的 `A.R3`（`CorrespondsTo` + `binding seat`）实际验证；`Existence`/`Property`/`Count`/`Streak` 由 S0/`bell-5of6`/组合 A/C 及变体覆盖；旧草稿字符串 identity 值兼容分支未单独测试。
4. **排序边界**：`JsCollation` 为 ASCII 标识符的 ICU 默认主/三级权重对照，已用 Node v26.13.0/en-US 向量及混合大小写变体全字段验证；未实现完整 ICU 多语言/locale 变体、变音符二级权重或非 ASCII CJK 排序，非 ASCII 仅按码点确定性回退。若未来夹具使用非 ASCII ID 或不同宿主 locale，应以固定规则/升级规格方式另行核对。
5. **哈希浮点边界**：当前 ResultHash 载荷只含整数/布尔/字符串/null；`StableJson` 对非哈希浮点字段只做调试用最短往返近似，不作为已验证的 JS 浮点格式实现。
6. **章节与表现**：`Chapter.cs` 按 `chapter.ts` 公式实现阶段/权重/提示；本机字段验证覆盖 `prologue`（S0）、`retain`（bell 首响、组合 A/C 及变体、ResidualSeat 变体）与组合 A 沙盒 6/6 分支；其余结局/自由实验/警告文本/多回溯历史路径未在 C# 实测。
7. **平台与 Unity**：仅在 macOS arm64 + .NET 10.0.405 控制台实测；未在 Unity EditMode/PlayMode、Windows、Linux、移动端或 IL2CPP/AOT 下运行；未验证 Unity 侧 JSON 库、`Quaternion` 符号/手性/坐标转换或动画插值；未测性能/内存与多线程。
8. **写入边界**：C# 侧只读冻结夹具与 `nodes.json`，不提供重新生成/覆盖夹具命令，也保留原有 TS 夹具、玩法、美术与编辑器不变；未提交/未推送远端。

## 6. 原有 TS 回归复跑（本次未改动原玩法/夹具/美术/系统配置）

```sh
cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine
node --version          # v26.13.0
npm test                # 86 passed, 0 failed
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项，0 差异
```

- 冻结夹具 SHA-256 仍为 `63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`，`nodes.json` SHA-256 仍为 `93b4fb1a3a11927b75728036de3913586028b0b169e023cd140b09c81a76e26a`。
- C# 改动全部位于 `rule-engine/csharp/`；仅本地提交相关 C# 源码、测试与文档，未修改 TS/冻结基准/系统配置/美术，未推送远端。
