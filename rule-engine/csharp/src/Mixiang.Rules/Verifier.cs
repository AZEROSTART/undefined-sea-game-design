using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mixiang.Rules;

/// <summary>独立版本化验收规格的 C# 侧关键常量（对应 replay/spec.ts），不读取被测夹具来自定通过标准。</summary>
public static class TrustedSpec
{
    public const string FixtureSchema = "mixiang.cross-engine.replay-suite";
    public const int FixtureSchemaVersion = 1;
    public const double TrustedCupPosePositionToleranceMax = 1e-6;
    public const double TrustedCupPoseQuaternionToleranceMax = 1e-6;
    public const int TrustedVersion = 1;
    public const int TrustedSeed = 20261229;

    public static readonly string[] CoveredCaseIds = ["bell-5of6"];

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

    public static JsonObject TrustedPoseConstants() => new()
    {
        ["raiseLift"] = 0.385,
        ["anomalyLift"] = 0.34,
        ["anomalyBob"] = 0.05,
        ["anomalySwayX"] = 0.03,
        ["anomalySwayZ"] = 0.025,
        ["cup06RestY"] = 1.605,
    };

    public static bool IsCaseCovered(string caseId) => CoveredCaseIds.Contains(caseId, StringComparer.Ordinal);
}

public sealed class VerificationResult
{
    public bool Ok => Diffs.Count == 0;
    public List<FieldDiff> Diffs { get; init; } = [];
    public int Checked { get; init; }
    public int InitialChecked { get; set; }
    public int BellChecked { get; set; }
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

    public static VerificationResult VerifyFixture(JsonNode fixture, PoseManifest manifest)
    {
        var root = fixture.AsObject();
        var diffs = new List<FieldDiff>();
        var notes = new List<string>
        {
            "独立 C# 覆盖范围：S0 初态 + bell-5of6 首响（Ring）；其它案例/操作/动作与 Unity 运行未覆盖。",
        };

        // 1) schema / schemaVersion：不兼容版本直接失败，不做静默迁移。
        var schemaResult = JsonComparer.Compare(JsonValue.Create(TrustedSpec.FixtureSchema), root["schema"], "$.schema", 0, 0);
        diffs.AddRange(schemaResult.Diffs);
        var versionResult = JsonComparer.Compare(JsonValue.Create(TrustedSpec.FixtureSchemaVersion), root["schemaVersion"], "$.schemaVersion", 0, 0);
        diffs.AddRange(versionResult.Diffs);
        if (diffs.Count > 0)
        {
            return new VerificationResult { Diffs = diffs, Checked = schemaResult.Checked + versionResult.Checked, Notes = notes };
        }

        // 2) 关键配置与独立可信上限（tolerance 是可信上限约束，不允许夹具自报放宽）。
        var configChecked = 0;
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
        CheckConfig(TrustedSpec.TrustedPoseConstants(), root["poseConstants"], "$.poseConstants");

        var tolerancesNode = root["tolerances"] as JsonObject;
        var effectivePos = 0.0;
        var effectiveQuat = 0.0;
        var tolerances = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (key, max, path) in new[]
                 {
                     ("cupPosePosition", TrustedSpec.TrustedCupPosePositionToleranceMax, "$.tolerances.cupPosePosition"),
                     ("cupPoseQuaternion", TrustedSpec.TrustedCupPoseQuaternionToleranceMax, "$.tolerances.cupPoseQuaternion"),
                 })
        {
            JsonNode? raw = tolerancesNode is not null && tolerancesNode.TryGetPropertyValue(key, out var n) ? n : null;
            var isValid = false;
            double value = 0;
            if (raw is null)
            {
                diffs.Add(new FieldDiff
                {
                    Path = path,
                    Kind = "missing",
                    Expected = $"有限数值，范围 [0, {max}]",
                    Actual = "<missing>",
                    Message = $"容差 {key} 必须为有限数值且在独立可信上限 {max} 内",
                });
                configChecked += 1;
            }
            else if (raw.GetValueKind() != JsonValueKind.Number)
            {
                diffs.Add(new FieldDiff
                {
                    Path = path,
                    Kind = "type",
                    Expected = $"有限数值，范围 [0, {max}]",
                    Actual = raw.ToJsonString(),
                    Message = $"容差 {key} 必须为有限数值且在独立可信上限 {max} 内",
                });
                configChecked += 1;
            }
            else
            {
                value = JsonComparer.AsDouble(raw);
                if (!double.IsFinite(value))
                {
                    diffs.Add(new FieldDiff
                    {
                        Path = path,
                        Kind = "value",
                        Expected = $"有限数值，范围 [0, {max}]",
                        Actual = raw.ToJsonString(),
                        Message = $"容差 {key} 不能是 NaN/Infinity",
                    });
                    configChecked += 1;
                }
                else if (value < 0)
                {
                    diffs.Add(new FieldDiff
                    {
                        Path = path,
                        Kind = "value",
                        Expected = ">= 0",
                        Actual = raw.ToJsonString(),
                        Message = $"容差 {key} 不能为负数",
                    });
                    configChecked += 1;
                }
                else if (value > max)
                {
                    diffs.Add(new FieldDiff
                    {
                        Path = path,
                        Kind = "value",
                        Expected = $"<= {max}",
                        Actual = raw.ToJsonString(),
                        Message = $"容差 {key}={value} 超出独立可信上限 {max}，不得以被测数据放宽通过标准",
                    });
                    configChecked += 1;
                }
                else
                {
                    isValid = true;
                    tolerances[key] = Math.Min(value, max);
                    configChecked += 1;
                }
            }
            if (isValid)
            {
                if (key == "cupPosePosition") effectivePos = tolerances[key];
                else effectiveQuat = tolerances[key];
            }
        }
        // 位姿常量与冻结 nodes.json 的一致性：cup.06 落碟 y 来自 manifest.rest[1]。
        var manifestCup06RestY = manifest.Get("cup.06").Rest[1];
        if (Math.Abs(manifestCup06RestY - 1.605) > 1e-12)
        {
            diffs.Add(new FieldDiff
            {
                Path = "$.poseConstants.cup06RestY",
                Kind = "value",
                Expected = "1.605",
                Actual = manifestCup06RestY.ToString("R"),
                Message = "nodes.json 的 cup.06 rest.y 偏离独立规格可信常量 1.605",
            });
            configChecked += 1;
        }

