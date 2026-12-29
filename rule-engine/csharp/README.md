# 《谜向》独立 C# 规则验证（S0 + `bell-5of6` 首响 + 组合 A 两响 + v1 完整性检查）

本目录是独立于 TypeScript 引擎的纯 C# 规则核心与验证程序，用于回答“同一份冻结夹具，能否由 C# 从输入独立推演出同样的状态、计分、事件顺序、杯位姿与 ResultHash”。它只读冻结 JSON（`../test/fixtures/cross-engine/v1/replay-suite.json` 与 `../editor/public/runtime/nodes.json`），不包含任何预期代算或按案例写死；所有预期仅用于最后的字段级比对，C# 运行时不调用 Node/TS。

> **运行边界**：这里是 **.NET 10 控制台程序** 的实测结果，**不是 Unity 运行结果**。本机没有安装 Unity，未启动 Unity Editor、未运行 EditMode/PlayMode 测试，也未验证 Unity 的 `JsonUtility`/Newtonsoft/坐标手性差异。

## 1. 可复现环境与命令

### 1.1 本机实测环境

- macOS 26.6.2（arm64）；项目基线 `3511d63`（复用已核验便携 SDK，不安装软件）。
- SDK：`/private/tmp/mixiang-dotnet-sdk.GI89oi/dotnet/dotnet`（SDK 10.0.405 / `Microsoft.NETCore.App 10.0.16` / osx-arm64）。
- 官方摘要核对与从零下载步骤见复核报告 `/private/tmp/mixiang-review.tqdFnt/REVIEW_REPORT.md` 与下方历史说明；已核验 SHA-512：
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

