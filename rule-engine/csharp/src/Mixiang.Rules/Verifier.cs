using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mixiang.Rules;

/// <summary>独立版本化验收规格的 C# 侧完整常量（对应 replay/spec.ts），不读取被测夹具来自定通过标准。</summary>
public static class TrustedSpec
{
    public const string FixtureSchema = "mixiang.cross-engine.replay-suite";
    public const int FixtureSchemaVersion = 1;
    public const double TrustedCupPosePositionToleranceMax = 1e-6;
    public const double TrustedCupPoseQuaternionToleranceMax = 1e-6;
    public const int TrustedVersion = 1;
    public const int TrustedSeed = 20261229;

    /// <summary>已实现行为验证的案例；其它必测案例只做独立结构校验。</summary>
    public static readonly string[] CoveredCaseIds =
    [
        "bell-5of6",
        "combo-a-6of6",
        "combo-c-three-rings",
        "combo-c-silent-controls",
        "backtrack-recovery",
        "danger-and-safe-ending",
    ];

    private const string TrustedGrayRulesJson =
        """{"gray.G":{"id":"gray.G","ownerKind":"gray","label":"每当回合开始且已证明的主人不是不存在者，该主人成为宾客。","subject":{"kind":"provenMaster"},"conditions":[{"kind":"Property","target":{"kind":"self"},"property":"identity","op":"notContains","value":"Nonexistent"}],"trigger":{"event":"RoundStarted"},"autoActivateOnProof":true,"action":{"kind":"Become","polarity":"add","identity":"Guest"}},"gray.L":{"id":"gray.L","ownerKind":"gray","label":"已入席的不存在者离开所在席。","subject":{"kind":"type","identity":"Nonexistent","seated":"seated"},"conditions":[],"action":{"kind":"SeatAt","polarity":"remove","target":{"kind":"seatOf","of":{"kind":"self"}},"signLegalLeave":true}},"gray.N":{"id":"gray.N","ownerKind":"gray","label":"每当合法离席，该宾客成为不存在者。","subject":{"kind":"eventSubject"},"conditions":[],"trigger":{"event":"Leave","legal":true},"action":{"kind":"Become","polarity":"add","identity":"Nonexistent"}}}""";

    private const string TrustedVocabularyJson =
        """{"objectTypes":["Guest","Seat","Cup","Bell","Badge","Reflection","Operator","Banquet"],"actions":["Belong","SeatAt","Follow","Face","Display","Ring","Raise","Become"],"conditions":["Event","Existence","Property","Count","Relation","Streak"],"relations":["BelongsTo","SeatedAt","CorrespondsTo","NearestTo","Observes","Reflects"],"identities":["Guest","MissingWarden","Autonomous","Operator","Nonexistent"],"parameterTypes":["Bool","BoundedInt","Enum","ObjectRef","ObjectSet","IdentitySet","TextToken","EventRef"],"events":["RoundStarted","BellRung","ObserveStarted","RaiseSucceeded","AllSeatedRaised","Leave"],"textTokens":["Blank","OperatorName"]}""";

    public static JsonObject TrustedLimits() => new()
    {
        ["maxSteps"] = 64,
        ["maxBindingsPerRule"] = 32,
        ["maxQueue"] = 128,
    };

    public static JsonObject TrustedEventPriority() => new()
    {
        ["RoundStarted"] = 0,
        ["ObserveStarted"] = 0,
        ["BellRung"] = 1,
        ["RaiseSucceeded"] = 2,
        ["AllSeatedRaised"] = 3,
        ["Leave"] = 4,
    };

    public static JsonObject TrustedVocabulary() => JsonNode.Parse(TrustedVocabularyJson)!.AsObject();

    public static JsonObject TrustedGrayRules() => JsonNode.Parse(TrustedGrayRulesJson)!.AsObject();

    public static JsonObject TrustedPoseConstants() => new()
    {
        ["raiseLift"] = 0.385,
        ["anomalyLift"] = 0.34,
        ["anomalyBob"] = 0.05,
        ["anomalySwayX"] = 0.03,
        ["anomalySwayZ"] = 0.025,
        ["cup06RestY"] = 1.605,
    };

    public sealed class RequiredCaseSpec
    {
        public required string Id { get; init; }
        public required int StepCount { get; init; }
        public required string[] StepSignatures { get; init; }
        public required string[] ExpectedSnapshots { get; init; }
        public required string[] ExpectedBranchIds { get; init; }
    }

