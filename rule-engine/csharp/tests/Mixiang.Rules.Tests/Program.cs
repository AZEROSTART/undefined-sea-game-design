using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Mixiang.Rules;

namespace Mixiang.Rules.Tests;

internal static class Program
{
    private const string ExpectedFixtureSha256 = "63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844";
    private const string ExpectedS0Hash = "c3477da0a9302feafdbd912aef5bc15d7e72c9ce2b82f770f24ba3ee0a0456c1";
    private const string ExpectedBellHash = "740341b3f4bcfca4977cdaca2bbe5dbb48c7032480d507e12e15c338180353dd";
    private const string ExpectedComboAFirstHash = "ca0424ff975c1dbbbe71965ff7e83ac33c82ca869ce437058a143eb24aea9476";
    private const string ExpectedComboASecondHash = "035e3c6ff4b567c3cda321a48f9fd40da98b30e222418f33d41b9f069cb73907";
    private const string ExpectedComboANoR2FirstHash = "7565484507977b8c6397e606c206d7ed98ac53451228f164f1ace26bbb3d1c7e";
    private const string ExpectedComboANoR2SecondHash = "7d336d7cdd76d8d7f29f75f46b92f8d8816980dde942199dd39907ee940338b5";
    private const string ExpectedComboALabelVariantSecondHash = "d87250bcbdeeab847feeef5cbb6ccbe47717230d1242722287a15aec41c0bef5";