tests: 22 passed, 0 failed, 22 total
verify: ok=True checked=2817 (config=102, structure=39, initial=291, bell-5of6=542, combo-a-6of6=1843) diffs=0 tolerances=(1E-06, 1E-06)
note: 验证分层：全部 6 个必测案例执行独立 v1 结构校验（顺序/步数/步序/操作签名/快照/分支）；行为重放与字段比对仅覆盖已实现案例 bell-5of6 与 combo-a-6of6。
note: 未实现行为验证的案例（combo-c-three-rings、combo-c-silent-controls、backtrack-recovery、danger-and-safe-ending）只校验结构，不声称其玩法/预期已通过 C# 验证；Unity 运行未覆盖。
```

### 2.1 S0 与 `bell-5of6` 首响回归（保持原基线）

- **S0 初态**：`snap.0000`、`0/6`、`resultHash = c3477da0a9302feafdbd912aef5bc15d7e72c9ce2b82f770f24ba3ee0a0456c1`、`cup.06` 落碟 `[0,1.605,2.0199999809265137]` / 单位四元数 `[0,0,0,1]`、章节 `prologue`、黑雾/云海/交叠 `72/28/0`；与 `initialState` 291 项字段比对 0 差异。
- **`bell-5of6` 首响**：`snap.0001`、`round=1`、`5/6`、`resultHash = 740341b3f4bcfca4977cdaca2bbe5dbb48c7032480d507e12e15c338180353dd`；9 个 trace 步 / 14 条 eventLog；事件 `serial` 顺序 `1 RoundStarted → 2 BellRung → 3..7 RaiseSucceeded(guest.01..05) → 8 AllSeatedRaised`（`sourceFireIds` 为 `S1.E2.F.base.0..4`）；`seat.06` 为 `EmptySeatNoLegalLeave`，`cup.01..05` 举起 `y=1.99`，`cup.06` 悬空异常（基准仍 `1.605`、去倾斜单位四元数、标签“悬空异常（无主）”），章节 `retain`（`58/42/0`）；与 `expect` 542 项字段比对 0 差异。

### 2.2 组合 A 两响（`combo-a-6of6`，独立推演 1843 项字段 0 差异）

输入规则（每步完整 4 槽 `A.R1/A.R2/A.R3/A.R4`）均从夹具 `operation` 解析，C# 独立推演：

- **首响 5/6**：`snap.0001`、`round=1`、`main`、`resultHash = ca0424ff975c1dbbbe71965ff7e83ac33c82ca869ce437058a143eb24aea9476`。9 个 trace 步 / 14 条 eventLog；`A.R1` 在 BellRung 步持久推演令 `seat.06` 获得 `Guest`（`CrossCategoryIdentity` 非阻塞异常），随后 `RaiseSucceeded` 步 `A.R2` 令 `seat.06` 自坐（`self.seat:seat.06` `SelfReference` 异常），`A.R3` 经 `CorrespondsTo` 绑定 `seat` 推得 `cup.06 belongs seat.06`；`A.R4` 仅举 `cup.01..05`，5 条 `RaiseSucceeded`（`serial 3..7`，`sourceFireIds` `S1.E2.A.R4.7..11`）+ `AllSeatedRaised`（`serial 8`，成员 `guest.01..05`）；`seat.06` 为 `NoRaiseRecord`（`guestId=seat.06`、`cupId=cup.06`）；`cup.06` 有主已落碟（`anomaly=false`、标签“已落碟”、单位四元数）；持久锁仅保留 6 条 `A.R3|{"seat":"seat.xx","self":"cup.xx"}|...`。
- **再响 6/6**：`snap.0002`、`round=2`、`main`、`resultHash = 035e3c6ff4b567c3cda321a48f9fd40da98b30e222418f33d41b9f069cb73907`。10 个 trace 步 / 16 条 eventLog；相同规则内容保留 6 条 `A.R3` 触发锁（`AlreadyTriggered` 不重复触发）；`A.R4` 重新按 `BellRung` 触发，产出 6 条 `RaiseSucceeded`（`serial 3..8`，`sourceFireIds` `S1.E2.A.R4.0..5`，最后一条 `seat.06/cup.06`）+ `AllSeatedRaised`（`serial 9`，6 成员 `guest.01..05,seat.06`）；`seat.06` 为 `Fulfillment/Fulfilled`，`cup.06` 举起 `y=1.99` 且恢复 `nodes.json` 的倾斜四元数、`anomaly=false`/标签“已举杯”；`sandboxComplete=true`、`storyEnding=false`；与 `expect` 逐字段比对（含事件、席位、关系、身份、状态、计数、位姿、哈希、章节、异常、触发锁）0 差异。
- **跨引擎独立变体核对**（只改输入、不改预期）：C# 直接运行并与 TS `RuleEngine` 独立结果核对一致：
  - 规则槽逆序安装：两步哈希与规范顺序完全相同（`ca04…`/`035e…`），证明槽位顺序不影响语义哈希。
  - 两步均删除 `A.R2`：首响 `5/6`、再响仍 `5/6`（`EmptySeatNoLegalLeave`），哈希分别为 `75654845…`/`7d336d7c…`，与 TS 一致，证明不是按案例写死 6/6。
  - 仅改 `A.R4` 中文 `label`：计分/事件不变，第二步哈希变为 `d87250bc…`，与 TS 一致。

### 2.3 独立 v1 完整性检查（按复核报告补齐）

- **分层明确**：
  - **结构验证（全部 6 个必测案例）**：对照 C# 独立规格 `TrustedSpec.RequiredCases` 核对 `cases` 必须为数组、案例 id 非空且唯一、无缺失/额外/重复案例、顺序与 v1 规格一致（`bell-5of6 → combo-a-6of6 → combo-c-three-rings → combo-c-silent-controls → backtrack-recovery → danger-and-safe-ending`）；逐案例核对步数（禁止截断/省略/追加）、`step` 编号、操作签名（规则槽 ID、`gray=`、`unlock=`、`backtrack[...]`、`retainEvidence[...]` 等）、每步预期 `snapshotId` 与 `branchId`。结构校验不依赖 TS 代码。
  - **行为验证（仅已实现案例 `bell-5of6` 与 `combo-a-6of6`）**：每个案例新建干净引擎，从 `initialWorld + engineConfig` 与输入规则/操作独立重放，逐字段比对预期；未实现行为的 4 个案例只做结构校验并在输出中明确注明，不声称其玩法/预期已通过 C# 验证；未覆盖操作（如 `silentOpen`）在已实现案例行为层仍显式失败并标注“未覆盖”。
- **配置漂移拒绝**：`version/seed/limits/eventPriority/poseConstants`、`vocabulary`（对象类型/动作/条件/关系/身份/参数类型/事件/文本令牌）、`grayRules`（G/L/N 完整 AST）、`tolerances`（仅允许 `cupPosePosition`/`cupPoseQuaternion`/`note`；缺失、非数值、负数、NaN/Infinity、超独立上限 `1e-6`、`note` 非字符串、额外未声明键均失败并定位路径）；有效容差只取可信上限内的夹具声明（无效声明回落 0）。
- **负例与合法变体测试**（均实跑通过）：
  - 结构/预期篡改：删 `combo-a-6of6` 整案、删其第 2 步、删 `danger-and-safe-ending` 整案、给 `bell-5of6` 追加第 2 步、追加重复案例、重复替换案例 id、调换案例顺序、改步号、改 `backtrack-recovery` 之外案例（`combo-c-silent-controls`）回溯目标签名、改 `combo-a-6of6` 预期快照/分支 ID 均失败并精确定位；
  - 配置漂移：改 `vocabulary.actions`、改 `grayRules.gray.G.label`、改 `grayRules.gray.L.action.signLegalLeave`、加 `tolerances.extraKey`、`tolerances.note` 置非字符串、删除 `tolerances.cupPoseQuaternion`、`tolerances` 非对象均失败并定位；
  - 行为篡改：改 `combo-a-6of6` 再响 `goal.completion`（实际独立推演为 6）、`cup.06` 四元数 `+2e-6` 失败 / `+5e-7` 通过、删异常记录、删 `triggerLocks`、只改输入规则 `A.R4` `label`（结构仍合法）只触发哈希差异不改变计分；未覆盖动作 `Follow`/`Face` 报 `ACTION_NOT_COVERED:*`；
  - 布尔差异提示修正：篡改 `chapter.sandboxComplete` 与嵌套 `milestones.everFiveResolved` 报告 `value` 差异与“值不一致：expected=false actual=true”，不再误报“类型不一致：expected=boolean actual=boolean”；
  - 合法变体：`tolerances.note` 合法字符串、更紧容差 `5e-7` + 位姿偏移 `4e-7`、修改非规格案例标题均通过；槽位逆序/删规则/改中文 label 独立推演与 TS 一致。

## 3. 实现内容（纯 C# 可复用逻辑）

| 文件 | 职责 |
| --- | --- |
| `src/Mixiang.Rules/CanonicalJson.cs` | 对齐 JS `JSON.stringify`/`stableStringify` 的规范 JSON 与 SHA-256：对象键 Ordinal 递归排序、数组保序、仅转义 `"`/`\`/控制字符、非 ASCII 中文与 `≥≠≤` 字面 UTF-8。 |
| `src/Mixiang.Rules/WorldState.cs` | 世界状态、关系、轮次统计、异常/冲突、证明日志、规范化与 `ToHashJson`（对应 `normalizeWorld`/`worldForHash`）。 |
| `src/Mixiang.Rules/Rules.cs` | 规则 AST 解析、实体解析、条件求值（`Existence`/`Property`/`Count`/`Relation` 含未绑定变量通用展开/`Streak`）、`Belong` 的 `CorrespondsTo` 反向绑定展开、绑定过滤器。 |
| `src/Mixiang.Rules/Core.cs` | 事件、trace、快照、`computeGoal`（六席履约/合法离席/未解决原因）、锚点/最近宾客/冻结位置。 |
| `src/Mixiang.Rules/Engine.cs` | 引擎与事件循环：开轮/敲钟、事件优先级批量排序、**持久规则**（每步与 review 求值、有效绑定集合、触发锁 `rule.id\|stable(env)\|targetKey` 的挂起/接受/解除、`AlreadyTriggered`）、**规则重装锁保留**（仅 id 与 AST 内容不变保留）、规则主体展开/条件/例外、动作计划 `Become`（身份增删、跨类别异常、`Nonexistent` 清举杯）、`SeatAt`（入席/离席校验、同席争抢/一人多席互斥、`self.seat` 自指异常）、`Belong`（归属/解除、`self.owner` 异常、换主清举杯）、`Raise`/`Ring`（同人同杯合并、`AllSeatedRaised`）、身份集合增删与同轮增删互斥、单值属性同值合并/异值互斥冲突、原子提交、步数/绑定/队列上限与精确状态循环保护、ResultHash。 |
| `src/Mixiang.Rules/Poses.cs` | 只读加载 `nodes.json` 的 `rest`/`rotationXYZW`；杯基准位姿（举起 `y+0.385`、`cup.06` 未举起去倾斜单位四元数、无主悬空只在开轮后成立）。 |
| `src/Mixiang.Rules/Chapter.cs` | 章节里程碑/阶段/提示权重/表现相位/警告/原因派生（由真实快照事实与历史推导）。 |
| `src/Mixiang.Rules/Projection.cs` | 把快照投影为夹具 `ExpectedState` 形状（只读观察，不含预期常量）。 |
| `src/Mixiang.Rules/Compare.cs` | 字段级深度比对器：数组顺序、对象键集合、字符串/布尔/null/整数精确比对；仅 `cupPoses.cup.NN.basePosition/baseQuaternion[N]` 使用 `\|expected-actual\| <= 1e-6`；布尔差异按值比较并输出 JSON 路径。 |
| `src/Mixiang.Rules/Verifier.cs` | 独立 v1 规格（完整 `REQUIRED_CASES`、`TRUSTED_VOCABULARY`、`TRUSTED_GRAY_RULES`、配置常量与容差上限）、配置/容差漂移校验、全案例结构校验、S0 + 已实现案例（`bell-5of6`/`combo-a-6of6`）行为逐字段比对。 |
| `tests/Mixiang.Rules.Tests/Program.cs` | 零依赖控制台测试套件（22 项，含负例/合法变体/布尔提示）。 |

