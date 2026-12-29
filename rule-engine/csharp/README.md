# 《谜向》首个独立 C# 规则验证（S0 + `bell-5of6` 首响）

本目录是独立于 TypeScript 引擎的纯 C# 规则核心与验证程序，用于回答“同一份冻结夹具，能否由 C# 从输入独立推演出同样的状态、计分、事件顺序、杯位姿与 ResultHash”。它只读冻结 JSON（`../test/fixtures/cross-engine/v1/replay-suite.json` 与 `../editor/public/runtime/nodes.json`），不含任何预期代算或硬编码解法；所有预期仅用于最后的字段级比对。

> **运行边界**：这里是 **.NET 10 控制台程序** 的实测结果，**不是 Unity 运行结果**。本机没有安装 Unity，未启动 Unity Editor、未运行 EditMode/PlayMode 测试，也未验证 Unity 的 `JsonUtility`/Newtonsoft/坐标手性差异。

## 1. 可复现环境与命令

### 1.1 本机实测环境

- macOS 26.6.2（arm64）；项目基线 `b91a2ab`。
- 本机原本没有 `dotnet` / `mono` / `csc` / `msbuild`。
- 从微软官方发布源取得 **受支持的 .NET 10 LTS** 便携 SDK：`dotnet-sdk-10.0.405-osx-arm64.tar.gz`（运行时 `Microsoft.NETCore.App 10.0.16`），解压到项目外的 `mktemp` 目录；不安装到系统目录、不用 `sudo`、不改全局配置或 shell 启动文件、不安装 Unity。
- 官方摘要核对：从 `https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json` 读取 `sdk.files[rid=osx-arm64]` 的 `url` 与 `hash`（SHA-512），下载后执行 `shasum -a 512 -c` 通过再解压。
- 实测下载文件的官方 SHA-512：
  `4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543`

### 1.2 从零复现（SDK 放在项目外、显式路径调用、禁用遥测）

```sh
SDKDIR=$(mktemp -d /tmp/mixiang-dotnet-sdk.XXXXXX)
curl -fsSL https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json -o "$SDKDIR/releases.json"
# 从 releases.json 核对当前 10.0 LTS 的 osx-arm64 SDK url/hash；本次对应：
curl -fL https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-osx-arm64.tar.gz -o "$SDKDIR/sdk.tar.gz"
echo "4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543  $SDKDIR/sdk.tar.gz" | shasum -a 512 -c -
mkdir -p "$SDKDIR/dotnet" "$SDKDIR/home"
tar -xzf "$SDKDIR/sdk.tar.gz" -C "$SDKDIR/dotnet"

export DOTNET_ROOT="$SDKDIR/dotnet"
export PATH="$SDKDIR/dotnet:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_CLI_HOME="$SDKDIR/home"
export NUGET_PACKAGES="$SDKDIR/nuget"
"$SDKDIR/dotnet/dotnet" --version

cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine/csharp
"$SDKDIR/dotnet/dotnet" run --project tests/Mixiang.Rules.Tests/Mixiang.Rules.Tests.csproj -c Release
```

- 项目零 NuGet 依赖（只用 BCL 的 `System.Text.Json`、`System.Security.Cryptography`），`dotnet build/run` 仅使用 SDK 自带包，不访问第三方包源；`bin/`、`obj/` 已在 `.gitignore` 排除。
- 测试程序支持可选参数 `--fixture <path> --manifest <path>`；默认从当前目录/程序目录向上查找仓库内的冻结夹具与 `nodes.json`。
- 退出码：全部测试通过返回 0，任一失败返回 1；每条差异打印精确 JSON 路径、expected、actual。

### 1.3 实测结果（本次）

