# 《谜向》独立 C# 规则验证（六案例 / 27 操作：回溯分叉、保留证据、证明链、灰规与危险/安全结局）

本目录是独立于 TypeScript 引擎的纯 C# 规则核心与验证程序，用于回答“同一份冻结夹具，能否由 C# 从输入独立推演出同样的状态、计分、事件顺序、杯位姿与 ResultHash”。它只读冻结 JSON（`../test/fixtures/cross-engine/v1/replay-suite.json` 与 `../editor/public/runtime/nodes.json`），不包含任何预期代算或按案例写死；所有预期仅用于最后的字段级比对，C# 运行时不调用 Node/TS，也不读取预期来驱动推演。

> **运行边界**：这里是 **.NET 10 控制台程序** 的实测结果，**不是 Unity 运行结果**。本机没有安装 Unity，未启动 Unity Editor、未运行 EditMode/PlayMode 测试，也未验证 Unity 的 `JsonUtility`/Newtonsoft/坐标手性差异；不宣称 Windows/Linux/移动端/IL2CPP/AOT 全平台等价。第四阶段浏览器 3D 视图为此前在 Orca 内置浏览器桌面视口单独验证的既有记录（见 [`rule-engine/README.md`](../README.md)），本轮文档核查未重跑浏览器 3D。

## 1. 可复现环境与命令

### 1.1 本机实测环境

- macOS 26.6.2（arm64）；**本轮实测代码版本 `c3ad7df`**（在 `1c4efca` 等历史本地提交之上，仅本地提交、未推送）；**冻结基准** 仍是 v1 夹具与 `nodes.json`（SHA-256 见 §6，本次未修改）。复用已核验便携 .NET SDK，不安装软件。
- SDK：便携 .NET SDK（SDK 10.0.405 / `Microsoft.NETCore.App 10.0.16` / osx-arm64）；下文以 `dotnet` 代指该便携 SDK 的可执行文件（若未加入 PATH，用其实际路径替换命令中的 `dotnet`）。
- 已核验 SHA-512（区分实际执行二进制与解压归档 `sdk.tar.gz`，二者哈希不同）：
  - 实际执行的 `dotnet` 二进制：
    `1db34f3f6d3fe608807796e7baa4aa92f28745942976e52182705687ee37e63a178ef11bc84898b1888ef80da9dedad610f21a2bce34d5e5834dc0957732e4ae`
  - 便携 SDK 归档 `sdk.tar.gz`：
    `4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543`
- 禁用遥测且不写系统：`DOTNET_CLI_TELEMETRY_OPTOUT=1`、`DOTNET_NOLOGO=1`、`DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`、`DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false`、`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`、`DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1`；使用隔离的 `DOTNET_CLI_HOME` / `NUGET_PACKAGES`；未安装/sudo/改 shell 配置。项目零 NuGet 依赖。

### 1.2 实跑命令

在仓库根目录执行；将 `<便携 SDK 根目录>` / `<隔离 CLI 目录>` / `<隔离包缓存目录>` 替换为本机解压与隔离目录，不写入系统或用户全局目录：

```sh
export DOTNET_ROOT="<便携 SDK 根目录>"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
export DOTNET_CLI_HOME="<隔离 CLI 目录>"
export NUGET_PACKAGES="<隔离包缓存目录>"

cd rule-engine/csharp
dotnet run --project tests/Mixiang.Rules.Tests/Mixiang.Rules.Tests.csproj -c Release

# 原 TS 回归（只读，不生成/覆盖夹具）：
cd ..   # rule-engine
node --version          # v26.13.0
npm test                # 92 passed, 0 failed（c3ad7df 前为 86 项；新增 6 项 phase5 回归）
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项字段级比对，0 差异
```

- 测试程序支持可选参数 `--fixture <path> --manifest <path>`；默认从当前目录/程序目录向上查找仓库内的冻结夹具与 `nodes.json`。
- 退出码：全部测试通过返回 0，任一失败返回 1；每条差异打印精确 JSON 路径、expected、actual。
- `bin/`、`obj/` 已在 `.gitignore` 排除；校验器只读，不写夹具与 `nodes.json`。

## 2. 本轮实测结果（代码版本 `c3ad7df`；便携 .NET SDK 10.0.405；Unity 未实跑）

以下为 `c3ad7df` 在 macOS arm64 + 便携 .NET SDK 10.0.405 的实跑输出（TS 与 C# 均从同一冻结夹具 v1 重放，夹具与 `nodes.json` 运行前后 SHA-256 不变）：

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
PASS  covered_all_six_cases_behavior_gate_and_tamper_localization
PASS  backtrack_recovery_branch_isolation_and_evidence_lifecycle
PASS  danger_6of6_vs_safe_ending_proof_chain_gray_and_manual_leave
PASS  changed_inputs_and_expectations_new_cases_recomputed_independently
PASS  badge_display_name_token_runtime_and_validation
PASS  focus_combo_b_look_away_refocus_backtrack
PASS  gray_override_priority_name_owner_identity_and_multi_conflict
PASS  initial_world_full_tree_self_consistency_rejects_unknown_fields
PASS  draft_validation_ring_non_object_subject_and_empty_id_regressions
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

