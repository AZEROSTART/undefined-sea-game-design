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

    private static JsonArray MakeArray(params JsonNode?[] items)
    {
        var arr = new JsonArray();
        foreach (var item in items) arr.Add(item);
        return arr;
    }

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
            ("covered_all_six_cases_behavior_gate_and_tamper_localization", TestCoveredVsUncoveredLayers),
            ("backtrack_recovery_branch_isolation_and_evidence_lifecycle", TestBacktrackRecoveryBehavior),
            ("danger_6of6_vs_safe_ending_proof_chain_gray_and_manual_leave", TestDangerAndSafeEndingBehavior),
            ("changed_inputs_and_expectations_new_cases_recomputed_independently", TestNewCasesInputExpectationTamper),
            ("badge_display_name_token_runtime_and_validation", TestBadgeDisplayRuntimeAndValidation),
            ("focus_combo_b_look_away_refocus_backtrack", TestFocusComboBBacktrack),
            ("gray_override_priority_name_owner_identity_and_multi_conflict", TestGrayOverridePriority),
            ("initial_world_full_tree_self_consistency_rejects_unknown_fields", TestInitialWorldFullTree),
            ("draft_validation_ring_non_object_subject_and_empty_id_regressions", TestDraftEdgeRegressions),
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
            Console.WriteLine($"verify: ok={result.Ok} checked={result.Checked} (config={result.ConfigChecked}, structure={result.StructureChecked}, initialWorld={result.InitialWorldChecked}, initial={result.InitialChecked}, bell-5of6={result.BellChecked}, combo-a-6of6={result.ComboAChecked}, combo-c-three-rings={result.ComboCThreeRingsChecked}, combo-c-silent-controls={result.ComboCSilentControlsChecked}, backtrack-recovery={result.BacktrackRecoveryChecked}, danger-and-safe-ending={result.DangerAndSafeEndingChecked}) diffs={result.Diffs.Count} tolerances=({result.CupPosePositionTolerance}, {result.CupPoseQuaternionTolerance})");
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

    private static Snapshot ApplyOperation(JsonObject fixture, RuleEngine engine, string caseId, int stepIndex)
    {
        var op = FindCase(fixture, caseId)["steps"]![stepIndex]!["operation"]!.AsObject();
        var name = op["op"]!.GetValue<string>();
        switch (name)
        {
            case "ring":
                return RunCaseStep(fixture, engine, caseId, stepIndex);
            case "silentOpen":
                return RunSilentStep(fixture, engine, caseId, stepIndex);
            case "backtrack":
                return engine.Backtrack(op["toSnapshot"]!.GetValue<string>());
            case "retainEvidence":
            {
                var ev = op["evidence"]!.AsObject();
                var outcome = engine.RetainEvidence(new EvidenceInput
                {
                    ObjectId = ev["objectId"]!.GetValue<string>(),
                    ConflictType = ev["conflictType"]?.GetValue<string>(),
                    VisiblePhenomenon = ev["visiblePhenomenon"]?.GetValue<string>(),
                    SourceSnapshotId = ev["sourceSnapshotId"]?.GetValue<string>(),
                });
                if (!outcome.Ok) throw new Exception($"retainEvidence failed: {outcome.Code} {outcome.Message}");
                return engine.GetCurrent();
            }
            case "clearEvidence":
                engine.ClearEvidence();
                return engine.GetCurrent();
            case "manualLeave":
                return engine.ManualLeave(op["guestId"]?.GetValue<string>(), op["seatId"]?.GetValue<string>());
            default:
                throw new Exception($"Unsupported operation in test helper: {name}");
        }
    }

    private static JsonObject RunThroughCase(JsonObject fixture, RuleEngine engine, string caseId, int count)
    {
        for (var i = 0; i < count; i++) ApplyOperation(fixture, engine, caseId, i);
        return Projector.ProjectState(engine, LoadManifest());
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
        Assert.Equal(24774, result.Checked, "C# 与 TS 的 24774 项字段比对总数应一致");
        Assert.Equal(292, result.InitialWorldChecked, "initialWorld 全树自洽校验应为 292 项");
        Assert.Equal(291, result.InitialChecked, "initialState 投影比对应为 291 项");
        Assert.True(result.Checked > 400, $"字段比对数量异常偏少：{result.Checked}");
        Assert.True(result.InitialChecked > 200, $"S0 字段比对数量异常偏少：{result.InitialChecked}");
        Assert.True(result.BellChecked > 200, $"bell-5of6 字段比对数量异常偏少：{result.BellChecked}");
        Assert.True(result.ComboAChecked > 1500, $"combo-a-6of6 字段比对数量异常偏少：{result.ComboAChecked}");
        Assert.True(result.ComboCThreeRingsChecked > 1000, $"combo-c-three-rings 字段比对数量异常偏少：{result.ComboCThreeRingsChecked}");
        Assert.True(result.ComboCSilentControlsChecked > 7000, $"combo-c-silent-controls 字段比对数量异常偏少：{result.ComboCSilentControlsChecked}");
        Assert.True(result.BacktrackRecoveryChecked > 5000, $"backtrack-recovery 字段比对数量异常偏少：{result.BacktrackRecoveryChecked}");
        Assert.True(result.DangerAndSafeEndingChecked > 6500, $"danger-and-safe-ending 字段比对数量异常偏少：{result.DangerAndSafeEndingChecked}");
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
        Assert.True(TrustedSpec.IsCaseCovered("backtrack-recovery"), "backtrack-recovery 应已实现行为验证");
        Assert.True(TrustedSpec.IsCaseCovered("danger-and-safe-ending"), "danger-and-safe-ending 应已实现行为验证");
        Assert.Equal(6, TrustedSpec.RequiredCases.Length, "v1 必测案例规格数");
        Assert.Equal(6, TrustedSpec.CoveredCaseIds.Length, "全部 6 个案例均应纳入行为验证");
        Assert.True(result.Notes.Any(n => n.Contains("全部 6 个必测案例执行独立 v1 结构校验", StringComparison.Ordinal)), "说明应声明全案例结构校验");
        Assert.True(result.Notes.Any(n => n.Contains("行为重放与字段比对覆盖全部 6 个案例", StringComparison.Ordinal) && n.Contains("共 27 个操作", StringComparison.Ordinal)), "说明应声明全部 6 案例/27 操作行为覆盖");
        Assert.True(result.Notes.Any(n => n.Contains("危险 6/6 与安全 LegalLeave 结局", StringComparison.Ordinal)), "说明应声明危险/安全结局覆盖");
        Assert.True(result.BacktrackRecoveryChecked > 5000 && result.DangerAndSafeEndingChecked > 6500, "新覆盖案例应有实际字段比较");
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
        Assert.True(TrustedSpec.IsCaseCovered("backtrack-recovery"), "backtrack-recovery 已纳入 C# 行为验证");
        Assert.True(TrustedSpec.IsCaseCovered("danger-and-safe-ending"), "danger-and-safe-ending 已纳入 C# 行为验证");

        var unsupported = CloneFixture();
        unsupported["cases"]![0]!["steps"]![0]!["operation"]!.AsObject().Remove("rules");
        unsupported["cases"]![0]!["steps"]![0]!["operation"]!["op"] = "teleport";
        unsupported["cases"]![0]!["steps"]![0]!["operation"]!["targetId"] = "cup.01";
        var unsupportedResult = ReplayVerifier.VerifyFixture(unsupported, LoadManifest());
        Assert.True(!unsupportedResult.Ok, "结构签名不匹配的未知操作 teleport 必须显式失败");
        Assert.True(unsupportedResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Message.Contains("操作标识", StringComparison.Ordinal)), "结构校验应报操作签名不符");
        Assert.True(unsupportedResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation.op" && d.Message.Contains("未覆盖", StringComparison.Ordinal)), "行为校验应显式标明未覆盖操作");

        // focus 已纳入运行时行为：篡改操作不应再报“未覆盖”，而应执行真实注视并产生字段差异。
        var focusTamper = CloneFixture();
        focusTamper["cases"]![0]!["steps"]![0]!["operation"]!.AsObject().Remove("rules");
        focusTamper["cases"]![0]!["steps"]![0]!["operation"]!["op"] = "focus";
        focusTamper["cases"]![0]!["steps"]![0]!["operation"]!["targetId"] = "cup.01";
        var focusTamperResult = ReplayVerifier.VerifyFixture(focusTamper, LoadManifest());
        Assert.True(!focusTamperResult.Ok, "篡改 focus 操作应产生真实行为差异");
        Assert.True(focusTamperResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Message.Contains("操作标识", StringComparison.Ordinal)), "结构校验应报 focus 操作签名不符");
        Assert.True(!focusTamperResult.Diffs.Any(d => d.Actual.Contains("未覆盖", StringComparison.Ordinal) || d.Message.Contains("未覆盖操作", StringComparison.Ordinal)), "focus 不应再报未覆盖操作");
        AssertHasDiff(focusTamperResult, "$.cases[0].steps[0].expect.resultHash");

        // Follow / Face 已纳入运行时行为：篡改规则会得到真实推演差异，而不是“未覆盖”异常。
        var action = CloneFixture();
        action["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["action"]!["kind"] = "Follow";
        action["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["action"]!["target"] = JsonNode.Parse("""{"kind":"self"}""");
        var actionResult = ReplayVerifier.VerifyFixture(action, LoadManifest());
        Assert.True(!actionResult.Ok, "篡改 Follow 规则应产生真实行为差异");
        Assert.True(!actionResult.Diffs.Any(d => d.Actual.Contains("ACTION_NOT_COVERED", StringComparison.Ordinal)), "Follow 不应再报未覆盖");
        AssertHasDiff(actionResult, "$.cases[0].steps[0].expect.resultHash");

        // 畸形未知动作在草稿校验阶段被明确拒绝。
        var malformed = CloneFixture();
        malformed["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["action"]!["kind"] = "Teleport";
        var malformedResult = ReplayVerifier.VerifyFixture(malformed, LoadManifest());
        Assert.True(!malformedResult.Ok, "未知动作必须显式失败");
        Assert.True(malformedResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Actual.Contains("UNKNOWN", StringComparison.Ordinal) || d.Actual.Contains("INVALID_VOCABULARY", StringComparison.Ordinal)),
            "未知动作应报告草稿校验问题");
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
        var revoked = revEngine.Ring(ParseRawRuleSlots(MakeArray(bellRule.DeepClone(), revoke.DeepClone(), null, null)));
        Assert.Equal("a53ed6c3a1a6016d7ce455b7439c14e1ef1b90f3286be7ef080c7838c562c7ec", revoked.ResultHash, "撤销宾客身份后哈希与 TS 一致");
        Assert.Equal(4, revoked.Goal.Completion, "撤销 guest.01 后 4/6");
        Assert.Equal("BlockedByConflict", revoked.Goal.SeatStatus["seat.01"].Reason, "seat.01 被残留冲突阻断");
        Assert.Equal("residual:guest.01@seat.01", string.Join(",", revoked.Goal.SeatStatus["seat.01"].BlockedBy), "seat.01 blockedBy residual");
        Assert.Equal(1, revoked.World.Conflicts.Count, "撤销后产生 1 条 residual 冲突");
        var revokedState = Projector.ProjectSnapshot(revEngine, revoked, manifest, null);
        Assert.Equal(78, revokedState["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "撤销后黑雾 78");
        Assert.Equal(22, revokedState["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "撤销后云海 22");

        var restored = revEngine.Ring(ParseRawRuleSlots(MakeArray(bellRule.DeepClone(), restore.DeepClone(), null, null)));
        Assert.Equal("713045cd60f3242f6239e3f85996598e5062e598ab086089efa66fc1344c153c", restored.ResultHash, "恢复身份后哈希与 TS 一致");
        Assert.Equal(0, restored.World.Conflicts.Count, "恢复 Guest 身份后 residual 冲突应清除");
        Assert.Equal(1, restored.World.Anomalies.Count, "历史 residual 异常仍保留以防丢失记录");
        Assert.Equal("NoRaiseRecord", restored.Goal.SeatStatus["seat.01"].Reason, "冲突清除后回到正常未举杯原因");
        Assert.Equal(4, restored.Goal.Completion, "恢复身份当轮仍需重新举杯，4/6");
        Assert.True(restored.World.Objects["guest.01"].Identities.Contains("Guest"), "guest.01 身份恢复");
        var restoredState = Projector.ProjectSnapshot(revEngine, restored, manifest, null);
        Assert.Equal(72, restoredState["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "恢复后黑雾 72");
        Assert.Equal(28, restoredState["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "恢复后云海 28");

        var again = revEngine.Ring(ParseRawRuleSlots(MakeArray(bellRule.DeepClone(), null, null, null)));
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
        foreach (var caseId in new[] { "bell-5of6", "combo-a-6of6", "combo-c-three-rings", "combo-c-silent-controls", "backtrack-recovery", "danger-and-safe-ending" })
        {
            foreach (var step in FindCase(fixture, caseId)["steps"]!.AsArray())
            {
                var op = step!["operation"] as JsonObject;
                if (op?["rules"] is not JsonArray rules) continue;
                var unlocks = (op["grantUnlocks"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
                var issues = DraftValidator.ValidateDraft(rules.DeepClone(), world, unlocks);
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
        Assert.Equal(0, DraftValidator.ValidateDraft(MakeArray(Mut(r => r["action"] = JsonNode.Parse("""{"kind":"Become","polarity":"add","identity":"Nonexistent"}"""))), world, new[] { "become:Nonexistent" }).Count,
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

        // 回归：Ring 动作配非对象主体（数字/字符串/数组/布尔）与 TS 一致返回校验问题，不再抛 NullReferenceException。
        foreach (var rawSubject in new[] { "42", "\"s\"", "[]", "false" })
        {
            AssertIssueKeys(Validate(Mut(r =>
            {
                r["id"] = "X";
                r["subject"] = JsonNode.Parse(rawSubject);
                r["action"] = JsonNode.Parse("""{"kind":"Ring"}""");
            })), "INVALID_RULE@subject#X", "ACTION_SUBJECT_MISMATCH@action#X");
        }
        AssertIssueKeys(Validate(Mut(r =>
        {
            r["id"] = "X";
            r["subject"] = JsonNode.Parse("""{"kind":"Bell"}""");
            r["action"] = JsonNode.Parse("""{"kind":"Ring"}""");
        })), "INVALID_VOCABULARY@subject#X", "ACTION_SUBJECT_MISMATCH@action#X");
        // 回归：重复空字符串 ID 必须给出 DUPLICATE_RULE_ID，且 JSON 诊断保留空 ruleId。
        var emptyIdRule = Mut(r =>
        {
            r["id"] = "";
            r["subject"] = JsonNode.Parse("""{"kind":"type","type":"Bell"}""");
            r["action"] = JsonNode.Parse("""{"kind":"Ring"}""");
        });
        var emptyIdIssues = Validate(emptyIdRule, emptyIdRule.DeepClone());
        AssertIssueKeys(emptyIdIssues, "INVALID_RULE@rules[0]#", "INVALID_RULE@rules[1]#", "DUPLICATE_RULE_ID@rules[1]#");
        Assert.Equal("", emptyIdIssues[2].RuleId ?? "<null>", "重复空 ID 的 ruleId 应保留空字符串");
        Assert.True(emptyIdIssues[2].ToJson().ContainsKey("ruleId"), "诊断 JSON 应包含空 ruleId 字段");
        Assert.True(emptyIdIssues.All(i => i.ToJson().ContainsKey("ruleId")), "草稿层问题 JSON 应包含 ruleId（含空字符串）");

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

        // backtrack-recovery 与 danger-and-safe-ending 已纳入行为验证：篡改预期必须失败并逐字段定位。
        var backtrackTamper = CloneFixture();
        FindCase(backtrackTamper, "backtrack-recovery")["steps"]![3]!["expect"]!["resultHash"] = new string('0', 64);
        var backtrackResult = ReplayVerifier.VerifyFixture(backtrackTamper, manifest);
        Assert.True(!backtrackResult.Ok, "backtrack-recovery 已覆盖行为验证，篡改哈希必须失败");
        AssertHasDiff(backtrackResult, "$.cases[4].steps[3].expect.resultHash");
        var backtrackDiff = backtrackResult.Diffs.First(d => d.Path == "$.cases[4].steps[3].expect.resultHash");
        Assert.True(backtrackDiff.Actual.Contains("ca0424ff975c1dbbbe71965ff7e83ac33c82ca869ce437058a143eb24aea9476", StringComparison.Ordinal),
            "回溯步实际哈希应来自独立推演而非预期");

        var dangerTamper = CloneFixture();
        FindCase(dangerTamper, "danger-and-safe-ending")["steps"]![8]!["expect"]!["chapter"]!["dangerousCompletion"] = false;
        FindCase(dangerTamper, "danger-and-safe-ending")["steps"]![9]!["expect"]!["chapter"]!["storyEnding"] = false;
        var dangerResult = ReplayVerifier.VerifyFixture(dangerTamper, manifest);
        Assert.True(!dangerResult.Ok, "danger-and-safe-ending 已覆盖行为验证，篡改危险/安全章节事实必须失败");
        AssertHasDiff(dangerResult, "$.cases[5].steps[8].expect.chapter.dangerousCompletion");
        AssertHasDiff(dangerResult, "$.cases[5].steps[9].expect.chapter.storyEnding");
        Assert.True(TrustedSpec.RequiredCases.All(c => TrustedSpec.IsCaseCovered(c.Id)) && TrustedSpec.CoveredCaseIds.Length == 6, "全部 6 个案例均标为已覆盖");
    }

    private static void TestBacktrackRecoveryBehavior()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);

        var s1 = ApplyOperation(fixture, engine, "backtrack-recovery", 0);
        Assert.Equal("snap.0001", s1.SnapshotId, "回溯案例首响快照");
        Assert.Equal(ExpectedComboAFirstHash, s1.ResultHash, "回溯案例首响哈希");
        Assert.Equal(5, s1.Goal.Completion, "回溯案例首响 5/6");
        Assert.True(engine.GetEvidence() is null, "首响后证据槽为空");

        ApplyOperation(fixture, engine, "backtrack-recovery", 1);
        Assert.Equal("snap.0001", engine.GetCurrent().SnapshotId, "保留证据不新增/移动快照");
        Assert.Equal(2, engine.Timeline.Count, "保留证据不写时间线");
        var ev = engine.GetEvidence();
        Assert.True(ev is not null, "保留证据后应存在证据槽");
        Assert.Equal("cup.06", ev!.ObjectId, "证据对象 cup.06");
        Assert.Equal("snap.0001", ev.SourceSnapshotId, "证据来源快照 snap.0001");
        Assert.Equal("Ownerless", ev.ConflictType, "证据类型 Ownerless");
        Assert.Equal("悬空", ev.VisiblePhenomenon, "证据现象 悬空");
        Assert.Equal(1, ev.Version, "证据版本");
        Assert.Equal(1, ev.RetainedAtRound, "证据保留轮次取来源快照 round");
        var pStep2 = Projector.ProjectState(engine, manifest);
        Assert.Equal("nearest", pStep2["chapter"]!["stageId"]!.GetValue<string>(), "保留证据后章节进入 nearest");
        Assert.Equal("cup.06", pStep2["evidence"]!["objectId"]!.GetValue<string>(), "投影包含当前证据槽");
        Assert.Equal(36, pStep2["chapter"]!["presentation"]!["mist"]!.GetValue<int>(), "保留证据后黑雾权重 36");
        Assert.Equal(29, pStep2["chapter"]!["presentation"]!["cloud"]!.GetValue<int>(), "保留证据后云海权重 29");
        Assert.Equal(35, pStep2["chapter"]!["presentation"]!["overlap"]!.GetValue<int>(), "保留证据后交叠权重 35");

        var s2 = ApplyOperation(fixture, engine, "backtrack-recovery", 2);
        Assert.Equal("snap.0002", s2.SnapshotId, "再响快照 snap.0002");
        Assert.Equal("main", s2.BranchId, "线性延伸保持 main 分支");
        Assert.Equal("snap.0001", s2.ParentId, "snap.0002 父快照 snap.0001");
        Assert.Equal("a235a417880dc05364e252031f32fb5fa56d00f08e4cd9b69dc73765144012cd", s2.ResultHash, "再响 6/6 哈希");
        Assert.Equal(6, s2.Goal.Completion, "再响 6/6");
        Assert.Equal("cup.06", s2.EvidenceAtInput!.ObjectId, "snap.0002 记录输入时证据槽");
        var s2HashAtCreate = s2.ResultHash;

        var s1Again = ApplyOperation(fixture, engine, "backtrack-recovery", 3);
        Assert.Equal("snap.0001", s1Again.SnapshotId, "回溯回到 snap.0001");
        Assert.Equal("snap.0001", engine.GetCurrent().SnapshotId, "当前指针回到 snap.0001");
        Assert.Equal(5, engine.GetCurrent().Goal.Completion, "回溯恢复 5/6");
        Assert.True(engine.GetEvidence() is not null && engine.GetEvidence()!.ObjectId == "cup.06", "回溯后证据槽仍保留（不随回溯清空）");
        Assert.Equal(3, engine.Timeline.Count, "回溯不新增也不删除快照");

        var s3 = ApplyOperation(fixture, engine, "backtrack-recovery", 4);
        Assert.Equal("snap.0003", s3.SnapshotId, "分叉新快照 snap.0003");
        Assert.Equal("branch:snap.0003", s3.BranchId, "从已有子节点的快照分叉得到独立 branchId");
        Assert.Equal("snap.0001", s3.ParentId, "分叉父快照 snap.0001");
        Assert.Equal(6, s3.Goal.Completion, "新分支再响 6/6");
        Assert.Equal(s2HashAtCreate, s3.ResultHash, "相同输入/证据/分支语义得相同哈希");
        Assert.Equal("snap.0002,snap.0003", string.Join(",", engine.GetSnapshot("snap.0001")!.Children), "旧分支子节点保留并追加新分支");

        // 跨分支隔离：旧分支 snap.0002 未被新分支覆盖，世界/证据/哈希独立保留。
        var oldSnap = engine.GetSnapshot("snap.0002")!;
        Assert.Equal("main", oldSnap.BranchId, "旧分支仍为 main");
        Assert.Equal("snap.0001", oldSnap.ParentId, "旧分支父节点不变");
        Assert.Equal(s2HashAtCreate, oldSnap.ResultHash, "旧分支哈希未变");
        Assert.Equal(0, oldSnap.Children.Count, "旧分支仍无子节点（未被新分支挂载）");
        Assert.True(!ReferenceEquals(oldSnap.World, s3.World), "新旧分支世界对象互相独立");
        Assert.Equal(StableJson.Stringify(oldSnap.World.ToHashJson()), StableJson.Stringify(s3.World.ToHashJson()), "新旧分支事实独立但等价");
        Assert.Equal("snap.0001", oldSnap.EvidenceAtInput!.SourceSnapshotId, "旧分支保留自身输入时证据槽");
        Assert.True(!ReferenceEquals(oldSnap.World.ProofTags, s3.World.ProofTags), "证明标签字典跨分支独立");

        var s2Again = ApplyOperation(fixture, engine, "backtrack-recovery", 5);
        Assert.Equal("snap.0002", s2Again.SnapshotId, "回溯回旧分支 snap.0002");
        Assert.Equal("main", engine.GetCurrent().BranchId, "旧分支仍为 main");
        Assert.Equal(6, engine.GetCurrent().Goal.Completion, "旧分支仍 6/6");
        Assert.Equal(s2HashAtCreate, engine.GetCurrent().ResultHash, "旧分支哈希保持不变");
        Assert.Equal(4, engine.Timeline.Count, "全流程仅 4 个快照（0/1/2/3）");

        // 证据槽生命周期与快照隔离：清空槽不篡改已写快照的 evidenceAtInput/哈希，但新输入哈希随输入时证据变化。
        engine.Backtrack("snap.0001");
        Assert.Equal(1, engine.GetEvidence()!.RetainedAtRound, "回溯后证据仍关联来源轮次");
        engine.ClearEvidence();
        Assert.True(engine.GetEvidence() is null, "清空证据槽");
        Assert.Equal("cup.06", oldSnap.EvidenceAtInput!.ObjectId, "清空槽不改变旧快照保存的证据记录");
        Assert.Equal(s2HashAtCreate, oldSnap.ResultHash, "清空槽不改变旧快照哈希");
        var s4 = RunCaseStep(fixture, engine, "backtrack-recovery", 2);
        Assert.Equal("snap.0004", s4.SnapshotId, "清空证据后再响生成 snap.0004");
        Assert.Equal("branch:snap.0004", s4.BranchId, "snap.0001 已有子节点，继续分叉");
        Assert.True(s4.EvidenceAtInput is null, "新快照记录输入时证据为空");
        Assert.True(s4.ResultHash != s2HashAtCreate, "证据槽变化改变输入时哈希/推演上下文");
        Assert.Equal(6, s4.Goal.Completion, "清空证据后组合 A 仍可 6/6");

        // 证据保留的失败路径显式报错且不改变槽/时间线。
        var dup = engine.RetainEvidence(new EvidenceInput { ObjectId = "cup.06", SourceSnapshotId = "snap.0001" });
        Assert.True(dup.Ok, "重新保留证据成功");
        var dupAgain = engine.RetainEvidence(new EvidenceInput { ObjectId = "cup.06", SourceSnapshotId = "snap.0001" });
        Assert.True(!dupAgain.Ok && dupAgain.Code == "EVIDENCE_REPLACE_CONFIRM", "已有证据未确认替换应拒绝");
        var missingSource = engine.RetainEvidence(new EvidenceInput { ObjectId = "cup.06", SourceSnapshotId = "snap.9999" }, confirmReplace: true);
        Assert.True(!missingSource.Ok && missingSource.Code == "EVIDENCE_SOURCE_MISSING", "来源快照不存在应拒绝");
        var missingObject = engine.RetainEvidence(new EvidenceInput { ObjectId = "cup.99", SourceSnapshotId = "snap.0001" }, confirmReplace: true);
        Assert.True(!missingObject.Ok && missingObject.Code == "EVIDENCE_OBJECT_MISSING", "证据对象不存在应拒绝");
        Assert.Equal("cup.06", engine.GetEvidence()!.ObjectId, "失败保留不破坏现有证据槽");
    }

    private static void TestDangerAndSafeEndingBehavior()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);

        ApplyOperation(fixture, engine, "danger-and-safe-ending", 0);
        ApplyOperation(fixture, engine, "danger-and-safe-ending", 1);
        var step3 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 2);
        var p3 = Projector.ProjectState(engine, manifest);
        Assert.Equal("seatMaster", p3["chapter"]!["stageId"]!.GetValue<string>(), "最近并列后章节 seatMaster");
        Assert.Equal("2009d735752d60274c9e81a9ef3f1a03a6368b6cafe3474daed535e76714e48e", step3.ResultHash, "最近并列步哈希");
        Assert.True(step3.World.ProofTags["cup.06"].Tie, "最近并列给保留杯留下 tie 证明标签");
        Assert.True(!step3.World.ProofTags["cup.06"].Follow && !step3.World.ProofTags["cup.06"].Reflection, "此步只有 tie");
        var amb = step3.World.Anomalies.Single()!.AsObject();
        Assert.Equal("ambiguous:F.nearest:cup.06:guest.01,guest.05", amb["key"]!.GetValue<string>(), "最近并列异常键");
        Assert.Equal("TargetAmbiguous", amb["type"]!.GetValue<string>(), "最近并列异常类型");
        Assert.Equal(false, amb["blocking"]!.GetValue<bool>(), "并列异常非阻断");
        var nearestFires = step3.Trace.First(t => t.Event?.Type == "BellRung").Fires.Where(f => f.RuleId == "F.nearest").ToList();
        Assert.True(nearestFires.Count == 6, $"F.nearest 应对六只杯子各触发一次，实际 {nearestFires.Count}");
        Assert.Equal(1, nearestFires.Count(f => f.Status == "ambiguous"), "仅 cup.06 目标并列");
        var ambFire = nearestFires.Single(f => f.Status == "ambiguous");
        Assert.Equal("ambiguous", ambFire.Status, "F.nearest fire 状态 ambiguous");
        Assert.Equal("ambiguous", ambFire.Outcome, "F.nearest fire outcome ambiguous");
        Assert.Equal("guest.01,guest.05", string.Join(",", ambFire.TargetIds ?? []), "并列目标不按 ID 偷选");

        var step4 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 3);
        var p4 = Projector.ProjectState(engine, manifest);
        Assert.Equal("reflection", p4["chapter"]!["stageId"]!.GetValue<string>(), "席主步骤后章节 reflection");
        Assert.Equal("3e51d09e2734988dfad098a427d54ae15278762739ae7f709a3b3ed5b1ded7c5", step4.ResultHash, "席主步骤哈希");
        foreach (var cup in Vocabulary.CupIds) Assert.True(step4.World.ProofTags[cup].Follow, $"{cup} 应留下 follow 证明标签");
        Assert.True(step4.World.Relations.Follows["cup.06"] == RootIds.Operator, "cup.06 跟随输入源 operator.player");
        Assert.True(step4.World.Relations.Belongs["cup.06"] == "seat.06", "无主 cup.06 先归对应席位 seat.06");
        Assert.Equal("cup.06", step4.World.ProofTags.Keys.Single(k => step4.World.ProofTags[k].Tie), "只有 cup.06 带 tie");

        var step5 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 4);
        var p5 = Projector.ProjectState(engine, manifest);
        Assert.Equal("proof", p5["chapter"]!["stageId"]!.GetValue<string>(), "倒影步骤后章节 proof（三标签齐但未认主）");
        Assert.Equal("a4c70ab27db3850069bd45a2134a4213fb31b9ffcf0d5add9cb2794685e79b32", step5.ResultHash, "倒影步骤哈希");
        Assert.True(step5.World.ProofTags["cup.06"].Tie && step5.World.ProofTags["cup.06"].Follow && step5.World.ProofTags["cup.06"].Reflection, "cup.06 三项证明标签齐全");
        Assert.True(step5.World.Relations.Reflects["reflection.06"] == RootIds.Operator, "reflection.06 映照 operator.player");
        Assert.True(step5.World.ProofLedger.Count == 0, "仅标签齐全尚未认主 proofLedger 为空");
        Assert.True(step5.World.Relations.Belongs["cup.06"] == "seat.06", "证明步骤前 cup.06 仍属于席位");

        var step6 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 5);
        var p6 = Projector.ProjectState(engine, manifest);
        Assert.Equal("registration", p6["chapter"]!["stageId"]!.GetValue<string>(), "证明步骤后章节 registration");
        Assert.Equal("003ca2fa7898caa4dddcf12614691646f13212576c809ff0ae9fd4299a78269a", step6.ResultHash, "证明步骤哈希");
        Assert.Equal("operator.player", string.Join(",", step6.World.ProofLedger), "证明成立 ledger 记录 operator.player");
        Assert.Equal("operator.player", step6.World.Relations.Belongs["cup.06"], "cup.06 归其倒影映照的操作者");
        Assert.Equal("gray.G", string.Join(",", step6.ActiveGrayRules), "证明成立后自动启用 gray.G");
        Assert.True(!step6.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "证明轮尚未登记操作者为宾客");
        Assert.Equal("operator.player", p6["chapter"]!["proofOwnerId"]!.GetValue<string>(), "章节证明主人 operator.player");

        var step7 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 6);
        var p7 = Projector.ProjectState(engine, manifest);
        Assert.Equal("danger", p7["chapter"]!["stageId"]!.GetValue<string>(), "登记步骤后章节 danger");
        Assert.Equal("9962a4d610e11d0b128b161496545ab1f3045b8201f6179658df06975941788c", step7.ResultHash, "登记步骤哈希");
        Assert.Equal("Guest,Operator", string.Join(",", step7.World.Objects[RootIds.Operator].Identities), "gray.G 使操作者成为宾客");
        Assert.True(!step7.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "登记后操作者未入席");
        var grayGFires = step7.Trace.First(t => t.Event?.Type == "RoundStarted").Fires.Where(f => f.RuleId == "gray.G").ToList();
        Assert.True(grayGFires.Count == 1, $"gray.G RoundStarted 应恰 1 条 fire，实际 {grayGFires.Count}");
        var gFire = grayGFires[0];
        Assert.Equal("proposed", gFire.Status, "gray.G 首轮触发状态");
        Assert.Equal("accepted", gFire.Outcome, "gray.G 首轮触发被接受");
        Assert.Equal("operator.player", string.Join(",", gFire.TargetIds ?? []), "gray.G 目标为已证明主人");

        var step8 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 7);
        var p8 = Projector.ProjectState(engine, manifest);
        Assert.Equal("dangerSeated", p8["chapter"]!["stageId"]!.GetValue<string>(), "危险首响后章节 dangerSeated");
        Assert.Equal("ec199b9597bf11ac897ab022760d74943b05ae718757f00d508c2e579819cddb", step8.ResultHash, "危险首响哈希");
        Assert.Equal("seat.06", step8.World.Relations.SeatedAt[RootIds.Operator], "F.danger 使操作者入席 seat.06");
        Assert.Equal(5, step8.Goal.Completion, "危险首响仍 5/6");
        Assert.Equal("NoRaiseRecord", step8.Goal.SeatStatus["seat.06"].Reason, "危险首响 seat.06 尚无举杯记录");
        var dangerFires = step8.Trace.First(t => t.Event?.Type == "BellRung").Fires.Where(f => f.RuleId == "F.danger").ToList();
        Assert.True(dangerFires.Count == 1, $"F.danger 首响应恰 1 条 fire，实际 {dangerFires.Count}");
        var dangerFire = dangerFires[0];
        Assert.Equal("proposed", dangerFire.Status, "F.danger 首响提案");
        Assert.Equal("accepted", dangerFire.Outcome, "F.danger 首响被接受");
        Assert.Equal("seat.06", string.Join(",", dangerFire.TargetIds ?? []), "F.danger 目标 seat.06");
        Assert.True(step8.Trace.Last().Misses.Any(m => m.RuleId == "F.danger" && m.Reason == "AlreadyTriggered"), "危险首响复查 F.danger 已锁跳过");

        var step9 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 8);
        var p9 = Projector.ProjectState(engine, manifest);
        Assert.Equal("dangerSeated", p9["chapter"]!["stageId"]!.GetValue<string>(), "危险 6/6 章节仍 dangerSeated");
        Assert.Equal("4c8aae27f0252ec6f0446a6c1c46dd021b0acca2556e080904bcc731967428be", step9.ResultHash, "危险 6/6 哈希");
        Assert.Equal(6, step9.Goal.Completion, "危险 6/6 完成度");
        Assert.Equal("Fulfillment", step9.Goal.SeatStatus["seat.06"].Via, "危险 6/6 通过履约解决席 6");
        Assert.Equal("operator.player", step9.Goal.SeatStatus["seat.06"].GuestId, "seat.06 入席者为操作者");
        Assert.Equal(true, p9["chapter"]!["dangerousCompletion"]!.GetValue<bool>(), "危险 6/6 dangerousCompletion=true");
        Assert.Equal(false, p9["chapter"]!["storyEnding"]!.GetValue<bool>(), "危险 6/6 不是剧情安全结局");
        Assert.Equal(false, p9["chapter"]!["endingAchieved"]!.GetValue<bool>(), "危险 6/6 未达成安全结局");
        Assert.Equal(0, step9.World.RoundStats.LegalLeaves.Count, "危险 6/6 无合法离席记录");
        Assert.True(p9["chapter"]!["warnings"]!.AsArray().Any(w => w!.GetValue<string>().Contains("危险完成", StringComparison.Ordinal)), "危险 6/6 警告明确不是安全结局");

        var step10 = ApplyOperation(fixture, engine, "danger-and-safe-ending", 9);
        var p10 = Projector.ProjectState(engine, manifest);
        Assert.Equal("ending", p10["chapter"]!["stageId"]!.GetValue<string>(), "裁定后章节 ending");
        Assert.Equal("b87beb34cb7f5861d379355544ecf2156e85f72bf132f3aa2635fd711470c7bc", step10.ResultHash, "安全结局哈希");
        Assert.Equal(6, step10.Goal.Completion, "安全结局 6/6");
        Assert.Equal("LegalLeave", step10.Goal.SeatStatus["seat.06"].Via, "seat.06 通过 LegalLeave 解决");
        Assert.Equal("LegalLeaveRecorded", step10.Goal.SeatStatus["seat.06"].Reason, "seat.06 原因 LegalLeaveRecorded");
        Assert.True(step10.Goal.SeatStatus["seat.06"].GuestId is null, "合法离席后 seat.06 无入席者");
        Assert.Equal(1, step10.World.RoundStats.LegalLeaves.Count, "安全结局恰有 1 条合法离席记录");
        var leaveRec = step10.World.RoundStats.LegalLeaves[0];
        Assert.Equal("seat.06", leaveRec.SeatId, "合法离席席位 seat.06");
        Assert.Equal("operator.player", leaveRec.GuestId, "合法离席宾客 operator.player");
        Assert.Equal("gray.L", leaveRec.IssuerRuleId, "合法离席签发者 gray.L");
        Assert.Equal("Guest,Nonexistent,Operator", string.Join(",", step10.World.Objects[RootIds.Operator].Identities), "裁定后操作者成为不存在者且保留宾客/操作者身份");
        Assert.True(!step10.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "安全结局操作者未入席");
        Assert.Equal("gray.G,gray.L,gray.N", string.Join(",", step10.ActiveGrayRules), "安全结局灰规 G/L/N 均激活");
        Assert.Equal("operator.player", string.Join(",", step10.World.ProofLedger), "安全结局保留证明链 ledger");
        Assert.Equal(true, p10["chapter"]!["storyEnding"]!.GetValue<bool>(), "安全结局 storyEnding=true");
        Assert.Equal(true, p10["chapter"]!["endingAchieved"]!.GetValue<bool>(), "安全结局 endingAchieved=true");
        Assert.Equal(false, p10["chapter"]!["dangerousCompletion"]!.GetValue<bool>(), "安全结局不再是危险完成");
        Assert.True(p10["chapter"]!["warnings"]!.AsArray().Count == 0, "安全结局无警告");
        var stepEvents = step10.Trace.SelectMany(t => t.EventsDispatched).ToList();
        var leaveEvent = stepEvents.Single(e => e.Type == "Leave");
        Assert.Equal(true, leaveEvent.Legal, "灰规 L 派发 legal=true 的 Leave 事件");
        Assert.Equal("gray.L", leaveEvent.SignerRuleId, "Leave 事件签发者 gray.L");
        Assert.Equal("operator.player", leaveEvent.GuestId, "Leave 事件 guestId operator.player");
        Assert.Equal("seat.06", leaveEvent.SeatId, "Leave 事件 seatId seat.06");
        var grayNFires = step10.Trace.First(t => t.Event?.Type == "Leave").Fires.Where(f => f.RuleId == "gray.N").ToList();
        Assert.True(grayNFires.Count == 1, $"gray.N 合法离席应恰 1 条 fire，实际 {grayNFires.Count}");
        var nFire = grayNFires[0];
        Assert.Equal("proposed", nFire.Status, "gray.N 在合法 Leave 上触发");
        Assert.Equal("accepted", nFire.Outcome, "gray.N 确认不存在者");

        // 手动离席不能充当合法离席/安全结局：即便 G/L/N 已激活、操作者已入席且证明成立。
        var (manualEngine, _) = CreateEngine(fixture);
        for (var i = 0; i < 9; i++) ApplyOperation(fixture, manualEngine, "danger-and-safe-ending", i);
        var protectOp = FindCase(fixture, "danger-and-safe-ending")["steps"]![8]!["operation"]!.AsObject();
        var grayRingRules = ParseRuleSlots(protectOp);
        var grayActiveStep = manualEngine.Ring(grayRingRules, new[] { "gray.L", "gray.N" }, new[] { "become:Nonexistent" });
        Assert.Equal(6, grayActiveStep.Goal.Completion, "激活 L/N 但不裁定仍为危险 6/6");
        Assert.Equal("gray.G,gray.L,gray.N", string.Join(",", grayActiveStep.ActiveGrayRules), "L/N 已激活");
        Assert.Equal(0, grayActiveStep.World.RoundStats.LegalLeaves.Count, "尚未有合法离席记录");
        Assert.True(grayActiveStep.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "操作者仍为宾客");
        Assert.True(!grayActiveStep.World.Objects[RootIds.Operator].Identities.Contains("Nonexistent"), "未裁定前操作者不是不存在者");
        var manualSnap = manualEngine.ManualLeave("operator.player", "seat.06");
        Assert.Equal(grayActiveStep.Round, manualSnap.Round, "manualLeave 不推进轮次");
        Assert.True(!manualSnap.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "手动离席移除操作者占座");
        Assert.Equal(0, manualSnap.World.RoundStats.LegalLeaves.Count, "手动离席不写合法离席记录");
        Assert.Equal("EmptySeatNoLegalLeave", manualSnap.Goal.SeatStatus["seat.06"].Reason, "手动离席后 seat.06 不计为合法离席解决");
        Assert.Equal(false, manualSnap.Goal.SeatStatus["seat.06"].Resolved, "手动离席后 seat.06 未解决");
        Assert.Equal(5, manualSnap.Goal.Completion, "手动离席后降为 5/6");
        Assert.True(!manualSnap.World.Objects[RootIds.Operator].Identities.Contains("Nonexistent"), "legal=false 的手动离席不触发 gray.N");
        var manualState = Projector.ProjectState(manualEngine, manifest);
        Assert.True(!manualState["chapter"]!["storyEnding"]!.GetValue<bool>(), "手动离席不构成安全结局");
        Assert.True(!manualState["chapter"]!["endingAchieved"]!.GetValue<bool>(), "手动离席不记录 endingAchieved");
        Assert.True(manualState["chapter"]!["stageId"]!.GetValue<string>() != "ending", "手动离席章节不进入 ending");
        var manualLeaveTrace = manualSnap.Trace.First(t => t.Event?.Type == "Leave");
        Assert.True(manualLeaveTrace.Event is not null, "手动离席产生可消费 Leave 事件");
        Assert.Equal(false, manualLeaveTrace.Event!.Legal, "手动离席事件 legal=false");
        Assert.Equal("system.manualLeave", manualLeaveTrace.Event.SourceRuleId, "手动离席来源 system.manualLeave");
        Assert.Equal("input", manualLeaveTrace.Event.SourceKind, "手动离席来源类型 input");
        Assert.True(!manualSnap.Trace.SelectMany(t => t.EventsDispatched).Any(e => e.Type == "Leave" && e.Legal == true), "手动离席不派发任何 legal=true 的 Leave");
        Assert.True(!manualLeaveTrace.Fires.Any(f => f.RuleId == "gray.N"), "legal=false 不触发 gray.N 合法离席确认");

        // 手动离席参数校验：未入席/缺字段被拒绝且不消耗快照序号与时间线。
        var (fresh, _) = CreateEngine(fixture);
        ApplyOperation(fixture, fresh, "bell-5of6", 0);
        var timelineBefore = fresh.Timeline.Count;
        var invalidLeave = Assert.Throws<RuleValidationException>(() => fresh.ManualLeave("operator.player", "seat.06"));
        Assert.Equal("NOT_SEATED", invalidLeave.Issues.Single().Code, "未入席手动离席报 NOT_SEATED");
        var missingLeave = Assert.Throws<RuleValidationException>(() => fresh.ManualLeave("", ""));
        Assert.Equal("INVALID_LEAVE", missingLeave.Issues.Single().Code, "缺字段手动离席报 INVALID_LEAVE");
        Assert.Equal(timelineBefore, fresh.Timeline.Count, "非法手动离席不写时间线");
        var manualGuest = fresh.ManualLeave("guest.01", "seat.01");
        Assert.Equal("snap.0002", manualGuest.SnapshotId, "非法尝试后合法手动离席仍用 snap.0002");
        Assert.Equal(0, manualGuest.World.RoundStats.LegalLeaves.Count, "移除普通宾客也不产生合法离席记录");
        Assert.Equal("EmptySeatNoLegalLeave", manualGuest.Goal.SeatStatus["seat.01"].Reason, "普通宾客手动离席不计合法离席");
        Assert.Equal(4, manualGuest.Goal.Completion, "基线 5/6 手动移走 1 人后 4/6");
        Assert.True(!manualGuest.World.Relations.SeatedAt.ContainsKey("guest.01"), "普通宾客手动离席占座边已移除");

        // 绕过证明链：缺少映照步骤时三标签不齐，证明不成立、灰规 G 不自动激活、登记/危险无法照常推进。
        var (bypass, _) = CreateEngine(fixture);
        ApplyOperation(fixture, bypass, "danger-and-safe-ending", 0);
        ApplyOperation(fixture, bypass, "danger-and-safe-ending", 1);
        ApplyOperation(fixture, bypass, "danger-and-safe-ending", 2);
        ApplyOperation(fixture, bypass, "danger-and-safe-ending", 3);
        // 第 5 步只用 F.base，跳过 F.reflection（无 reflection 标签/映照）。
        var noReflOp = FindCase(fixture, "danger-and-safe-ending")["steps"]![4]!["operation"]!.AsObject();
        var noReflSlots = ParseRuleSlots(noReflOp);
        noReflSlots[1] = null;
        noReflSlots[2] = null;
        noReflSlots[3] = null;
        var noReflSnap = bypass.Ring(noReflSlots);
        Assert.True(!noReflSnap.World.ProofTags["cup.06"].Reflection, "跳过映照后无 reflection 标签");
        Assert.True(noReflSnap.World.ProofTags["cup.06"].Tie && noReflSnap.World.ProofTags["cup.06"].Follow, "仅保留 tie/follow 两标签");
        var proofOp = FindCase(fixture, "danger-and-safe-ending")["steps"]![5]!["operation"]!.AsObject();
        var proofSlots = ParseRuleSlots(proofOp);
        var blockedProof = bypass.Ring(proofSlots);
        Assert.True(blockedProof.World.ProofLedger.Count == 0, "证明链未齐时 F.proof 不能认主");
        Assert.True(!blockedProof.ActiveGrayRules.Contains("gray.G"), "证明不成立不自动激活 gray.G");
        Assert.True(blockedProof.World.Relations.Belongs["cup.06"] != RootIds.Operator, "cup.06 未归操作者");
        Assert.True(!blockedProof.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "操作者未被登记为宾客");
        var baseAgainOp = FindCase(fixture, "danger-and-safe-ending")["steps"]![6]!["operation"]!.AsObject();
        var afterBypass = bypass.Ring(ParseRuleSlots(baseAgainOp));
        Assert.True(!afterBypass.ActiveGrayRules.Contains("gray.G"), "无证明时登记轮不会激活 gray.G");
        Assert.True(!afterBypass.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "无证明时操作者不成为宾客");
        var dangerOp = FindCase(fixture, "danger-and-safe-ending")["steps"]![7]!["operation"]!.AsObject();
        var dangerBlocked = Projector.ProjectState(bypass, manifest);
        bypass.Ring(ParseRuleSlots(dangerOp));
        var afterDangerAttempt = Projector.ProjectState(bypass, manifest);
        Assert.True(!bypass.GetCurrent().World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "无宾客/无 cup.06 归属时危险入席不能绕过");
        Assert.True(!afterDangerAttempt["chapter"]!["endingAchieved"]!.GetValue<bool>(), "绕过证明链无法到达安全结局");
        Assert.True(!afterDangerAttempt["chapter"]!["dangerousCompletion"]!.GetValue<bool>(), "绕过证明链不构成危险完成");
    }

    private static RuleDef?[] ParseRuleSlotsJson(string json)
    {
        var arr = JsonNode.Parse(json) as JsonArray ?? throw new Exception("规则槽 JSON 必须为数组");
        var slots = new RuleDef?[4];
        for (var i = 0; i < Math.Min(4, arr.Count); i++)
        {
            slots[i] = arr[i] is null ? null : RuleParser.Parse(arr[i]!);
        }
        return slots;
    }

    private static RuleDef ParseRuleJson(string json) => RuleParser.Parse(JsonNode.Parse(json)!);

    private static RuleEngine CreateEngineWithGray(JsonObject fixture, params (string Id, string Json)[] customGray)
    {
        var gray = RuleEngine.LoadDefaultGrayRules();
        foreach (var (id, json) in customGray) gray[id] = RuleParser.Parse(JsonNode.Parse(json)!);
        var root = fixture.AsObject();
        var cfg = root["engineConfig"]!.AsObject();
        var world = WorldState.FromJson(root["initialWorld"]!.AsObject());
        return new RuleEngine(world, new EngineConfig
        {
            Version = cfg["version"]!.GetValue<int>(),
            Seed = cfg["seed"]!.GetValue<int>(),
            Limits = new SimulationLimits
            {
                MaxSteps = cfg["limits"]!["maxSteps"]!.GetValue<int>(),
                MaxBindingsPerRule = cfg["limits"]!["maxBindingsPerRule"]!.GetValue<int>(),
                MaxQueue = cfg["limits"]!["maxQueue"]!.GetValue<int>(),
            },
        }, gray);
    }

    private const string ComboBRulesJson = """[{"id":"B.R1","ownerKind":"player","label":"每当操作者注视没有入席者的席位，操作者 成为 宾客。","subject":{"kind":"type","type":"Operator"},"conditions":[{"kind":"Existence","target":{"kind":"occupantOf","of":{"kind":"event","field":"targetId"}},"exists":false}],"trigger":{"event":"ObserveStarted"},"action":{"kind":"Become","polarity":"add","identity":"Guest"}},{"id":"B.R2","ownerKind":"player","label":"若操作者具有宾客身份，且操作者注视没有入席者的席位，操作者 入席 该席位。","subject":{"kind":"type","type":"Operator"},"conditions":[{"kind":"Property","target":{"kind":"self"},"property":"identity","op":"contains","value":"Guest"},{"kind":"Relation","relation":"Observes","left":{"kind":"self"},"right":{"kind":"binding","name":"seat","targetType":"Seat","filters":[{"kind":"EmptySeat"}]}}],"action":{"kind":"SeatAt","polarity":"add","target":{"kind":"binding","name":"seat","targetType":"Seat","filters":[{"kind":"EmptySeat"}]}}},{"id":"B.R3","ownerKind":"player","label":"若杯子与席位对应，杯子 属于 入席该席位的宾客。","subject":{"kind":"type","type":"Cup"},"conditions":[{"kind":"Relation","relation":"CorrespondsTo","left":{"kind":"self"},"right":{"kind":"binding","name":"seat","targetType":"Seat"}}],"action":{"kind":"Belong","polarity":"add","target":{"kind":"occupantOf","of":{"kind":"binding","name":"seat","targetType":"Seat"}}}},{"id":"B.R4","ownerKind":"player","label":"每当钟响起，已入席宾客 举起 与其席位对应且属于自己的杯子。","subject":{"kind":"type","identity":"Guest","seated":"seated"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Raise","polarity":"add","target":{"kind":"corresponding","of":{"kind":"seatOf","of":{"kind":"self"}},"targetType":"Cup"}}}]""";

    private static void TestBadgeDisplayRuntimeAndValidation()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);
        var set06 = ParseRuleJson("""{"id":"D.badge.06","ownerKind":"player","label":"每当钟响起，badge.06 显示 OperatorName。","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"OperatorName"}}}""");
        var setBlank06 = ParseRuleJson("""{"id":"D.badge.06","ownerKind":"player","label":"每当钟响起，badge.06 显示 Blank。","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"Blank"}}}""");
        var setAll = ParseRuleJson("""{"id":"D.allbadges","ownerKind":"player","label":"每当钟响起，工牌 显示 OperatorName。","subject":{"kind":"type","type":"Badge"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"OperatorName"}}}""");

        var s1 = engine.Ring(new RuleDef?[] { set06, null, null, null });
        Assert.Equal("snap.0001", s1.SnapshotId, "Badge 显示首响快照");
        Assert.Equal("af3427ca2b7e4e8f1f3066bf42886257ba124794a344edfd0024fbcfbb865450", s1.ResultHash, "Badge 显示首响哈希与 TS 一致");
        Assert.Equal("OperatorName", s1.World.Objects["badge.06"].Name, "badge.06 写入 OperatorName");
        Assert.Equal("Blank", s1.World.Objects["badge.01"].Name, "其它工牌保持 Blank");
        Assert.True(s1.World.Objects["seat.06"].Name is null && s1.World.Objects["cup.06"].Name is null, "令牌只写入工牌，不写席位/杯子");
        var p1 = Projector.ProjectState(engine, manifest);
        Assert.Equal(1, p1["worldStats"]!["eventCounts"]!["BellRung"]!.GetValue<int>(), "显示规则消费钟响事件");

        var s2 = engine.Ring(new RuleDef?[] { set06, null, null, null });
        Assert.Equal("snap.0002", s2.SnapshotId, "重复显示生成新快照");
        Assert.Equal("64ad5e828f7177f6ed0fc75f4d48b55bf2a66e918d80d5eae2c42ae7f37b0944", s2.ResultHash, "重复同值显示哈希与 TS 一致");
        Assert.Equal("OperatorName", s2.World.Objects["badge.06"].Name, "重复同值显示保持 OperatorName");
        Assert.True(s2.World.Conflicts.Count == 0 && s2.World.Anomalies.Count == 0, "单提案同值不产生冲突或异常");

        var s3 = engine.Ring(new RuleDef?[] { setBlank06, null, null, null });
        Assert.Equal("12e6ba42841dc347656ca3aea385154777fb338929e1f8447013e32f9c02d09f", s3.ResultHash, "显示 Blank 回写哈希与 TS 一致");
        Assert.Equal("Blank", s3.World.Objects["badge.06"].Name, "受控令牌 Blank 可回写工牌");

        var s4 = engine.Ring(new RuleDef?[] { setAll, null, null, null });
        Assert.Equal("0c8a608a79b7cb123ef7731fed1967313d845d943e1953369f745b38906e435c", s4.ResultHash, "按类型 Badge 批量显示哈希与 TS 一致");
        for (var i = 1; i <= 6; i++)
        {
            Assert.Equal("OperatorName", s4.World.Objects[$"badge.0{i}"].Name, $"badge.0{i} 被显示为 OperatorName");
        }

        // 负例：席位/杯子令牌、工牌对象目标、未知令牌均被校验拒绝，且不写时间线。
        var (badEngine, _) = CreateEngine(fixture);
        var badRules = new (string Json, string Code, string Path)[]
        {
            ("""{"id":"N.seat.token","ownerKind":"player","subject":{"kind":"id","id":"seat.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"OperatorName"}}}""", "INVALID_ACTION_SUBJECT_TYPE", "subject"),
            ("""{"id":"N.cup.token","ownerKind":"player","subject":{"kind":"id","id":"cup.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"OperatorName"}}}""", "INVALID_ACTION_SUBJECT_TYPE", "subject"),
            ("""{"id":"N.badge.obj","ownerKind":"player","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"const","id":"cup.06"}}}""", "INVALID_ACTION_TARGET_TYPE", "action.target"),
            ("""{"id":"N.badge.badtoken","ownerKind":"player","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"Hacker"}}}""", "INVALID_VOCABULARY", "action.target"),
        };
        foreach (var (json, code, path) in badRules)
        {
            var rule = ParseRuleJson(json);
            var ex = Assert.Throws<RuleValidationException>(() => badEngine.Ring(new RuleDef?[] { rule, null, null, null }));
            Assert.True(ex.Issues.Any(i => i.Code == code && i.Path == path),
                $"非法 Display 草稿应报 {code}@{path}，实际：{string.Join(",", ex.Issues.Select(i => $"{i.Code}@{i.Path}"))}");
            Assert.Equal("snap.0000", badEngine.GetCurrent().SnapshotId, "非法 Display 草稿不推进时间线");
            Assert.Equal(1, badEngine.Timeline.Count, "非法 Display 草稿不新增快照");
            Assert.Equal("Blank", badEngine.GetCurrent().World.Objects["badge.06"].Name, "非法草稿不写入工牌名字");
            Assert.True(badEngine.GetCurrent().World.Objects["seat.06"].Name is null && badEngine.GetCurrent().World.Objects["cup.06"].Name is null, "非法草稿不写非工牌对象");
        }
    }

    private static void TestFocusComboBBacktrack()
    {
        var fixture = LoadFixture();
        var manifest = LoadManifest();
        var (engine, _) = CreateEngine(fixture);
        var bRules = ParseRuleSlotsJson(ComboBRulesJson);

        var s1 = engine.Ring(bRules);
        Assert.Equal("snap.0001", s1.SnapshotId, "组合 B 首响快照");
        Assert.Equal("27cc0cf98ca3c1bb8454e34d1c67c1480ba2ef7add58b67cb2e112fd6e384f95", s1.ResultHash, "组合 B 首响哈希与 TS 一致");
        Assert.Equal(5, s1.Goal.Completion, "组合 B 首响 5/6");
        Assert.True(s1.World.FocusId is null && s1.World.Relations.Observes.Count == 0, "S0 无焦点/注视关系");

        // 看已占席：产生 ObserveStarted 但 B.R1 条件不成立，操作者不被登记。
        var s2 = engine.Focus("seat.01");
        Assert.Equal("snap.0002", s2.SnapshotId, "注视已占席生成快照");
        Assert.Equal("5d71f98e37894f0917badf141960d17b01da6d8756f82ece768daca038cc22d9", s2.ResultHash, "注视已占席哈希与 TS 一致");
        Assert.Equal(1, s2.Round, "focus 不推进轮次");
        Assert.Equal("seat.01", s2.World.FocusId, "focusId 记录 seat.01");
        Assert.Equal("seat.01", s2.World.Relations.Observes[RootIds.Operator], "observes.operator.player=seat.01");
        Assert.Equal("Operator", string.Join(",", s2.World.Objects[RootIds.Operator].Identities), "看已占席不登记操作者为宾客");
        Assert.Equal("ObserveStarted", s2.Trace.First().Event!.Type, "focus 首步消费 ObserveStarted 事件");
        Assert.Equal("system.focusInput", s2.Trace.First().Event!.SourceRuleId, "ObserveStarted 来源 system.focusInput");
        Assert.Equal("input", s2.Trace.First().Event!.SourceKind, "ObserveStarted 来源类型 input");
        Assert.Equal("seat.01", s2.Trace.First().Event!.SubjectId, "ObserveStarted 主体为目标席位");
        Assert.Equal(3, engine.Timeline.Count, "focus 新增 1 个快照");

        // 再次聚焦同一目标：不变、不生成新快照/新事件。
        var same = engine.Focus("seat.01");
        Assert.Equal("snap.0002", same.SnapshotId, "重复聚焦同一目标保持快照");
        Assert.Equal(3, engine.Timeline.Count, "重复聚焦不新增快照");
        Assert.True(ReferenceEquals(same, s2), "重复聚焦同一目标直接返回当前快照对象（未执行新推演）");
        Assert.Equal(s2.Trace.Count, same.Trace.Count, "重复聚焦不追加 trace 步");

        // 看空席：B.R1 登记宾客，B.R2 入席，B.R3 杯归操作者。
        var s3 = engine.Focus("seat.06");
        Assert.Equal("snap.0003", s3.SnapshotId, "注视空席生成快照");
        Assert.Equal("e5bf68e80a360aeb03a7bbb753a1dffce59058f90909ffd392dba43d3ee5ac6f", s3.ResultHash, "注视空席哈希与 TS 一致");
        Assert.Equal(1, s3.Round, "focus 不推进轮次");
        Assert.Equal("seat.06", s3.World.FocusId, "focusId=seat.06");
        Assert.Equal("seat.06", s3.World.Relations.Observes[RootIds.Operator], "observes.operator.player=seat.06");
        Assert.Equal("Guest,Operator", string.Join(",", s3.World.Objects[RootIds.Operator].Identities), "B.R1 使操作者成为宾客");
        Assert.Equal("seat.06", s3.World.Relations.SeatedAt[RootIds.Operator], "B.R2 使操作者入席 seat.06");
        Assert.Equal("operator.player", s3.World.Relations.Belongs["cup.06"], "B.R3 使 cup.06 属于操作者");
        Assert.Equal(5, s3.Goal.Completion, "注视入席后仍 5/6（尚未举杯）");
        var s3Fires = s3.Trace.SelectMany(t => t.Fires).ToList();
        Assert.True(s3Fires.Any(f => f.RuleId == "B.R1" && f.Status == "proposed" && f.Outcome == "accepted"), "B.R1 首视提出并被接受");
        Assert.True(s3Fires.Any(f => f.RuleId == "B.R2" && f.Status == "proposed" && f.Outcome == "accepted"), "B.R2 持续条件重新匹配并入席");
        Assert.True(s3Fires.Any(f => f.RuleId == "B.R3" && f.Status == "proposed" && f.Outcome == "accepted"), "B.R3 持续条件归杯");
        var p3 = Projector.ProjectState(engine, manifest);
        Assert.Equal("seat.06", p3["ruleState"]!["focusId"]!.GetValue<string>(), "投影 ruleState.focusId");
        Assert.Equal("seat.06", p3["relations"]!["observes"]!["operator.player"]!.GetValue<string>(), "投影 relations.observes 记录注视目标");

        // 再敲一次（沿用已装填规则）：六位宾客举杯 6/6。
        var activeSlots = engine.GetCurrent().ActivePlayerRules.Select(r => r).ToArray();
        var s4 = engine.Ring(activeSlots);
        Assert.Equal("snap.0004", s4.SnapshotId, "组合 B 次响快照");
        Assert.Equal("03abb58f75227d404093bffca08e9eab0ac7326fc7223283f34958e640a2a912", s4.ResultHash, "组合 B 6/6 哈希与 TS 一致");
        Assert.Equal(2, s4.Round, "次响推进到第 2 轮");
        Assert.Equal(6, s4.Goal.Completion, "注视入席 + 再响达 6/6");
        Assert.Equal(6, s4.World.RoundStats.RaiseRecords.Count, "六条举杯记录含操作者");
        Assert.True(s4.World.RoundStats.RaiseRecords.Any(r => r.GuestId == RootIds.Operator && r.SeatId == "seat.06" && r.CupId == "cup.06"), "操作者 @ seat.06 举起 cup.06");
        Assert.Equal("seat.06", s4.World.FocusId, "再响保持 focusId=seat.06");

        // 移开视线：清除 observes/focusId，不产生 ObserveStarted，不撤销已入席事实。
        var s5 = engine.Focus(null);
        Assert.Equal("snap.0005", s5.SnapshotId, "移开视线生成快照");
        Assert.Equal("ae91b2b93b95053d17d801d2aa3e637c55c3661d5f05a913ca15a8f8c9d371e5", s5.ResultHash, "移开视线哈希与 TS 一致");
        Assert.True(s5.World.FocusId is null && s5.World.Relations.Observes.Count == 0, "移开视线清除 focusId 与 observes");
        Assert.Equal(2, s5.Round, "移开视线不改变轮次");
        Assert.Equal("seat.06", s5.World.Relations.SeatedAt[RootIds.Operator], "移开视线不撤销已入席");
        Assert.True(!s5.World.RoundStats.EventCounts.ContainsKey("ObserveStarted") || s5.World.RoundStats.EventCounts["ObserveStarted"] == 0, "移开视线不产生新 ObserveStarted 事件统计");
        Assert.True(s5.Trace.Count == 1 && s5.Trace[0].Kind == "review" && s5.Trace[0].Event is null, "移开视线仅一次 review 步且不消费新事件");

        var s6 = engine.Focus("seat.01");
        Assert.Equal("snap.0006", s6.SnapshotId, "移开后看 seat.01 生成快照");
        Assert.Equal("e8fd0ebe31134ffaa6bf1eafee7003c67887272cb077c59281fd165f6b14deb6", s6.ResultHash, "移开后看 seat.01 哈希与 TS 一致");
        var s7 = engine.Focus("seat.06");
        Assert.Equal("snap.0007", s7.SnapshotId, "再次聚焦 seat.06 生成快照");
        Assert.Equal("d3f6ff975695b35e911f15641aa7bc12bdf58b679e1830005c6501bf836a22ae", s7.ResultHash, "再次聚焦 seat.06 哈希与 TS 一致");
        Assert.Equal("seat.06", s7.World.Relations.Observes[RootIds.Operator], "再次聚焦恢复注视关系");
        var s8 = engine.Focus(null);
        Assert.Equal("1202aa213b8e5bed00cb19742071183d9b4062ac87712a34061b6a99a11f6b92", s8.ResultHash, "第二次移开哈希与 TS 一致");
        var s9 = engine.Focus("seat.06");
        Assert.Equal("22d1bc74616aa8ce132dc96009dd16c118250af5f1abdc19c317caac3c262dfd", s9.ResultHash, "第三次聚焦 seat.06 哈希与 TS 一致");

        // 回溯到注视前：撤销操作者登记；旧分支快照保持不变。
        var preFocus = engine.Backtrack("snap.0001");
        Assert.Equal("snap.0001", engine.GetCurrent().SnapshotId, "回溯到注视前 snap.0001");
        Assert.Equal(10, engine.Timeline.Count, "回溯不新增/删除快照");
        Assert.Equal("27cc0cf98ca3c1bb8454e34d1c67c1480ba2ef7add58b67cb2e112fd6e384f95", preFocus.ResultHash, "回溯后旧快照哈希不变");
        Assert.True(!preFocus.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "回溯到注视前操作者不是宾客");
        Assert.True(!preFocus.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "回溯到注视前操作者未入席");
        Assert.True(!preFocus.World.Relations.Belongs.ContainsKey("cup.06"), "回溯到注视前 cup.06 仍无主");
        Assert.Equal(1, preFocus.Round, "回溯保留第 1 轮");

        var s10 = engine.Focus("seat.06");
        Assert.Equal("snap.0010", s10.SnapshotId, "从已有子节点的注视前快照分叉新快照");
        Assert.Equal("branch:snap.0010", s10.BranchId, "新分支 branchId=branch:snap.0010");
        Assert.Equal("snap.0001", s10.ParentId, "新分支父快照 snap.0001");
        Assert.Equal("1a78a68610f31100f775ff5007bc7a059ca083bb433b191f342969af21c28042", s10.ResultHash, "新分支聚焦哈希与 TS 一致");
        Assert.Equal("snap.0002,snap.0010", string.Join(",", engine.GetSnapshot("snap.0001")!.Children), "旧子节点保留并追加新分支");
        var oldBranchSnap5 = engine.GetSnapshot("snap.0005")!;
        Assert.Equal("ae91b2b93b95053d17d801d2aa3e637c55c3661d5f05a913ca15a8f8c9d371e5", oldBranchSnap5.ResultHash, "旧分支快照哈希不被新分支篡改");
        Assert.Equal("main", oldBranchSnap5.BranchId, "旧分支保持 main");
        Assert.True(oldBranchSnap5.World.FocusId is null, "旧分支快照 focusId 保持 null");

        var s11 = engine.Ring(engine.GetCurrent().ActivePlayerRules.Select(r => r).ToArray());
        Assert.Equal("snap.0011", s11.SnapshotId, "新分支再响 snap.0011");
        Assert.Equal("branch:snap.0010", s11.BranchId, "新分支线性延伸保持 branch:snap.0010");
        Assert.Equal("03abb58f75227d404093bffca08e9eab0ac7326fc7223283f34958e640a2a912", s11.ResultHash, "新分支再响与旧分支 6/6 哈希一致");
        Assert.Equal("snap.0010", s11.ParentId, "线性延伸父快照 snap.0010");

        var back2 = engine.Backtrack("snap.0002");
        Assert.Equal("5d71f98e37894f0917badf141960d17b01da6d8756f82ece768daca038cc22d9", back2.ResultHash, "回溯到旧分支 snap.0002 哈希不变");
        Assert.Equal("seat.01", back2.World.FocusId, "旧分支 focusId=seat.01");
        Assert.True(!back2.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "旧分支 snap.0002 未登记入席");
        var back5 = engine.Backtrack("snap.0005");
        Assert.Equal("ae91b2b93b95053d17d801d2aa3e637c55c3661d5f05a913ca15a8f8c9d371e5", back5.ResultHash, "回溯到旧分支 snap.0005 哈希不变");
        Assert.Equal("branch:snap.0010", s11.BranchId, "旧分支回溯不改变新分支元数据");
        Assert.Equal(12, engine.Timeline.Count, "全流程新增 11 个快照 + S0 = 12");

        // focus 合法/非法边界：注视操作者/钟/杯子合法；不存在/宴会/缺少 targetId 报 INVALID_FOCUS_TARGET 且不改时间线。
        var (fresh, _) = CreateEngine(fixture);
        var f1 = fresh.Focus("cup.03");
        Assert.Equal("snap.0001", f1.SnapshotId, "S0 可直接注视 cup.03");
        Assert.Equal("snap.0001", fresh.Focus("cup.03").SnapshotId, "重复注视同一目标不变");
        Assert.Equal(2, fresh.Timeline.Count, "重复注视不新增快照");
        var fNull = fresh.Focus(null);
        Assert.Equal("snap.0002", fNull.SnapshotId, "注视后移开 null 生成快照");
        Assert.True(fNull.World.FocusId is null && fNull.World.Relations.Observes.Count == 0, "移开清除 focusId/observes");
        Assert.Equal("snap.0002", fresh.Focus(null).SnapshotId, "S0 空焦点重复移开不变");
        Assert.Equal(3, fresh.Timeline.Count, "重复移开不新增快照");
        var fOp = fresh.Focus("operator.player");
        Assert.Equal("operator.player", fOp.World.Relations.Observes[RootIds.Operator], "可注视操作者自身");
        var fBell = fresh.Focus("bell.01");
        Assert.Equal("bell.01", fBell.World.FocusId, "可注视钟");
        Assert.Equal("seat.06", fresh.Focus("seat.06").World.FocusId, "可注视席位");
        var countBefore = fresh.Timeline.Count;
        var focusIdBefore = fresh.GetCurrent().World.FocusId;
        var bad = new (string? Target, bool Provided, string MessagePart)[]
        {
            ("no.such", true, "不能注视目标：no.such"),
            ("banquet.01", true, "不能注视目标：banquet.01"),
            (null, false, "焦点输入必须提供 targetId"),
        };
        foreach (var (target, provided, part) in bad)
        {
            var ex = Assert.Throws<RuleValidationException>(() => fresh.Focus(target, provided));
            Assert.Equal("INVALID_FOCUS_TARGET", ex.Issues.Single().Code, "非法 focus 问题码");
            Assert.True(ex.Issues.Single().Message.Contains(part, StringComparison.Ordinal), $"非法 focus 消息应包含 {part}");
            Assert.Equal(countBefore, fresh.Timeline.Count, "非法 focus 不写时间线");
            Assert.Equal(focusIdBefore, fresh.GetCurrent().World.FocusId, "非法 focus 不改变当前焦点");
        }
        var branchAgain = fresh.Backtrack("snap.0001");
        Assert.Equal("cup.03", branchAgain.World.FocusId, "回溯回首次注视快照");
        var branchFocus = fresh.Focus("seat.06");
        Assert.Equal("branch:snap.0006", branchFocus.BranchId, "从回溯快照重新注视产生新分支");
        Assert.Equal("cup.03", fresh.GetSnapshot("snap.0001")!.World.FocusId, "原注视快照不被新分支修改");
    }

    private static void TestGrayOverridePriority()
    {
        var fixture = LoadFixture();
        const string grayName = """{"id":"gray.Xname","ownerKind":"gray","label":"灰：工牌显示操作者名。","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"OperatorName"}}}""";
        const string grayBlank = """{"id":"gray.Xblank","ownerKind":"gray","label":"灰：工牌显示空白。","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"Blank"}}}""";
        const string grayOwner = """{"id":"gray.Xowner","ownerKind":"gray","label":"灰：cup.06 属于 seat.06。","subject":{"kind":"id","id":"cup.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Belong","polarity":"add","target":{"kind":"const","id":"seat.06"}}}""";
        const string grayRemGuest = """{"id":"gray.XremGuest","ownerKind":"gray","label":"灰：操作者不再是宾客。","subject":{"kind":"id","id":"operator.player"},"conditions":[],"trigger":{"event":"ObserveStarted"},"action":{"kind":"Become","polarity":"remove","identity":"Guest"}}""";
        var pName = ParseRuleJson("""{"id":"P.Xname","ownerKind":"player","label":"每当钟响起，badge.06 显示 Blank。","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"Blank"}}}""");
        var pB = ParseRuleJson("""{"id":"P.Xb","ownerKind":"player","label":"每当钟响起，badge.06 显示 OperatorName。","subject":{"kind":"id","id":"badge.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Display","polarity":"add","target":{"kind":"token","value":"OperatorName"}}}""");
        var pOwner = ParseRuleJson("""{"id":"P.Xowner","ownerKind":"player","label":"每当钟响起，cup.06 属于 guest.01。","subject":{"kind":"id","id":"cup.06"},"conditions":[],"trigger":{"event":"BellRung"},"action":{"kind":"Belong","polarity":"add","target":{"kind":"const","id":"guest.01"}}}""");
        var bRules = ParseRuleSlotsJson(ComboBRulesJson);

        // 1) 单值属性 Name：灰色提案优先于普通提案，保留被拒来源与 GrayOverride 异常。
        var eName = CreateEngineWithGray(fixture, ("gray.Xname", grayName), ("gray.Xblank", grayBlank));
        var g1 = eName.Ring(new RuleDef?[] { pName, null, null, null }, new[] { "gray.Xname" });
        Assert.Equal("snap.0001", g1.SnapshotId, "灰规 Name 覆盖首响快照");
        Assert.Equal("95be573f52c8b6d562bb3b8a7e9a12b74e0995597c310b7bac4837e16c675e96", g1.ResultHash, "灰规 Name 覆盖哈希与 TS 一致");
        Assert.Equal("OperatorName", g1.World.Objects["badge.06"].Name, "灰色提案 OperatorName 胜出");
        var nameAnom = g1.World.Anomalies.Single()!.AsObject();
        Assert.Equal("gray.override:name:badge.06", nameAnom["key"]!.GetValue<string>(), "Name GrayOverride 异常键");
        Assert.Equal("GrayOverride", nameAnom["type"]!.GetValue<string>(), "Name 异常类型 GrayOverride");
        Assert.Equal("badge.06", nameAnom["objectId"]!.GetValue<string>(), "Name GrayOverride objectId");
        Assert.Equal(false, nameAnom["blocking"]!.GetValue<bool>(), "GrayOverride 非阻断");
        var nd = nameAnom["details"]!.AsObject();
        Assert.Equal("Name", nd["property"]!.GetValue<string>(), "Name details.property");
        Assert.Equal("Blank", nd["oldValue"]!.GetValue<string>(), "Name details.oldValue=Blank");
        Assert.Equal("OperatorName", nd["winner"]!.GetValue<string>(), "Name details.winner");
        Assert.Equal("gray.Xname", string.Join(",", nd["winnerSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Name winnerSources");
        Assert.Equal("P.Xname", string.Join(",", nd["rejectedSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Name rejectedSources 保留普通被拒来源");
        Assert.True(g1.World.Conflicts.Count == 0, "灰色优先已裁决，不留下互斥冲突");

        var g2 = eName.Ring(new RuleDef?[] { pName, null, null, null });
        Assert.Equal("ae91070f45229791d1abc7d13f9ad423cd53eadb853d27585b6c85c80143f450", g2.ResultHash, "灰规 Name 覆盖次响哈希与 TS 一致");
        Assert.Equal("OperatorName", g2.World.Objects["badge.06"].Name, "多次触发保持灰色优先赢家");

        // 回溯后换灰规为 Blank，仍由灰色提案胜出。
        eName.Backtrack("snap.0000");
        var g3 = eName.Ring(new RuleDef?[] { pB, null, null, null }, new[] { "gray.Xblank" });
        Assert.Equal("snap.0003", g3.SnapshotId, "回溯后新分支再响");
        Assert.Equal("branch:snap.0003", g3.BranchId, "回溯后新分支 branch:snap.0003");
        Assert.Equal("8937d2755e2a52fdedbeda7699512a59dfd732910988b68df26c2ad7d9174419", g3.ResultHash, "回溯后灰规 Blank 覆盖哈希与 TS 一致");
        Assert.Equal("Blank", g3.World.Objects["badge.06"].Name, "灰色 Blank 覆盖普通 OperatorName");
        var blankAnom = g3.World.Anomalies.Single()!.AsObject();
        Assert.Equal("gray.override:name:badge.06", blankAnom["key"]!.GetValue<string>(), "Blank 覆盖异常键");
        Assert.Equal("Blank", blankAnom["details"]!["winner"]!.GetValue<string>(), "Blank details.winner");
        Assert.Equal("P.Xb", string.Join(",", blankAnom["details"]!["rejectedSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Blank rejectedSources");

        // 2) 单值属性 Owner：灰色优先覆盖提案来源。
        var eOwner = CreateEngineWithGray(fixture, ("gray.Xowner", grayOwner));
        var o1 = eOwner.Ring(new RuleDef?[] { pOwner, null, null, null }, new[] { "gray.Xowner" });
        Assert.Equal("4f282c8e47356c2278144e80d20f3dbf81c90973171b5f77e6bbba52115cf0dc", o1.ResultHash, "灰规 Owner 覆盖哈希与 TS 一致");
        Assert.Equal("seat.06", o1.World.Relations.Belongs["cup.06"], "灰色 Owner 提案 seat.06 胜出");
        var ownerAnom = o1.World.Anomalies.Single()!.AsObject();
        Assert.Equal("gray.override:owner:cup.06", ownerAnom["key"]!.GetValue<string>(), "Owner GrayOverride 异常键");
        Assert.Equal("Owner", ownerAnom["details"]!["property"]!.GetValue<string>(), "Owner details.property");
        Assert.Equal("seat.06", ownerAnom["details"]!["winner"]!.GetValue<string>(), "Owner 赢家 seat.06");
        Assert.Equal("gray.Xowner", string.Join(",", ownerAnom["details"]!["winnerSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Owner winnerSources");
        Assert.Equal("P.Xowner", string.Join(",", ownerAnom["details"]!["rejectedSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Owner rejectedSources");

        // 3) 身份增删：灰色移除 Guest 优先于组合 B 的普通添加，阻断 B.R2/B.R3 入席登记。
        var eId = CreateEngineWithGray(fixture, ("gray.XremGuest", grayRemGuest));
        var i1 = eId.Ring(bRules, new[] { "gray.XremGuest" });
        Assert.Equal("aa4f0c0753eec4a124741c010d83142721ca020a787d7b9608be23b46d139cf9", i1.ResultHash, "带灰规移除的组合 B 首响哈希与 TS 一致");
        var i2 = eId.Focus("seat.06");
        Assert.Equal("8476cd4065b71a92fe021668dc896a039834fa6e4814124300321f3a7253161e", i2.ResultHash, "灰规移除 Guest 阻断入席哈希与 TS 一致");
        var idAnom = i2.World.Anomalies.Single()!.AsObject();
        Assert.Equal("gray.override:identity:operator.player:Guest", idAnom["key"]!.GetValue<string>(), "Identity GrayOverride 异常键");
        Assert.Equal("remove", idAnom["details"]!["winner"]!.GetValue<string>(), "Identity 灰色 remove 胜出");
        Assert.Equal("gray.XremGuest", string.Join(",", idAnom["details"]!["winnerSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Identity winnerSources");
        Assert.Equal("B.R1", string.Join(",", idAnom["details"]!["rejectedSources"]!.AsArray().Select(x => x!.GetValue<string>())), "Identity rejectedSources 记录 B.R1");
        Assert.True(!i2.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "灰色移除后操作者不成为宾客");
        Assert.True(!i2.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "无宾客身份后 B.R2 不能入席");
        Assert.True(!i2.World.Relations.Belongs.ContainsKey("cup.06"), "无入席后 B.R3 不能把 cup.06 归操作者");
        Assert.Equal(5, i2.Goal.Completion, "阻断后仍 5/6");
        var i3 = eId.Focus(null);
        Assert.Equal("690453c6566f82c6955a46c173c8f3af769f4005e6313e4517c7dd47877a8931", i3.ResultHash, "灰规身份移开后哈希与 TS 一致");
        var i4 = eId.Focus("seat.06");
        Assert.Equal("8ea578f0f54a8d1a0f7ec927ddd3413b436e68d7457e974123331579d33ff500", i4.ResultHash, "灰规身份再次聚焦仍被移除哈希与 TS 一致");
        var i5 = eId.Ring(eId.GetCurrent().ActivePlayerRules.Select(r => r).ToArray());
        Assert.Equal("cb0265559af457554c21bd7682b9d35283cea0e27f85ee84b19af2ebffa49b1d", i5.ResultHash, "灰规身份阻断后再响哈希与 TS 一致");
        Assert.True(!i5.World.Objects[RootIds.Operator].Identities.Contains("Guest"), "再响后仍无 Guest 身份");
        Assert.True(!i5.World.Relations.SeatedAt.ContainsKey(RootIds.Operator), "再响后仍未入席");
        Assert.Equal(5, i5.Goal.Completion, "阻断后再响仍 5/6");

        // 4) 多灰规异值不产生“单灰优先”，而是 MutualExclusion 保留旧锚点。
        var eMulti = CreateEngineWithGray(fixture, ("gray.Xname", grayName), ("gray.Xblank", grayBlank));
        var m1 = eMulti.Ring(new RuleDef?[] { pB, null, null, null }, new[] { "gray.Xname", "gray.Xblank" });
        Assert.Equal("352dded6b79a94f53cf42585dd76fb990810a9798c9c486d4c5195c38b691ea8", m1.ResultHash, "多灰规异值互斥哈希与 TS 一致");
        Assert.Equal("Blank", m1.World.Objects["badge.06"].Name, "异值互斥保留旧锚点 Blank");
        var mAnom = m1.World.Anomalies.Single()!.AsObject();
        Assert.Equal("mutual.exclusion:name:badge.06:\"Blank\"|\"OperatorName\"", mAnom["key"]!.GetValue<string>(), "多灰互斥异常键");
        Assert.Equal("MutualExclusion", mAnom["type"]!.GetValue<string>(), "多灰异值类型 MutualExclusion 而非 GrayOverride");
        Assert.Equal(true, mAnom["blocking"]!.GetValue<bool>(), "异值互斥为阻断异常");
        Assert.True(m1.World.Conflicts.Count(c => c?["key"]?.GetValue<string>() == "name:badge.06") == 1, "写入 name:badge.06 互斥冲突");
        var mValues = mAnom["details"]!["values"]!.AsArray();
        Assert.Equal(2, mValues.Count, "互斥包含两个值组");
        Assert.True(mValues.All(v => v!["gray"]!.GetValue<bool>()), "两组都来自灰色规则时不进入单灰优先分支");
        Assert.True(!m1.World.Anomalies.Any(a => a?["type"]?.GetValue<string>() == "GrayOverride"), "不产生 GrayOverride 异常");
    }

    private static void TestInitialWorldFullTree()
    {
        var manifest = LoadManifest();
        var baseResult = ReplayVerifier.VerifyFixture(LoadFixture(), manifest);
        Assert.True(baseResult.Ok, "基线 initialWorld 全树校验通过");
        Assert.Equal(292, baseResult.InitialWorldChecked, "initialWorld 全树自洽比较为 292 项");
        Assert.Equal(291, baseResult.InitialChecked, "initialState 投影比较仍为 291 项");
        Assert.Equal(24774, baseResult.Checked, "C# 验证总数 24774 与 TS 一致");

        // 未知对象字段曾被 C# 静默裁剪；现在必须按精确 JSON 路径报错。
        var unknownObj = CloneFixture();
        unknownObj["initialWorld"]!["objects"]!["guest.01"]!["zzz"] = 1;
        var rObj = ReplayVerifier.VerifyFixture(unknownObj, manifest);
        Assert.True(!rObj.Ok, "initialWorld.objects.guest.01.zzz 必须被拒绝而不是静默丢弃");
        AssertHasDiff(rObj, "$.initialWorld.objects.guest.01.zzz");
        var objDiff = rObj.Diffs.First(d => d.Path == "$.initialWorld.objects.guest.01.zzz");
        Assert.Equal("missing", objDiff.Kind, "未知字段应报 expected 存在但 actual 缺失");
        Assert.Equal("1", objDiff.Expected, "差异保留原始未知字段值");

        var unknownTop = CloneFixture();
        unknownTop["initialWorld"]!["zzz"] = 1;
        var rTop = ReplayVerifier.VerifyFixture(unknownTop, manifest);
        Assert.True(!rTop.Ok, "initialWorld 顶层未知字段也不得静默丢弃");
        AssertHasDiff(rTop, "$.initialWorld.zzz");

        var unknownRel = CloneFixture();
        unknownRel["initialWorld"]!["relations"]!["zzz"] = new JsonObject();
        var rRel = ReplayVerifier.VerifyFixture(unknownRel, manifest);
        Assert.True(!rRel.Ok, "relations 未知字段不得静默丢弃");
        AssertHasDiff(rRel, "$.initialWorld.relations.zzz");

        var unknownProof = CloneFixture();
        unknownProof["initialWorld"]!["proofTags"]!["cup.06"] = new JsonObject { ["zzz"] = true };
        var rProof = ReplayVerifier.VerifyFixture(unknownProof, manifest);
        Assert.True(!rProof.Ok, "proofTags 对象内未知字段不得静默丢弃");
        AssertHasDiff(rProof, "$.initialWorld.proofTags.cup.06.zzz");

        var unknownNested = CloneFixture();
        unknownNested["initialWorld"]!["objects"]!["badge.01"]!["extra"] = new JsonObject { ["x"] = 1 };
        var rNested = ReplayVerifier.VerifyFixture(unknownNested, manifest);
        Assert.True(!rNested.Ok, "嵌套未知字段不得静默丢弃");
        AssertHasDiff(rNested, "$.initialWorld.objects.badge.01.extra");

        // 缺失已知字段/已知值篡改同样定位到 initialWorld 路径。
        var missingField = CloneFixture();
        missingField["initialWorld"]!["objects"]!["guest.01"]!.AsObject().Remove("raised");
        var rMissing = ReplayVerifier.VerifyFixture(missingField, manifest);
        Assert.True(!rMissing.Ok, "缺失 known 字段不得被默认值悄悄填补");
        AssertHasDiff(rMissing, "$.initialWorld.objects.guest.01.raised");

        var changedVisible = CloneFixture();
        changedVisible["initialWorld"]!["objects"]!["guest.01"]!["visible"] = false;
        var rVisible = ReplayVerifier.VerifyFixture(changedVisible, manifest);
        Assert.True(!rVisible.Ok, "initialWorld 已知字段变化应被行为/初态哈希捕获");
        AssertHasDiff(rVisible, "$.initialState.resultHash");
        Assert.True(rVisible.Diffs.All(d => !d.Path.StartsWith("$.initialWorld", StringComparison.Ordinal)), "合法形状的已知值变化在自洽全树比对上仍一致，需由独立规格/哈希层捕获");

        // 畸形 initialWorld：返回可读验证问题而非抛异常/NRE。
        var missingRelations = CloneFixture();
        missingRelations["initialWorld"]!.AsObject().Remove("relations");
        VerificationResult rMalformed;
        try
        {
            rMalformed = ReplayVerifier.VerifyFixture(missingRelations, manifest);
        }
        catch (Exception ex)
        {
            throw new Exception($"畸形 initialWorld 不应让校验器抛异常：{ex.GetType().Name}: {ex.Message}");
        }
        Assert.True(!rMalformed.Ok, "缺失 relations 必须失败");
        AssertHasDiff(rMalformed, "$.initialWorld");
        Assert.True(rMalformed.Diffs.Any(d => d.Message.Contains("initialWorld", StringComparison.Ordinal)), "畸形 initialWorld 应有可读消息");

        var wrongTypeObjects = CloneFixture();
        wrongTypeObjects["initialWorld"]!["objects"] = new JsonArray();
        VerificationResult rWrongType;
        try
        {
            rWrongType = ReplayVerifier.VerifyFixture(wrongTypeObjects, manifest);
        }
        catch (Exception ex)
        {
            throw new Exception($"objects 类型错误不应让校验器抛异常：{ex.GetType().Name}: {ex.Message}");
        }
        Assert.True(!rWrongType.Ok, "objects 类型错误必须失败");
        AssertHasDiff(rWrongType, "$.initialWorld");
    }

    private static void TestNewCasesInputExpectationTamper()
    {
        var manifest = LoadManifest();
        // 1) 篡改预期：实际值仍来自 C# 独立推演，并按字段路径报错。
        var tamperBacktrack = CloneFixture();
        FindCase(tamperBacktrack, "backtrack-recovery")["steps"]![3]!["expect"]!["resultHash"] = new string('0', 64);
        FindCase(tamperBacktrack, "backtrack-recovery")["steps"]![3]!["expect"]!["goal"]!["completion"] = 4;
        FindCase(tamperBacktrack, "backtrack-recovery")["steps"]![4]!["expect"]!["branchId"] = "main";
        var r1 = ReplayVerifier.VerifyFixture(tamperBacktrack, manifest);
        Assert.True(!r1.Ok, "篡改回溯预期必须失败");
        AssertHasDiff(r1, "$.cases[4].steps[3].expect.resultHash");
        AssertHasDiff(r1, "$.cases[4].steps[3].expect.goal.completion");
        AssertHasDiff(r1, "$.cases[4].steps[4].expect.branchId");
        var hashDiff = r1.Diffs.First(d => d.Path == "$.cases[4].steps[3].expect.resultHash");
        Assert.True(hashDiff.Actual.Contains(ExpectedComboAFirstHash, StringComparison.Ordinal), "回溯预期篡改后 actual 仍为独立推演哈希");

        var tamperDanger = CloneFixture();
        FindCase(tamperDanger, "danger-and-safe-ending")["steps"]![8]!["expect"]!["resultHash"] = new string('f', 64);
        FindCase(tamperDanger, "danger-and-safe-ending")["steps"]![9]!["expect"]!["goal"]!["seatStatus"]!["seat.06"]!["via"] = "Fulfillment";
        FindCase(tamperDanger, "danger-and-safe-ending")["steps"]![9]!["expect"]!["ruleState"]!["activeGrayRules"] = MakeArray("gray.G");
        FindCase(tamperDanger, "danger-and-safe-ending")["steps"]![6]!["expect"]!["proof"]!["ledger"] = new JsonArray();
        var r2 = ReplayVerifier.VerifyFixture(tamperDanger, manifest);
        Assert.True(!r2.Ok, "篡改危险/安全结局预期必须失败");
        AssertHasDiff(r2, "$.cases[5].steps[8].expect.resultHash");
        AssertHasDiff(r2, "$.cases[5].steps[9].expect.goal.seatStatus.seat.06.via");
        AssertHasDiff(r2, "$.cases[5].steps[9].expect.ruleState.activeGrayRules");
        AssertHasDiff(r2, "$.cases[5].steps[6].expect.proof.ledger");
        var dangerHashDiff = r2.Diffs.First(d => d.Path == "$.cases[5].steps[8].expect.resultHash");
        Assert.True(dangerHashDiff.Actual.Contains("4c8aae27f0252ec6f0446a6c1c46dd021b0acca2556e080904bcc731967428be", StringComparison.Ordinal),
            "危险 6/6 预期篡改后 actual 仍为独立推演哈希");

        // 2) 改变输入：证据对象改为 cup.05，后续证明链输入/预期应随之重算并在对应步骤报差异。
        var changeEvidence = CloneFixture();
        FindCase(changeEvidence, "danger-and-safe-ending")["steps"]![1]!["operation"]!["evidence"]!["objectId"] = "cup.05";
        var r3 = ReplayVerifier.VerifyFixture(changeEvidence, manifest);
        Assert.True(!r3.Ok, "改变证据对象输入必须导致重放差异");
        AssertHasDiff(r3, "$.cases[5].steps[1].expect.evidence.objectId");
        AssertHasDiff(r3, "$.cases[5].steps[5].expect.resultHash");

        // 3) 改变输入：从证明轮移除 F.proof，证明链不再成立，后续不得误判安全结局。
        var noProofRule = CloneFixture();
        FindCase(noProofRule, "danger-and-safe-ending")["steps"]![5]!["operation"]!["rules"]![1] = null;
        var r4 = ReplayVerifier.VerifyFixture(noProofRule, manifest);
        Assert.True(!r4.Ok, "移除证明规则输入必须导致差异");
        AssertHasDiff(r4, "$.cases[5].steps[5].expect.proof.ledger");
        AssertHasDiff(r4, "$.cases[5].steps[9].expect.chapter.stageId");
        Assert.True(r4.Diffs.Any(d => d.Path == "$.cases[5].steps[9].expect.chapter.endingAchieved" && d.Actual == "false"),
            "移除证明后安全结局必须实算为 false");

        // 4) 改变输入：回溯案例第二次敲钟删除 A.R4（举杯规则），新分支本轮无举杯变为 0/6，旧分支 main 仍保留 6/6。
        var noR4 = CloneFixture();
        FindCase(noR4, "backtrack-recovery")["steps"]![4]!["operation"]!["rules"]![3] = null;
        var r5 = ReplayVerifier.VerifyFixture(noR4, manifest);
        Assert.True(!r5.Ok, "改变回溯分叉输入必须导致差异");
        AssertHasDiff(r5, "$.cases[4].steps[4].expect.resultHash");
        Assert.True(r5.Diffs.Any(d => d.Path == "$.cases[4].steps[4].expect.goal.completion" && d.Actual == "0"),
            "删 A.R4 的新分支实算完成度 0");
        Assert.True(!r5.Diffs.Any(d => d.Path.StartsWith("$.cases[4].steps[5]", StringComparison.Ordinal)),
            "回溯回旧分支 snap.0002 的结果不受新分支输入改变影响（跨分支隔离）");
        Assert.True(!r5.Diffs.Any(d => d.Path.StartsWith("$.cases[4].steps[2]", StringComparison.Ordinal)),
            "修改第 5 步输入不应影响第 3 步旧分支推演");

        // 5) 改变输入：回溯案例移除 retainEvidence 来源/对象或改为 clearEvidence 结构校验仍拦截。
        var clearShape = CloneFixture();
        FindCase(clearShape, "backtrack-recovery")["steps"]![1]!["operation"] = JsonNode.Parse("""{"op":"clearEvidence"}""");
        var r6 = ReplayVerifier.VerifyFixture(clearShape, manifest);
        Assert.True(!r6.Ok, "替换操作为 clearEvidence 必须被结构规格与行为层拒绝");
        Assert.True(r6.Diffs.Any(d => d.Path == "$.cases[4].steps[1].operation"), "结构校验应拒绝操作签名不符");
    }

    private static void TestDraftEdgeRegressions()
    {
        var fixture = LoadFixture();
        var (engine, _) = CreateEngine(fixture);
        var world = engine.GetCurrent().World;
        List<ValidationIssue> Validate(params JsonNode?[] rules)
        {
            var arr = new JsonArray();
            foreach (var r in rules) arr.Add(r is null ? null : r.DeepClone());
            return DraftValidator.ValidateDraft(arr, world, Array.Empty<string>());
        }
        JsonNode RingRule(object? subject, string id)
        {
            var o = new JsonObject
            {
                ["id"] = id,
                ["ownerKind"] = "player",
                ["conditions"] = new JsonArray(),
                ["action"] = JsonNode.Parse("""{"kind":"Ring"}"""),
            };
            if (subject is JsonNode sn) o["subject"] = sn;
            else if (subject is null) o["subject"] = null;
            return o;
        }
        // Ring + 非对象 subject：数字/字符串/数组/布尔/null 都只返回诊断，不抛异常。
        foreach (var raw in new[] { "42", "\"s\"", "[]", "false", "null", "true", "1.5" })
        {
            var ringIssues = Validate(RingRule(JsonNode.Parse(raw), "X"));
            AssertIssueKeys(ringIssues, "INVALID_RULE@subject#X", "ACTION_SUBJECT_MISMATCH@action#X");
            Assert.True(ringIssues.All(i => i.ToJson()["code"] is not null), "问题 JSON 可序列化");
        }
        // 合法钟主体仍通过。
        AssertIssueKeys(Validate(RingRule(JsonNode.Parse("""{"kind":"type","type":"Bell"}"""), "X")));
        AssertIssueKeys(Validate(RingRule(JsonNode.Parse("""{"kind":"id","id":"bell.01"}"""), "X")));
        // 重复空字符串 ID：与 TS 一样产生 DUPLICATE_RULE_ID，且不因空 ID 被吞掉。
        var emptyA = RingRule(JsonNode.Parse("""{"kind":"type","type":"Bell"}"""), "");
        var emptyIssues = Validate(emptyA, emptyA.DeepClone());
        AssertIssueKeys(emptyIssues, "INVALID_RULE@rules[0]#", "INVALID_RULE@rules[1]#", "DUPLICATE_RULE_ID@rules[1]#");
        Assert.True(emptyIssues[1].ToJson()["ruleId"] is JsonValue rv1 && rv1.GetValue<string>() == "", "空 ID 问题仍输出 ruleId 空字符串");
        Assert.True(emptyIssues[2].ToJson()["ruleId"] is JsonValue rv2 && rv2.GetValue<string>() == "", "重复空 ID 诊断输出 ruleId 空字符串");
        // 空 ID 不重复时不产生 DUPLICATE_RULE_ID；与合法 ID 混合也不误报。
        AssertIssueKeys(Validate(RingRule(JsonNode.Parse("""{"kind":"type","type":"Bell"}"""), "")),
            "INVALID_RULE@rules[0]#");
        var mixed = Validate(RingRule(JsonNode.Parse("""{"kind":"type","type":"Bell"}"""), ""), RingRule(JsonNode.Parse("""{"kind":"type","type":"Bell"}"""), "X"));
        AssertIssueKeys(mixed, "INVALID_RULE@rules[0]#");
        // 通过引擎提交同一非法草稿（解析前校验）不会 NRE，也不写时间线。
        var rawDraft = MakeArray((JsonNode)RingRule(JsonNode.Parse("42"), "X").DeepClone());
        var draftIssues = DraftValidator.ValidateDraft(rawDraft, world, Array.Empty<string>());
        AssertIssueKeys(draftIssues, "INVALID_RULE@subject#X", "ACTION_SUBJECT_MISMATCH@action#X");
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