        // 3) 从夹具 initialWorld + engineConfig 从零重建引擎（不以预期代算）。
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
        var initialWorldNode = root["initialWorld"] as JsonObject
            ?? throw new FormatException("夹具缺少 initialWorld");
        var world = WorldState.FromJson(initialWorldNode);
        var engine = new RuleEngine(world, engineConfig);

        // 4) S0 初态字段级比对。
        var actualInitial = Projector.ProjectState(engine, manifest);
        var initialCompare = JsonComparer.Compare(root["initialState"], actualInitial, "$.initialState", effectivePos, effectiveQuat);
        diffs.AddRange(initialCompare.Diffs);

        // 5) bell-5of6 首响：按输入规则独立推演。
        var cases = root["cases"] as JsonArray ?? new JsonArray();
        var caseIndex = -1;
        JsonObject? bellCase = null;
        for (var i = 0; i < cases.Count; i++)
        {
            if (cases[i] is JsonObject c && c["id"]?.GetValue<string>() == "bell-5of6")
            {
                caseIndex = i;
                bellCase = c;
                break;
            }
        }
        var bellChecked = 0;
        if (bellCase is null)
        {
            diffs.Add(new FieldDiff
            {
                Path = "$.cases",
                Kind = "missing",
                Expected = "包含必测案例 bell-5of6",
                Actual = "<missing>",
                Message = "夹具缺少必测案例 bell-5of6",
            });
            return new VerificationResult
            {
                Diffs = diffs,
                Checked = configChecked + initialCompare.Checked,
                InitialChecked = initialCompare.Checked,
                CupPosePositionTolerance = effectivePos,
                CupPoseQuaternionTolerance = effectiveQuat,
                Notes = notes,
            };
        }
        var prefix = $"$.cases[{caseIndex}].steps[0]";
        var steps = bellCase["steps"] as JsonArray;
        if (steps is null || steps.Count < 1)
        {
            diffs.Add(new FieldDiff
            {
                Path = prefix,
                Kind = "missing",
                Expected = "bell-5of6 至少 1 步",
                Actual = "<missing>",
                Message = "bell-5of6 缺少首步",
            });
            return new VerificationResult
            {
                Diffs = diffs,
                Checked = configChecked + initialCompare.Checked,
                InitialChecked = initialCompare.Checked,
                Notes = notes,
            };
        }
        var stepNode = steps[0] as JsonObject;
        var operation = stepNode?["operation"] as JsonObject;
        var opName = operation?["op"]?.GetValue<string>();
        if (opName != "ring")
        {
            diffs.Add(new FieldDiff
            {
                Path = $"{prefix}.operation.op",
                Kind = "value",
                Expected = "ring",
                Actual = opName ?? "<missing>",
                Message = "C# 独立校验当前仅覆盖 bell-5of6 首步 ring；其它操作未覆盖",
            });
            return new VerificationResult
            {
                Diffs = diffs,
                Checked = configChecked + initialCompare.Checked,
                InitialChecked = initialCompare.Checked,
                CupPosePositionTolerance = effectivePos,
                CupPoseQuaternionTolerance = effectiveQuat,
                Notes = notes,
            };
        }

        var ruleSlots = new RuleDef?[4];
        if (operation!["rules"] is JsonArray rulesArr)
        {
            for (var i = 0; i < Math.Min(4, rulesArr.Count); i++)
            {
                ruleSlots[i] = rulesArr[i] is null ? null : RuleParser.Parse(rulesArr[i]!);
            }
        }
        var activateGray = (operation["activateGray"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
        var grantUnlocks = (operation["grantUnlocks"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
        try
        {
            engine.Ring(ruleSlots, activateGray, grantUnlocks);
        }
        catch (Exception ex) when (ex is NotSupportedException or SimulationAbortException)
        {
            diffs.Add(new FieldDiff
            {
                Path = $"{prefix}.operation",
                Kind = "value",
                Expected = "C# 已覆盖的 ring 推演",
                Actual = ex.Message,
                Message = $"C# 推演未能覆盖该输入：{ex.Message}",
            });
            return new VerificationResult
            {
                Diffs = diffs,
                Checked = configChecked + initialCompare.Checked,
                InitialChecked = initialCompare.Checked,
                CupPosePositionTolerance = effectivePos,
                CupPoseQuaternionTolerance = effectiveQuat,
                Notes = notes,
            };
        }

        var actualBell = Projector.ProjectState(engine, manifest);
        var bellCompare = JsonComparer.Compare(stepNode!["expect"], actualBell, $"{prefix}.expect", effectivePos, effectiveQuat);
        diffs.AddRange(bellCompare.Diffs);
        bellChecked = bellCompare.Checked;

        return new VerificationResult
        {
            Diffs = diffs,
            Checked = configChecked + initialCompare.Checked + bellChecked,
            InitialChecked = initialCompare.Checked,
            BellChecked = bellChecked,
            CupPosePositionTolerance = effectivePos,
            CupPoseQuaternionTolerance = effectiveQuat,
            Notes = notes,
        };
    }
}