```text
PASS  canonical_json_matches_js_stringify_escaping
PASS  fixture_is_frozen_and_verifier_does_not_write
PASS  verify_s0_and_bell_full_field_match
PASS  s0_hash_goal_pose_and_chapter
PASS  bell_first_ring_state_scoring_events_poses_hash
PASS  negative_tampered_expected_goal_fails_with_path
PASS  negative_tampered_event_order_fails_with_path
PASS  negative_tampered_hash_and_seat_reason_fails_with_path
PASS  negative_tampered_pose_and_tolerance_boundary
PASS  negative_relaxed_tolerance_rejected_by_independent_spec
PASS  negative_input_rule_change_localizes_differences
PASS  negative_chinese_label_change_changes_result_hash
PASS  negative_schema_version_and_s0_tamper_rejected
PASS  uncovered_cases_and_operations_are_explicit

tests: 14 passed, 0 failed, 14 total
verify: ok=True checked=852 (initial=291, bell-5of6=542) diffs=0 tolerances=(1E-06, 1E-06)
```

- 独立 C# 推演 **S0 初态**：`snap.0000`、完成度 `0/6`、`resultHash = c3477da0a9302feafdbd912aef5bc15d7e72c9ce2b82f770f24ba3ee0a0456c1`、`cup.06` 落碟 `[0,1.605,2.0199999809265137]` / 单位四元数 `[0,0,0,1]`、章节 `prologue`、黑雾/云海/交叠 `72/28/0`；与 `initialState` 291 项字段比对 0 差异。
- 独立 C# 推演 **`bell-5of6` 首响**：从 `operation.rules` 的基线规则 `F.base` 推演，`snap.0001`、`round=1`、`5/6`、`resultHash = 740341b3f4bcfca4977cdaca2bbe5dbb48c7032480d507e12e15c338180353dd`；9 个 trace 步 / 14 条 eventLog；事件 `serial` 顺序为 `1 RoundStarted → 2 BellRung → 3..7 RaiseSucceeded(guest.01..05) → 8 AllSeatedRaised`（`sourceFireIds` 为 `S1.E2.F.base.0..4`）；`seat.06` 为 `EmptySeatNoLegalLeave`，`cup.01..05` 举起 `y=1.99`，`cup.06` 悬空异常（基准仍 `1.605`、去倾斜单位四元数、标签“悬空异常（无主）”），章节 `retain`（`58/42/0`）；与 `expect` 542 项字段比对 0 差异。
- 夹具只读未被改写：前后 SHA-256 均为 `63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`，mtime 未变；`nodes.json` 未被写入。

## 2. 实现内容（可复用纯 C# 逻辑）

| 文件 | 职责 |
| --- | --- |
| `src/Mixiang.Rules/CanonicalJson.cs` | 对齐 JS `JSON.stringify`/`stableStringify` 的规范 JSON 写入与 SHA-256：对象键 Ordinal 递归排序、数组保序、仅转义 `"`/`\`/控制字符、非 ASCII 中文与 `≥≠≤` 字面 UTF-8（不转成 `\uXXXX`）；规范字符串单测含中文、`<>&'`、`\u0001` 与科学计数法 |
| `src/Mixiang.Rules/WorldState.cs` | 世界状态、关系、轮次统计、证明日志、对象/关系/统计的序列化与 `Normalize`（对应 `normalizeWorld`/`worldForHash`） |
| `src/Mixiang.Rules/Rules.cs` | 规则 AST 读取（`RuleDef`/`SubjectSelector`/`EventTrigger`/`Condition`/`ActionDef`/全部 `EntityExpr` 种类）、实体解析、条件求值（`Existence`/`Property`/`Count`/`Relation`/`Streak`） |
| `src/Mixiang.Rules/Core.cs` | 事件实例、trace、快照、`computeGoal`（六席履约/合法离席/未解决原因）、席位与锚点查询、开轮冻结位置 |
| `src/Mixiang.Rules/Engine.cs` | 引擎与事件循环：`ring` 开轮、`RoundStarted`/`BellRung` 入队、事件优先级批量排序、规则主体展开/触发匹配/条件过滤/例外、动作计划（`Raise` 归属/席位/对应杯校验、`Ring`）、同人同杯合并、`RaiseSucceeded`、`AllSeatedRaised`、举杯记录剪枝、轮次计数/连续与累计统计、步数/绑定/队列上限与精确状态循环保护、原子提交、ResultHash |
| `src/Mixiang.Rules/Poses.cs` | 只读加载 `nodes.json` 的 `rest`/`rotationXYZW`；按 `three3d-core.js` 规则计算杯基准位姿（举起 `y+0.385`、`cup.06` 未举起去倾斜单位四元数、无主悬空只在开轮后成立） |
| `src/Mixiang.Rules/Chapter.cs` | 章节里程碑/阶段/提示权重/表现相位/警告/原因派生（由真实快照事实与历史推导） |
| `src/Mixiang.Rules/Projection.cs` | 把快照投影为夹具 `ExpectedState` 形状（只读观察，不含预期常量） |
| `src/Mixiang.Rules/Compare.cs` | 字段级深度比对器：数组顺序、对象键集合、字符串/布尔/null/整数精确比对；仅 `cupPoses.cup.NN.basePosition/baseQuaternion[N]` 使用 `|expected-actual| <= 1e-6`（`>` 失败）并输出 JSON 路径 |
| `src/Mixiang.Rules/Verifier.cs` | 独立规格常量（`schemaVersion`、`version/seed/limits/eventPriority/poseConstants`、容差可信上限 `1e-6`）、配置校验、从 `initialWorld`+`engineConfig` 重建引擎、S0 与 `bell-5of6` 逐字段比对 |
| `tests/Mixiang.Rules.Tests/Program.cs` | 零依赖控制台测试套件（14 项） |