    public static readonly RequiredCaseSpec[] RequiredCases =
    [
        new()
        {
            Id = "bell-5of6",
            StepCount = 1,
            StepSignatures = ["ring[F.base,null,null,null]"],
            ExpectedSnapshots = ["snap.0001"],
            ExpectedBranchIds = ["main"],
        },
        new()
        {
            Id = "combo-a-6of6",
            StepCount = 2,
            StepSignatures = ["ring[A.R1,A.R2,A.R3,A.R4]", "ring[A.R1,A.R2,A.R3,A.R4]"],
            ExpectedSnapshots = ["snap.0001", "snap.0002"],
            ExpectedBranchIds = ["main", "main"],
        },
        new()
        {
            Id = "combo-c-three-rings",
            StepCount = 1,
            StepSignatures = ["ring[C.R1,C.R2,C.R3,C.R4]"],
            ExpectedSnapshots = ["snap.0001"],
            ExpectedBranchIds = ["main"],
        },
        new()
        {
            Id = "combo-c-silent-controls",
            StepCount = 7,
            StepSignatures =
            [
                "ring[C.R1,C.R2,C.R3,C.R4]",
                "backtrack[snap.0001]",
                "silentOpen[C.R1,C.R2,C.R3,C.R4]",
                "backtrack[snap.0001]",
                "silentOpen[C.R1,null,C.R3,C.R4]",
                "backtrack[snap.0001]",
                "silentOpen[C.R1,C.R2,C.R3,null]",
            ],
            ExpectedSnapshots =
            [
                "snap.0001", "snap.0001", "snap.0002", "snap.0001", "snap.0003", "snap.0001", "snap.0004",
            ],
            ExpectedBranchIds =
            [
                "main", "main", "main", "main", "branch:snap.0003", "main", "branch:snap.0004",
            ],
        },
        new()
        {
            Id = "backtrack-recovery",
            StepCount = 6,
            StepSignatures =
            [
                "ring[A.R1,A.R2,A.R3,A.R4]",
                "retainEvidence[cup.06]",
                "ring[A.R1,A.R2,A.R3,A.R4]",
                "backtrack[snap.0001]",
                "ring[A.R1,A.R2,A.R3,A.R4]",
                "backtrack[snap.0002]",
            ],
            ExpectedSnapshots =
            [
                "snap.0001", "snap.0001", "snap.0002", "snap.0001", "snap.0003", "snap.0002",
            ],
            ExpectedBranchIds =
            [
                "main", "main", "main", "main", "branch:snap.0003", "main",
            ],
        },
        new()
        {
            Id = "danger-and-safe-ending",
            StepCount = 10,
            StepSignatures =
            [
                "ring[F.base,null,null,null]",
                "retainEvidence[cup.06]",
                "ring[F.base,F.nearest,null,null]",
                "ring[F.base,F.seatOwner.belong,F.seatOwner.followSeatMaster,F.seatOwner.followInputSource]",
                "ring[F.base,F.reflection,null,null]",
                "ring[F.base,F.proof,null,null]",
                "ring[F.base,null,null,null]",
                "ring[F.base,F.danger,null,null]",
                "ring[F.base,F.danger,null,null]",
                "ring[F.base,F.ruling,null,null]+gray=gray.L,gray.N+unlock=become:Nonexistent",
            ],
            ExpectedSnapshots =
            [
                "snap.0001", "snap.0001", "snap.0002", "snap.0003", "snap.0004",
                "snap.0005", "snap.0006", "snap.0007", "snap.0008", "snap.0009",
            ],
            ExpectedBranchIds = ["main", "main", "main", "main", "main", "main", "main", "main", "main", "main"],
        },
    ];

    public static string RuleSlotsSignature(JsonNode? rules)
    {
        if (rules is not JsonArray arr) return "<no-rules>";
        var parts = new List<string>();
        foreach (var rule in arr)
        {
            if (rule is null) parts.Add("null");
            else if (rule is JsonObject ro && ro["id"] is JsonValue idv && idv.TryGetValue<string>(out var id)) parts.Add(id);
            else parts.Add("?");
        }
        return string.Join(",", parts);
    }

    public static string OperationSignature(JsonNode? raw)
    {
        if (raw is not JsonObject op) return "<invalid>";
        var kind = op["op"] is JsonValue kv && kv.TryGetValue<string>(out var ks) ? ks : null;
        if (kind is "ring" or "silentOpen")
        {
            var sig = $"{kind}[{RuleSlotsSignature(op["rules"])}]";
            var gray = op["activateGray"] is JsonArray ga ? ga.Select(x => NodeToText(x)).ToList() : [];
            var unlocks = op["grantUnlocks"] is JsonArray ua ? ua.Select(x => NodeToText(x)).ToList() : [];
            if (gray.Count > 0) sig += $"+gray={string.Join(",", gray)}";
            if (unlocks.Count > 0) sig += $"+unlock={string.Join(",", unlocks)}";
            return sig;
        }
        if (kind == "backtrack") return $"backtrack[{NodeToText(op["toSnapshot"])}]";
        if (kind == "retainEvidence")
        {
            var objectId = (op["evidence"] as JsonObject)?["objectId"];
            return $"retainEvidence[{NodeToText(objectId)}]";
        }
        if (kind == "focus") return $"focus[{NodeToText(op["targetId"])}]";
        if (kind == "manualLeave") return $"manualLeave[{NodeToText(op["guestId"])}@{NodeToText(op["seatId"])}]";
        if (kind == "clearEvidence") return "clearEvidence";
        return NodeToText(raw["op"]);
    }