    private static string _fixturePath = string.Empty;
    private static string _manifestPath = string.Empty;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--fixture" && i + 1 < args.Length) _fixturePath = args[++i];
            if (args[i] == "--manifest" && i + 1 < args.Length) _manifestPath = args[++i];
        }
        var repoRoot = FindRepoRoot() ?? Directory.GetCurrentDirectory();
        if (string.IsNullOrEmpty(_fixturePath)) _fixturePath = Path.Combine(repoRoot, ReplayVerifier.DefaultFixtureRelativePath);
        if (string.IsNullOrEmpty(_manifestPath)) _manifestPath = Path.Combine(repoRoot, ReplayVerifier.DefaultManifestRelativePath);
        Console.WriteLine($"fixture : {Path.GetFullPath(_fixturePath)}");
        Console.WriteLine($"manifest: {Path.GetFullPath(_manifestPath)}");
        Console.WriteLine();

        var tests = new (string Name, Action Body)[]
        {
            ("canonical_json_matches_js_stringify_escaping", TestCanonicalJson),
            ("fixture_is_frozen_and_verifier_does_not_write", TestFixtureFrozenAndReadOnly),
            ("verify_s0_bell_and_combo_a_full_field_match", TestVerifyFullFieldMatch),
            ("verify_all_cases_structure_and_covered_behavior_layers", TestVerificationLayers),
            ("s0_hash_goal_pose_and_chapter", TestS0Details),
            ("bell_first_ring_state_scoring_events_poses_hash", TestBellFirstRing),
            ("combo_a_two_rings_state_scoring_events_poses_hash", TestComboATwoRings),
            ("combo_a_input_variants_recompute_independently", TestComboAInputVariants),
            ("legal_variants_tolerance_note_tighter_and_metadata", TestLegalVariants),
            ("negative_tampered_expected_goal_fails_with_path", TestTamperedGoal),
            ("negative_tampered_event_order_fails_with_path", TestTamperedEventOrder),
            ("negative_tampered_hash_and_seat_reason_fails_with_path", TestTamperedHashAndSeatReason),
            ("negative_tampered_pose_and_tolerance_boundary", TestPoseTolerance),
            ("negative_relaxed_tolerance_rejected_by_independent_spec", TestRelaxedTolerance),
            ("negative_input_rule_change_localizes_differences", TestInputRuleChange),
            ("negative_chinese_label_change_changes_result_hash", TestChineseLabelHash),
            ("negative_schema_version_and_s0_tamper_rejected", TestSchemaAndInitialTamper),
            ("negative_structure_gate_rejects_missing_duplicate_reorder_truncate_append_replace", TestStructureGateNegatives),
            ("negative_config_drift_vocabulary_grayrules_extra_tolerance_and_note", TestConfigDriftNegatives),
            ("negative_combo_a_behavior_tamper_and_rule_change", TestComboABehaviorNegatives),
            ("negative_boolean_diff_reports_value_not_type", TestBooleanDiffMessage),
            ("uncovered_cases_and_operations_are_explicit", TestUncoveredBoundaries),
        };

        var failed = 0;
        var fixture = ReplayVerifier.LoadJsonFile(_fixturePath);
        var manifest = PoseManifest.Load(_manifestPath);
        foreach (var (name, body) in tests)
        {
            try
            {
                body();
                Console.WriteLine($"PASS  {name}");
            }
            catch (Exception ex)
            {
                failed += 1;
                Console.WriteLine($"FAIL  {name}");
                Console.WriteLine($"      {ex.Message}");
            }
        }
        Console.WriteLine();
        Console.WriteLine($"tests: {tests.Length - failed} passed, {failed} failed, {tests.Length} total");
        PrintCoverageSummary(fixture, manifest);
        return failed == 0 ? 0 : 1;
    }

    private static void PrintCoverageSummary(JsonNode fixture, PoseManifest manifest)
    {
        try
        {
            var result = ReplayVerifier.VerifyFixture(fixture, manifest);
            Console.WriteLine($"verify: ok={result.Ok} checked={result.Checked} (config={result.ConfigChecked}, structure={result.StructureChecked}, initial={result.InitialChecked}, bell-5of6={result.BellChecked}, combo-a-6of6={result.ComboAChecked}) diffs={result.Diffs.Count} tolerances=({result.CupPosePositionTolerance}, {result.CupPoseQuaternionTolerance})");
            foreach (var note in result.Notes) Console.WriteLine($"note: {note}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"verify summary unavailable: {ex.Message}");
        }
    }

    private static string? FindRepoRoot()
    {
        var candidates = new List<string> { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
        foreach (var start in candidates)
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, ReplayVerifier.DefaultFixtureRelativePath))
                    && File.Exists(Path.Combine(dir.FullName, ReplayVerifier.DefaultManifestRelativePath)))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }
        return null;
    }

    private static JsonObject LoadFixture() => ReplayVerifier.LoadJsonFile(_fixturePath).AsObject();
    private static PoseManifest LoadManifest() => PoseManifest.Load(_manifestPath);

    private static (RuleEngine Engine, Snapshot Root) CreateEngine(JsonObject fixture)
    {
        var root = fixture.AsObject();
        var cfg = root["engineConfig"]!.AsObject();
        var world = WorldState.FromJson(root["initialWorld"]!.AsObject());
        var engine = new RuleEngine(world, new EngineConfig
        {
            Version = cfg["version"]!.GetValue<int>(),
            Seed = cfg["seed"]!.GetValue<int>(),
            Limits = new SimulationLimits
            {
                MaxSteps = cfg["limits"]!["maxSteps"]!.GetValue<int>(),
                MaxBindingsPerRule = cfg["limits"]!["maxBindingsPerRule"]!.GetValue<int>(),
                MaxQueue = cfg["limits"]!["maxQueue"]!.GetValue<int>(),
            },
        });
        return (engine, engine.GetCurrent());
    }

    private static Snapshot RunBellFirstStep(JsonObject fixture, RuleEngine engine)
    {
        var op = fixture["cases"]![0]!["steps"]![0]!["operation"]!.AsObject();
        var rulesArr = op["rules"]!.AsArray();
        var rules = new RuleDef?[4];
        for (var i = 0; i < Math.Min(4, rulesArr.Count); i++)
        {
            rules[i] = rulesArr[i] is null ? null : RuleParser.Parse(rulesArr[i]!);
        }
        return engine.Ring(rules);
    }

    private static RuleDef?[] ParseRuleSlots(JsonObject operation)
    {
        var rulesArr = operation["rules"] as JsonArray ?? new JsonArray();
        var rules = new RuleDef?[4];
        for (var i = 0; i < Math.Min(4, rulesArr.Count); i++)
        {
            rules[i] = rulesArr[i] is null ? null : RuleParser.Parse(rulesArr[i]!);
        }
        return rules;
    }

    private static JsonObject FindCase(JsonObject fixture, string caseId)
    {
        foreach (var node in fixture["cases"]!.AsArray())
        {
            if (node is JsonObject c && c["id"]?.GetValue<string>() == caseId) return c;
        }
        throw new Exception($"fixture missing case {caseId}");
    }

    private static Snapshot RunCaseStep(JsonObject fixture, RuleEngine engine, string caseId, int stepIndex)
    {
        var op = FindCase(fixture, caseId)["steps"]![stepIndex]!["operation"]!.AsObject();
        var activateGray = (op["activateGray"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
        var grantUnlocks = (op["grantUnlocks"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
        return engine.Ring(ParseRuleSlots(op), activateGray, grantUnlocks);
    }

    private static JsonObject CloneFixture() => (JsonObject)LoadFixture().DeepClone();

    // ------------------------------- tests -------------------------------

    private static void TestCanonicalJson()
    {
        var input = JsonNode.Parse("{\"b\":\"中文<>&'\\u0001\\n\",\"a\":[1,true,null,1.5e-7],\"A\":0}")!;
        var expected = "{\"A\":0,\"a\":[1,true,null,1.5e-7],\"b\":\"中文<>&'\\u0001\\n\"}";
        Assert.Equal(expected, StableJson.Stringify(input), "StableJson 与 JS JSON.stringify 规范不一致");
        Assert.Equal(StableJson.Sha256Hex("abc"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "SHA-256 小写十六进制");
    }

    private static void TestFixtureFrozenAndReadOnly()
    {
        var beforeBytes = File.ReadAllBytes(_fixturePath);
        var beforeHash = Convert.ToHexString(SHA256.HashData(beforeBytes)).ToLowerInvariant();
        var beforeWrite = File.GetLastWriteTimeUtc(_fixturePath);
        var manifestBefore = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_manifestPath))).ToLowerInvariant();
        Assert.Equal(ExpectedFixtureSha256, beforeHash, "冻结夹具 SHA-256 与文档记录不一致（不应改写夹具）");
        var result = ReplayVerifier.VerifyFiles(_fixturePath, _manifestPath);
        Assert.True(result.Ok, "基线校验应通过");
        var afterBytes = File.ReadAllBytes(_fixturePath);
        var afterHash = Convert.ToHexString(SHA256.HashData(afterBytes)).ToLowerInvariant();
        var manifestAfter = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_manifestPath))).ToLowerInvariant();
        Assert.Equal(beforeHash, afterHash, "校验后夹具内容被改变");
        Assert.Equal(beforeWrite, File.GetLastWriteTimeUtc(_fixturePath), "校验不应写夹具文件");
        Assert.Equal(manifestBefore, manifestAfter, "校验不应写 nodes.json");
    }

    private static void TestVerifyFullFieldMatch()
    {
        var result = ReplayVerifier.VerifyFiles(_fixturePath, _manifestPath);
        Assert.True(result.Ok, "S0 + bell-5of6 字段级校验应通过；diffs=" + string.Join("; ", result.Diffs.Take(5).Select(d => $"{d.Path}: {d.Message}")));
        Assert.True(result.Checked > 400, $"字段比对数量异常偏少：{result.Checked}");
        Assert.True(result.InitialChecked > 200, $"S0 字段比对数量异常偏少：{result.InitialChecked}");
        Assert.True(result.BellChecked > 200, $"bell-5of6 字段比对数量异常偏少：{result.BellChecked}");
        Assert.True(result.ComboAChecked > 1500, $"combo-a-6of6 字段比对数量异常偏少：{result.ComboAChecked}");
        Assert.True(result.StructureChecked > 35, $"结构校验字段数量异常偏少：{result.StructureChecked}");
        Assert.True(result.ConfigChecked > 20, $"配置校验字段数量异常偏少：{result.ConfigChecked}");
        Assert.True(result.CupPosePositionTolerance == 1e-6 && result.CupPoseQuaternionTolerance == 1e-6, "有效容差应来自独立可信上限 1e-6");
    }

    private static void TestS0Details()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, root) = CreateEngine(fixture);
        Assert.Equal("snap.0000", root.SnapshotId, "S0 快照 ID");
        Assert.Equal(0, root.Round, "S0 轮次");
        Assert.Equal(0, root.Goal.Completion, "S0 完成度");
        Assert.Equal(ExpectedS0Hash, root.ResultHash, "S0 ResultHash");
        var state = Projector.ProjectSnapshot(engine, root, manifest, null);
        Assert.Equal("prologue", state["chapter"]!["stageId"]!.GetValue<string>(), "S0 章节阶段");
        Assert.Equal(72, state["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "S0 黑雾权重");
        Assert.Equal(28, state["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "S0 云海权重");
        var cup06 = state["cupPoses"]!["cup.06"]!.AsObject();
        Assert.Equal(false, cup06["anomaly"]!.GetValue<bool>(), "S0 cup.06 不应悬空");
        Assert.Equal("初态落碟", cup06["phaseLabel"]!.GetValue<string>(), "S0 cup.06 标签");
        Assert.Nearly(1.605, cup06["basePosition"]![1]!.GetValue<double>(), 0, "S0 cup.06 rest.y");
        Assert.Nearly(2.0199999809265137, cup06["basePosition"]![2]!.GetValue<double>(), 0, "S0 cup.06 rest.z");
        var q = cup06["baseQuaternion"]!.AsArray();
        Assert.Equal(0.0, q[0]!.GetValue<double>(), "S0 cup.06 q.x");
        Assert.Equal(0.0, q[1]!.GetValue<double>(), "S0 cup.06 q.y");
        Assert.Equal(0.0, q[2]!.GetValue<double>(), "S0 cup.06 q.z");
        Assert.Equal(1.0, q[3]!.GetValue<double>(), "S0 cup.06 q.w");
    }

    private static void TestBellFirstRing()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);
        var snap = RunBellFirstStep(fixture, engine);
        Assert.Equal("snap.0001", snap.SnapshotId, "首响快照 ID");
        Assert.Equal("snap.0000", snap.ParentId, "首响父快照");
        Assert.Equal("main", snap.BranchId, "首响分支");
        Assert.Equal(1, snap.Round, "首响轮次");
        Assert.Equal(ExpectedBellHash, snap.ResultHash, "首响 ResultHash");
        Assert.Equal(5, snap.Goal.Completion, "首响完成度");
        Assert.Equal("EmptySeatNoLegalLeave", snap.Goal.SeatStatus["seat.06"].Reason, "seat.06 原因");
        Assert.Equal("Fulfillment", snap.Goal.SeatStatus["seat.05"].Via, "seat.05 履约途径");
        Assert.Equal(9, snap.Trace.Count, "trace 步数");
        Assert.Equal(14, snap.EventLog.Count, "eventLog 条数");
        Assert.Equal(5, snap.World.RoundStats.RaiseRecords.Count, "举杯记录数");
        Assert.Equal(1, snap.World.Objects["bell.01"].RoundRingCount ?? -1, "本轮钟响计数");
        Assert.Equal(1, snap.World.Objects["bell.01"].TotalRingCount ?? -1, "累计钟响计数");

        // 事件顺序：serial 1 RoundStarted, 2 BellRung, 3..7 RaiseSucceeded guest.01..05, 8 AllSeatedRaised。
        var dispatched = snap.Trace.SelectMany(s => s.EventsDispatched).ToList();
        Assert.Equal(6, dispatched.Count, "派发事件数");
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(3 + i, dispatched[i].Serial, $"举杯事件 serial[{i}]");
            Assert.Equal("RaiseSucceeded", dispatched[i].Type, "举杯事件类型");
            Assert.Equal($"guest.0{i + 1}", dispatched[i].SubjectId, "举杯主体顺序");
            Assert.Equal($"cup.0{i + 1}", dispatched[i].CupId, "举杯杯顺序");
            Assert.Equal($"S1.E2.F.base.{i}", dispatched[i].SourceFireIds!.Single(), "fireId 关联");
        }
        Assert.Equal(8, dispatched[5].Serial, "全员举杯 serial");
        Assert.Equal("AllSeatedRaised", dispatched[5].Type, "全员举杯类型");
        Assert.Equal("guest.01,guest.02,guest.03,guest.04,guest.05", dispatched[5].SubjectId, "全员举杯成员");

        var bellStep = snap.Trace[1];
        Assert.Equal(2, bellStep.Event!.Serial, "BellRung serial");
        Assert.Equal(0, bellStep.GoalBefore.Completion, "BellRung 步前完成度");
        Assert.Equal(5, bellStep.Goal.Completion, "BellRung 步后完成度");
        Assert.Equal(5, bellStep.Fires.Count, "F.base fire 数");
        Assert.True(bellStep.Fires.All(f => f.Status == "proposed" && f.Outcome == "accepted"), "F.base 全部 accepted");
        Assert.Equal("review", snap.Trace[8].Kind, "末尾复查步");

        var state = Projector.ProjectState(engine, manifest);
        Assert.Equal("retain", state["chapter"]!["stageId"]!.GetValue<string>(), "首响章节阶段");
        Assert.Equal(58, state["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "首响黑雾权重");
        Assert.Equal(42, state["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "首响云海权重");
        var cup01 = state["cupPoses"]!["cup.01"]!.AsObject();
        Assert.Equal(true, cup01["raised"]!.GetValue<bool>(), "cup.01 已举");
        Assert.Nearly(1.99, cup01["basePosition"]![1]!.GetValue<double>(), 0, "cup.01 举起 y=rest+0.385");
        Assert.Equal("已举杯", cup01["phaseLabel"]!.GetValue<string>(), "cup.01 标签");
        var cup06 = state["cupPoses"]!["cup.06"]!.AsObject();
        Assert.Equal(false, cup06["raised"]!.GetValue<bool>(), "cup.06 未举");
        Assert.Equal(true, cup06["anomaly"]!.GetValue<bool>(), "cup.06 悬空异常");
        Assert.Equal(1, cup06["hoverWeight"]!.GetValue<int>(), "cup.06 hoverWeight");
        Assert.Equal("悬空异常（无主）", cup06["phaseLabel"]!.GetValue<string>(), "cup.06 标签");
        Assert.Nearly(1.605, cup06["basePosition"]![1]!.GetValue<double>(), 0, "cup.06 基准仍落碟 y");
        Assert.Equal(0.0, cup06["baseQuaternion"]![1]!.GetValue<double>(), "cup.06 清除倾斜");
        Assert.Equal(1.0, cup06["baseQuaternion"]![3]!.GetValue<double>(), "cup.06 单位四元数");
    }

    private static void TestTamperedGoal()
    {
        var fixture = CloneFixture();
        fixture["cases"]![0]!["steps"]![0]!["expect"]!["goal"]!["completion"] = 4;
        var result = ReplayVerifier.VerifyFixture(fixture, LoadManifest());
        Assert.True(!result.Ok, "篡改 goal.completion 必须失败");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.goal.completion");
    }

    private static void TestTamperedEventOrder()
    {
        var fixture = CloneFixture();
        var dispatched = fixture["cases"]![0]!["steps"]![0]!["expect"]!["events"]!["dispatched"]!.AsArray();
        var first = dispatched[0]!.DeepClone();
        var second = dispatched[1]!.DeepClone();
        dispatched[0] = second;
        dispatched[1] = first;
        var result = ReplayVerifier.VerifyFixture(fixture, LoadManifest());
        Assert.True(!result.Ok, "篡改事件顺序必须失败");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.events.dispatched[0].subjectId");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.events.dispatched[1].subjectId");
    }

    private static void TestTamperedHashAndSeatReason()
    {
        var fixture = CloneFixture();
        var expect = fixture["cases"]![0]!["steps"]![0]!["expect"]!.AsObject();
        expect["resultHash"] = "0000000000000000000000000000000000000000000000000000000000000000";
        expect["goal"]!["seatStatus"]!["seat.06"]!["reason"] = "Fulfilled";
        var result = ReplayVerifier.VerifyFixture(fixture, LoadManifest());
        Assert.True(!result.Ok, "篡改哈希与席位原因必须失败");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.resultHash");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.goal.seatStatus.seat.06.reason");
    }

    private static void TestPoseTolerance()
    {
        var manifest = LoadManifest();
        // 容差内：+5e-7 应通过。
        var within = CloneFixture();
        var posWithin = within["cases"]![0]!["steps"]![0]!["expect"]!["cupPoses"]!["cup.06"]!["basePosition"]!.AsArray();
        posWithin[1] = posWithin[1]!.GetValue<double>() + 5e-7;
        var withinResult = ReplayVerifier.VerifyFixture(within, manifest);
        Assert.True(withinResult.Ok, "5e-7 位姿偏差在 1e-6 容差内应通过；diffs=" + string.Join("; ", withinResult.Diffs.Select(d => d.Path)));

        // 超容差：+2e-6 失败并精确定位。
        var beyond = CloneFixture();
        var posBeyond = beyond["cases"]![0]!["steps"]![0]!["expect"]!["cupPoses"]!["cup.06"]!["basePosition"]!.AsArray();
        posBeyond[1] = posBeyond[1]!.GetValue<double>() + 2e-6;
        var beyondResult = ReplayVerifier.VerifyFixture(beyond, manifest);
        Assert.True(!beyondResult.Ok, "2e-6 位姿偏差应失败");
        AssertHasDiff(beyondResult, "$.cases[0].steps[0].expect.cupPoses.cup.06.basePosition[1]");

        // 非位姿数值无容差：计数 +1e-6 也应失败（改为 4 计数明显不同）。
        var countTamper = CloneFixture();
        countTamper["cases"]![0]!["steps"]![0]!["expect"]!["counts"]!["raiseRecords"] = 4;
        var countResult = ReplayVerifier.VerifyFixture(countTamper, manifest);
        Assert.True(!countResult.Ok, "非位姿计数必须精确比对");
        AssertHasDiff(countResult, "$.cases[0].steps[0].expect.counts.raiseRecords");

        // 大偏差 +0.005 失败并定位。
        var big = CloneFixture();
        var posBig = big["cases"]![0]!["steps"]![0]!["expect"]!["cupPoses"]!["cup.06"]!["basePosition"]!.AsArray();
        posBig[1] = posBig[1]!.GetValue<double>() + 0.005;
        var bigResult = ReplayVerifier.VerifyFixture(big, manifest);
        Assert.True(!bigResult.Ok, "+0.005 位姿偏差应失败");
        AssertHasDiff(bigResult, "$.cases[0].steps[0].expect.cupPoses.cup.06.basePosition[1]");
    }

    private static void TestRelaxedTolerance()
    {
        var fixture = CloneFixture();
        fixture["tolerances"]!["cupPosePosition"] = 0.01;
        var arr = fixture["cases"]![0]!["steps"]![0]!["expect"]!["cupPoses"]!["cup.06"]!["basePosition"]!.AsArray();
        arr[1] = arr[1]!.GetValue<double>() + 0.005;
        var result = ReplayVerifier.VerifyFixture(fixture, LoadManifest());
        Assert.True(!result.Ok, "夹具放宽容差必须被独立规格拒绝");
        AssertHasDiff(result, "$.tolerances.cupPosePosition");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.cupPoses.cup.06.basePosition[1]");
        Assert.True(result.CupPosePositionTolerance <= 1e-6, "有效容差不得超过独立可信上限（无效声明回落到 0）");

        var negative = CloneFixture();
        negative["tolerances"]!["cupPoseQuaternion"] = -0.000001;
        var negativeResult = ReplayVerifier.VerifyFixture(negative, LoadManifest());
        Assert.True(!negativeResult.Ok, "负容差必须失败");
        AssertHasDiff(negativeResult, "$.tolerances.cupPoseQuaternion");
    }

    private static void TestInputRuleChange()
    {
        // 负例：不改预期，只改输入规则（已入席 -> 未入席），实际推演应变化并与预期多处不一致。
        var fixture = CloneFixture();
        fixture["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["subject"]!["seated"] = "unseated";
        var result = ReplayVerifier.VerifyFixture(fixture, LoadManifest());
        Assert.True(!result.Ok, "输入规则变化后实际结果应偏离冻结预期");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.goal.completion");
        AssertHasDiff(result, "$.cases[0].steps[0].expect.resultHash");
        Assert.True(result.Diffs.Any(d => d.Path.StartsWith("$.cases[0].steps[0].expect.events.dispatched", StringComparison.Ordinal)),
            "事件派发差异应被定位");
        Assert.True(result.Diffs.Any(d => d.Path == "$.cases[0].steps[0].expect.goal.completion" && d.Actual == "0"),
            "实际完成度应为独立推演的 0（而非读取预期）");

        // 对照：改规则 label（中文）不改语义，哈希应改变，其余字段保持一致。
        var labelFixture = CloneFixture();
        labelFixture["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["label"] = "每当钟响起，已入席宾客 举起 与其席位对应且属于自己的杯子。（改）";
        var labelResult = ReplayVerifier.VerifyFixture(labelFixture, LoadManifest());
        Assert.True(!labelResult.Ok, "规则 label 变更应使 ResultHash 变化");
        AssertHasDiff(labelResult, "$.cases[0].steps[0].expect.resultHash");
        Assert.True(!labelResult.Diffs.Any(d => d.Path.EndsWith(".goal.completion", StringComparison.Ordinal)),
            "仅改 label 不应改变计分");
    }

    private static void TestChineseLabelHash()
    {
        var fixture = LoadFixture();
        var (engine, _) = CreateEngine(fixture);
        var snap = RunBellFirstStep(fixture, engine);
        // 哈希载荷含中文 label；其稳定序列化必须保留字面 UTF-8 中文（非 \uXXXX）。
        var payload = StableJson.Stringify(new JsonObject
        {
            ["label"] = "每当钟响起，已入席宾客 举起 与其席位对应且属于自己的杯子。",
        });
        Assert.Equal("{\"label\":\"每当钟响起，已入席宾客 举起 与其席位对应且属于自己的杯子。\"}", payload, "中文不得被转义");
        Assert.Equal(ExpectedBellHash, snap.ResultHash, "含中文规则的 ResultHash 应与冻结预期一致");
        Assert.True(!StableJson.Stringify(new JsonObject { ["label"] = "甲" }).Equals(
            StableJson.Stringify(new JsonObject { ["label"] = "乙" })), "不同中文 label 的规范 JSON 应不同");
    }

    private static void TestSchemaAndInitialTamper()
    {
        var fixture = CloneFixture();
        fixture["schemaVersion"] = 2;
        var result = ReplayVerifier.VerifyFixture(fixture, LoadManifest());
        Assert.True(!result.Ok, "schemaVersion=2 必须被拒绝");
        AssertHasDiff(result, "$.schemaVersion");

        var initial = CloneFixture();
        initial["initialState"]!["resultHash"] = "bad";
        var initialResult = ReplayVerifier.VerifyFixture(initial, LoadManifest());
        Assert.True(!initialResult.Ok, "S0 预期哈希篡改必须被定位");
        AssertHasDiff(initialResult, "$.initialState.resultHash");

        var missingCase = CloneFixture();
        missingCase["cases"]!.AsArray().Clear();
        var missingResult = ReplayVerifier.VerifyFixture(missingCase, LoadManifest());
        Assert.True(!missingResult.Ok, "缺少必测案例必须失败");
        AssertHasDiff(missingResult, "$.cases");
    }


    private static void TestVerificationLayers()
    {
        var result = ReplayVerifier.VerifyFiles(_fixturePath, _manifestPath);
        Assert.True(result.Ok, "结构 + 已覆盖行为校验应通过");
        Assert.True(TrustedSpec.IsCaseCovered("bell-5of6"), "bell-5of6 应已实现行为验证");
        Assert.True(TrustedSpec.IsCaseCovered("combo-a-6of6"), "combo-a-6of6 应已实现行为验证");
        Assert.True(!TrustedSpec.IsCaseCovered("combo-c-three-rings"), "combo-c-three-rings 只做结构校验");
        Assert.True(!TrustedSpec.IsCaseCovered("danger-and-safe-ending"), "danger-and-safe-ending 只做结构校验");
        Assert.Equal(6, TrustedSpec.RequiredCases.Length, "v1 必测案例规格数");
        Assert.True(result.Notes.Any(n => n.Contains("全部 6 个必测案例执行独立 v1 结构校验", StringComparison.Ordinal)), "说明应声明全案例结构校验");
        Assert.True(result.Notes.Any(n => n.Contains("行为重放与字段比对仅覆盖已实现案例", StringComparison.Ordinal)), "说明应分开已实现案例行为验证");
    }

    private static void TestComboATwoRings()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);
        var first = RunCaseStep(fixture, engine, "combo-a-6of6", 0);
        Assert.Equal("snap.0001", first.SnapshotId, "组合A首响快照");
        Assert.Equal("snap.0000", first.ParentId, "组合A首响父快照");
        Assert.Equal("main", first.BranchId, "组合A首响分支");
        Assert.Equal(1, first.Round, "组合A首响轮次");
        Assert.Equal(5, first.Goal.Completion, "组合A首响 5/6");
        Assert.Equal(ExpectedComboAFirstHash, first.ResultHash, "组合A首响 ResultHash");
        Assert.Equal("NoRaiseRecord", first.Goal.SeatStatus["seat.06"].Reason, "首响 seat.06 未解决原因");
        Assert.Equal("seat.06", first.Goal.SeatStatus["seat.06"].GuestId, "首响 seat.06 已是宾客并占座");
        Assert.Equal("seat.06", first.World.Relations.Belongs["cup.06"], "首响 cup.06 属于 seat.06");
        Assert.True(first.World.Objects["seat.06"].Identities.Contains("Guest"), "首响 seat.06 获得 Guest 身份");
        Assert.True(first.World.Relations.SeatedAt.TryGetValue("seat.06", out var selfSeat) && selfSeat == "seat.06", "首响 seat.06 自坐");
        Assert.Equal(9, first.Trace.Count, "首响 trace 步数");
        Assert.Equal(14, first.EventLog.Count, "首响 eventLog 条数");
        var firstDispatched = first.Trace.SelectMany(s => s.EventsDispatched).ToList();
        Assert.Equal(6, firstDispatched.Count, "首响派发事件数");
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(3 + i, firstDispatched[i].Serial, $"首响举杯 serial[{i}]");
            Assert.Equal($"guest.0{i + 1}", firstDispatched[i].GuestId, "首响举杯宾客顺序");
            Assert.Equal($"S1.E2.A.R4.{7 + i}", firstDispatched[i].SourceFireIds!.Single(), "首响 A.R4 fireId");
        }
        Assert.Equal(8, firstDispatched[5].Serial, "首响全员举杯 serial");
        Assert.Equal("guest.01,guest.02,guest.03,guest.04,guest.05", firstDispatched[5].SubjectId, "首响全员举杯成员");
        Assert.Equal(2, first.World.Anomalies.Count, "首响异常数");
        Assert.Equal("cross.identity:seat.06:Guest", first.World.Anomalies[0]!["key"]!.GetValue<string>(), "首响身份越界异常");
        Assert.Equal("self.seat:seat.06", first.World.Anomalies[1]!["key"]!.GetValue<string>(), "首响自入席异常");
        Assert.Equal(6, first.TriggerLocks.Count, "首响持久锁数");
        Assert.True(first.TriggerLocks.All(k => k.StartsWith("A.R3|", StringComparison.Ordinal)), "首响仅保留 A.R3 持久锁");
        var firstState = Projector.ProjectSnapshot(engine, first, manifest, null);
        var firstCup06 = firstState["cupPoses"]!["cup.06"]!.AsObject();
        Assert.Equal(false, firstCup06["raised"]!.GetValue<bool>(), "首响 cup.06 未举");
        Assert.Equal(false, firstCup06["anomaly"]!.GetValue<bool>(), "首响 cup.06 不悬空");
        Assert.Equal("已落碟", firstCup06["phaseLabel"]!.GetValue<string>(), "首响 cup.06 标签");
        Assert.Equal("seat.06", firstCup06["owner"]!.GetValue<string>(), "首响 cup.06 owner");
        Assert.Equal("seat.06", firstCup06["occupant"]!.GetValue<string>(), "首响 cup.06 occupant");
        Assert.Equal(0.0, firstCup06["baseQuaternion"]![1]!.GetValue<double>(), "首响 cup.06 落碟单位四元数");

        var second = RunCaseStep(fixture, engine, "combo-a-6of6", 1);
        Assert.Equal("snap.0002", second.SnapshotId, "组合A再响快照");
        Assert.Equal("snap.0001", second.ParentId, "组合A再响父快照");
        Assert.Equal("main", second.BranchId, "组合A再响分支");
        Assert.Equal(2, second.Round, "组合A再响轮次");
        Assert.Equal(6, second.Goal.Completion, "组合A再响 6/6");
        Assert.Equal(ExpectedComboASecondHash, second.ResultHash, "组合A再响 ResultHash");
        Assert.Equal("Fulfillment", second.Goal.SeatStatus["seat.06"].Via, "再响 seat.06 履约");
        Assert.Equal("seat.06", second.Goal.SeatStatus["seat.06"].GuestId, "再响 seat.06 guest");
        Assert.Equal(10, second.Trace.Count, "再响 trace 步数");
        Assert.Equal(16, second.EventLog.Count, "再响 eventLog 条数");
        Assert.Equal(6, second.World.RoundStats.RaiseRecords.Count, "再响 6 条举杯记录");
        Assert.Equal(2, second.World.Objects["bell.01"].TotalRingCount ?? -1, "累计钟响计数");
        Assert.Equal(6, second.TriggerLocks.Count, "再响沿用相同规则内容保留持久锁");
        var secondDispatched = second.Trace.SelectMany(s => s.EventsDispatched).ToList();
        Assert.Equal(7, secondDispatched.Count, "再响派发事件数");
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(3 + i, secondDispatched[i].Serial, $"再响举杯 serial[{i}]");
            Assert.Equal(i == 5 ? "seat.06" : $"guest.0{i + 1}", secondDispatched[i].GuestId, "再响举杯宾客顺序");
            Assert.Equal($"cup.0{i + 1}", secondDispatched[i].CupId, "再响举杯杯顺序");
            Assert.Equal($"S1.E2.A.R4.{i}", secondDispatched[i].SourceFireIds!.Single(), "再响 A.R4 fireId 重新从 0 计数");
        }
        Assert.Equal(9, secondDispatched[6].Serial, "再响全员举杯 serial");
        Assert.Equal("guest.01,guest.02,guest.03,guest.04,guest.05,seat.06", secondDispatched[6].SubjectId, "再响全员举杯 6 成员");
        Assert.Equal(6, secondDispatched[6].Members!.Count, "再响 AllSeatedRaised members");
        var secondState = Projector.ProjectSnapshot(engine, second, manifest, null);
        var secondCup06 = secondState["cupPoses"]!["cup.06"]!.AsObject();
        Assert.Equal(true, secondCup06["raised"]!.GetValue<bool>(), "再响 cup.06 已举");
        Assert.Equal(false, secondCup06["anomaly"]!.GetValue<bool>(), "再响 cup.06 不悬空");
        Assert.Equal("已举杯", secondCup06["phaseLabel"]!.GetValue<string>(), "再响 cup.06 标签");
        Assert.Nearly(1.99, secondCup06["basePosition"]![1]!.GetValue<double>(), 0, "再响 cup.06 举起 y=rest+0.385");
        var materialTilt = manifest.Get("cup.06").RotationXYZW;
        Assert.Equal(materialTilt[0], secondCup06["baseQuaternion"]![0]!.GetValue<double>(), "再响 cup.06 恢复清单四元数 x");
        Assert.Equal(materialTilt[3], secondCup06["baseQuaternion"]![3]!.GetValue<double>(), "再响 cup.06 恢复清单四元数 w");
        Assert.Equal(true, secondState["chapter"]!["sandboxComplete"]!.GetValue<bool>(), "再响沙盒 6/6");
        Assert.Equal(false, secondState["chapter"]!["storyEnding"]!.GetValue<bool>(), "再响不是剧情结局");
    }

    private static void TestComboAInputVariants()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();

        // 合法变体1：四槽规则逆序安装（规则按 id 排序执行，槽位顺序不影响哈希与推演）。
        var (engineOrder, _) = CreateEngine(fixture);
        foreach (var stepIndex in new[] { 0, 1 })
        {
            var op = FindCase(fixture, "combo-a-6of6")["steps"]![stepIndex]!["operation"]!.AsObject();
            var original = ParseRuleSlots(op);
            var reversed = original.Reverse().ToArray();
            var snap = engineOrder.Ring(reversed);
            Assert.Equal(stepIndex == 0 ? 5 : 6, snap.Goal.Completion, "槽位逆序完成度应与规范顺序一致");
            Assert.Equal(stepIndex == 0 ? ExpectedComboAFirstHash : ExpectedComboASecondHash, snap.ResultHash, "槽位逆序哈希不变");
        }

        // 合法变体2：删除 A.R2（入席规则），再响仍为 5/6 且哈希变化（证明非按案例写死 6/6）。
        var (engineNoR2, _) = CreateEngine(fixture);
        var op0 = FindCase(fixture, "combo-a-6of6")["steps"]![0]!["operation"]!.AsObject();
        var rules1 = ParseRuleSlots(op0);
        rules1[1] = null;
        var firstNoR2 = engineNoR2.Ring(rules1);
        Assert.Equal(5, firstNoR2.Goal.Completion, "删 A.R2 首响仍 5/6");
        Assert.Equal(ExpectedComboANoR2FirstHash, firstNoR2.ResultHash, "删 A.R2 首响哈希与 TS 独立推演一致");
        var rules2 = ParseRuleSlots(op0);
        rules2[1] = null;
        var secondNoR2 = engineNoR2.Ring(rules2);
        Assert.Equal(5, secondNoR2.Goal.Completion, "删 A.R2 再响仍只有 5/6");
        Assert.Equal(ExpectedComboANoR2SecondHash, secondNoR2.ResultHash, "删 A.R2 再响哈希与 TS 独立推演一致");
        Assert.Equal("EmptySeatNoLegalLeave", secondNoR2.Goal.SeatStatus["seat.06"].Reason, "删 A.R2 后 seat.06 未入席");

        // 合法变体3：只改 A.R4 中文 label，完成度与事件不变但哈希变化。
        var (engineLabel, _) = CreateEngine(fixture);
        var labelOp = FindCase(fixture, "combo-a-6of6")["steps"]![0]!["operation"]!.AsObject();
        var labelRules1 = ParseRuleSlots(labelOp);
        var firstLabel = engineLabel.Ring(labelRules1);
        Assert.Equal(ExpectedComboAFirstHash, firstLabel.ResultHash, "改 label 前首响哈希匹配");
        var rawLabelRule = labelOp["rules"]![3]!.AsObject();
        rawLabelRule["label"] = rawLabelRule["label"]!.GetValue<string>() + "（变体）";
        var labelRules2 = ParseRuleSlots(labelOp);
        var secondLabel = engineLabel.Ring(labelRules2);
        Assert.Equal(6, secondLabel.Goal.Completion, "改 label 不应改变计分");
        Assert.Equal(ExpectedComboALabelVariantSecondHash, secondLabel.ResultHash, "改 label 后结果哈希与 TS 独立推演一致");
        var state = Projector.ProjectSnapshot(engineLabel, secondLabel, manifest, null);
        Assert.Equal(6, state["goal"]!["completion"]!.GetValue<int>(), "投影完成度仍为 6");
    }

    private static void TestLegalVariants()
    {
        var manifest = LoadManifest();
        // 合法变体：tolerances 允许 note 字符串；更紧容差 5e-7 + 位姿 +4e-7 应通过。
        var fixture = CloneFixture();
        fixture["tolerances"]!["note"] = "合法说明：仅位姿分量容差";
        fixture["tolerances"]!["cupPosePosition"] = 5e-7;
        foreach (var step in fixture["cases"]![1]!["steps"]!.AsArray())
        {
            var pos = step!["expect"]!["cupPoses"]!["cup.06"]!["basePosition"]!.AsArray();
            pos[1] = pos[1]!.GetValue<double>() + 4e-7;
        }
        fixture["cases"]![1]!["title"] = "组合 A 两响（合法变体标题）";
        var result = ReplayVerifier.VerifyFixture(fixture, manifest);
        Assert.True(result.Ok, "合法变体（note/更紧容差/容差内偏移/标题）应通过；diffs=" + string.Join("; ", result.Diffs.Take(5).Select(d => $"{d.Path}: {d.Message}")));
        Assert.True(result.CupPosePositionTolerance <= 5e-7, "有效容差应采用夹具声明的更紧容差 5e-7");
    }

    private static void TestStructureGateNegatives()
    {
        var manifest = LoadManifest();

        var missingCombo = CloneFixture();
        var cases = missingCombo["cases"]!.AsArray();
        var comboIndex = Enumerable.Range(0, cases.Count).First(i => cases[i]!["id"]!.GetValue<string>() == "combo-a-6of6");
        cases.RemoveAt(comboIndex);
        var missingComboResult = ReplayVerifier.VerifyFixture(missingCombo, manifest);
        Assert.True(!missingComboResult.Ok, "删除 combo-a-6of6 整案必须失败");
        Assert.True(missingComboResult.Diffs.Any(d => d.Path == "$.cases" && d.Message.Contains("combo-a-6of6", StringComparison.Ordinal)), "应报缺少 combo-a-6of6");

        var missingStep = CloneFixture();
        var comboCase = FindCase(missingStep, "combo-a-6of6");
        comboCase["steps"]!.AsArray().RemoveAt(1);
        var missingStepResult = ReplayVerifier.VerifyFixture(missingStep, manifest);
        Assert.True(!missingStepResult.Ok, "删除 combo-a-6of6 第 2 步必须失败");
        AssertHasDiff(missingStepResult, "$.cases[1].steps");
        AssertHasDiff(missingStepResult, "$.cases[1].steps[1]");

        var missingDanger = CloneFixture();
        var dangerCases = missingDanger["cases"]!.AsArray();
        var dangerIndex = Enumerable.Range(0, dangerCases.Count).First(i => dangerCases[i]!["id"]!.GetValue<string>() == "danger-and-safe-ending");
        dangerCases.RemoveAt(dangerIndex);
        var missingDangerResult = ReplayVerifier.VerifyFixture(missingDanger, manifest);
        Assert.True(!missingDangerResult.Ok, "删除 danger-and-safe-ending 整案必须失败");
        Assert.True(missingDangerResult.Diffs.Any(d => d.Path == "$.cases" && d.Message.Contains("danger-and-safe-ending", StringComparison.Ordinal)), "应报缺少 danger-and-safe-ending");

        var extraStep = CloneFixture();
        var bellCase = FindCase(extraStep, "bell-5of6");
        bellCase["steps"]!.AsArray().Add(bellCase["steps"]![0]!.DeepClone());
        var extraStepResult = ReplayVerifier.VerifyFixture(extraStep, manifest);
        Assert.True(!extraStepResult.Ok, "给 bell-5of6 追加第 2 步必须失败");
        AssertHasDiff(extraStepResult, "$.cases[0].steps");
        AssertHasDiff(extraStepResult, "$.cases[0].steps[1].operation");

        var duplicate = CloneFixture();
        var duplicateCases = duplicate["cases"]!.AsArray();
        duplicateCases.Add(duplicateCases[0]!.DeepClone());
        var duplicateResult = ReplayVerifier.VerifyFixture(duplicate, manifest);
        Assert.True(!duplicateResult.Ok, "追加重复案例必须失败");
        AssertHasDiff(duplicateResult, "$.cases[6].id");

        var duplicateReplace = CloneFixture();
        var replaceCases = duplicateReplace["cases"]!.AsArray();
        replaceCases[1]!["id"] = "bell-5of6";
        var replaceResult = ReplayVerifier.VerifyFixture(duplicateReplace, manifest);
        Assert.True(!replaceResult.Ok, "重复替换 combo-a-6of6 必须失败");
        AssertHasDiff(replaceResult, "$.cases[1].id");
        Assert.True(replaceResult.Diffs.Any(d => d.Path == "$.cases" && d.Message.Contains("combo-a-6of6", StringComparison.Ordinal)), "替换后应报缺少 combo-a-6of6");

        var reordered = CloneFixture();
        var reorderCases = reordered["cases"]!.AsArray();
        var firstCase = reorderCases[0]!.DeepClone();
        reorderCases[0] = reorderCases[1]!.DeepClone();
        reorderCases[1] = firstCase;
        var reorderResult = ReplayVerifier.VerifyFixture(reordered, manifest);
        Assert.True(!reorderResult.Ok, "调换案例顺序必须失败");
        AssertHasDiff(reorderResult, "$.cases[0].id");
        AssertHasDiff(reorderResult, "$.cases[1].id");

        var stepNumber = CloneFixture();
        FindCase(stepNumber, "combo-a-6of6")["steps"]![1]!["step"] = 1;
        var stepNumberResult = ReplayVerifier.VerifyFixture(stepNumber, manifest);
        Assert.True(!stepNumberResult.Ok, "改步号必须失败");
        AssertHasDiff(stepNumberResult, "$.cases[1].steps[1].step");

        var sig = CloneFixture();
        var silentCase = FindCase(sig, "combo-c-silent-controls");
        silentCase["steps"]![1]!["operation"]!["toSnapshot"] = "snap.0002";
        var sigResult = ReplayVerifier.VerifyFixture(sig, manifest);
        Assert.True(!sigResult.Ok, "改回溯目标操作标识必须失败");
        AssertHasDiff(sigResult, "$.cases[3].steps[1].operation");

        var snapTamper = CloneFixture();
        FindCase(snapTamper, "combo-a-6of6")["steps"]![0]!["expect"]!["snapshotId"] = "snap.0009";
        var snapResult = ReplayVerifier.VerifyFixture(snapTamper, manifest);
        Assert.True(!snapResult.Ok, "改预期快照 ID 必须失败");
        AssertHasDiff(snapResult, "$.cases[1].steps[0].expect.snapshotId");

        var branchTamper = CloneFixture();
        FindCase(branchTamper, "combo-a-6of6")["steps"]![1]!["expect"]!["branchId"] = "branch:snap.0002";
        var branchResult = ReplayVerifier.VerifyFixture(branchTamper, manifest);
        Assert.True(!branchResult.Ok, "改预期分支 ID 必须失败");
        AssertHasDiff(branchResult, "$.cases[1].steps[1].expect.branchId");
    }

    private static void TestConfigDriftNegatives()
    {
        var manifest = LoadManifest();

        var vocab = CloneFixture();
        vocab["engineConfig"]!["vocabulary"]!["actions"]!.AsArray().Add("Teleport");
        var vocabResult = ReplayVerifier.VerifyFixture(vocab, manifest);
        Assert.True(!vocabResult.Ok, "篡改 vocabulary 必须失败");
        Assert.True(vocabResult.Diffs.Any(d => d.Path.StartsWith("$.engineConfig.vocabulary", StringComparison.Ordinal)), "应定位 vocabulary 差异");

        var gray = CloneFixture();
        gray["engineConfig"]!["grayRules"]!["gray.G"]!["label"] = "被篡改的灰规标签";
        var grayResult = ReplayVerifier.VerifyFixture(gray, manifest);
        Assert.True(!grayResult.Ok, "篡改 grayRules 必须失败");
        AssertHasDiff(grayResult, "$.engineConfig.grayRules.gray.G.label");

        var grayAction = CloneFixture();
        grayAction["engineConfig"]!["grayRules"]!["gray.L"]!["action"]!["signLegalLeave"] = false;
        var grayActionResult = ReplayVerifier.VerifyFixture(grayAction, manifest);
        Assert.True(!grayActionResult.Ok, "篡改 grayRules 动作必须失败");
        AssertHasDiff(grayActionResult, "$.engineConfig.grayRules.gray.L.action.signLegalLeave");

        var extraTol = CloneFixture();
        extraTol["tolerances"]!["extraKey"] = 0.5;
        var extraTolResult = ReplayVerifier.VerifyFixture(extraTol, manifest);
        Assert.True(!extraTolResult.Ok, "增加未声明容差键必须失败");
        AssertHasDiff(extraTolResult, "$.tolerances.extraKey");

        var badNote = CloneFixture();
        badNote["tolerances"]!["note"] = 123;
        var badNoteResult = ReplayVerifier.VerifyFixture(badNote, manifest);
        Assert.True(!badNoteResult.Ok, "容差 note 非字符串必须失败");
        AssertHasDiff(badNoteResult, "$.tolerances.note");

        var missingTolKey = CloneFixture();
        missingTolKey["tolerances"]!.AsObject().Remove("cupPoseQuaternion");
        var missingTolResult = ReplayVerifier.VerifyFixture(missingTolKey, manifest);
        Assert.True(!missingTolResult.Ok, "缺失容差键必须失败");
        AssertHasDiff(missingTolResult, "$.tolerances.cupPoseQuaternion");

        var tolNotObject = CloneFixture();
        tolNotObject["tolerances"] = 5;
        var tolNotObjectResult = ReplayVerifier.VerifyFixture(tolNotObject, manifest);
        Assert.True(!tolNotObjectResult.Ok, "容差非对象必须失败");
        AssertHasDiff(tolNotObjectResult, "$.tolerances");
    }

    private static void TestComboABehaviorNegatives()
    {
        var manifest = LoadManifest();

        var tamperedGoal = CloneFixture();
        FindCase(tamperedGoal, "combo-a-6of6")["steps"]![1]!["expect"]!["goal"]!["completion"] = 5;
        var goalResult = ReplayVerifier.VerifyFixture(tamperedGoal, manifest);
        Assert.True(!goalResult.Ok, "篡改组合A再响完成度必须失败");
        AssertHasDiff(goalResult, "$.cases[1].steps[1].expect.goal.completion");
        Assert.True(goalResult.Diffs.Any(d => d.Path == "$.cases[1].steps[1].expect.goal.completion" && d.Actual == "6"), "实际完成度应为独立推演的 6");

        var quat = CloneFixture();
        var quatArr = FindCase(quat, "combo-a-6of6")["steps"]![1]!["expect"]!["cupPoses"]!["cup.06"]!["baseQuaternion"]!.AsArray();
        quatArr[1] = quatArr[1]!.GetValue<double>() + 2e-6;
        var quatResult = ReplayVerifier.VerifyFixture(quat, manifest);
        Assert.True(!quatResult.Ok, "组合A再响 cup.06 四元数 +2e-6 必须失败");
        AssertHasDiff(quatResult, "$.cases[1].steps[1].expect.cupPoses.cup.06.baseQuaternion[1]");

        var quatWithin = CloneFixture();
        var quatWithinArr = FindCase(quatWithin, "combo-a-6of6")["steps"]![1]!["expect"]!["cupPoses"]!["cup.06"]!["baseQuaternion"]!.AsArray();
        quatWithinArr[1] = quatWithinArr[1]!.GetValue<double>() + 5e-7;
        var quatWithinResult = ReplayVerifier.VerifyFixture(quatWithin, manifest);
        Assert.True(quatWithinResult.Ok, "+5e-7 在容差内应通过；diffs=" + string.Join("; ", quatWithinResult.Diffs.Take(5).Select(d => d.Path)));

        var anomalies = CloneFixture();
        FindCase(anomalies, "combo-a-6of6")["steps"]![0]!["expect"]!["anomalies"]!.AsArray().RemoveAt(0);
        var anomaliesResult = ReplayVerifier.VerifyFixture(anomalies, manifest);
        Assert.True(!anomaliesResult.Ok, "删除组合A首响异常必须失败");
        Assert.True(anomaliesResult.Diffs.Any(d => d.Path.StartsWith("$.cases[1].steps[0].expect.anomalies", StringComparison.Ordinal)), "应定位 anomalies 差异");

        var locks = CloneFixture();
        FindCase(locks, "combo-a-6of6")["steps"]![1]!["expect"]!["ruleState"]!["triggerLocks"]!.AsArray().RemoveAt(0);
        var locksResult = ReplayVerifier.VerifyFixture(locks, manifest);
        Assert.True(!locksResult.Ok, "篡改组合A再响 triggerLocks 必须失败");
        Assert.True(locksResult.Diffs.Any(d => d.Path.StartsWith("$.cases[1].steps[1].expect.ruleState.triggerLocks", StringComparison.Ordinal)), "应定位 triggerLocks 差异");

        // 只改输入规则 label（结构签名只核对规则槽 ID，仍结构合法），推演哈希应变化且计分不变。
        var labelChange = CloneFixture();
        foreach (var step in FindCase(labelChange, "combo-a-6of6")["steps"]!.AsArray())
        {
            var ruleOp = step!["operation"]!.AsObject();
            ruleOp["rules"]![3]!["label"] = ruleOp["rules"]![3]!["label"]!.GetValue<string>() + "（输入变更）";
        }
        var labelResult = ReplayVerifier.VerifyFixture(labelChange, manifest);
        Assert.True(!labelResult.Ok, "组合A输入规则 label 变更应导致结果哈希差异");
        Assert.True(labelResult.Diffs.Any(d => d.Path == "$.cases[1].steps[1].expect.resultHash"), "应定位组合A再响结果哈希差异");
        Assert.True(!labelResult.Diffs.Any(d => d.Path.EndsWith(".expect.goal.completion", StringComparison.Ordinal)), "仅改 label 不应改变计分");
        Assert.True(!labelResult.Diffs.Any(d => d.Path.StartsWith("$.cases[1].steps", StringComparison.Ordinal) && d.Path.Contains(".operation", StringComparison.Ordinal)), "仅改规则 label 不应破坏案例结构");
    }

    private static void TestBooleanDiffMessage()
    {
        var manifest = LoadManifest();
        var fixture = CloneFixture();
        FindCase(fixture, "combo-a-6of6")["steps"]![1]!["expect"]!["chapter"]!["sandboxComplete"] = false;
        var result = ReplayVerifier.VerifyFixture(fixture, manifest);
        Assert.True(!result.Ok, "篡改布尔字段必须失败");
        var diff = result.Diffs.FirstOrDefault(d => d.Path == "$.cases[1].steps[1].expect.chapter.sandboxComplete");
        Assert.True(diff is not null, "应定位到 sandboxComplete 布尔差异");
        Assert.Equal("value", diff!.Kind, "布尔差异 kind 应为 value 而非 type");
        Assert.Equal("false", diff.Expected, "夹具篡改后的 expected 应为 false");
        Assert.Equal("true", diff.Actual, "独立推演 actual 应为 true");
        Assert.True(diff.Message.Contains("值不一致", StringComparison.Ordinal), "布尔差异提示应为值不一致");
        Assert.True(!diff.Message.Contains("类型不一致", StringComparison.Ordinal), "布尔差异不得误报类型不一致");

        var nested = CloneFixture();
        FindCase(nested, "combo-a-6of6")["steps"]![0]!["expect"]!["chapter"]!["milestones"]!["everFiveResolved"] = false;
        var nestedResult = ReplayVerifier.VerifyFixture(nested, manifest);
        var nestedDiff = nestedResult.Diffs.FirstOrDefault(d => d.Path == "$.cases[1].steps[0].expect.chapter.milestones.everFiveResolved");
        Assert.True(nestedDiff is not null && nestedDiff.Kind == "value" && nestedDiff.Message.Contains("值不一致", StringComparison.Ordinal),
            "嵌套布尔差异也应报告值不一致而非类型不一致");
    }

    private static void TestUncoveredBoundaries()
    {
        Assert.True(TrustedSpec.IsCaseCovered("combo-a-6of6"), "combo-a-6of6 已纳入 C# 行为验证");
        Assert.True(TrustedSpec.IsCaseCovered("bell-5of6"), "bell-5of6 应在 C# 覆盖范围");
        Assert.True(!TrustedSpec.IsCaseCovered("danger-and-safe-ending"), "danger-and-safe-ending 只做结构校验");

        var silent = CloneFixture();
        silent["cases"]![0]!["steps"]![0]!["operation"]!["op"] = "silentOpen";
        var silentResult = ReplayVerifier.VerifyFixture(silent, LoadManifest());
        Assert.True(!silentResult.Ok, "结构签名不匹配的 silentOpen 必须显式失败");
        Assert.True(silentResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Message.Contains("操作标识", StringComparison.Ordinal)), "结构校验应报操作签名不符");
        Assert.True(silentResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation.op" && d.Message.Contains("未覆盖", StringComparison.Ordinal)), "行为校验应显式标明未覆盖操作");

        var action = CloneFixture();
        action["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["action"]!["kind"] = "Follow";
        var actionResult = ReplayVerifier.VerifyFixture(action, LoadManifest());
        Assert.True(!actionResult.Ok, "未覆盖动作 Follow 必须显式失败而非静默算错");
        Assert.True(actionResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Actual.Contains("ACTION_NOT_COVERED:Follow", StringComparison.Ordinal)),
            "未覆盖动作应报告 ACTION_NOT_COVERED:Follow");

        var comboAction = CloneFixture();
        comboAction["cases"]![1]!["steps"]![0]!["operation"]!["rules"]![2]!["action"]!["kind"] = "Face";
        var comboActionResult = ReplayVerifier.VerifyFixture(comboAction, LoadManifest());
        Assert.True(!comboActionResult.Ok, "组合A中未覆盖动作 Face 必须显式失败");
        Assert.True(comboActionResult.Diffs.Any(d => d.Path == "$.cases[1].steps[0].operation" && d.Actual.Contains("ACTION_NOT_COVERED:Face", StringComparison.Ordinal)),
            "组合A未覆盖动作应报告 ACTION_NOT_COVERED:Face");
    }

    // ------------------------------- assertions -------------------------------

    private static void AssertHasDiff(VerificationResult result, string path)
    {
        Assert.True(result.Diffs.Any(d => d.Path == path),
            $"未在差异中定位到 {path}；实际路径：{string.Join(", ", result.Diffs.Select(d => d.Path).Take(12))}");
    }
}

internal static class Assert
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception($"{message}: expected={expected} actual={actual}");
        }
    }

    public static void Nearly(double expected, double actual, double tolerance, string message)
    {
        if (Math.Abs(expected - actual) > tolerance)
        {
            throw new Exception($"{message}: expected={expected} actual={actual}");
        }
    }
}
