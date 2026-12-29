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
            ("residual_seat_conflict_anomaly_scoring_chapter_and_recovery", TestResidualSeatRegression),
            ("mixed_case_rule_id_locale_order_and_identity_conflict_variants", TestMixedCaseCollationAndConflicts),
            ("draft_validation_rejects_invalid_supported_actions_atomically", TestDraftValidation),
            ("combo_c_three_rings_and_silent_controls_field_aligned", TestComboCThreeRingsAndSilentControls),
            ("combo_c_valid_variants_slot_order_and_label", TestComboCVariants),
            ("combo_c_remove_exception_step_limit_atomic_rollback", TestComboCStepLimitRollback),
            ("covered_combo_c_behavior_gate_and_uncovered_cases_structure_only", TestCoveredVsUncoveredLayers),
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
            Console.WriteLine($"verify: ok={result.Ok} checked={result.Checked} (config={result.ConfigChecked}, structure={result.StructureChecked}, initial={result.InitialChecked}, bell-5of6={result.BellChecked}, combo-a-6of6={result.ComboAChecked}, combo-c-three-rings={result.ComboCThreeRingsChecked}, combo-c-silent-controls={result.ComboCSilentControlsChecked}) diffs={result.Diffs.Count} tolerances=({result.CupPosePositionTolerance}, {result.CupPoseQuaternionTolerance})");
            foreach (var d in result.Diffs.Take(40)) Console.WriteLine($"DIFF {d.Path} [{d.Kind}] {d.Message} | expected={d.Expected} actual={d.Actual}");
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

    private static Snapshot RunSilentStep(JsonObject fixture, RuleEngine engine, string caseId, int stepIndex)
    {
        var op = FindCase(fixture, caseId)["steps"]![stepIndex]!["operation"]!.AsObject();
        var activateGray = (op["activateGray"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
        var grantUnlocks = (op["grantUnlocks"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
        return engine.SilentOpen(ParseRuleSlots(op), activateGray, grantUnlocks);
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
        Assert.True(result.ComboCThreeRingsChecked > 1000, $"combo-c-three-rings 字段比对数量异常偏少：{result.ComboCThreeRingsChecked}");
        Assert.True(result.ComboCSilentControlsChecked > 7000, $"combo-c-silent-controls 字段比对数量异常偏少：{result.ComboCSilentControlsChecked}");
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
        Assert.True(TrustedSpec.IsCaseCovered("combo-c-three-rings"), "combo-c-three-rings 应已实现行为验证");
        Assert.True(TrustedSpec.IsCaseCovered("combo-c-silent-controls"), "combo-c-silent-controls 应已实现行为验证");
        Assert.True(!TrustedSpec.IsCaseCovered("backtrack-recovery"), "backtrack-recovery 只做结构校验");
        Assert.True(!TrustedSpec.IsCaseCovered("danger-and-safe-ending"), "danger-and-safe-ending 只做结构校验");
        Assert.Equal(6, TrustedSpec.RequiredCases.Length, "v1 必测案例规格数");
        Assert.True(result.Notes.Any(n => n.Contains("全部 6 个必测案例执行独立 v1 结构校验", StringComparison.Ordinal)), "说明应声明全案例结构校验");
        Assert.True(result.Notes.Any(n => n.Contains("行为重放与字段比对覆盖已实现案例 bell-5of6、combo-a-6of6、combo-c-three-rings、combo-c-silent-controls", StringComparison.Ordinal)), "说明应分开已实现案例行为验证");
        Assert.True(result.Notes.Any(n => n.Contains("backtrack-recovery、danger-and-safe-ending", StringComparison.Ordinal) && n.Contains("只校验结构", StringComparison.Ordinal)), "说明应明确未支持案例只做结构校验");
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

        var unsupported = CloneFixture();
        unsupported["cases"]![0]!["steps"]![0]!["operation"]!.AsObject().Remove("rules");
        unsupported["cases"]![0]!["steps"]![0]!["operation"]!["op"] = "focus";
        unsupported["cases"]![0]!["steps"]![0]!["operation"]!["targetId"] = "cup.01";
        var unsupportedResult = ReplayVerifier.VerifyFixture(unsupported, LoadManifest());
        Assert.True(!unsupportedResult.Ok, "结构签名不匹配的未覆盖操作 focus 必须显式失败");
        Assert.True(unsupportedResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Message.Contains("操作标识", StringComparison.Ordinal)), "结构校验应报操作签名不符");
        Assert.True(unsupportedResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation.op" && d.Message.Contains("未覆盖", StringComparison.Ordinal)), "行为校验应显式标明未覆盖操作");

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

    private static JsonArray CloneRules(JsonObject operation)
    {
        var arr = new JsonArray();
        if (operation["rules"] is JsonArray rules)
        {
            foreach (var rule in rules) arr.Add(rule is null ? null : rule.DeepClone());
        }
        return arr;
    }

    private static RuleDef?[] ParseRawRuleSlots(JsonArray rules)
    {
        var slots = new RuleDef?[Math.Max(4, rules.Count)];
        for (var i = 0; i < rules.Count; i++)
        {
            slots[i] = rules[i] is null ? null : RuleParser.Parse(rules[i]!);
        }
        return slots.Length > 4 ? slots[..4] : slots;
    }

    private static List<string> IssueKeys(IEnumerable<ValidationIssue> issues)
    {
        return issues.Select(i => $"{i.Code}@{i.Path ?? "-"}#{i.RuleId ?? "-"}").ToList();
    }

    private static void AssertIssueKeys(IEnumerable<ValidationIssue> issues, params string[] expected)
    {
        var actual = IssueKeys(issues);
        Assert.Equal(string.Join(" | ", expected), string.Join(" | ", actual), "校验问题序列应与 TS validateDraft 一致");
    }

    private static void TestResidualSeatRegression()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var comboOp = FindCase(fixture, "combo-a-6of6")["steps"]![0]!["operation"]!.AsObject();

        // 任意合法变体：第 1 响基线，第 2 响把 A.R1 改为“有 Guest 身份的席位移除 Guest”。
        var (engine, _) = CreateEngine(fixture);
        var first = engine.Ring(ParseRuleSlots(comboOp));
        Assert.Equal(ExpectedComboAFirstHash, first.ResultHash, "残留席位变体首响应与基线一致");
        var raw = CloneRules(comboOp);
        var removeRule = (JsonObject)raw[0]!.DeepClone();
        removeRule["subject"] = JsonNode.Parse("""{"kind":"type","type":"Seat","identity":"Guest"}""");
        removeRule["conditions"] = new JsonArray();
        removeRule["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"remove","identity":"Guest"}""");
        raw[0] = removeRule;
        var second = engine.Ring(ParseRawRuleSlots(raw));
        Assert.Equal("ce4291e56295bcc95122ebfcd0f716f31e71f7935226115a88ff485934d81bb7", second.ResultHash,
            "移除已入席 Guest 身份后的 ResultHash 应与独立 TS 推演一致（含 ResidualSeat 冲突）");
        Assert.Equal(5, second.Goal.Completion, "残留席位异常使 seat.06 不计分：5/6");
        var seat06 = second.Goal.SeatStatus["seat.06"];
        Assert.Equal("BlockedByConflict", seat06.Reason, "seat.06 应因残留席位冲突被阻断");
        Assert.Equal("residual:seat.06@seat.06", string.Join(",", seat06.BlockedBy), "blockedBy 应指向 residual 冲突键");
        Assert.Equal(3, second.World.Anomalies.Count, "异常数应为 3（cross.identity + residual + self.seat）");
        Assert.True(second.World.Anomalies.Any(a => a?["key"]?.GetValue<string>() == "residual:seat.06@seat.06"
            && a["type"]?.GetValue<string>() == "ResidualSeat"
            && a["blocking"]?.GetValue<bool>() == true
            && a["subjectId"]?.GetValue<string>() == "seat.06"
            && a["seatId"]?.GetValue<string>() == "seat.06"
            && a["message"]?.GetValue<string>() == "席位 seat.06 仍记得一个已不是宾客的对象 seat.06"
            && a["details"]?["guestId"]?.GetValue<string>() == "seat.06"
            && a["details"]?["seatId"]?.GetValue<string>() == "seat.06"), "应生成完整 ResidualSeat 阻断异常");
        Assert.Equal(1, second.World.Conflicts.Count, "应生成 1 条 ResidualSeat 冲突");
        var conflict = second.World.Conflicts[0]!;
        Assert.Equal("residual:seat.06@seat.06", conflict["key"]?.GetValue<string>(), "ResidualSeat 冲突键");
        Assert.Equal("ResidualSeat", conflict["type"]?.GetValue<string>(), "ResidualSeat 冲突类型");
        Assert.Equal("Identity", conflict["property"]?.GetValue<string>(), "ResidualSeat 冲突属性");
        Assert.Equal("seat.06", conflict["objectId"]?.GetValue<string>(), "ResidualSeat objectId");
        Assert.Equal("seat.06", conflict["oldValue"]?.GetValue<string>(), "ResidualSeat oldValue 为占座边");
        Assert.Equal("system.qualification", conflict["sources"]![0]?.GetValue<string>(), "ResidualSeat 来源");
        Assert.Equal("SeatedWithoutGuest", conflict["values"]![0]!["value"]?.GetValue<string>(), "ResidualSeat values[0].value");
        Assert.Equal(false, conflict["values"]![0]!["gray"]!.GetValue<bool>(), "ResidualSeat gray=false");
        Assert.Equal(5, second.World.RoundStats.RaiseRecords.Count, "失去身份后举杯记录被清理，仅剩 5 条");
        var state = Projector.ProjectSnapshot(engine, second, manifest, null);
        Assert.Equal(47, state["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "ResidualSeat 冲突使黑雾权重为 47");
        Assert.Equal(25, state["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "云海权重 25");
        Assert.Equal(28, state["chapter"]!["presentation"]!["overlap"]!.GetValue<int>(), "交叠权重 28");
        Assert.Equal("mist", state["chapter"]!["presentation"]!["phase"]!.GetValue<string>(), "相位应为黑雾");

        // 恢复身份后残留冲突解除（异常保留历史，计分不再被阻断）。
        var bellRule = FindCase(fixture, "bell-5of6")["steps"]![0]!["operation"]!["rules"]![0]!.DeepClone();
        var revoke = JsonNode.Parse("""{"id":"T06.revoke","ownerKind":"player","label":"T06.revoke","subject":{"kind":"id","id":"guest.01"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Become","polarity":"remove","identity":"Guest"}}""")!;
        var restore = JsonNode.Parse("""{"id":"T06.restore","ownerKind":"player","label":"T06.restore","subject":{"kind":"id","id":"guest.01"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Become","polarity":"add","identity":"Guest"}}""")!;
        var (revEngine, _) = CreateEngine(fixture);
        var revoked = revEngine.Ring(ParseRawRuleSlots(new JsonArray(bellRule.DeepClone(), revoke.DeepClone(), null, null)));
        Assert.Equal("a53ed6c3a1a6016d7ce455b7439c14e1ef1b90f3286be7ef080c7838c562c7ec", revoked.ResultHash, "撤销宾客身份后哈希与 TS 一致");
        Assert.Equal(4, revoked.Goal.Completion, "撤销 guest.01 后 4/6");
        Assert.Equal("BlockedByConflict", revoked.Goal.SeatStatus["seat.01"].Reason, "seat.01 被残留冲突阻断");
        Assert.Equal("residual:guest.01@seat.01", string.Join(",", revoked.Goal.SeatStatus["seat.01"].BlockedBy), "seat.01 blockedBy residual");
        Assert.Equal(1, revoked.World.Conflicts.Count, "撤销后产生 1 条 residual 冲突");
        var revokedState = Projector.ProjectSnapshot(revEngine, revoked, manifest, null);
        Assert.Equal(78, revokedState["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "撤销后黑雾 78");
        Assert.Equal(22, revokedState["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "撤销后云海 22");

        var restored = revEngine.Ring(ParseRawRuleSlots(new JsonArray(bellRule.DeepClone(), restore.DeepClone(), null, null)));
        Assert.Equal("713045cd60f3242f6239e3f85996598e5062e598ab086089efa66fc1344c153c", restored.ResultHash, "恢复身份后哈希与 TS 一致");
        Assert.Equal(0, restored.World.Conflicts.Count, "恢复 Guest 身份后 residual 冲突应清除");
        Assert.Equal(1, restored.World.Anomalies.Count, "历史 residual 异常仍保留以防丢失记录");
        Assert.Equal("NoRaiseRecord", restored.Goal.SeatStatus["seat.01"].Reason, "冲突清除后回到正常未举杯原因");
        Assert.Equal(4, restored.Goal.Completion, "恢复身份当轮仍需重新举杯，4/6");
        Assert.True(restored.World.Objects["guest.01"].Identities.Contains("Guest"), "guest.01 身份恢复");
        var restoredState = Projector.ProjectSnapshot(revEngine, restored, manifest, null);
        Assert.Equal(72, restoredState["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "恢复后黑雾 72");
        Assert.Equal(28, restoredState["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "恢复后云海 28");

        var again = revEngine.Ring(ParseRawRuleSlots(new JsonArray(bellRule.DeepClone(), null, null, null)));
        Assert.Equal("5b2abab75ad967775d5f84a744faa0bfca2091eeaf50bfb884fdacaa5532831c", again.ResultHash, "再响哈希与 TS 一致");
        Assert.Equal(5, again.Goal.Completion, "再响恢复 5/6");
        Assert.Equal("Fulfillment", again.Goal.SeatStatus["seat.01"].Via, "seat.01 恢复履约");
    }

    private static void TestMixedCaseCollationAndConflicts()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        // Node v26.13.0/en-US localeCompare 固定向量：不能把混合大小写 ID 当成 Ordinal。
        var ids = new[]
        {
            "A.R4", "A.addG", "A.rmG", "A.R3", "A.R1", "A.R2", "F.base", "a", "A", "a_b", "a-b", "a.b",
            "A.R10", "B.x", "b.x", "A10", "A2", "C.R1", "C.R2", "C.R3", "C.R4", "A_1", "A-1", "A.1",
        };
        var sorted = ids.OrderBy(x => x, JsCollation.Comparer.Instance).ToList();
        var expectedSorted = new[]
        {
            "a", "A", "A_1", "a_b", "A-1", "a-b", "A.1", "A.addG", "a.b", "A.R1", "A.R10", "A.R2", "A.R3",
            "A.R4", "A.rmG", "A10", "A2", "b.x", "B.x", "C.R1", "C.R2", "C.R3", "C.R4", "F.base",
        };
        Assert.Equal(string.Join(",", expectedSorted), string.Join(",", sorted), "JsCollation 应与 Node localeCompare 向量一致");
        Assert.True(JsCollation.Compare("A.addG", "A.R4") < 0, "A.addG 应排在 A.R4 前（与 Ordinal 相反）");
        Assert.True(JsCollation.Compare("A.R1", "A.R10") < 0 && JsCollation.Compare("A.R10", "A.R2") < 0, "A.R1 短前缀先于 A.R10，且按数字主权重 A.R10 先于 A.R2");
        Assert.True(JsCollation.Compare("a", "A") < 0 && JsCollation.Compare("A", "a") > 0, "主权重相同，小写先于大写");
        Assert.True(JsCollation.Compare("B.x", "b.x") > 0 && JsCollation.Compare("b.x", "B.x") < 0, "主权重相同，小写先于大写（首字母 B/b）");
        Assert.True(JsCollation.Compare("A.addG", "A.addG") == 0, "相同 ID 比较为 0");

        var comboOp = FindCase(fixture, "combo-a-6of6")["steps"]![0]!["operation"]!.AsObject();
        var (engine, _) = CreateEngine(fixture);
        var first = engine.Ring(ParseRuleSlots(comboOp));
        Assert.Equal(ExpectedComboAFirstHash, first.ResultHash, "混合大小写变体首响应与基线一致");

        // 第 2 响：A.addG/A.rmG 同轮增删 Guest，规则执行顺序按 localeCompare（A.addG 在 A.R4 前）。
        var raw = new JsonArray();
        raw.Add(JsonNode.Parse("""{"id":"A.addG","ownerKind":"player","label":"已有宾身份的席位再加宾客。","subject":{"kind":"type","type":"Seat","identity":"Guest"},"conditions":[],"action":{"kind":"Become","polarity":"add","identity":"Guest"}}"""));
        raw.Add(JsonNode.Parse("""{"id":"A.rmG","ownerKind":"player","label":"已有宾身份的席位移除宾客。","subject":{"kind":"type","type":"Seat","identity":"Guest"},"conditions":[],"action":{"kind":"Become","polarity":"remove","identity":"Guest"}}"""));
        raw.Add(comboOp["rules"]![2]!.DeepClone());
        raw.Add(comboOp["rules"]![3]!.DeepClone());
        var second = engine.Ring(ParseRawRuleSlots(raw));
        Assert.Equal("73e1c080d2e10bb733a4f7a9c0c0a70a69000bc37bd101fb8bc0246013f2d626", second.ResultHash,
            "混合大小写规则 ID 同轮身份增删的 ResultHash 应与 TS localeCompare 推演一致");
        Assert.Equal(5, second.Goal.Completion, "身份互斥冲突使 seat.06 暂计 5/6");
        Assert.Equal("BlockedByConflict", second.Goal.SeatStatus["seat.06"].Reason, "seat.06 应被 identity:seat.06:Guest 阻断");
        Assert.Equal("identity:seat.06:Guest", string.Join(",", second.Goal.SeatStatus["seat.06"].BlockedBy), "blockedBy identity 冲突");
        Assert.Equal(3, second.World.Anomalies.Count, "异常 3 条：cross.identity + mutual.exclusion + self.seat");
        Assert.Equal(1, second.World.Conflicts.Count, "冲突 1 条 Identity");
        var conflict = second.World.Conflicts[0]!;
        Assert.Equal("Identity", conflict["type"]?.GetValue<string>(), "冲突类型 Identity");
        Assert.Equal("A.addG,A.rmG", string.Join(",", conflict["sources"]!.AsArray().Select(x => x!.GetValue<string>())), "冲突来源应含两个混合大小写规则 ID");
        Assert.Equal("A.addG,A.rmG", string.Join(",", conflict["values"]!.AsArray().Select(v => v!["sources"]![0]!.GetValue<string>())), "冲突 values 来源顺序");
        var state = Projector.ProjectSnapshot(engine, second, manifest, null);
        Assert.Equal(50, state["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "互斥冲突黑雾 50");
        Assert.Equal(24, state["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "互斥冲突云海 24");
        Assert.Equal(26, state["chapter"]!["presentation"]!["overlap"]!.GetValue<int>(), "互斥冲突交叠 26");
        // 执行顺序：BellRung 步的 fires 应为 A.addG（rejected）、A.R4×6（accepted）、A.rmG（rejected）。
        var bellStep = second.Trace.First(t => t.Event?.Type == "BellRung");
        var fireSummary = bellStep.Fires.Select(f => $"{f.RuleId}:{f.Outcome}").ToList();
        Assert.Equal(
            "A.addG:rejected,A.R4:accepted,A.R4:accepted,A.R4:accepted,A.R4:accepted,A.R4:accepted,A.R4:accepted,A.rmG:rejected",
            string.Join(",", fireSummary),
            "混合大小写规则应按 localeCompare 顺序展开并产生稳定 fire 顺序");
        Assert.Equal(1, bellStep.Fires.Count(f => f.RuleId == "A.addG" && f.RejectionReason == "同轮互斥：身份 Guest 保留旧锚点"), "A.addG 被同级互斥拒绝");
        Assert.Equal(1, bellStep.Fires.Count(f => f.RuleId == "A.rmG" && f.RejectionReason == "同轮互斥：身份 Guest 保留旧锚点"), "A.rmG 被同级互斥拒绝");
        var firstRaise = second.Trace.SelectMany(t => t.EventsDispatched).First(e => e.Type == "RaiseSucceeded");
        Assert.Equal("S1.E2.A.R4.1", firstRaise.SourceFireIds!.Single(), "A.addG 占据 fire 序号 0，A.R4 从 1 开始");

        // 大写 ID 对照（A.R1/A.R2）行为相同但哈希随 ID 变化。
        var (upperEngine, _) = CreateEngine(fixture);
        upperEngine.Ring(ParseRuleSlots(comboOp));
        var upperRaw = CloneRules(comboOp);
        upperRaw[0] = JsonNode.Parse("""{"id":"A.R1","ownerKind":"player","label":"已有宾客身份的席位再加宾客。","subject":{"kind":"type","type":"Seat","identity":"Guest"},"conditions":[],"action":{"kind":"Become","polarity":"add","identity":"Guest"}}""");
        upperRaw[1] = JsonNode.Parse("""{"id":"A.R2","ownerKind":"player","label":"已有宾客身份的席位移除宾客。","subject":{"kind":"type","type":"Seat","identity":"Guest"},"conditions":[],"action":{"kind":"Become","polarity":"remove","identity":"Guest"}}""");
        var upperSecond = upperEngine.Ring(ParseRawRuleSlots(upperRaw));
        Assert.Equal("b463ee157ea8d290173e1d5f66788b9488e982e9c1bfb3d3fb173a876ebcdae7", upperSecond.ResultHash,
            "大写规则 ID 同轮互斥哈希应与 TS 一致");
        Assert.Equal("BlockedByConflict", upperSecond.Goal.SeatStatus["seat.06"].Reason, "大写规则同样阻断 seat.06");
        Assert.Equal(6, upperSecond.World.RoundStats.RaiseRecords.Count, "大写规则下 A.R4 仍举 6 杯，记录 6 条");
        var upperBell = upperSecond.Trace.First(t => t.Event?.Type == "BellRung");
        Assert.Equal("A.R1,A.R2,A.R4", string.Join(",", upperBell.Fires.Select(f => f.RuleId).Distinct()), "大写规则按 ID 排序展开");
    }

    private static void TestDraftValidation()
    {
        var fixture = LoadFixture();
        var (engine, _) = CreateEngine(fixture);
        var world = engine.GetCurrent().World;
        JsonNode BaseRule() => JsonNode.Parse("""{"id":"F.base","ownerKind":"player","label":"每当钟响起，已入席宾客 举起 与其席位对应且属于自己的杯子。","subject":{"kind":"type","identity":"Guest","seated":"seated"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Raise","polarity":"add","target":{"kind":"corresponding","of":{"kind":"seatOf","of":{"kind":"self"}},"targetType":"Cup"}}}""")!;
        JsonNode Mut(Action<JsonObject> mutate)
        {
            var node = BaseRule();
            mutate(node.AsObject());
            return node;
        }
        List<ValidationIssue> Validate(params JsonNode?[] rules)
        {
            var arr = new JsonArray();
            foreach (var r in rules) arr.Add(r is null ? null : r.DeepClone());
            return DraftValidator.ValidateDraft(arr, world, Array.Empty<string>());
        }

        // 夹具覆盖案例的规则全部通过草稿校验。
        foreach (var caseId in new[] { "bell-5of6", "combo-a-6of6", "combo-c-three-rings", "combo-c-silent-controls" })
        {
            foreach (var step in FindCase(fixture, caseId)["steps"]!.AsArray())
            {
                var op = step!["operation"] as JsonObject;
                if (op?["rules"] is not JsonArray rules) continue;
                var issues = DraftValidator.ValidateDraft(rules.DeepClone(), world, Array.Empty<string>());
                Assert.Equal(0, issues.Count, $"{caseId} 合法规则不应被校验拒绝：{string.Join("; ", IssueKeys(issues))}");
            }
        }

        AssertIssueKeys(Validate(BaseRule()));
        AssertIssueKeys(Validate(Mut(r => r["subject"] = JsonNode.Parse("""{"kind":"type","identity":"MissingWarden","seated":"seated"}"""))),
            "MISSING_GUEST_CAPABILITY@action#F.base");
        AssertIssueKeys(Validate(Mut(r => r["subject"] = JsonNode.Parse("""{"kind":"type","type":"Seat","identity":"Autonomous","seated":"unseated"}"""))),
            "MISSING_GUEST_CAPABILITY@action#F.base");
        AssertIssueKeys(Validate(Mut(r =>
        {
            r["subject"] = JsonNode.Parse("""{"kind":"type","type":"Seat","identity":"Autonomous","seated":"unseated"}""");
            r["action"] = JsonNode.Parse("""{"kind":"SeatAt","polarity":"add","target":{"kind":"self"}}""");
        })), "MISSING_GUEST_CAPABILITY@action#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"add","identity":"Operator"}"""))),
            "PROTECTED_IDENTITY@action.identity#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"remove","identity":"MissingWarden"}"""))),
            "PROTECTED_IDENTITY@action.identity#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"add","identity":"Nonexistent"}"""))),
            "PERMISSION_DENIED@action.identity#F.base");
        Assert.Equal(0, DraftValidator.ValidateDraft(new JsonArray(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"add","identity":"Nonexistent"}"""))), world, new[] { "become:Nonexistent" }).Count,
            "显式解锁 become:Nonexistent 后 Become Nonexistent 应通过校验");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"add","identity":"6/6"}"""))),
            "TARGET_PROTECTED@action.identity#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"SeatAt","polarity":"remove","target":{"kind":"seatOf","of":{"kind":"self"}},"signLegalLeave":true}"""))),
            "PERMISSION_DENIED@action.signLegalLeave#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"SeatAt","polarity":"add","target":{"kind":"self"},"signLegalLeave":true}"""))),
            "PERMISSION_DENIED@action.signLegalLeave#F.base", "INVALID_RULE@action.signLegalLeave#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Raise","polarity":"remove","target":{"kind":"corresponding","of":{"kind":"seatOf","of":{"kind":"self"}},"targetType":"Cup"}}"""))),
            "INVALID_POLARITY@action.polarity#F.base");
        AssertIssueKeys(Validate(Mut(r => r["subject"] = JsonNode.Parse("""{"kind":"id","id":"banquet.01"}"""))),
            "TARGET_PROTECTED@subject#F.base", "MISSING_GUEST_CAPABILITY@action#F.base");
        AssertIssueKeys(Validate(Mut(r => r["subject"] = JsonNode.Parse("""{"kind":"id","id":"nope"}"""))),
            "UNKNOWN_OBJECT@subject.id#F.base", "MISSING_GUEST_CAPABILITY@action#F.base");
        AssertIssueKeys(Validate(Mut(r => r["subject"] = JsonNode.Parse("""{"kind":"type"}"""))),
            "SUBJECT_SCOPE_REQUIRED@subject#F.base", "MISSING_GUEST_CAPABILITY@action#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"]!.AsObject().Remove("target"))),
            "INVALID_ACTION_TARGET_TYPE@action.target#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"]!["target"] = null)),
            "INVALID_VOCABULARY@action.target#F.base", "INVALID_ACTION_TARGET_TYPE@action.target#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"]!["target"] = JsonNode.Parse("""{"kind":"const","id":"nope"}"""))),
            "UNKNOWN_OBJECT@action.target#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"]!["target"] = JsonNode.Parse("""{"kind":"const","id":"banquet.01"}"""))),
            "TARGET_PROTECTED@action.target#F.base");
        AssertIssueKeys(Validate(Mut(r => r["conditions"] = JsonNode.Parse("""[{"kind":"Existence","target":{"kind":"self"},"exists":true},{"kind":"Existence","target":{"kind":"self"},"exists":true},{"kind":"Existence","target":{"kind":"self"},"exists":true}]"""))),
            "CONDITION_LIMIT@conditions#F.base");
        AssertIssueKeys(Validate(Mut(r => r["conditions"] = JsonNode.Parse("""[{"kind":"Or"}]"""))),
            "UNSUPPORTED_LOGIC@conditions[0]#F.base");
        AssertIssueKeys(Validate(Mut(r => r["exception"] = JsonNode.Parse("""{"kind":"Existence","target":{"kind":"self"},"exists":true,"exception":{"kind":"Existence","target":{"kind":"self"},"exists":true}}"""))),
            "NESTED_EXCEPTION@exception#F.base");
        AssertIssueKeys(Validate(Mut(r => { r["exception"] = null; r["exceptions"] = new JsonArray(); })),
            "EXCEPTION_LIMIT@exceptions#F.base");
        AssertIssueKeys(Validate(Mut(r => r["trigger"] = null)), "INVALID_RULE@trigger#F.base");
        AssertIssueKeys(Validate(Mut(r => { r["subject"] = JsonNode.Parse("""{"kind":"type","type":null,"identity":"Guest"}"""); r["action"] = JsonNode.Parse("""{"kind":"Become","identity":"Guest"}"""); })),
            "INVALID_VOCABULARY@subject.type#F.base");
        AssertIssueKeys(Validate(Mut(r => { r["subject"]!["seated"] = null; r["action"] = JsonNode.Parse("""{"kind":"Become","identity":"Guest"}"""); })),
            "INVALID_RULE@subject.seated#F.base");
        AssertIssueKeys(Validate(Mut(r => { r["subject"]!["identity"] = null; r["action"] = JsonNode.Parse("""{"kind":"Become","identity":"Guest"}"""); })),
            "INVALID_VOCABULARY@subject.identity#F.base", "SUBJECT_SCOPE_REQUIRED@subject#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","identity":"Guest","polarity":5}"""))),
            "INVALID_POLARITY@action.polarity#F.base");
        AssertIssueKeys(Validate(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","identity":"Guest","polarity":null}"""))));
        AssertIssueKeys(Validate(BaseRule(), BaseRule()), "DUPLICATE_RULE_ID@rules[1]#F.base");
        AssertIssueKeys(Validate(BaseRule(), BaseRule(), BaseRule(), BaseRule(), BaseRule()),
            "SLOT_LIMIT@rules#-", "DUPLICATE_RULE_ID@rules[1]#F.base", "DUPLICATE_RULE_ID@rules[2]#F.base",
            "DUPLICATE_RULE_ID@rules[3]#F.base", "DUPLICATE_RULE_ID@rules[4]#F.base");
        AssertIssueKeys(Validate(BaseRule(), null, null, null));
        AssertIssueKeys(Validate(Mut(r => { r["action"] = JsonNode.Parse("""{"kind":"Follow","polarity":"add","target":{"kind":"token","value":"Blank"}}"""); })),
            "INVALID_ACTION_TARGET_TYPE@action.target#F.base", "INVALID_ACTION_TARGET_TYPE@action.target#F.base");
        AssertIssueKeys(Validate(Mut(r => { r["subject"] = JsonNode.Parse("""{"kind":"type","type":"Seat"}"""); r["action"] = JsonNode.Parse("""{"kind":"Display","polarity":"add","target":{"kind":"self"}}"""); })),
            "INVALID_ACTION_SUBJECT_TYPE@subject#F.base");

        // 非法草稿在 Ring/SilentOpen 提交前被拒绝，且不写快照、不消耗快照序号。
        var invalidRule = (JsonObject)Mut(r => r["subject"] = JsonNode.Parse("""{"kind":"type","identity":"MissingWarden","seated":"seated"}""")).DeepClone();
        var ex = Assert.Throws<RuleValidationException>(() => engine.Ring(new RuleDef?[] { RuleParser.Parse(invalidRule), null, null, null }));
        Assert.Equal("MISSING_GUEST_CAPABILITY@action#F.base", IssueKeys(ex.Issues).Single(), "Ring 拒绝非法草稿并保留问题明细");
        Assert.Equal("snap.0000", engine.GetCurrent().SnapshotId, "校验失败不切快照");
        Assert.Equal(1, engine.Timeline.Count, "校验失败不写时间线");
        Assert.Equal(0, engine.GetCurrent().World.RoundStats.RaiseRecords.Count, "校验失败不产生举杯记录");
        var exSilent = Assert.Throws<RuleValidationException>(() => engine.SilentOpen(new RuleDef?[] { RuleParser.Parse(invalidRule), null, null, null }));
        Assert.Equal("MISSING_GUEST_CAPABILITY@action#F.base", IssueKeys(exSilent.Issues).Single(), "SilentOpen 同样执行草稿校验");
        Assert.Equal(1, engine.Timeline.Count, "SilentOpen 校验失败不写时间线");
        var valid = engine.Ring(ParseRuleSlots(FindCase(fixture, "bell-5of6")["steps"]![0]!["operation"]!.AsObject()));
        Assert.Equal("snap.0001", valid.SnapshotId, "先前校验失败不消耗快照序号");
        Assert.Equal(ExpectedBellHash, valid.ResultHash, "校验失败后合法敲钟仍得到基线哈希");
    }

    private static void TestComboCThreeRingsAndSilentControls()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);
        var first = RunCaseStep(fixture, engine, "combo-c-three-rings", 0);
        Assert.Equal("snap.0001", first.SnapshotId, "组合 C 三响快照");
        Assert.Equal("main", first.BranchId, "组合 C 分支");
        Assert.Equal(1, first.Round, "组合 C 轮次");
        Assert.Equal(5, first.Goal.Completion, "组合 C 三响后 5/6");
        Assert.Equal("EmptySeatNoLegalLeave", first.Goal.SeatStatus["seat.06"].Reason, "组合 C 不改变 seat.06 空席原因");
        Assert.Equal("51bfc169a2dd881b50427f802f12505b6630dffe806df92ab0a45b0ff3d92592", first.ResultHash, "组合 C 三响哈希");
        var firstState = Projector.ProjectSnapshot(engine, first, manifest, null);
        Assert.Equal(23, firstState["counts"]!["traceSteps"]!.GetValue<int>(), "组合 C trace 步数");
        Assert.Equal(42, firstState["counts"]!["eventLogEntries"]!.GetValue<int>(), "组合 C eventLog 条数");
        Assert.Equal(15, firstState["counts"]!["popped"]!["RaiseSucceeded"]!.GetValue<int>(), "组合 C 消费 15 次举杯（3 批 ×5）");
        Assert.Equal(3, firstState["counts"]!["popped"]!["BellRung"]!.GetValue<int>(), "组合 C 消费 3 次钟响");
        Assert.Equal(3, firstState["counts"]!["popped"]!["AllSeatedRaised"]!.GetValue<int>(), "组合 C 3 次全员举杯");
        Assert.Equal(15, firstState["counts"]!["dispatched"]!["RaiseSucceeded"]!.GetValue<int>(), "组合 C 派发 15 次举杯");
        Assert.Equal(2, firstState["counts"]!["dispatched"]!["BellRung"]!.GetValue<int>(), "组合 C 规则额外派发 2 次钟响（加输入共 3 次）");
        Assert.Equal(3, firstState["counts"]!["dispatched"]!["AllSeatedRaised"]!.GetValue<int>(), "组合 C 派发 3 次全员举杯");
        Assert.Equal(3, firstState["counts"]!["bellRoundRingCount"]!.GetValue<int>(), "本轮钟响计数累计为 3");
        Assert.Equal(3, firstState["counts"]!["bellTotalRingCount"]!.GetValue<int>(), "累计钟响计数为 3");
        Assert.Equal(5, firstState["counts"]!["raiseRecords"]!.GetValue<int>(), "本轮举杯记录 5 条");
        Assert.Equal(0, firstState["counts"]!["anomalies"]!.GetValue<int>(), "组合 C 异常为 0");
        Assert.Equal(0, firstState["counts"]!["conflicts"]!.GetValue<int>(), "组合 C 冲突为 0");
        for (var i = 1; i <= 5; i++)
        {
            var gid = $"guest.0{i}";
            Assert.True(first.World.Objects[gid].Identities.Contains("Autonomous"), $"{gid} 三响后获得持续身份 Autonomous");
            Assert.Equal(1, first.World.RoundStats.RaiseRecords.Count(r => r.GuestId == gid), $"{gid} 三批同名记录合并为 1 条");
        }
        Assert.Equal(5, first.TriggerLocks.Count, "五名宾客各一条 C.R3 持久锁");
        Assert.True(first.TriggerLocks.All(k => k.StartsWith("C.R3|", StringComparison.Ordinal)), "仅 C.R3 持久锁");
        Assert.Equal("retain", firstState["chapter"]!["stageId"]!.GetValue<string>(), "组合 C 章节阶段");
        Assert.Equal(58, firstState["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "组合 C 黑雾 58");
        Assert.Equal(42, firstState["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "组合 C 云海 42");
        Assert.Equal(0, firstState["chapter"]!["presentation"]!["overlap"]!.GetValue<int>(), "组合 C 交叠 0");

        // 静默开轮三组对照：从同一 snap.0001 回溯后分别静默开轮。
        var controls = FindCase(fixture, "combo-c-silent-controls");
        var (ctlEngine, _) = CreateEngine(fixture);
        var ctlFirst = RunCaseStep(fixture, ctlEngine, "combo-c-silent-controls", 0);
        Assert.Equal("51bfc169a2dd881b50427f802f12505b6630dffe806df92ab0a45b0ff3d92592", ctlFirst.ResultHash, "静默对照首响与三响案例一致");
        var back1 = ctlEngine.Backtrack("snap.0001");
        Assert.Equal("snap.0001", back1.SnapshotId, "回溯返回目标快照");
        Assert.Equal("snap.0001", ctlEngine.GetCurrent().SnapshotId, "回溯只移动当前指针");
        Assert.Equal(2, ctlEngine.Timeline.Count, "回溯不新增快照");

        // 对照 1：全规则静默开轮 → 20 举杯 / 3 钟响 / 5 分。
        var fullSilent = RunSilentStep(fixture, ctlEngine, "combo-c-silent-controls", 2);
        Assert.Equal("snap.0002", fullSilent.SnapshotId, "全规则静默快照");
        Assert.Equal("snap.0001", fullSilent.ParentId, "全规则静默父快照");
        Assert.Equal("main", fullSilent.BranchId, "线性延伸继承 main 分支");
        Assert.Equal(2, fullSilent.Round, "全规则静默进入第 2 轮");
        Assert.Equal(5, fullSilent.Goal.Completion, "全规则静默仍 5/6");
        Assert.Equal("603691061f532d92639f7ec2574b152371f7518cd28152e2c95a54155ed46847", fullSilent.ResultHash, "全规则静默哈希");
        var fullState = Projector.ProjectSnapshot(ctlEngine, fullSilent, manifest, null);
        Assert.Equal(29, fullState["counts"]!["traceSteps"]!.GetValue<int>(), "全规则静默 trace 步数 29");
        Assert.Equal(55, fullState["counts"]!["eventLogEntries"]!.GetValue<int>(), "全规则静默 eventLog 55");
        Assert.Equal(20, fullState["counts"]!["popped"]!["RaiseSucceeded"]!.GetValue<int>(), "全规则静默举杯 20");
        Assert.Equal(3, fullState["counts"]!["popped"]!["BellRung"]!.GetValue<int>(), "全规则静默钟响 3");
        Assert.Equal(4, fullState["counts"]!["popped"]!["AllSeatedRaised"]!.GetValue<int>(), "全规则静默全员举杯 4");
        Assert.Equal(20, fullState["counts"]!["dispatched"]!["RaiseSucceeded"]!.GetValue<int>(), "全规则静默派发举杯 20");
        Assert.Equal(3, fullState["counts"]!["dispatched"]!["BellRung"]!.GetValue<int>(), "全规则静默派发钟响 3");
        Assert.Equal(3, fullState["counts"]!["bellRoundRingCount"]!.GetValue<int>(), "第 2 轮本轮钟响计数从 0 重新累计到 3");
        Assert.Equal(6, fullState["counts"]!["bellTotalRingCount"]!.GetValue<int>(), "累计钟响计数 3+3=6");
        Assert.Equal(5, fullState["counts"]!["raiseRecords"]!.GetValue<int>(), "新轮举杯记录重置后重新 5 条");
        Assert.Equal(5, fullSilent.TriggerLocks.Count, "同内容 C.R3 锁保留 5 条");
        Assert.True(fullSilent.World.Objects["guest.01"].Identities.Contains("Autonomous"), "跨轮持续身份 Autonomous 保留");

        Assert.Equal("snap.0001", ctlEngine.Backtrack("snap.0001").SnapshotId, "再次回溯 snap.0001");
        Assert.Equal(3, ctlEngine.Timeline.Count, "回溯不删除 snap.0002");
        // 对照 2：删 R2 静默开轮 → 5 举杯 / 0 钟响 / 5 分。
        var noR2 = RunSilentStep(fixture, ctlEngine, "combo-c-silent-controls", 4);
        Assert.Equal("snap.0003", noR2.SnapshotId, "删 R2 静默快照");
        Assert.Equal("snap.0001", noR2.ParentId, "删 R2 静默父快照");
        Assert.Equal("branch:snap.0003", noR2.BranchId, "从已有子节点的 snap.0001 分叉");
        Assert.Equal(2, noR2.Round, "删 R2 静默第 2 轮");
        Assert.Equal(5, noR2.Goal.Completion, "删 R2 静默 5/6");
        Assert.Equal("a9c601660e168e99b9c0f6d68ebb0bc7d77d63cbb7443ede1b4d8153c7aea2af", noR2.ResultHash, "删 R2 静默哈希");
        var noR2State = Projector.ProjectSnapshot(ctlEngine, noR2, manifest, null);
        Assert.Equal(8, noR2State["counts"]!["traceSteps"]!.GetValue<int>(), "删 R2 静默 trace 步数 8");
        Assert.Equal(13, noR2State["counts"]!["eventLogEntries"]!.GetValue<int>(), "删 R2 静默 eventLog 13");
        Assert.Equal(5, noR2State["counts"]!["popped"]!["RaiseSucceeded"]!.GetValue<int>(), "删 R2 静默举杯 5");
        Assert.Equal(0, noR2State["counts"]!["popped"]!["BellRung"]!.GetValue<int>(), "删 R2 静默钟响 0");
        Assert.Equal(1, noR2State["counts"]!["popped"]!["AllSeatedRaised"]!.GetValue<int>(), "删 R2 静默全员举杯 1");
        Assert.Equal(5, noR2State["counts"]!["dispatched"]!["RaiseSucceeded"]!.GetValue<int>(), "删 R2 静默派发举杯 5");
        Assert.Equal(0, noR2State["counts"]!["dispatched"]!["BellRung"]!.GetValue<int>(), "删 R2 静默派发钟响 0");
        Assert.Equal(0, noR2State["counts"]!["bellRoundRingCount"]!.GetValue<int>(), "本轮钟响计数为 0");
        Assert.Equal(3, noR2State["counts"]!["bellTotalRingCount"]!.GetValue<int>(), "累计钟响计数保留 3");
        Assert.Equal(5, noR2State["counts"]!["raiseRecords"]!.GetValue<int>(), "删 R2 静默举杯记录 5");
        Assert.Equal(0, noR2.TriggerLocks.Count, "删 R2 静默后 C.R3 条件不成立，触发锁清空");
        Assert.True(noR2.World.Objects["guest.01"].Identities.Contains("Autonomous"), "静默开轮不清除持续身份");

        Assert.Equal("snap.0001", ctlEngine.Backtrack("snap.0001").SnapshotId, "第三次回溯 snap.0001");
        Assert.Equal(4, ctlEngine.Timeline.Count, "回溯后时间线保留 snap.0002/snap.0003");
        // 对照 3：删 R4 静默开轮 → 0 举杯 / 0 钟响 / 0 分。
        var noR4 = RunSilentStep(fixture, ctlEngine, "combo-c-silent-controls", 6);
        Assert.Equal("snap.0004", noR4.SnapshotId, "删 R4 静默快照");
        Assert.Equal("snap.0001", noR4.ParentId, "删 R4 静默父快照");
        Assert.Equal("branch:snap.0004", noR4.BranchId, "删 R4 再次从 snap.0001 分叉");
        Assert.Equal(2, noR4.Round, "删 R4 静默第 2 轮");
        Assert.Equal(0, noR4.Goal.Completion, "删 R4 静默新轮清空记录：0/6");
        Assert.Equal("9defd268756c25f1f733016c5e31d77815562436e5b44d33cd6236744d3bac7c", noR4.ResultHash, "删 R4 静默哈希");
        var noR4State = Projector.ProjectSnapshot(ctlEngine, noR4, manifest, null);
        Assert.Equal(2, noR4State["counts"]!["traceSteps"]!.GetValue<int>(), "删 R4 静默 trace 步数 2");
        Assert.Equal(1, noR4State["counts"]!["eventLogEntries"]!.GetValue<int>(), "删 R4 静默 eventLog 1（仅 RoundStarted）");
        Assert.Equal(0, noR4State["counts"]!["popped"]!["RaiseSucceeded"]!.GetValue<int>(), "删 R4 静默举杯 0");
        Assert.Equal(0, noR4State["counts"]!["popped"]!["BellRung"]!.GetValue<int>(), "删 R4 静默钟响 0");
        Assert.Equal(0, noR4State["counts"]!["popped"]!["AllSeatedRaised"]!.GetValue<int>(), "删 R4 静默全员举杯 0");
        Assert.Equal(0, noR4State["counts"]!["bellRoundRingCount"]!.GetValue<int>(), "本轮钟响计数 0");
        Assert.Equal(3, noR4State["counts"]!["bellTotalRingCount"]!.GetValue<int>(), "累计钟响计数保留 3");
        Assert.Equal(0, noR4State["counts"]!["raiseRecords"]!.GetValue<int>(), "删 R4 静默举杯记录 0");
        Assert.Equal(0, noR4.TriggerLocks.Count, "删 R4 静默触发锁清空");
        Assert.Equal(72, noR4State["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "删 R4 静默黑雾 72");
        Assert.Equal(28, noR4State["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "删 R4 静默云海 28");
        Assert.True(noR4.World.Objects["guest.01"].Identities.Contains("Autonomous"), "删 R4 后持续身份仍在世界状态保留");
        Assert.Equal(5, ctlEngine.Timeline.Count, "三次静默分支共存 snap.0000..snap.0004");
        Assert.Equal("branch:snap.0003", ctlEngine.GetSnapshot("snap.0003")!.BranchId, "旧分支 snap.0003 保留");
        Assert.Equal("branch:snap.0004", ctlEngine.GetSnapshot("snap.0004")!.BranchId, "旧分支 snap.0004 保留");
    }

    private static void TestComboCVariants()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var op = FindCase(fixture, "combo-c-three-rings")["steps"]![0]!["operation"]!.AsObject();
        var (engine, _) = CreateEngine(fixture);
        var reordered = ParseRuleSlots(op).Reverse().ToArray();
        var snap = engine.Ring(reordered);
        Assert.Equal("51bfc169a2dd881b50427f802f12505b6630dffe806df92ab0a45b0ff3d92592", snap.ResultHash, "槽位顺序不影响组合 C 语义哈希");
        Assert.Equal(5, snap.Goal.Completion, "槽位顺序不影响组合 C 计分");
        Assert.Equal(5, snap.TriggerLocks.Count, "槽位顺序不影响持久锁");
        Assert.Equal("C.R4,C.R3,C.R2,C.R1", string.Join(",", snap.ActivePlayerRules.Select(r => r?.Id)), "实际槽位记录保持输入顺序");

        var labeledRaw = CloneRules(op);
        var labelRule = (JsonObject)labeledRaw[0]!.DeepClone();
        labelRule["label"] = labelRule["label"]!.GetValue<string>() + "（变体）";
        labeledRaw[0] = labelRule;
        var (labelEngine, _) = CreateEngine(fixture);
        var labeled = labelEngine.Ring(ParseRawRuleSlots(labeledRaw));
        Assert.Equal(5, labeled.Goal.Completion, "改 label 不改变组合 C 计分");
        Assert.True(labeled.ResultHash != "51bfc169a2dd881b50427f802f12505b6630dffe806df92ab0a45b0ff3d92592", "改 label 应改变结果哈希");
        Assert.Equal(3, labeled.World.Objects["bell.01"].RoundRingCount ?? -1, "改 label 仍为三响");
        Assert.Equal(15, labeled.World.RoundStats.Cumulative["RaiseSucceeded"], "改 label 仍消费 15 次举杯");

        // 静默全规则槽位逆序：与夹具 snap.0002 哈希一致（不按槽位写死）。
        var (silentEngine, _) = CreateEngine(fixture);
        RunCaseStep(fixture, silentEngine, "combo-c-silent-controls", 0);
        silentEngine.Backtrack("snap.0001");
        var silentRaw = CloneRules(FindCase(fixture, "combo-c-silent-controls")["steps"]![2]!["operation"]!.AsObject());
        var silentRules = ParseRawRuleSlots(silentRaw).Reverse().ToArray();
        var silent = silentEngine.SilentOpen(silentRules);
        Assert.Equal("snap.0002", silent.SnapshotId, "逆序静默开轮快照");
        Assert.Equal("603691061f532d92639f7ec2574b152371f7518cd28152e2c95a54155ed46847", silent.ResultHash, "逆序静默全规则哈希与夹具一致");
        Assert.Equal(20, Projector.ProjectSnapshot(silentEngine, silent, manifest, null)["counts"]!["popped"]!["RaiseSucceeded"]!.GetValue<int>(), "逆序静默全规则仍 20 举杯");
    }

    private static void TestComboCStepLimitRollback()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);
        var op = FindCase(fixture, "combo-c-three-rings")["steps"]![0]!["operation"]!.AsObject();
        var raw = CloneRules(op);
        var ringRule = (JsonObject)raw[1]!.DeepClone();
        ringRule.Remove("exception");
        raw[1] = ringRule;
        var slots = ParseRawRuleSlots(raw);
        var ex = Assert.Throws<SimulationAbortException>(() => engine.Ring(slots));
        Assert.Equal("StepLimitExceeded", ex.Code, "去掉 C.R2 例外后应触发步数上限");
        Assert.Equal(64, ex.Steps, "步数上限为 64");
        Assert.True(ex.Message.Contains("已回滚整个输入", StringComparison.Ordinal), "中止信息应声明原子回滚");
        Assert.Equal("snap.0000", engine.GetCurrent().SnapshotId, "超限后当前快照仍为 snap.0000");
        Assert.Equal(1, engine.Timeline.Count, "超限不新增快照");
        Assert.Equal(0, engine.GetCurrent().Round, "超限不推进轮次");
        Assert.Equal(0, engine.GetCurrent().Goal.Completion, "超限不留下完成度");
        Assert.Equal(0, engine.GetCurrent().World.RoundStats.RaiseRecords.Count, "超限不留下举杯记录");
        Assert.Equal(0, engine.GetCurrent().World.Objects["bell.01"].RoundRingCount ?? -1, "超限不留下本轮钟响计数");
        Assert.Equal(0, engine.GetCurrent().World.Objects["bell.01"].TotalRingCount ?? -1, "超限不留下累计钟响计数");
        Assert.Equal(0, engine.GetCurrent().World.Anomalies.Count, "超限不留下异常");
        Assert.Equal(0, engine.GetCurrent().World.Conflicts.Count, "超限不留下冲突");
        Assert.Equal(0, engine.GetCurrent().World.RoundStats.EventCounts.Count, "超限不留下事件统计");

        // 回滚是原子的：随后合法敲钟从干净 snap.0000 生成 snap.0001（未消耗序号/时间线）。
        var valid = engine.Ring(ParseRuleSlots(FindCase(fixture, "bell-5of6")["steps"]![0]!["operation"]!.AsObject()));
        Assert.Equal("snap.0001", valid.SnapshotId, "回滚后合法输入仍生成 snap.0001");
        Assert.Equal(ExpectedBellHash, valid.ResultHash, "回滚后合法输入哈希与基线一致");
        Assert.Equal(5, valid.Goal.Completion, "回滚后合法输入正常 5/6");
        var state = Projector.ProjectState(engine, manifest);
        Assert.Equal(5, state["goal"]!["completion"]!.GetValue<int>(), "投影完成度 5");
    }

    private static void TestCoveredVsUncoveredLayers()
    {
        var manifest = LoadManifest();
        // 已纳入行为验证的 combo-c 预期篡改必须失败并定位。
        var comboTamper = CloneFixture();
        FindCase(comboTamper, "combo-c-three-rings")["steps"]![0]!["expect"]!["goal"]!["completion"] = 4;
        var comboResult = ReplayVerifier.VerifyFixture(comboTamper, manifest);
        Assert.True(!comboResult.Ok, "combo-c-three-rings 已覆盖行为验证，篡改完成度必须失败");
        AssertHasDiff(comboResult, "$.cases[2].steps[0].expect.goal.completion");

        var silentTamper = CloneFixture();
        FindCase(silentTamper, "combo-c-silent-controls")["steps"]![4]!["expect"]!["resultHash"] = new string('0', 64);
        var silentResult = ReplayVerifier.VerifyFixture(silentTamper, manifest);
        Assert.True(!silentResult.Ok, "combo-c-silent-controls 已覆盖行为验证，篡改哈希必须失败");
        AssertHasDiff(silentResult, "$.cases[3].steps[4].expect.resultHash");

        // 未支持案例仍只做结构校验：篡改其 expect 行为字段不会假称已行为验证。
        var uncovered = CloneFixture();
        FindCase(uncovered, "backtrack-recovery")["steps"]![0]!["expect"]!["goal"]!["completion"] = 1;
        FindCase(uncovered, "danger-and-safe-ending")["steps"]![0]!["expect"]!["resultHash"] = new string('0', 64);
        var uncoveredResult = ReplayVerifier.VerifyFixture(uncovered, manifest);
        Assert.True(uncoveredResult.Ok, "backtrack-recovery / danger-and-safe-ending 仅结构校验，行为字段篡改不在 C# 行为层比较范围");
        Assert.True(uncoveredResult.Notes.Any(n => n.Contains("backtrack-recovery、danger-and-safe-ending", StringComparison.Ordinal) && n.Contains("只校验结构", StringComparison.Ordinal)), "输出必须明确区分未支持案例只做结构校验");
        Assert.True(!TrustedSpec.IsCaseCovered("backtrack-recovery") && !TrustedSpec.IsCaseCovered("danger-and-safe-ending"), "未支持案例不得标为已覆盖");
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

    public static T Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new Exception($"期望抛出 {typeof(T).Name}，实际抛出 {ex.GetType().Name}: {ex.Message}");
        }
        throw new Exception($"期望抛出 {typeof(T).Name}，但未抛出异常");
    }
}