确定性要点：所有字典使用 `StringComparer.Ordinal`；事件 `serial` 单次输入内单调递增；同批事件按 `RoundStarted=0/ObserveStarted=0/BellRung=1/RaiseSucceeded=2/AllSeatedRaised=3/Leave=4` 排序并在同优先级按键与创建顺序稳定排序；规则按 `id` 排序；`sum/round` 用 JS 风格 `floor(x+0.5)`（避免 C# 银行家舍入）；不使用时间、随机数、环境 locale 或哈希集合迭代顺序。v1 夹具中规则/对象/异常 ID 均为 ASCII，`Ordinal` 与 Node 的 `localeCompare` 结果一致（见下方边界说明）。

## 3. 负例与独立推演证据

- **预期篡改定位**：分别改 `goal.completion`、交换 `events.dispatched[0]/[1]`、改 `resultHash` 与 `seat.06.reason`、改 `cup.06` 位姿 `+0.005`、改 `initialState.resultHash`、置 `schemaVersion=2`、删空 `cases`，校验均失败并报告 `$.cases[0].steps[0].expect...` / `$.initialState.resultHash` / `$.schemaVersion` / `$.cases` 路径。
- **容差边界**：位姿 `+5e-7` 通过、`+2e-6` 失败并定位到 `$.cases[0].steps[0].expect.cupPoses.cup.06.basePosition[1]`；非位姿计数 `raiseRecords` 改 4 直接失败（无容差）。
- **独立可信上限**：把夹具 `tolerances.cupPosePosition` 放宽到 `0.01` 并把位姿改 `+0.005`，同时报 `$.tolerances.cupPosePosition` 配置失败与位姿字段失败（有效容差取 `min(夹具, 1e-6)`；负容差同样被拒）。
- **不是用预期算答案**：
  - 只改输入规则 `F.base` 的主体筛选 `seated: seated → unseated`，预期不动：实际推演完成度变为 0、事件不再派发、哈希变化，校验报告 `...expect.goal.completion`（actual=0）、`...expect.resultHash` 与事件派发差异路径；
  - 只改输入规则中文 `label`（语义不变）：计分不变，但包含非 ASCII 字面 UTF-8 的 ResultHash 改变并定位 `...expect.resultHash`，证明哈希确实由输入规则 AST 计算且与 JS 规范化一致。
- **未覆盖项显式失败**：把首步操作改为 `silentOpen` 报 `$.cases[0].steps[0].operation.op` 未覆盖；把动作改为 `Belong` 报 `$.cases[0].steps[0].operation` `ACTION_NOT_COVERED:Belong`，不会静默给出错值。