tests: 37 passed, 0 failed, 37 total
verify: ok=True checked=24774 (config=102, structure=39, initialWorld=292, initial=291, bell-5of6=542, combo-a-6of6=1843, combo-c-three-rings=1310, combo-c-silent-controls=7804, backtrack-recovery=5561, danger-and-safe-ending=6990) diffs=0 tolerances=(1E-06, 1E-06)
note: 验证分层：全部 6 个必测案例执行独立 v1 结构校验（顺序/步数/步序/操作签名/快照/分支）；行为重放与字段比对覆盖全部 6 个案例 bell-5of6、combo-a-6of6、combo-c-three-rings、combo-c-silent-controls、backtrack-recovery、danger-and-safe-ending，共 27 个操作。
note: C# 行为重放覆盖回溯分叉/证据保留/跨分支隔离、证明链与灰规 G/L/N、危险 6/6 与安全 LegalLeave 结局，以及 initialWorld 全树自洽校验（含未知字段检测）；Unity 运行仍未覆盖。
```

字段计数口径为比较器实际计入的标量叶节点数（数组/对象容器本身不计；缺失/多余键另计 1）：

| 分项 | 计数 | 说明 |
| --- | ---: | --- |
| config | 102 | `engineConfig`（version/seed/limits/eventPriority/vocabulary/grayRules）、`poseConstants`、`tolerances` 独立可信规格核对 |
| structure | 39 | 6 案例槽位 + 6 个 steps 数组检查 + 27 个步骤记录（1+2+1+7+6+10） |
| initialWorld | 292 | `initialWorld` 全树自洽校验：夹具原始 JSON 与引擎重建世界逐叶比对（objects 208 + relations 45 + frozenSeatPositions 32 + ringOrder 6 + focusId 1），0 差异；未知/缺失字段按精确路径报错 |
| initial | 291 | S0 `initialState` 全字段（`Projector.ProjectState`）比对，0 差异 |
| bell-5of6 | 542 | 1 步完整投影，0 差异 |
| combo-a-6of6 | 1843 | 首响 887 + 再响 956，0 差异 |
| combo-c-three-rings | 1310 | 1 步完整投影（三响/15 举杯/3 全员举杯/5 条持续锁），0 差异 |
| combo-c-silent-controls | 7804 | 7 步（首响 + 3 次回溯 + 3 次静默开轮）完整投影，0 差异 |
| backtrack-recovery | 5561 | 6 步（首响、保留证据、再响、回溯、新分支再响、回溯旧分支）完整投影，0 差异 |
| danger-and-safe-ending | 6990 | 10 步（基线、保留证据、最近并列、席主跟随、倒影映照、证明、登记、危险两响、裁定）完整投影，0 差异 |
| **合计** | **24774** | 102+39+292+291+542+1843+1310+7804+5561+6990=24774，与 TS 的 24774 项完全同口径、同计数，0 差异 |

> **292 项差异的准确说明（修订上轮口径）**：上一版 C# README 曾把 24482 与 TS 24774 的 292 项差写成“初始世界全树比较与字段形状口径差异”，实测它**完全且仅**来自 TS 校验器额外执行的 `addCompare(fixture.initialWorld, rootEngine.getCurrent().world, '$.initialWorld')`（`replay/verify.ts`），C# 当时未做这一步；其余分项计数（config 102、structure 39、initialState 291、27 步行为 24050）原本就逐项相等。本轮 C# 已补上 `initialWorld` 全树自洽比较（292 项），因此两端总数现在都是 24774。注意两者语义：TS 那一步是原始 `initialWorld` 与 `RuleEngine` 构造时 `cloneJson(initialWorld)` 的往返自洽；C# 用同一份 292 项逐叶比较夹具原始 `initialWorld` 与引擎模型重建世界，因此还会把 C# 模型不认识的字段（如 `objects.guest.01.zzz`、顶层 `zzz`、`relations.zzz`、`proofTags.cup.06.zzz`）按精确路径报为缺失，关闭“未知字段被静默裁剪”的边界。合法形状内的已知值篡改（例如把 `guest.01.visible` 改为 `false`）在两边自洽比较中都会同时出现在输入和重建世界侧而不产生 `initialWorld` 差异，但会由独立的 `initialState` 投影、S0 哈希与 27 步重放差异捕获。

## 3. 本轮新增与修复（第四阶段：回溯恢复 + 危险/安全结局）

### 3.1 回溯分叉、证据槽与分支隔离

- `RuleEngine.Backtrack` 只移动当前快照指针，不删除旧快照/旧子节点、不新增快照；从已有子节点的快照分叉时新快照 `branchId=branch:<snapId>`，线性延伸保持原 `branchId`。
- `RuleEngine.RetainEvidence` / `ClearEvidence` / `GetEvidence` 实现异常保留槽：
  - `retainEvidence` 记录 `sourceSnapshotId`（默认当前快照）、`objectId`、`conflictType`（默认 `Ownerless`）、`visiblePhenomenon`（默认 `悬空`）、`version`、`retainedAtRound=source.round`；不新增快照。
  - 已有证据未确认替换返回 `EVIDENCE_REPLACE_CONFIRM`；来源快照不存在返回 `EVIDENCE_SOURCE_MISSING`；对象不存在/不存在实体返回 `EVIDENCE_OBJECT_MISSING`，失败不破坏原槽。
  - 回溯不恢复/清空证据槽；清空槽不篡改旧快照保存的 `evidenceAtInput` 与历史 ResultHash。每个快照在生成时记录输入时证据槽并参与 ResultHash；模拟时仅当版本一致、来源快照仍在时间线、证据对象仍存在时把证据传入规则上下文。
- `backtrack-recovery` 独立推演结果：`snap.0001 main 5/6`（hash `ca0424ff…`）→ 证据槽 `cup.06`；再响 `snap.0002 main 6/6`（hash `a235a417…`）；回溯 `snap.0001` 恢复 5/6 且证据仍保留；再响生成 `snap.0003 branch:snap.0003 6/6`（同哈希）；回溯回旧分支 `snap.0002 main 6/6`，旧分支不被覆盖。
- 回归（`backtrack_recovery_branch_isolation_and_evidence_lifecycle`）显式核对：`snap.0001.Children=[snap.0002,snap.0003]`、旧分支 `snap.0002` 的 `main/Parent/World/ProofTags/EvidenceAtInput/ResultHash` 不被新分支修改、新旧分支世界独立但事实等价、清空证据后新输入哈希改变而旧快照记录不变、证据失败路径与来源/对象校验。

### 3.2 身份关系、证明链、最近并列与灰规 G/L/N

- `Engine` 加入灰规加载/激活与 `activateGray`/`grantUnlocks` 校验（未知灰规 `UNKNOWN_GRAY_RULE`、未知解锁 `UNKNOWN_UNLOCK`）；已激活灰规参与规则执行与锁名空间（与玩家规则同 ID+内容保锁）；开轮时重查移除来源已变更/移除的非 `ResidualSeat` 冲突。
- 证明链：`PlanAction` 对目标并列返回 `ambiguous` 并记录 `TargetAmbiguous` 异常（`blocking=false`，键 `ambiguous:<ruleId>:<subjectId>:<candidates>`，不按 ID 偷选）；`containsNearest` 时给主体对象写入 `tie` 证明标签。`Follow` 成功写入 `follow` 标签；`Display` 更新 `Reflects` 时按对应杯写入 `reflection` 标签。证明成立条件：有效证据 + 保留杯三项标签齐全 + 保留杯主人 = 对应倒影映照对象，写入 `proofLedger`；结束后若 `proofLedger` 非空则 `autoActivateOnProof` 自动启用 `gray.G`（在快照冻结前）。
- 运行时动作扩展：`Follow`/`Face`/`Display`（Reflection 显示对象）/`Belong`/`SeatAt`/`Raise`/`Ring`/`Become`；`Become remove` 与 `SeatAt remove`（灰色 L 签发合法离席）；单值属性（Owner/Follow/Face/Reflects）支持灰色优先 `GrayOverride`（保留被拒来源/异常），同轮异值互斥保留旧锚点；身份同轮增删异值互斥，灰色优先覆盖时同样保留被拒来源。
- `danger-and-safe-ending` 独立推演结果：
  - 基线 5/6 `snap.0001`（`740341b3…`）保留 `cup.06` 证据；最近步 `snap.0002`（`2009d735…`）：`cup.06` 与 `guest.01`/`guest.05` 等距并列 → 1 条 `TargetAmbiguous` 异常、`tie` 标签、不改主人；
  - 席主步 `snap.0003`（`3e51d09e…`）：`cup.06` 先归 `seat.06`、再跟随输入源 `operator.player`，六个杯留下 `follow` 标签；倒影步 `snap.0004`（`a4c70ab2…`）：`reflection.06` 映照 `operator.player`，`cup.06` 三项标签齐；
  - 证明步 `snap.0005`（`003ca2fa…`）：`cup.06` 归 `operator.player`、`proofLedger=[operator.player]`、自动启用 `gray.G`，章节 `registration`；
  - 登记步 `snap.0006`（`9962a4d6…`）：`gray.G` 使操作者成为宾客（`Guest,Operator`）但未入席，章节 `danger`；
  - 危险首响 `snap.0007`（`ec199b95…`）：`F.danger` 入席 `seat.06`，5/6，`seat.06=NoRaiseRecord`，章节 `dangerSeated`；危险再响 `snap.0008`（`4c8aae27…`）：六杯全举 **危险 6/6**（`Fulfillment`），`dangerousCompletion=true`、`storyEnding=false`、`endingAchieved=false`、警告明确“危险完成，不是剧情安全结局”，`legalLeaves=0`；
  - 裁定步 `snap.0009`（`b87beb34…`）：灰规 G/L/N 均激活，`F.ruling` 使操作者成为 `Nonexistent`（保留 `Guest,Operator`），`gray.L` 签发合法离席 `Leave(legal=true, signerRuleId=gray.L)` 并写 `legalLeaves=[{seat.06,operator.player,gray.L}]`，`gray.N` 确认；最终 `seat.06` 以 **LegalLeave** 解决 **安全 6/6**，`storyEnding=true`、`endingAchieved=true`、`dangerousCompletion=false`、章节 `ending`。
- 回归（`danger_6of6_vs_safe_ending_proof_chain_gray_and_manual_leave`）逐项断言上述状态、哈希、章节、事件、灰规、证明标签/ledger 与危险/安全结局差异。

### 3.3 手动离席判定与绕过保护

- `RuleEngine.ManualLeave` 实现手动离席输入：校验缺失字段 `INVALID_LEAVE`、未入席 `NOT_SEATED`，失败不写时间线/不消耗快照序号；成功时移除占座边与举杯记录、派发 `Leave(legal=false, sourceRuleId=system.manualLeave, sourceKind=input)`、保持轮次不变。
- 手动离席**不写 `legalLeaves`**、不触发 `gray.N`（其触发器要求 `Leave legal=true`）、不使空席变成 `LegalLeave`。回归验证：
  - 在 G/L/N 已激活、操作者已入席且证明成立的危险 6/6 快照上手动离席 `operator.player@seat.06`：`legalLeaves=0`、`seat.06=EmptySeatNoLegalLeave`、完成度降为 5/6、操作者不成为 `Nonexistent`、不出现 ending；
  - 基线 5/6 手动移走 `guest.01`：不写合法离席、`seat.01=EmptySeatNoLegalLeave`、降为 4/6；
  - 绕过证明链回归：跳过倒影步使 `cup.06` 只有 `tie/follow`、`F.proof` 不能认主、`gray.G` 不自动激活、操作者不被登记为宾客、后续危险入席与安全结局均不成立。

### 3.4 草稿校验边界修复（上轮复审报告两项）

- **Ring 配非对象主体**：`DraftValidator` 的 `SelectorGuaranteesType` 改为可空安全；`Ring` 动作配数字/字符串/数组/布尔/null 主体与 TS 一致返回 `INVALID_RULE@subject` + `ACTION_SUBJECT_MISMATCH@action`，不再抛 `NullReferenceException`；合法 `Bell` 主体仍通过。
- **重复空字符串 ID**：空字符串 `id` 仍视为“字符串 ID”参与重复检测，产生 `DUPLICATE_RULE_ID`（`ruleId=""`），且草稿层所有问题 JSON 保留空 `ruleId` 字段；与 TS 诊断顺序/字段一致。回归（`draft_validation_ring_non_object_subject_and_empty_id_regressions`）覆盖非对象主体各类型、空 ID 单条/重复/混合及 JSON 形状。

### 3.5 改变输入/预期与负例

- 回归（`changed_inputs_and_expectations_new_cases_recomputed_independently`）：
  - 篡改 `backtrack-recovery` 的回溯步哈希/完成度/新分支 `branchId`、篡改 `danger-and-safe-ending` 的危险 6/6 哈希/最终 LegalLeave/灰规列表/证明 ledger：校验失败并逐字段定位；差异中的 actual 仍为 C# 独立推演值（如回溯 `ca0424ff…`、危险 `4c8aae27…`）；
  - 改变输入：证据对象由 `cup.06` 改 `cup.05` → 证据字段与后续证明步哈希重算差异；移除证明轮 `F.proof` → ledger/章节/安全结局实算为不成立；回溯案例第 5 步删除 `A.R4` → 新分支实算 0/6、第 3 步与回溯旧分支第 6 步不受影响（跨分支隔离）；替换为 `clearEvidence` → 结构与行为层拒绝。
- 既有负例（预期篡改路径、事件顺序、杯位姿容差、独立规格容差上限、配置漂移、结构闸门、ResidualSeat、组合 A/C 变体、超限原子回滚）全部保持通过。

### 3.6 第五阶段：Badge Display 文字令牌、focus/组合 B、灰规优先与 initialWorld 全树校验

- **Badge Display 文字令牌运行时**：`Engine` 将工牌 `Display` 令牌提案收入 `collector.Names`，按单值属性 `name`（冲突类型 `Name`、属性名 `Name`）应用，与 TS 一样支持灰色优先 `GrayOverride`、同轮异值互斥与同值合并；`OperatorName`/`Blank` 都只写入 `Badge.name`，不写 `seat.06`/`cup.06` 等非工牌对象。回归 `badge_display_name_token_runtime_and_validation` 覆盖：`badge.06` 显示 `OperatorName`（`snap.0001` 哈希 `af3427ca…`）、重复同值（`snap.0002` `64ad5e82…`）、回写 `Blank`（`snap.0003` `12e6ba42…`）、按 `type=Badge` 批量显示（`snap.0004` `0c8a608a…`）；以及席位/杯子令牌、工牌对象目标、未知文字令牌 4 类校验负例均不写时间线。
- **focus 注视/移开/再次聚焦与组合 B**：`RuleEngine.Focus(targetId, targetProvided)` 实现 TS 同语义校验：缺失 `targetId`、不存在对象、`banquet.01` 均抛 `RuleValidationException(INVALID_FOCUS_TARGET)` 且不改时间线/焦点；`targetId=null` 清除 `relations.observes["operator.player"]` 与 `focusId` 且不派发 `ObserveStarted`；合法目标设置 `observes.operator.player=target`、`focusId=target`，派发 `ObserveStarted(subjectId=targetId=target, sourceRuleId=system.focusInput, sourceKind=input)` 并进入 review；`focus` 不推进 `round`，沿用当前规则/灰规/解锁/证据槽与触发锁；同一目标直接返回当前快照（不新增快照/不追加 trace）。组合 B 回归 `focus_combo_b_look_away_refocus_backtrack` 逐项断言：看已占席 `snap.0002`（`5d71f98e…`）不登记宾客；重复看 `unchanged` 不新建快照；看空席 `snap.0003`（`e5bf68e8…`）B.R1/B.R2/B.R3 生效、操作者成为 `Guest,Operator`、入席 `seat.06`、`cup.06` 归操作者且仍 5/6；再响 `snap.0004`（`03abb58f…`）6/6、6 条举杯记录含 `operator.player@seat.06/cup.06`；移开 `snap.0005`（`ae91b2b9…`）清焦点但保留入席事实、仅 1 条 review trace；随后看 `seat.01`→`seat.06`→移开→再看 `seat.06` 的哈希与 TS 一致；回溯到注视前 `snap.0001` 撤销操作者登记且旧分支快照不变；从 `snap.0001` 重新注视生成 `snap.0010 branch:snap.0010`（`1a78a686…`），`snap.0001.children=[snap.0002,snap.0010]`，新分支再响 `snap.0011`（`03abb58f…`）与旧分支 `snap.0002`/`snap.0005` 世界、`focusId`、哈希互不覆盖。`Verifier` 行为重放已支持 `focus` 操作；`uncovered_cases_and_operations_are_explicit` 改为验证未知操作 `teleport` 仍报“未覆盖”，并断言篡改 `focus` 不再报未覆盖而产生真实字段差异。
- **灰规优先（单值属性 + 身份）**：回归 `gray_override_priority_name_owner_identity_and_multi_conflict` 用自定义灰规独立锁定 TS 语义：
  - 单灰值组（Name）：`gray.Xname` 显示 `OperatorName` 对普通 `P.Xname` 显示 `Blank` → 灰规胜出（`snap.0001` `95be573f…`），`GrayOverride` 异常键 `gray.override:name:badge.06`，`details={property:Name, oldValue:Blank, winner:OperatorName, winnerSources:[gray.Xname], rejectedSources:[P.Xname]}`，无互斥冲突；回溯换 `gray.Xblank` 对 `P.Xb` → 新分支 `snap.0003` `8937d275…`，赢家 `Blank`；
  - 单灰值组（Owner）：`gray.Xowner` 把 `cup.06` 属于 `seat.06` 覆盖 `P.Xowner` 属于 `guest.01`（`snap.0001` `4f282c8e…`）；
  - 身份增删：`gray.XremGuest` 在 `ObserveStarted` 移除 `Guest` 覆盖 `B.R1` 添加 → `gray.override:identity:operator.player:Guest`、赢家 `remove`、`rejectedSources=[B.R1]`，阻断 B.R2/B.R3 入席与归杯（`snap.0002` `8476cd40…`），移开/再聚焦/再响仍 5/6 且操作者不是宾客（后续哈希 `690453c6…`/`8ea578f0…`/`cb026555…`）；
  - 多灰规异值：`gray.Xname` 与 `gray.Xblank` 同时激活且普通提案同轮出现时，`grayGroups.length=2` 不进入单灰优先，而是 `mutual.exclusion:name:badge.06:"Blank"|"OperatorName"`（`MutualExclusion`、`blocking=true`）并保留旧锚点 `Blank`（`snap.0001` `352dded6…`），不产生 `GrayOverride`。
- **initialWorld 全树自洽校验与未知字段**：`WorldState.ToWorldJson()` 输出模型完整 JSON 形状；`ReplayVerifier.VerifyFixture` 在引擎重建后执行 `JsonComparer.Compare(root["initialWorld"], engine.GetCurrent().World.ToWorldJson(), "$.initialWorld", 0, 0)`，计入 `InitialWorldChecked=292` 与总 `Checked=24774`。回归 `initial_world_full_tree_self_consistency_rejects_unknown_fields` 断言基线 `InitialWorldChecked=292`、`InitialChecked=291`、`Checked=24774`，并验证 `objects.guest.01.zzz`、`objects.badge.01.extra`、顶层 `zzz`、`relations.zzz`、`proofTags.cup.06.zzz`、删除已知 `objects.guest.01.raised` 都产生精确路径差异；已知值篡改 `objects.guest.01.visible=false` 通过自洽层但由 `$.initialState.resultHash` 捕获；缺失 `relations` / `objects` 为数组等畸形 `initialWorld` 返回可读 `$.initialWorld` 差异而不抛异常。
- **TS 草稿校验空值修复**：`src/rules.ts` 的 `selectorGuaranteesType` / `selectorGuaranteesIdentity` / `selectorStructuralType` 改为可空安全并容忍畸形对象；`subject` 为 `null`、缺失、数字、字符串、数组、布尔、`{}`、`{kind:null}` 时，8 种动作不再抛 `TypeError`，`Ring` 返回 `[INVALID_RULE@subject, ACTION_SUBJECT_MISMATCH@action]`，与 C# `DraftValidator` 诊断序列一致。TS 新增 `test/phase5-focus-badge-validation.test.ts` 6 项回归（P5.1–P5.6）。
- **独立差分实测（本地临时 harness，不写入仓库）**：用同一份 `scenarios.json` 分别驱动 TS `RuleEngine` + `replay/projection.ts` 与 C# `RuleEngine` + `Projector.ProjectState`，对 **8 个场景 / 50 个步骤**的完整 `ProjectState` 投影、归一化世界树及全部时间线快照元数据（snapshotId/parentId/branchId/children/round/hash/规则槽/灰规/锁/解锁/evidenceAtInput/world）做深度比较，并对 **73 个草稿变体**（8 动作 × 9 种缺失/畸形 subject + 重复 ID）比较 `validateDraft` 输出：**逐字段 0 差异（场景 50/50 步一致，草稿 73/73 一致）**。场景覆盖：`badge_display_operator`、`badge_display_validation_negatives`、`combo_b_focus_backtrack`（15 步）、`focus_basic_and_invalid`（14 步）、`gray_override_name`、`gray_override_owner`、`gray_override_identity_blocks_combo_b`、`gray_multi_conflict_keeps_anchor`。

## 4. 实现内容（纯 C# 可复用逻辑）

| 文件 | 职责 |
| --- | --- |
| `src/Mixiang.Rules/CanonicalJson.cs` | 对齐 JS `JSON.stringify`/`stableStringify` 的规范 JSON 与 SHA-256：对象键 Ordinal 递归排序、数组保序、仅转义 `"`/`\`/控制字符、非 ASCII 中文与 `≥≠≤` 字面 UTF-8。 |
| `src/Mixiang.Rules/Collation.cs` | `JsCollation`：Node `localeCompare` 的 ASCII 主/三级权重确定性对照（标点/数字/字母分档、字母忽略大小写共享主权重、小写先于大写）。 |
| `src/Mixiang.Rules/DraftValidator.cs` | 草稿校验（TS `validateDraft`/`validateRule` 对照）、`ValidationIssue`/`RuleValidationException`；含 Ring 非对象主体与空 ID 重复修复。 |
| `src/Mixiang.Rules/WorldState.cs` | 世界状态、关系、轮次统计、异常/冲突、证明标签/`proofLedger`、规范化与 `ToHashJson`；`ToWorldJson` 用于 `initialWorld` 全树自洽校验（未知字段不被静默裁剪）。 |
| `src/Mixiang.Rules/Rules.cs` | 规则 AST 解析、实体解析、条件求值（`Existence`/`Property`/`Count`/`Relation` 含未绑定变量通用展开/`Streak`）、绑定过滤器、保留证据属性（`retainedEvidenceType`/`isRetainedCupOwner`）。 |
| `src/Mixiang.Rules/Core.cs` | 事件、trace、快照、`EvidenceSlot`、`computeGoal`（履约/合法离席/阻断原因）、`IsEligibleGuest`、最近宾客/冻结位置/锚点。 |
| `src/Mixiang.Rules/Engine.cs` | 引擎与事件循环：`Ring`/`SilentOpen`/`Focus`/`ManualLeave`/`Backtrack`、证据槽 `RetainEvidence`/`ClearEvidence`/`GetEvidence`、灰规激活与 `autoActivateOnProof`、动作 `Ring`/`Raise`/`Become`/`SeatAt`/`Belong`/`Follow`/`Face`/`Display`（Reflection 对象与 Badge 名字令牌）、`TargetAmbiguous`、证明标签与 ledger、灰色优先/互斥、合法离席签发、`ResidualSeat`、永久锁、上限与精确循环保护、ResultHash。 |
| `src/Mixiang.Rules/Poses.cs` | 只读加载 `nodes.json` 的 `rest`/`rotationXYZW`；杯基准位姿（举起 `y+0.385`、`cup.06` 未举起去倾斜单位四元数、无主悬空只在开轮后成立）。 |
| `src/Mixiang.Rules/Chapter.cs` | 章节里程碑/阶段/提示权重/表现相位/警告/原因派生（由真实快照事实与分支历史推导，覆盖 danger/dangerSeated/ruling/ending/free 与危险/安全区分）。 |
| `src/Mixiang.Rules/Projection.cs` | 把快照投影为夹具 `ExpectedState` 形状（只读观察，不含预期常量）。 |
| `src/Mixiang.Rules/Compare.cs` | 字段级深度比对器：数组顺序、对象键集合、字符串/布尔/null/整数精确比对；仅 `cupPoses.cup.NN.basePosition/baseQuaternion[N]` 使用 `\|expected-actual\| <= 1e-6`；布尔差异按值比较并输出 JSON 路径。 |
| `src/Mixiang.Rules/Verifier.cs` | 独立 v1 规格（`REQUIRED_CASES`、`TRUSTED_VOCABULARY`、`TRUSTED_GRAY_RULES`、配置常量与容差上限）、配置/容差漂移校验、全案例结构校验、`initialWorld` 全树自洽校验（含畸形结构可读报错）、行为层支持 `ring/silentOpen/focus/backtrack/retainEvidence/clearEvidence/manualLeave` 并覆盖全部 6 个案例。 |
| `tests/Mixiang.Rules.Tests/Program.cs` | 零依赖控制台测试套件（37 项，含六案例/27 操作校验、回溯分叉与证据隔离、危险/安全结局、手动离席/绕过证明链负例、Badge Display 正反例、focus/组合 B/回溯、灰规优先正反例、initialWorld 全树/未知字段/畸形结构负例、草稿校验边界、既有组合 A/C/ResidualSeat/排序/回滚负例）。 |

