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
            ("verify_s0_and_bell_full_field_match", TestVerifyFullFieldMatch),
            ("s0_hash_goal_pose_and_chapter", TestS0Details),
            ("bell_first_ring_state_scoring_events_poses_hash", TestBellFirstRing),
            ("negative_tampered_expected_goal_fails_with_path", TestTamperedGoal),
            ("negative_tampered_event_order_fails_with_path", TestTamperedEventOrder),
            ("negative_tampered_hash_and_seat_reason_fails_with_path", TestTamperedHashAndSeatReason),
            ("negative_tampered_pose_and_tolerance_boundary", TestPoseTolerance),
            ("negative_relaxed_tolerance_rejected_by_independent_spec", TestRelaxedTolerance),
            ("negative_input_rule_change_localizes_differences", TestInputRuleChange),
            ("negative_chinese_label_change_changes_result_hash", TestChineseLabelHash),
            ("negative_schema_version_and_s0_tamper_rejected", TestSchemaAndInitialTamper),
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
            Console.WriteLine($"verify: ok={result.Ok} checked={result.Checked} (initial={result.InitialChecked}, bell-5of6={result.BellChecked}) diffs={result.Diffs.Count} tolerances=({result.CupPosePositionTolerance}, {result.CupPoseQuaternionTolerance})");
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

    private static void TestUncoveredBoundaries()
    {
        Assert.True(!TrustedSpec.IsCaseCovered("combo-a-6of6"), "combo-a-6of6 当前不在 C# 覆盖范围");
        Assert.True(TrustedSpec.IsCaseCovered("bell-5of6"), "bell-5of6 应在 C# 覆盖范围");

        var silent = CloneFixture();
        silent["cases"]![0]!["steps"]![0]!["operation"]!["op"] = "silentOpen";
        var silentResult = ReplayVerifier.VerifyFixture(silent, LoadManifest());
        Assert.True(!silentResult.Ok, "未覆盖操作 silentOpen 必须显式失败");
        AssertHasDiff(silentResult, "$.cases[0].steps[0].operation.op");
        Assert.True(silentResult.Diffs.Any(d => d.Message.Contains("未覆盖", StringComparison.Ordinal)), "差异信息应标明未覆盖");

        var action = CloneFixture();
        action["cases"]![0]!["steps"]![0]!["operation"]!["rules"]![0]!["action"]!["kind"] = "Belong";
        var actionResult = ReplayVerifier.VerifyFixture(action, LoadManifest());
        Assert.True(!actionResult.Ok, "未覆盖动作 Belong 必须显式失败而非静默算错");
        Assert.True(actionResult.Diffs.Any(d => d.Path == "$.cases[0].steps[0].operation" && d.Actual.Contains("ACTION_NOT_COVERED:Belong", StringComparison.Ordinal)),
            "未覆盖动作应报告 ACTION_NOT_COVERED:Belong");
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