## 4. 未覆盖项与已知边界（明确标明）

1. **未覆盖案例/操作**：只验证 S0 与 `bell-5of6` 首响；其余 5 个案例 / 26 个操作（`combo-a-6of6`、`combo-c-three-rings`、`combo-c-silent-controls`、`backtrack-recovery`、`danger-and-safe-ending`）以及 `silentOpen`、`focus`、`manualLeave`、`retainEvidence`、`clearEvidence`、`backtrack` 均未在 C# 中实现/验证。
2. **未覆盖规则能力**：持续规则（`trigger` 为 null）、灰色规则 G/L/N 与 `activateGray`/`grantUnlocks`、`autoActivateOnProof`、证据槽/`proofLedger`/证明链自动激活；动作 `Belong`/`SeatAt`/`Follow`/`Face`/`Display`/`Become`、`Raise` 的 `remove` 极性；目标并列（`TargetAmbiguous`/最近宾客并列）、同轮互斥冲突与冲突记录、席位争抢/入席离席冲突、自指（自举杯/自属于/自入席）、身份增删、ResidualSeat 异常、`nearestGuests` 的并列记录等。当前遇到未覆盖动作/操作/持久规则/灰色规则会显式抛 `*_NOT_COVERED` 或报验证差异，而不是假装通过。
3. **条件覆盖**：`Existence`/`Property`/`Count`/`Relation`（无绑定变量）/`Streak` 已实现但仅由 S0/`bell-5of6` 的无条件路径实际验证；`Relation` 条件两侧含未绑定变量的展开、`binding` 过滤器分支等未覆盖并显式拒绝；旧草稿字符串 identity 值兼容分支未单独测试。
4. **配置校验范围**：C# 独立校验核对了 `schema/schemaVersion/version/seed/limits/eventPriority/poseConstants/tolerances` 上限与 `nodes.json` 的 `cup.06 rest.y`；`engineConfig.grayRules` 完整 AST 与 `vocabulary` 逐项配置校验未在 C# 重做（保持现有 TS `replay/spec.ts` 规格为准）。
5. **排序边界**：v1 夹具对象/规则/冲突 ID 全为 ASCII，C# 用 `Ordinal` 与 Node `localeCompare` 结果一致；未实现 JS `localeCompare` 的 ICU 排序仿真，也未对含大小写/标点/非 ASCII ID 的未来夹具做跨语言排序验证（与 `replay/README.md` 的已知边界一致）。
6. **哈希浮点边界**：当前 ResultHash 载荷只含整数/布尔/字符串/null；`StableJson` 对非哈希浮点字段只做调试用最短往返近似，不作为已验证的 JS 浮点格式实现。
7. **章节与表现**：`Chapter.cs` 按 `chapter.ts` 公式实现了全部阶段分支，但只有 `prologue`（S0）与 `retain`（首响）经字段级验证；结局/自由实验/警告文本/多分支历史回溯路径未在 C# 实测。
8. **平台与 Unity**：仅在 macOS arm64 + .NET 10.0.405 控制台实测；未在 Unity EditMode/PlayMode、Windows、Linux、移动端或 IL2CPP/AOT 下运行；未验证 Unity 侧 JSON 库、`Quaternion` 符号/手性/坐标转换或动画插值；未测性能/内存与多线程。
9. **写入边界**：C# 侧只读冻结夹具与 `nodes.json`，不提供重新生成/覆盖夹具命令，也保留原有 TS 夹具、玩法、美术与编辑器不变。

## 5. 原有 TS 回归复跑（本次未改动原玩法/夹具/美术）

```sh
cd /Users/xxxxzluo/games/projects/undefined-sea-game-design/rule-engine
node --version          # v26.13.0
npm test                # 86/86 通过
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24,774 项，0 差异
```

C# 新增文件全部位于 `rule-engine/csharp/`；SDK 位于临时目录且未入库，`bin/`、`obj/` 由 `.gitignore` 排除，未推送远端。