确定性要点：所有字典使用 `StringComparer.Ordinal`；事件 `serial` 单次输入内单调递增；同批事件按 `RoundStarted=0/ObserveStarted=0/BellRung=1/RaiseSucceeded=2/AllSeatedRaised=3/Leave=4` 排序并稳定排序；规则按 `id` 排序；`sum/round` 用 JS 风格 `floor(x+0.5)`；不使用时间、随机数、环境 locale 或哈希集合迭代顺序；v1 夹具 ID 为 ASCII，`Ordinal` 与 Node `localeCompare` 结果一致（见边界说明）。

## 4. 未覆盖项与已知边界

1. **结构已验、行为未实现的案例/操作**：`combo-c-three-rings`、`combo-c-silent-controls`、`backtrack-recovery`、`danger-and-safe-ending` 仅由独立 v1 结构校验检查（顺序/步数/签名/快照/分支），其玩法行为预期未在 C# 中重放验证；`silentOpen`、`focus`、`manualLeave`、`retainEvidence`、`clearEvidence`、`backtrack` 与 `activateGray`/`grantUnlocks` 未实现，遇到时显式报未覆盖/抛 `*_NOT_COVERED`。
2. **未覆盖规则能力**：灰色规则 G/L/N 运行时激活/`autoActivateOnProof`/证据槽/证明链/`proofLedger`；动作 `Follow`/`Face`/`Display`/`Become` 的其余分支、`SeatAt` 合法离席灰色签发（代码保留通用路径但未经验证）、`Raise` 的 `remove` 极性；`nearestGuests` 目标并列 `TargetAmbiguous` 与最近宾客并列记录；目标并列/多目标动作；部分冲突/残留席位 `ResidualSeat` 路径。当前遇到未覆盖动作/操作/灰规会显式抛 `*_NOT_COVERED` 或报验证差异，而不是假装通过。
3. **条件覆盖**：`Relation` 绑定展开已由 `combo-a-6of6` 的 `A.R3`（`CorrespondsTo` + `binding seat`）实际验证；`Existence`/`Property`/`Count`/`Streak` 由 S0/`bell-5of6`/组合 A 及变体覆盖；旧草稿字符串 identity 值兼容分支未单独测试。
4. **排序边界**：v1 夹具对象/规则/冲突 ID 全为 ASCII，C# 用 `Ordinal` 与 Node `localeCompare` 结果一致；未实现 JS `localeCompare` 的 ICU 排序仿真，也未对含大小写/标点/非 ASCII ID 的未来夹具做跨语言排序验证（与 `replay/README.md` 的已知边界一致）。
5. **哈希浮点边界**：当前 ResultHash 载荷只含整数/布尔/字符串/null；`StableJson` 对非哈希浮点字段只做调试用最短往返近似，不作为已验证的 JS 浮点格式实现。
6. **章节与表现**：`Chapter.cs` 按 `chapter.ts` 公式实现阶段/权重/提示；本机字段验证覆盖 `prologue`（S0）、`retain`（bell 首响）与组合 A 的 `retain`/沙盒 6/6 分支；其余结局/自由实验/警告文本/多回溯历史路径未在 C# 实测。
7. **平台与 Unity**：仅在 macOS arm64 + .NET 10.0.405 控制台实测；未在 Unity EditMode/PlayMode、Windows、Linux、移动端或 IL2CPP/AOT 下运行；未验证 Unity 侧 JSON 库、`Quaternion` 符号/手性/坐标转换或动画插值；未测性能/内存与多线程。
8. **写入边界**：C# 侧只读冻结夹具与 `nodes.json`，不提供重新生成/覆盖夹具命令，也保留原有 TS 夹具、玩法、美术与编辑器不变。

## 5. 原有 TS 回归复跑（本次未改动原玩法/夹具/美术/系统配置）

```sh
cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine
node --version          # v26.13.0
npm test                # 86 passed, 0 failed
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项，0 差异
```

C# 改动全部位于 `rule-engine/csharp/`；SDK 位于临时目录且未入库，`bin/`、`obj/` 由 `.gitignore` 排除；未推送远端。