确定性要点：所有字典使用 `StringComparer.Ordinal`；仅 TS 使用 `localeCompare` 的排序位点改用 `JsCollation`（其余 TS 默认 `.sort()` 保持码元序）；事件 `serial` 单次输入内单调递增；同批事件按 `RoundStarted=0/ObserveStarted=0/BellRung=1/RaiseSucceeded=2/AllSeatedRaised=3/Leave=4` 排序并稳定排序；`sum/round` 用 JS 风格 `floor(x+0.5)`；不使用时间、随机数、环境 locale 或哈希集合迭代顺序；引擎不读取夹具 `expect`。

## 5. 未覆盖项与已知边界

1. **操作与输入边界**：`focus` 已纳入运行时与 `Verifier` 行为覆盖（注视/移开/再次聚焦/非法目标/组合 B/回溯分叉）；`Display` 已覆盖 `Reflection` 显示对象与 `Badge` 文字令牌 `OperatorName`/`Blank` 运行时（不含任意文本；席位/杯子令牌与工牌对象目标明确拒绝）；`Raise` 的 `remove` 极性仍由校验拒绝；`manualLeave`/`retainEvidence`/`clearEvidence`/`focus` 行为已实现并有回归，但冻结夹具 27 操作本身不包含这些操作（在测试/临时差分 harness 中额外验证）；未覆盖 Unity/3D UI 侧注视动画与工牌叠印表现。
2. **灰规与动作覆盖**：灰规 G/L/N 的常规路径（自动激活、登记、签发合法离席、确认）已覆盖；`GrayOverride` 单值属性已用自定义灰规独立验证 `Name`/`Owner` 及身份 `Guest` 增删（灰规优先、赢家来源、被拒来源、异常键与哈希均与 TS 一致）；`Follow`/`Face`/`Reflects` 走同一单值属性实现但未各自单独构造灰规回归；多灰规异值已验证保留旧锚点与 `MutualExclusion`，但三组及以上灰规/跨属性组合优先级未穷举。目标并列目前仅覆盖 `nearestGuests`（`TargetAmbiguous` + `tie`）；其他表达式并列按同一 `ambiguous` 路径实现但未由夹具单独实测。
3. **条件覆盖**：`Relation` 绑定展开已由 `combo-a-6of6` 的 `A.R3` 与 `F.reflection` 实际验证；`Existence`/`Property`/`Count`/`Streak` 由六案例及变体覆盖；旧草稿字符串 identity 值兼容分支未单独测试。
4. **排序边界**：`JsCollation` 为 ASCII 标识符的 ICU 默认主/三级权重对照，已用 Node v26.13.0/en-US 向量及混合大小写变体全字段验证；未实现完整 ICU 多语言/locale 变体、变音符二级权重或非 ASCII CJK 排序，非 ASCII 仅按码点确定性回退。若未来夹具使用非 ASCII ID 或不同宿主 locale，应以固定规则/升级规格方式另行核对。
5. **哈希浮点边界**：当前 ResultHash 载荷只含整数/布尔/字符串/null；`StableJson` 对非哈希浮点字段只做调试用最短往返近似，不作为已验证的 JS 浮点格式实现。
6. **章节与表现**：`Chapter.cs` 按 `chapter.ts` 公式实现阶段/权重/提示；本机字段验证已覆盖 `prologue`、`bell`、`retain`、`nearest`、`seatMaster`、`reflection`、`proof`、`registration`、`danger`、`dangerSeated`、`ruling`、`ending` 与组合 A 沙盒 6/6；`free` 分支（达成安全结局后继续实验）与更复杂多分支历史路径未在 C# 夹具实测。
7. **跨分支重复/并发**：C# 单引擎顺序提交与回溯已验证；多引擎并发或同一快照并行提交的线程安全未设计/未测。
8. **平台与 Unity**：仅在 macOS arm64 + 便携 .NET SDK 10.0.405（.NET 10 控制台）实测；未在 Unity EditMode/PlayMode、Windows、Linux、移动端或 IL2CPP/AOT 下运行；未验证 Unity 侧 JSON 库、`Quaternion` 符号/手性/坐标转换或动画插值；未测性能/内存与多线程；不宣称全平台等价。浏览器 3D 视图为此前在 Orca 内置浏览器桌面视口单独验证的既有记录（见 [`rule-engine/README.md`](../README.md)），不是本轮 C# 复验，也不代表 Unity 运行结果。
9. **校验边界**：TS `validateDraft` 已修复 `subject` 为 `null`/缺失/畸形时的 `TypeError`，本次差分覆盖 8 动作 × 9 种畸形 subject（73 个草稿变体输出完全一致）；更早复审报告提到的 9 处其他畸形值诊断消息文本差异（如 `null` vs `undefined` 文案）未在本轮统一。C# 对 `initialWorld` 顶层未知字段更严格（TS 自洽比较会忽略顶层额外键而 C# 全树比较报错），这是为落实“未知字段不被静默丢弃”而有意收紧；`initialWorld` 自洽层本身不替代独立 S0 规格/生成器重建，合法形状的已知值篡改由独立 `initialState`/哈希/案例重放层捕获；畸形 `initialWorld` 目前以 `$.initialWorld` 聚合差异报告而非逐字段路径。
10. **写入边界**：C# 侧只读冻结夹具与 `nodes.json`，不提供重新生成/覆盖夹具命令；TS 仅最小修复 `src/rules.ts` 空值保护并新增测试，未改冻结夹具、玩法设计、美术或编辑器；所有改动仅本地提交，未推送远端。

## 6. TS 回归复跑（当前 `c3ad7df`：92/92；冻结夹具/玩法/美术/系统配置未改）

```sh
cd rule-engine   # 从仓库根目录
node --version          # v26.13.0
npm test                # 92 passed, 0 failed（c3ad7df 前为 86 项；新增 P5.1–P5.6 共 6 项）
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项，0 差异
```

- 冻结夹具（v1）SHA-256 仍为 `63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`，`nodes.json` SHA-256 仍为 `93b4fb1a3a11927b75728036de3913586028b0b169e023cd140b09c81a76e26a`（运行前后一致）。
- 当前实测代码版本 `c3ad7df` 的代码改动位于 `rule-engine/csharp/`（`Engine.cs`/`Verifier.cs`/`WorldState.cs`、`tests/.../Program.cs`）以及 TS 最小空值修复 `rule-engine/src/rules.ts` 与新增测试 `rule-engine/test/phase5-focus-badge-validation.test.ts`；本次仅修订 `rule-engine/README.md`、`rule-engine/replay/README.md`、`rule-engine/csharp/README.md` 三份文档，未改代码、冻结基准、玩法设计、美术或 `art/`，未安装软件，仅本地提交，未推送远端。