    private static string NodeToText(JsonNode? node)
    {
        if (node is null) return "undefined";
        if (node is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        return node.ToJsonString();
    }

    public static bool IsCaseCovered(string caseId) => CoveredCaseIds.Contains(caseId, StringComparer.Ordinal);
}

public sealed class VerificationResult
{
    public bool Ok => Diffs.Count == 0;
    public List<FieldDiff> Diffs { get; init; } = [];
    public int Checked { get; init; }
    public int InitialChecked { get; set; }
    public int InitialWorldChecked { get; set; }
    public int BellChecked { get; set; }
    public int ComboAChecked { get; set; }
    public int ComboCThreeRingsChecked { get; set; }
    public int ComboCSilentControlsChecked { get; set; }
    public int BacktrackRecoveryChecked { get; set; }
    public int DangerAndSafeEndingChecked { get; set; }
    public int StructureChecked { get; set; }
    public int ConfigChecked { get; set; }
    public double CupPosePositionTolerance { get; init; }
    public double CupPoseQuaternionTolerance { get; init; }
    public List<string> Notes { get; init; } = [];
}

public static class ReplayVerifier
{
    public const string DefaultFixtureRelativePath = "rule-engine/test/fixtures/cross-engine/v1/replay-suite.json";
    public const string DefaultManifestRelativePath = "rule-engine/editor/public/runtime/nodes.json";

    public static JsonNode LoadJsonFile(string path)
    {
        return JsonNode.Parse(File.ReadAllText(path)) ?? throw new FormatException($"空 JSON：{path}");
    }

    public static VerificationResult VerifyFiles(string fixturePath, string manifestPath)
    {
        var fixture = LoadJsonFile(fixturePath);
        var manifest = PoseManifest.Load(manifestPath);
        return VerifyFixture(fixture, manifest);
    }

    private static void AddDiff(List<FieldDiff> diffs, string path, string kind, string expected, string actual, string message)
    {
        diffs.Add(new FieldDiff
        {
            Path = path,
            Kind = kind,
            Expected = expected,
            Actual = actual,
            Message = message,
        });
    }

    private static string PreviewNode(JsonNode? node)
    {
        if (node is null) return "<missing>";
        var text = node.ToJsonString();
        return text.Length > 240 ? text[..237] + "..." : text;
    }

    public static VerificationResult VerifyFixture(JsonNode fixture, PoseManifest manifest)
    {
        var root = fixture.AsObject();
        var diffs = new List<FieldDiff>();
        var notes = new List<string>
        {
            "验证分层：全部 6 个必测案例执行独立 v1 结构校验（顺序/步数/步序/操作签名/快照/分支）；行为重放与字段比对覆盖全部 6 个案例 bell-5of6、combo-a-6of6、combo-c-three-rings、combo-c-silent-controls、backtrack-recovery、danger-and-safe-ending，共 27 个操作。",
            "C# 行为重放覆盖回溯分叉/证据保留/跨分支隔离、证明链与灰规 G/L/N、危险 6/6 与安全 LegalLeave 结局，以及 initialWorld 全树自洽校验（含未知字段检测）；Unity 运行仍未覆盖。",
        };
        var configChecked = 0;
        var structureChecked = 0;

        // 1) schema / schemaVersion：不兼容版本直接失败，不做静默迁移。
        var schemaResult = JsonComparer.Compare(JsonValue.Create(TrustedSpec.FixtureSchema), root["schema"], "$.schema", 0, 0);
        diffs.AddRange(schemaResult.Diffs);
        var versionResult = JsonComparer.Compare(JsonValue.Create(TrustedSpec.FixtureSchemaVersion), root["schemaVersion"], "$.schemaVersion", 0, 0);
        diffs.AddRange(versionResult.Diffs);
        if (diffs.Count > 0)
        {
            return new VerificationResult { Diffs = diffs, Checked = schemaResult.Checked + versionResult.Checked, Notes = notes };
        }

        // 2) 关键配置与独立可信上限（不信任夹具自报标准）。
        void CheckConfig(JsonNode? expected, JsonNode? actual, string path)
        {
            var res = JsonComparer.Compare(expected, actual, path, 0, 0);
            diffs.AddRange(res.Diffs);
            configChecked += res.Checked;
        }
        var cfg = root["engineConfig"] as JsonObject ?? new JsonObject();
        CheckConfig(JsonValue.Create(TrustedSpec.TrustedVersion), cfg["version"], "$.engineConfig.version");
        CheckConfig(JsonValue.Create(TrustedSpec.TrustedSeed), cfg["seed"], "$.engineConfig.seed");
        CheckConfig(TrustedSpec.TrustedLimits(), cfg["limits"], "$.engineConfig.limits");
        CheckConfig(TrustedSpec.TrustedEventPriority(), cfg["eventPriority"], "$.engineConfig.eventPriority");
        CheckConfig(TrustedSpec.TrustedVocabulary(), cfg["vocabulary"], "$.engineConfig.vocabulary");
        CheckConfig(TrustedSpec.TrustedGrayRules(), cfg["grayRules"], "$.engineConfig.grayRules");
        CheckConfig(TrustedSpec.TrustedPoseConstants(), root["poseConstants"], "$.poseConstants");

        var effectivePos = 0.0;
        var effectiveQuat = 0.0;
        if (root["tolerances"] is not JsonObject tolerancesNode)
        {
            var raw = root["tolerances"];
            AddDiff(diffs, "$.tolerances", raw is null ? "missing" : "type",
                "object { cupPosePosition, cupPoseQuaternion }", PreviewNode(raw), "缺少容差声明对象");
            configChecked += 1;
        }
        else
        {
            foreach (var (key, max, path) in new[]
                     {
                         ("cupPosePosition", TrustedSpec.TrustedCupPosePositionToleranceMax, "$.tolerances.cupPosePosition"),
                         ("cupPoseQuaternion", TrustedSpec.TrustedCupPoseQuaternionToleranceMax, "$.tolerances.cupPoseQuaternion"),
                     })
            {
                JsonNode? raw = tolerancesNode.TryGetPropertyValue(key, out var n) ? n : null;
                var isValid = false;
                double value = 0;
                if (raw is null)
                {
                    AddDiff(diffs, path, "missing", $"有限数值，范围 [0, {max}]", "<missing>",
                        $"容差 {key} 必须为有限数值且在独立可信上限 {max} 内");
                    configChecked += 1;
                }
                else if (raw.GetValueKind() != JsonValueKind.Number)
                {
                    AddDiff(diffs, path, "type", $"有限数值，范围 [0, {max}]", raw.ToJsonString(),
                        $"容差 {key} 必须为有限数值且在独立可信上限 {max} 内");
                    configChecked += 1;
                }
                else
                {
                    value = JsonComparer.AsDouble(raw);
                    if (!double.IsFinite(value))
                    {
                        AddDiff(diffs, path, "value", $"有限数值，范围 [0, {max}]", raw.ToJsonString(),
                            $"容差 {key} 不能是 NaN/Infinity");
                        configChecked += 1;
                    }
                    else if (value < 0)
                    {
                        AddDiff(diffs, path, "value", ">= 0", raw.ToJsonString(), $"容差 {key} 不能为负数");
                        configChecked += 1;
                    }
                    else if (value > max)
                    {
                        AddDiff(diffs, path, "value", $"<= {max}", raw.ToJsonString(),
                            $"容差 {key}={value} 超出独立可信上限 {max}，不得以被测数据放宽通过标准");
                        configChecked += 1;
                    }
                    else
                    {
                        isValid = true;
                        configChecked += 1;
                    }
                }
                if (isValid)
                {
                    if (key == "cupPosePosition") effectivePos = Math.Min(value, max);
                    else effectiveQuat = Math.Min(value, max);
                }
            }
            if (tolerancesNode.TryGetPropertyValue("note", out var noteNode)
                && (noteNode is null || noteNode.GetValueKind() != JsonValueKind.String))
            {
                AddDiff(diffs, "$.tolerances.note", "type", "string", PreviewNode(noteNode), "容差 note 必须为字符串");
                configChecked += 1;
            }
            foreach (var (key, valueNode) in tolerancesNode)
            {
                if (key is "cupPosePosition" or "cupPoseQuaternion" or "note") continue;
                AddDiff(diffs, $"$.tolerances.{key}", "unexpected", "<missing>", PreviewNode(valueNode), "未声明的容差字段");
                configChecked += 1;
            }
        }
        // 位姿常量与冻结 nodes.json 的一致性：cup.06 落碟 y 来自 manifest.rest[1]。
        var manifestCup06RestY = manifest.Get("cup.06").Rest[1];
        if (Math.Abs(manifestCup06RestY - 1.605) > 1e-12)
        {
            AddDiff(diffs, "$.poseConstants.cup06RestY", "value", "1.605",
                manifestCup06RestY.ToString("R", CultureInfo.InvariantCulture),
                "nodes.json 的 cup.06 rest.y 偏离独立规格可信常量 1.605");
            configChecked += 1;
        }

        // 3) 独立 v1 案例结构校验：覆盖全部必测案例，拒绝遗漏/重复/错序/截断/追加/替换。
        ValidateCasesSpec(root, diffs, ref structureChecked);

        // 4) 从夹具 initialWorld + engineConfig 从零重建引擎（不以预期代算）。
        var engineConfig = new EngineConfig
        {
            Version = cfg["version"]?.GetValue<int>() ?? 1,
            Seed = cfg["seed"]?.GetValue<int>() ?? 20261229,
            Limits = new SimulationLimits
            {
                MaxSteps = cfg["limits"]?["maxSteps"]?.GetValue<int>() ?? 64,
                MaxBindingsPerRule = cfg["limits"]?["maxBindingsPerRule"]?.GetValue<int>() ?? 32,
                MaxQueue = cfg["limits"]?["maxQueue"]?.GetValue<int>() ?? 128,
            },
        };
        var initialWorldNode = root["initialWorld"] as JsonObject;
        if (initialWorldNode is null)
        {
            AddDiff(diffs, "$.initialWorld", "missing", "完整 S0 世界", "<missing>", "夹具缺少 initialWorld");
            return new VerificationResult
            {
                Diffs = diffs,
                Checked = configChecked + structureChecked,
                ConfigChecked = configChecked,
                StructureChecked = structureChecked,
                Notes = notes,
            };
        }
        WorldState world;
        try
        {
            world = WorldState.FromJson(initialWorldNode);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or NullReferenceException or ArgumentException or KeyNotFoundException or FormatException)
        {
            AddDiff(diffs, "$.initialWorld", "type", "完整可解析的 S0 世界对象", ex.Message,
                $"initialWorld 结构无法解析：{ex.Message}");
            return new VerificationResult
            {
                Diffs = diffs,
                Checked = configChecked + structureChecked + 1,
                ConfigChecked = configChecked,
                StructureChecked = structureChecked,
                Notes = notes,
            };
        }
        var grayRules = new Dictionary<string, RuleDef>(StringComparer.Ordinal);
        if (cfg["grayRules"] is JsonObject grayObj)
        {
            foreach (var (gid, gnode) in grayObj)
            {
                if (gnode is not null) grayRules[gid] = RuleParser.Parse(gnode);
            }
        }
        var engine = new RuleEngine(world, engineConfig, grayRules);

        // 4b) initialWorld 全树自洽校验：原始夹具 JSON 与引擎重建世界逐叶比对；
        // 模型未识别的字段（例如 objects.*.zzz）会在此处按精确路径报出，绝不静默丢弃。
        var initialWorldCompare = JsonComparer.Compare(root["initialWorld"], engine.GetCurrent().World.ToWorldJson(), "$.initialWorld", 0, 0);
        diffs.AddRange(initialWorldCompare.Diffs);

        // 5) S0 初态字段级比对。
        var actualInitial = Projector.ProjectState(engine, manifest);
        var initialCompare = JsonComparer.Compare(root["initialState"], actualInitial, "$.initialState", effectivePos, effectiveQuat);
        diffs.AddRange(initialCompare.Diffs);

        // 6) 已实现覆盖案例行为验证：逐案例新建引擎、按步独立推演、全字段比对。
        var cases = root["cases"] as JsonArray ?? new JsonArray();
        var bellChecked = 0;
        var comboAChecked = 0;
        var comboCThreeChecked = 0;
        var comboCControlsChecked = 0;
        var backtrackChecked = 0;
        var dangerChecked = 0;
        var behaviorChecked = 0;
        foreach (var required in TrustedSpec.RequiredCases)
        {
            if (!TrustedSpec.IsCaseCovered(required.Id)) continue;
            var caseIndex = -1;
            for (var i = 0; i < cases.Count; i++)
            {
                if (cases[i] is JsonObject c && c["id"] is JsonValue idv && idv.TryGetValue<string>(out var cid) && cid == required.Id)
                {
                    caseIndex = i;
                    break;
                }
            }
            if (caseIndex < 0) continue; // 缺失案例已由结构校验报出。
            if (cases[caseIndex] is not JsonObject caseObj || caseObj["steps"] is not JsonArray steps) continue;
            var caseEngine = new RuleEngine(world, engineConfig, grayRules);
            var caseChecked = 0;
            for (var stepIndex = 0; stepIndex < steps.Count; stepIndex++)
            {
                if (steps[stepIndex] is not JsonObject stepNode) continue;
                var prefix = $"$.cases[{caseIndex}].steps[{stepIndex}]";
                var operation = stepNode["operation"] as JsonObject;
                var opName = operation?["op"] is JsonValue ov && ov.TryGetValue<string>(out var s) ? s : null;
                if (opName is not ("ring" or "silentOpen" or "focus" or "backtrack" or "retainEvidence" or "clearEvidence" or "manualLeave"))
                {
                    AddDiff(diffs, $"{prefix}.operation.op", opName is null ? "missing" : "value", "ring|silentOpen|focus|backtrack|retainEvidence|clearEvidence|manualLeave", opName ?? "<missing>",
                        $"C# 独立行为校验未覆盖该操作：{opName ?? "<missing>"}");
                    behaviorChecked += 1;
                    break;
                }
                var activateGray = (operation!["activateGray"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
                var grantUnlocks = (operation["grantUnlocks"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
                try
                {
                    if (opName == "backtrack")
                    {
                        var toSnapshot = operation["toSnapshot"]?.GetValue<string>() ?? string.Empty;
                        caseEngine.Backtrack(toSnapshot);
                    }
                    else if (opName == "focus")
                    {
                        var hasTarget = operation.TryGetPropertyValue("targetId", out var targetNode);
                        if (!hasTarget)
                        {
                            caseEngine.Focus(null, targetProvided: false);
                        }
                        else if (targetNode is null)
                        {
                            caseEngine.Focus(null);
                        }
                        else if (targetNode is JsonValue targetValue && targetValue.TryGetValue<string>(out var targetId))
                        {
                            caseEngine.Focus(targetId);
                        }
                        else
                        {
                            throw new RuleValidationException([new ValidationIssue { Code = "INVALID_FOCUS_TARGET", Message = $"不能注视目标：{targetNode.ToJsonString()}" }]);
                        }
                    }
                    else if (opName == "retainEvidence")
                    {
                        var evNode = operation["evidence"] as JsonObject ?? new JsonObject();
                        var evOutcome = caseEngine.RetainEvidence(new EvidenceInput
                        {
                            ObjectId = evNode["objectId"]?.GetValue<string>() ?? string.Empty,
                            ConflictType = evNode["conflictType"]?.GetValue<string>(),
                            VisiblePhenomenon = evNode["visiblePhenomenon"]?.GetValue<string>(),
                            SourceSnapshotId = evNode["sourceSnapshotId"]?.GetValue<string>(),
                        });
                        if (!evOutcome.Ok)
                        {
                            throw new InvalidOperationException($"{evOutcome.Code}: {evOutcome.Message}");
                        }
                    }
                    else if (opName == "clearEvidence")
                    {
                        caseEngine.ClearEvidence();
                    }
                    else if (opName == "manualLeave")
                    {
                        caseEngine.ManualLeave(operation["guestId"]?.GetValue<string>(), operation["seatId"]?.GetValue<string>());
                    }
                    else
                    {
                        // 先校验原始草稿再解析，非法草稿不进入推演（与 TS prepareCommand 同层）。
                        var rawRules = operation["rules"] as JsonArray ?? new JsonArray();
                        var baseSnap = caseEngine.GetCurrent();
                        var effectiveUnlocks = baseSnap.Unlocks
                            .Concat(grantUnlocks)
                            .Distinct(StringComparer.Ordinal)
                            .OrderBy(x => x, StringComparer.Ordinal)
                            .ToList();
                        var validationIssues = new List<ValidationIssue>();
                        foreach (var gid in activateGray)
                        {
                            if (gid != "gray.G" && gid != "gray.L" && gid != "gray.N")
                            {
                                validationIssues.Add(new ValidationIssue { Code = "UNKNOWN_GRAY_RULE", Message = $"未知灰色规则：{gid}" });
                            }
                        }
                        foreach (var u in grantUnlocks)
                        {
                            if (u != "become:Nonexistent")
                            {
                                validationIssues.Add(new ValidationIssue { Code = "UNKNOWN_UNLOCK", Message = $"未知解锁令牌：{u}" });
                            }
                        }
                        var draftIssues = DraftValidator.ValidateDraft(rawRules, baseSnap.World, effectiveUnlocks);
                        validationIssues.AddRange(draftIssues);
                        if (validationIssues.Count > 0)
                        {
                            var detail = new JsonObject
                            {
                                ["phase"] = "validation",
                                ["errors"] = new JsonArray(validationIssues.Select(i => (JsonNode?)i.ToJson()).ToArray()),
                            }.ToJsonString();
                            AddDiff(diffs, $"{prefix}.operation", "value", "ok", detail,
                                $"{opName} 重放未成功：草稿校验未通过");
                            behaviorChecked += 1;
                            break;
                        }
                        var ruleSlots = new RuleDef?[rawRules.Count];
                        for (var i = 0; i < rawRules.Count; i++)
                        {
                            ruleSlots[i] = rawRules[i] is null ? null : RuleParser.Parse(rawRules[i]!);
                        }
                        if (opName == "silentOpen") caseEngine.SilentOpen(ruleSlots, activateGray, grantUnlocks);
                        else caseEngine.Ring(ruleSlots, activateGray, grantUnlocks);
                    }
                }
                catch (Exception ex) when (ex is NotSupportedException or SimulationAbortException or RuleValidationException or KeyNotFoundException or FormatException or InvalidOperationException)
                {
                    var detail = ex is RuleValidationException rve
                        ? "validation: " + string.Join("; ", rve.Issues.Select(i => $"{i.Code}@{i.Path ?? i.RuleId ?? "rule"}"))
                        : ex.Message;
                    AddDiff(diffs, $"{prefix}.operation", "value", "C# 已覆盖的推演", detail,
                        $"C# 推演未能覆盖该输入：{detail}");
                    behaviorChecked += 1;
                    break;
                }
                var actual = Projector.ProjectState(caseEngine, manifest);
                var compare = JsonComparer.Compare(stepNode["expect"], actual, $"{prefix}.expect", effectivePos, effectiveQuat);
                diffs.AddRange(compare.Diffs);
                caseChecked += compare.Checked;
            }
            behaviorChecked += caseChecked;
            if (required.Id == "bell-5of6") bellChecked = caseChecked;
            else if (required.Id == "combo-a-6of6") comboAChecked = caseChecked;
            else if (required.Id == "combo-c-three-rings") comboCThreeChecked = caseChecked;
            else if (required.Id == "combo-c-silent-controls") comboCControlsChecked = caseChecked;
            else if (required.Id == "backtrack-recovery") backtrackChecked = caseChecked;
            else if (required.Id == "danger-and-safe-ending") dangerChecked = caseChecked;
        }

        return new VerificationResult
        {
            Diffs = diffs,
            Checked = configChecked + structureChecked + initialWorldCompare.Checked + initialCompare.Checked + behaviorChecked,
            InitialChecked = initialCompare.Checked,
            InitialWorldChecked = initialWorldCompare.Checked,
            BellChecked = bellChecked,
            ComboAChecked = comboAChecked,
            ComboCThreeRingsChecked = comboCThreeChecked,
            ComboCSilentControlsChecked = comboCControlsChecked,
            BacktrackRecoveryChecked = backtrackChecked,
            DangerAndSafeEndingChecked = dangerChecked,
            StructureChecked = structureChecked,
            ConfigChecked = configChecked,
            CupPosePositionTolerance = effectivePos,
            CupPoseQuaternionTolerance = effectiveQuat,
            Notes = notes,
        };
    }

    /// <summary>独立规格核对：必测案例 ID 完整且唯一、顺序/步数/步序/操作签名/快照/分支与 v1 规格一致。</summary>
    private static void ValidateCasesSpec(JsonObject root, List<FieldDiff> diffs, ref int checkedCount)
    {
        if (root["cases"] is not JsonArray cases)
        {
            AddDiff(diffs, "$.cases", root["cases"] is null ? "missing" : "type", "array of required cases",
                PreviewNode(root["cases"]), "cases 必须为数组");
            checkedCount += 1;
            return;
        }
        var requiredIds = TrustedSpec.RequiredCases.Select(c => c.Id).ToList();
        var requiredSet = requiredIds.ToHashSet(StringComparer.Ordinal);
        var indicesById = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var ids = new List<string?>();
        for (var index = 0; index < cases.Count; index++)
        {
            checkedCount += 1;
            if (cases[index] is not JsonObject caseObj)
            {
                ids.Add(null);
                AddDiff(diffs, $"$.cases[{index}]", "type", "object case", PreviewNode(cases[index]), "案例必须为对象");
                continue;
            }
            var idNode = caseObj["id"];
            if (idNode is not JsonValue idv || !idv.TryGetValue<string>(out var id) || string.IsNullOrEmpty(id))
            {
                ids.Add(null);
                AddDiff(diffs, $"$.cases[{index}].id", "type", "non-empty string", PreviewNode(idNode), "案例 id 必须为非空字符串");
                continue;
            }
            ids.Add(id);
            if (!indicesById.TryGetValue(id, out var list))
            {
                list = [];
                indicesById[id] = list;
            }
            list.Add(index);
        }
        foreach (var (id, indices) in indicesById)
        {
            for (var k = 1; k < indices.Count; k++)
            {
                var index = indices[k];
                AddDiff(diffs, $"$.cases[{index}].id", "value",
                    $"唯一案例 id（首次出现在 cases[{indices[0]}]）", id, $"案例 id 重复：{id}");
                checkedCount += 1;
            }
        }
        foreach (var req in TrustedSpec.RequiredCases)
        {
            if (indicesById.ContainsKey(req.Id)) continue;
            AddDiff(diffs, "$.cases", "missing", req.Id, "<missing>", $"缺少 v1 必测案例：{req.Id}");
            checkedCount += 1;
        }
        foreach (var (id, indices) in indicesById)
        {
            if (requiredSet.Contains(id)) continue;
            foreach (var index in indices)
            {
                AddDiff(diffs, $"$.cases[{index}].id", "unexpected", "<missing>", id, $"案例 {id} 不在 v1 必测规格中");
                checkedCount += 1;
            }
        }
        for (var index = 0; index < TrustedSpec.RequiredCases.Length; index++)
        {
            var expectedId = TrustedSpec.RequiredCases[index].Id;
            var actualId = index < ids.Count ? ids[index] : null;
            if (actualId == expectedId) continue;
            AddDiff(diffs, $"$.cases[{index}].id", actualId is null ? "missing" : "value", expectedId, actualId ?? "<missing>",
                $"案例顺序不符合 v1 规格：第 {index + 1} 个应为 {expectedId}");
            checkedCount += 1;
        }

        foreach (var req in TrustedSpec.RequiredCases)
        {
            if (!indicesById.TryGetValue(req.Id, out var indices) || indices.Count == 0) continue;
            var index = indices[0];
            if (cases[index] is not JsonObject caseObj) continue;
            var prefix = $"$.cases[{index}]";
            if (caseObj["steps"] is not JsonArray steps)
            {
                AddDiff(diffs, $"{prefix}.steps", caseObj["steps"] is null ? "missing" : "type", $"array({req.StepCount})",
                    PreviewNode(caseObj["steps"]), $"必测案例 {req.Id} 的 steps 必须为数组");
                checkedCount += 1;
                continue;
            }
            checkedCount += 1;
            if (steps.Count != req.StepCount)
            {
                AddDiff(diffs, $"{prefix}.steps", "value", req.StepCount.ToString(CultureInfo.InvariantCulture),
                    steps.Count.ToString(CultureInfo.InvariantCulture),
                    $"案例 {req.Id} 步数 {steps.Count} 不符合 v1 规格 {req.StepCount}（禁止截断/省略/追加）");
            }
            for (var j = 0; j < steps.Count; j++)
            {
                var stepPrefix = $"{prefix}.steps[{j}]";
                checkedCount += 1;
                if (steps[j] is not JsonObject stepObj)
                {
                    AddDiff(diffs, stepPrefix, "type", "object step", PreviewNode(steps[j]), "步骤必须为对象");
                    continue;
                }
                if (j >= req.StepCount)
                {
                    AddDiff(diffs, $"{stepPrefix}.operation", "unexpected", "<missing>",
                        TrustedSpec.OperationSignature(stepObj["operation"]),
                        $"案例 {req.Id} 多出第 {j + 1} 步，超出 v1 规格");
                    continue;
                }
                var expectedStepNumber = j + 1;
                var stepNodeValue = stepObj["step"];
                var stepNumberOk = stepNodeValue is JsonValue sv && sv.TryGetValue<int>(out var stepNumber) && stepNumber == expectedStepNumber;
                if (!stepNumberOk)
                {
                    AddDiff(diffs, $"{stepPrefix}.step", "value", expectedStepNumber.ToString(CultureInfo.InvariantCulture),
                        PreviewNode(stepNodeValue), $"案例 {req.Id} 第 {j + 1} 步的 step 编号必须为 {expectedStepNumber}");
                }
                var expectedSig = req.StepSignatures[j];
                var actualSig = TrustedSpec.OperationSignature(stepObj["operation"]);
                if (actualSig != expectedSig)
                {
                    AddDiff(diffs, $"{stepPrefix}.operation", "value", expectedSig, actualSig,
                        $"案例 {req.Id} 第 {j + 1} 步操作标识不符合 v1 规格");
                }
                if (stepObj["expect"] is not JsonObject expect)
                {
                    AddDiff(diffs, $"{stepPrefix}.expect", stepObj["expect"] is null ? "missing" : "type", "object expect",
                        PreviewNode(stepObj["expect"]), "步骤缺少预期对象");
                    continue;
                }
                var snap = expect["snapshotId"];
                if (!(snap is JsonValue snv && snv.TryGetValue<string>(out var snapStr) && snapStr == req.ExpectedSnapshots[j]))
                {
                    AddDiff(diffs, $"{stepPrefix}.expect.snapshotId", "value", req.ExpectedSnapshots[j], PreviewNode(snap),
                        $"案例 {req.Id} 第 {j + 1} 步预期快照不符合 v1 规格");
                }
                var branch = expect["branchId"];
                if (!(branch is JsonValue brv && brv.TryGetValue<string>(out var brStr) && brStr == req.ExpectedBranchIds[j]))
                {
                    AddDiff(diffs, $"{stepPrefix}.expect.branchId", "value", req.ExpectedBranchIds[j], PreviewNode(branch),
                        $"案例 {req.Id} 第 {j + 1} 步预期分支不符合 v1 规格");
                }
            }
            for (var j = steps.Count; j < req.StepCount; j++)
            {
                AddDiff(diffs, $"{prefix}.steps[{j}]", "missing",
                    $"{{step: {j + 1}, operation: {req.StepSignatures[j]}}}", "<missing>",
                    $"案例 {req.Id} 缺少 v1 必测第 {j + 1} 步（{req.StepSignatures[j]}）");
                checkedCount += 1;
            }
        }
    }
}
