using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Mixiang.Rules;
using UnityEngine;

namespace MixiangUnity
{
    public sealed class CheckReport
    {
        public readonly List<string> Lines = new List<string>();
        public int Passed;
        public int Failed;

        public void Check(string name, bool condition, string detail = "")
        {
            if (condition) Passed += 1; else Failed += 1;
            Lines.Add((condition ? "PASS  " : "FAIL  ") + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
        }

        public void Info(string line)
        {
            Lines.Add("INFO  " + line);
        }
    }

    /// <summary>
    /// 不依赖画面的集成自检：Unity 进程内加载同一份 netstandard2.1 规则核心与冻结夹具，
    /// 运行全量 24774 项回放字段比对，并验证 GLB 加载、坐标手性、词表目录、四槽控制器、事件驱动杯动画与拾取规则。
    /// 不写任何夹具文件；Editor 批处理与播放器自动巡检共用同一实现。
    /// </summary>
    public static class MixiangSelfTest
    {
        public static CheckReport Run(string streamingMixiangDir, string overrideDir = null)
        {
            var report = new CheckReport();
            GameAssets assets = null;
            try
            {
                assets = GameAssets.Load(streamingMixiangDir, overrideDir);
                report.Check("assets-load", assets.Manifest.ByNodeName.Count == 31 && assets.Manifest.ById.Count == 25 && assets.InitialWorld.Objects.Count == 32,
                    $"manifestNodes={assets.Manifest.ByNodeName.Count} engineIds={assets.Manifest.ById.Count} (6 saucers have no engineId) initialObjects={assets.InitialWorld.Objects.Count} fixtureVersion={assets.FixtureVersion} seed={assets.FixtureSeed}");
            }
            catch (Exception ex)
            {
                report.Check("assets-load", false, ex.Message);
                return report;
            }

            Safe(report, "core-replay-verifier", () => TestReplayVerifier(assets, report));
            Safe(report, "fixture-operation-hashes-in-unity", () => TestFixtureOperationHashes(assets, report));
            Safe(report, "glb-loader-and-materials", () => TestGlbLoader(assets, report));
            Safe(report, "gltf-to-unity-handedness", () => TestHandedness(assets, report));
            Safe(report, "rule-catalog-and-combo-a-roundtrip", () => TestRuleCatalog(assets, report));
            Safe(report, "controller-s0-bell-5of6-anomaly-focus", () => TestControllerBasics(assets, report));
            Safe(report, "controller-invalid-draft-rejected", () => TestInvalidDraft(assets, report));
            Safe(report, "controller-combo-a-two-rings-5of6-to-6of6", () => TestComboA(assets, report));
            Safe(report, "cup-animator-event-driven", () => TestAnimator(assets, report));
            Safe(report, "pick-logic-and-bell-gate", () => TestPickLogic(report));
            return report;
        }

        private static void Safe(CheckReport report, string name, Action body)
        {
            try { body(); }
            catch (Exception ex)
            {
                report.Check(name, false, "异常：" + ex.GetType().Name + " " + ex.Message);
            }
        }

        private static string HashOfCase(GameAssets assets, string caseId, int stepIndex)
        {
            var cases = assets.Fixture["cases"]!.AsArray();
            var c = cases.First(x => x!["id"]!.GetValue<string>() == caseId)!;
            return c["steps"]![stepIndex]!["expect"]!["resultHash"]!.GetValue<string>();
        }

        private static JsonArray RulesOfCase(GameAssets assets, string caseId, int stepIndex)
        {
            var cases = assets.Fixture["cases"]!.AsArray();
            var c = cases.First(x => x!["id"]!.GetValue<string>() == caseId)!;
            return c["steps"]![stepIndex]!["operation"]!["rules"]!.AsArray();
        }

        private static void TestReplayVerifier(GameAssets assets, CheckReport report)
        {
            var fixture = JsonNode.Parse(System.IO.File.ReadAllText(assets.FixturePath));
            var poseManifest = PoseManifest.Load(assets.NodesPath);
            var result = ReplayVerifier.VerifyFixture(fixture, poseManifest);
            report.Check("replay-verifier-ok", result.Ok, $"diffs={result.Diffs.Count} checked={result.Checked}");
            report.Check("replay-verifier-checked-24774", result.Checked == 24774, $"checked={result.Checked} comboA={result.ComboAChecked} initialWorld={result.InitialWorldChecked}");
            if (result.Diffs.Count > 0)
            {
                foreach (var d in result.Diffs.Take(3)) report.Lines.Add("DIFF " + d.Path + " " + d.Message);
            }
        }

        private static RuleDef[] RuleDefsFromCaseStep(GameAssets assets, string caseId, int stepIndex)
        {
            var rules = RulesOfCase(assets, caseId, stepIndex);
            var defs = new RuleDef[4];
            for (var i = 0; i < 4; i++) defs[i] = rules[i] == null ? null : RuleParser.Parse(rules[i]!);
            return defs;
        }

        /// <summary>把冻结夹具里的原始操作规则（保留 A.R1…/F.base 等 ID 与中文标签）交给 Unity 进程内的引擎直接推演，核对夹具 ResultHash。</summary>
        private static void TestFixtureOperationHashes(GameAssets assets, CheckReport report)
        {
            var bellEngine = new RuleEngine(assets.InitialWorld, assets.EngineConfig);
            var bell = bellEngine.Ring(RuleDefsFromCaseStep(assets, "bell-5of6", 0));
            report.Check("fixture-bell-5of6-result-hash", bell.ResultHash == HashOfCase(assets, "bell-5of6", 0) && bell.Goal.Completion == 5,
                $"hash={bell.ResultHash.Substring(0, 12)} completion={bell.Goal.Completion}");
            var engineA = new RuleEngine(assets.InitialWorld, assets.EngineConfig);
            var a1 = engineA.Ring(RuleDefsFromCaseStep(assets, "combo-a-6of6", 0));
            var a2 = engineA.Ring(RuleDefsFromCaseStep(assets, "combo-a-6of6", 1));
            report.Check("fixture-combo-a-result-hashes", a1.ResultHash == HashOfCase(assets, "combo-a-6of6", 0) && a2.ResultHash == HashOfCase(assets, "combo-a-6of6", 1)
                && a1.Goal.Completion == 5 && a2.Goal.Completion == 6,
                $"first={a1.ResultHash.Substring(0, 12)}/{a1.Goal.Completion} second={a2.ResultHash.Substring(0, 12)}/{a2.Goal.Completion}");
        }

        private static void TestGlbLoader(GameAssets assets, CheckReport report)
        {
            var root = new GameObject("MixiangSelfTestGLB");
            try
            {
                var glb = GlbRuntimeLoader.Load(assets.GlbPath, root.transform);
                var camNames = string.Join(",", glb.Cameras.Select(c => c.Name));
                report.Check("glb-cameras-hero-survey", glb.Cameras.Count == 2 && glb.Cameras.Any(c => c.Name == "Hero") && glb.Cameras.Any(c => c.Name == "Survey"), camNames);
                report.Check("glb-mesh-nodes-31", glb.MeshNodes.Count == 31, "meshNodes=" + glb.MeshNodes.Count);
                report.Check("glb-materials-42", glb.Materials.Count == 42 && glb.UnityMaterials.All(m => m != null && m.shader != null), "materials=" + glb.Materials.Count);
                report.Check("glb-triangles-284352", glb.TotalTriangles == 284352, "triangles=" + glb.TotalTriangles + " vertices=" + glb.TotalVertices);
                var ids = new[] { "cup.01", "cup.02", "cup.03", "cup.04", "cup.05", "cup.06", "bell.01", "banquet.01", "seat.06", "badge.06" };
                report.Check("glb-engine-ids", ids.All(glb.ObjectsByEngineId.ContainsKey), "mappedIds=" + glb.ObjectsByEngineId.Count);
                var crystal = glb.UnityMaterials.FirstOrDefault(m => m.name == "Crystal");
                report.Check("glb-crystal-transparent", crystal != null && crystal.GetFloat("_Surface") > 0.5f && crystal.GetFloat("_ZWrite") < 0.5f && Mathf.Abs(crystal.GetColor("_BaseColor").a - 0.38f) < 0.01f,
                    crystal == null ? "missing" : $"surface={crystal.GetFloat("_Surface")} alpha={crystal.GetColor("_BaseColor").a:F3}");
                var smokedQuartz = glb.UnityMaterials.FirstOrDefault(m => m.name == "Smoked quartz");
                report.Check("glb-smoked-quartz-transparent", smokedQuartz != null && smokedQuartz.GetFloat("_Surface") > 0.5f && smokedQuartz.GetFloat("_ZWrite") < 0.5f && Mathf.Abs(smokedQuartz.GetColor("_BaseColor").a - 0.53f) < 0.01f,
                    smokedQuartz == null ? "missing" : $"surface={smokedQuartz.GetFloat("_Surface")} alpha={smokedQuartz.GetColor("_BaseColor").a:F3}");
                report.Check("glb-shader-is-urp-lit", glb.UnityMaterials.All(m => m.shader.name.Contains("Universal Render Pipeline")), glb.UnityMaterials[0].shader.name);
                var tableMesh = glb.MeshByNodeName["RT_Table"];
                var spec = assets.Manifest.ByNodeName["RT_Table"];
                var bmin = GltfToUnity.Position(spec.Min[0], spec.Min[1], spec.Min[2]);
                var bmax = GltfToUnity.Position(spec.Max[0], spec.Max[1], spec.Max[2]);
                var expMin = Vector3.Min(bmin, bmax);
                var expMax = Vector3.Max(bmin, bmax);
                var boundsOk = Vector3.Distance(tableMesh.LocalBounds.min, expMin) < 1e-3f && Vector3.Distance(tableMesh.LocalBounds.max, expMax) < 1e-3f;
                report.Check("glb-table-bounds-match-manifest", boundsOk, $"loadedMin={tableMesh.LocalBounds.min} loadedMax={tableMesh.LocalBounds.max} manifestMin={expMin} manifestMax={expMax}");
                var tableGo = glb.ObjectsByEngineId["banquet.01"];
                report.Check("glb-table-go-transform", Vector3.Distance(tableGo.transform.localPosition, GltfToUnity.Position(0, 1.559999942779541, 0)) < 1e-4f,
                    $"pos={tableGo.transform.localPosition} active={tableGo.activeInHierarchy}");
                // 清理临时对象与材质
                foreach (var m in glb.UnityMaterials) UnityEngine.Object.DestroyImmediate(m);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void TestHandedness(GameAssets assets, CheckReport report)
        {
            var root = new GameObject("MixiangSelfTestCam");
            try
            {
                var glb = GlbRuntimeLoader.Load(assets.GlbPath, root.transform);
                foreach (var name in new[] { "Hero", "Survey" })
                {
                    var camInfo = glb.Cameras.First(c => c.Name == name);
                    var node = glb.Nodes.First(n => n.CameraIndex >= 0 && glb.Cameras[n.CameraIndex] == camInfo);
                    var forward = node.Rotation * Vector3.forward;
                    var towardOrigin = (-node.Position).normalized;
                    var dot = Vector3.Dot(forward, towardOrigin);
                    report.Check("camera-" + name + "-looks-at-table", dot > 0.9f, $"pos=({node.Position.x:F2},{node.Position.y:F2},{node.Position.z:F2}) dot={dot:F4}");
                    report.Check("camera-" + name + "-fov", camInfo.YfovRadians > 0.3f && camInfo.YfovRadians < 0.8f, $"yfovDeg={camInfo.YfovRadians * Mathf.Rad2Deg:F2}");
                }
                // 四元数镜像共轭：M·(q·v) == q'·(M·v)
                var q = new double[] { 0.08328869938850403, 0.01645033434033394, 0.19306699931621552, 0.9775058627128601 };
                var qn = PoseMath.QuatNormalize(q);
                var v = new double[] { 0.3, -0.4, 0.5 };
                double[] Rot(double[] qq, double[] vv)
                {
                    var t = PoseMath.QuatMul(qq, new double[] { vv[0], vv[1], vv[2], 0 });
                    t = PoseMath.QuatMul(t, new[] { -qq[0], -qq[1], -qq[2], qq[3] });
                    return new[] { t[0], t[1], t[2] };
                }
                var gltfRot = Rot(qn, v);
                var mirrored = new[] { gltfRot[0], gltfRot[1], -gltfRot[2] };
                var unityQ = new Quaternion((float)-qn[0], (float)-qn[1], (float)qn[2], (float)qn[3]);
                var unity = unityQ * new Vector3((float)v[0], (float)v[1], (float)-v[2]);
                var err = Math.Abs(unity.x - mirrored[0]) + Math.Abs(unity.y - mirrored[1]) + Math.Abs(unity.z - mirrored[2]);
                report.Check("quaternion-mirror-conjugation", err < 1e-5,
                    $"err={err:E2} gltfRot=({gltfRot[0]:F4},{gltfRot[1]:F4},{gltfRot[2]:F4}) mirrored=({mirrored[0]:F4},{mirrored[1]:F4},{mirrored[2]:F4}) unity=({unity.x:F4},{unity.y:F4},{unity.z:F4}) qn=({qn[0]:F4},{qn[1]:F4},{qn[2]:F4},{qn[3]:F4})");
                foreach (var m in glb.UnityMaterials) UnityEngine.Object.DestroyImmediate(m);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void TestRuleCatalog(GameAssets assets, CheckReport report)
        {
            var combo = RulesOfCase(assets, "combo-a-6of6", 0);
            // 槽 1 基线举杯句 ↔ A.R4；槽 2–4 依次对应 A.R1/R2/R3，槽位顺序不影响结果（由核心已验证）。
            var fixtureBySlot = new[] { combo[3]!.AsObject(), combo[0]!.AsObject(), combo[1]!.AsObject(), combo[2]!.AsObject() };
            var drafts = new SlotDraft[4];
            drafts[0] = SlotDraft.Baseline();
            drafts[1] = new SlotDraft { Subject = RuleCatalog.SubjAnySeat, Trigger = RuleCatalog.TrigContinuous, Cond1 = RuleCatalog.CondSeatEmpty, Cond2 = RuleCatalog.CondNone, Action = RuleCatalog.ActBecomeGuest };
            drafts[2] = new SlotDraft { Subject = RuleCatalog.SubjGuestUnseatedSeat, Trigger = RuleCatalog.TrigContinuous, Cond1 = RuleCatalog.CondNone, Cond2 = RuleCatalog.CondNone, Action = RuleCatalog.ActSeatAtSelf };
            drafts[3] = new SlotDraft { Subject = RuleCatalog.SubjAnyCup, Trigger = RuleCatalog.TrigContinuous, Cond1 = RuleCatalog.CondCupCorrespondsSeat, Cond2 = RuleCatalog.CondNone, Action = RuleCatalog.ActBelongSeatedGuest };
            var raw = new JsonArray();
            var okFields = true;
            for (var i = 0; i < 4; i++)
            {
                var built = RuleCatalog.BuildRuleJson(i, drafts[i]);
                raw.Add(built);
                var exp = fixtureBySlot[i];
                foreach (var key in new[] { "subject", "conditions", "action" })
                {
                    var a = StableJson.Stringify(built[key]);
                    var b = StableJson.Stringify(exp[key]);
                    if (a != b) { okFields = false; report.Lines.Add($"FIELD-MISMATCH slot{i + 1} {key}: built={a} fixture={b}"); }
                }
                var trigA = built["trigger"] == null ? "<none>" : StableJson.Stringify(built["trigger"]);
                var trigB = exp["trigger"] == null ? "<none>" : StableJson.Stringify(exp["trigger"]);
                if (trigA != trigB) { okFields = false; report.Lines.Add($"FIELD-MISMATCH slot{i + 1} trigger: built={trigA} fixture={trigB}"); }
            }
            report.Check("combo-a-draft-matches-fixture-structure", okFields, "baseline + A.R1 + A.R2 + A.R3");
            var issues = DraftValidator.ValidateDraft(raw, assets.InitialWorld, new List<string>());
            report.Check("combo-a-draft-validator-zero-issues", issues.Count == 0, "issues=" + issues.Count + (issues.Count > 0 ? " " + string.Join(";", issues.Select(x => x.Code)) : ""));
            var roundtrip = true;
            for (var i = 0; i < 4; i++)
            {
                if (!RuleCatalog.TryFromRule(RuleCatalog.BuildRuleJson(i, drafts[i]), out var back)) { roundtrip = false; break; }
                if (back.Subject != drafts[i].Subject || back.Trigger != drafts[i].Trigger || back.Cond1 != drafts[i].Cond1 || back.Cond2 != drafts[i].Cond2 || back.Action != drafts[i].Action) { roundtrip = false; break; }
            }
            report.Check("rule-draft-roundtrip", roundtrip);
            report.Info("combo-a slot labels: " + string.Join(" | ", drafts.Select((d, i) => $"槽{i + 1} {RuleCatalog.BuildLabel(d)}")));
        }

        public static GameController NewComboAController(GameAssets assets)
        {
            var c = new GameController(assets.InitialWorld, assets.EngineConfig);
            c.AddBaselineSlot(1);
            c.EnsureSlotField(1, SlotField.Subject, RuleCatalog.SubjAnySeat);
            c.EnsureSlotField(1, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(1, SlotField.Cond1, RuleCatalog.CondSeatEmpty);
            c.EnsureSlotField(1, SlotField.Action, RuleCatalog.ActBecomeGuest);
            c.AddBaselineSlot(2);
            c.EnsureSlotField(2, SlotField.Subject, RuleCatalog.SubjGuestUnseatedSeat);
            c.EnsureSlotField(2, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(2, SlotField.Action, RuleCatalog.ActSeatAtSelf);
            c.AddBaselineSlot(3);
            c.EnsureSlotField(3, SlotField.Subject, RuleCatalog.SubjAnyCup);
            c.EnsureSlotField(3, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(3, SlotField.Cond1, RuleCatalog.CondCupCorrespondsSeat);
            c.EnsureSlotField(3, SlotField.Action, RuleCatalog.ActBelongSeatedGuest);
            return c;
        }

        private static void TestControllerBasics(GameAssets assets, CheckReport report)
        {
            var c = new GameController(assets.InitialWorld, assets.EngineConfig);
            var s0Hash = assets.Fixture["initialState"]!["resultHash"]!.GetValue<string>();
            report.Check("s0-hash-matches-fixture", c.Current.ResultHash == s0Hash && c.Current.Round == 0 && c.Current.Goal.Completion == 0,
                $"hash={c.Current.ResultHash.Substring(0, 12)} round={c.Current.Round} completion={c.Current.Goal.Completion} slots:1基线+3空");

            // 六杯选取注视：走真实 Engine.Focus 与 ObserveStarted 事件。
            var focusOk = true;
            var detail = "";
            for (var i = 0; i < PoseMath.CupIds.Length; i++)
            {
                var cupId = PoseMath.CupIds[i];
                c.SetSelected(cupId);
                var prev = c.Current;
                if (!c.FocusSelected()) { focusOk = false; detail = "focus failed " + cupId; break; }
                var cur = c.Current;
                var observe = cur.Trace.Any(st => st.Event?.Type == "ObserveStarted" || (st.EventsDispatched != null && st.EventsDispatched.Any(e => e.Type == "ObserveStarted")));
                var observes = cur.World.Relations.Observes.TryGetValue("operator.player", out var obs) && obs == cupId;
                if (cur.World.FocusId != cupId || !observe || !observes || cur.ParentId != prev.SnapshotId || cur.Goal.Completion != 0)
                {
                    focusOk = false;
                    detail = $"{cupId}: focusId={cur.World.FocusId} observeEvent={observe} observes={observes} parent={cur.ParentId}";
                    break;
                }
                detail = "cup.06 focusId=" + cur.World.FocusId;
            }
            report.Check("focus-six-cups-real-observe-events", focusOk, detail);
            var beforeClear = c.Current;
            report.Check("clear-focus-creates-snapshot", c.ClearFocus() && c.Current.World.FocusId == null && c.Current.ParentId == beforeClear.SnapshotId,
                $"snapshot={c.Current.SnapshotId} focus={(c.Current.World.FocusId ?? "null")}");

            // 只保留基线规则 → 敲钟 5/6。
            c.Restart();
            var pre = c.Current;
            report.Check("ring-baseline-accepted", c.SubmitRing(), "prev=" + pre.SnapshotId);
            var bell = c.Current;
            var bellHash = HashOfCase(assets, "bell-5of6", 0);
            var raiseOrder = PoseMath.RaiseEventCupOrder(bell.Trace);
            var cup06 = PoseMath.DescribeWorldCup(bell.World, bell.Round, "cup.06");
            var seat06Reason = bell.Goal.SeatStatus.TryGetValue("seat.06", out var st06) ? st06.Reason : "";
            report.Check("first-ring-5of6-from-engine", bell.Round == 1 && bell.Goal.Completion == 5 && bell.SnapshotId == "snap.0001" && bell.ParentId == "snap.0000",
                $"round={bell.Round} completion={bell.Goal.Completion} snapshot={bell.SnapshotId}");
            // 玩法槽规则使用 u.slotN 稳定 ID 与目录标签，夹具夹具操作用 F.base 等 ID；ResultHash 含规则 ID/标签，故与独立第二次运行比对确定性（夹具原始 ID 的哈希另由 fixture-operation-hashes-in-unity 核对）。
            var cDeterminism = new GameController(assets.InitialWorld, assets.EngineConfig);
            cDeterminism.SubmitRing();
            report.Check("first-ring-hash-deterministic-across-runs", bell.ResultHash == cDeterminism.Current.ResultHash && bell.ResultHash != bellHash && bellHash.Length == 64,
                $"playableHash={bell.ResultHash.Substring(0, 12)} repeat={cDeterminism.Current.ResultHash.Substring(0, 12)} fixtureIdHash={bellHash.Substring(0, 12)}");
            report.Check("first-ring-raise-events-5-cups", raiseOrder.Count == 5 && raiseOrder.SequenceEqual(new[] { "cup.01", "cup.02", "cup.03", "cup.04", "cup.05" }),
                "raise=" + string.Join(",", raiseOrder));
            report.Check("sixth-cup-anomaly-after-first-ring", cup06.Anomaly && cup06.Owner == null && !cup06.Raised && seat06Reason == "EmptySeatNoLegalLeave",
                $"anomaly={cup06.Anomaly} owner={cup06.Owner ?? "null"} seat06Reason={seat06Reason}");

            var ev = c.RetainSixthCupAnomaly();
            report.Check("retain-sixth-cup-evidence", ev != null && ev.Ok && c.GetEvidence() != null && c.GetEvidence().ObjectId == "cup.06", ev == null ? "null" : "code=" + (ev.Code ?? "ok"));
            report.Check("clear-evidence", c.ClearEvidence() && c.GetEvidence() == null);

            // 撤销回首响前：回到 S0，完成度 0；再敲生成分叉新快照。
            report.Check("undo-returns-to-s0", c.Undo() && c.Current.SnapshotId == "snap.0000" && c.Current.Goal.Completion == 0 && c.Current.Round == 0,
                $"now={c.Current.SnapshotId} completion={c.Current.Goal.Completion} slots={string.Join(",", c.Slots.Select(s => s == null ? "空" : "规则"))}");
            // 撤销回 S0 后草稿载入 S0 的生效规则（全空），重新在槽 1 添加基线句再敲钟 → 生成分叉快照，仍 5/6。
            c.AddBaselineSlot(0);
            report.Check("re-ring-after-undo-branches", c.SubmitRing() && c.Current.ParentId == "snap.0000" && c.Current.BranchId.StartsWith("branch:", StringComparison.Ordinal) && c.Current.Goal.Completion == 5,
                $"snapshot={c.Current.SnapshotId} branch={c.Current.BranchId} completion={c.Current.Goal.Completion}");
            report.Check("restart-resets-s0-and-baseline-draft", c.Restart() && c.Current.Goal.Completion == 0 && c.Current.Round == 0 && c.Current.SnapshotId == "snap.0000" && c.Slots[0] != null && c.Slots[1] == null && c.Slots[2] == null && c.Slots[3] == null,
                $"timeline={c.Engine.Timeline.Count}");
        }

        private static void TestInvalidDraft(GameAssets assets, CheckReport report)
        {
            var c = new GameController(assets.InitialWorld, assets.EngineConfig);
            c.AddBaselineSlot(1);
            c.EnsureSlotField(1, SlotField.Subject, RuleCatalog.SubjAnySeat);
            c.EnsureSlotField(1, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(1, SlotField.Cond1, RuleCatalog.CondSeatEmpty);
            c.EnsureSlotField(1, SlotField.Action, 4); // Become Nonexistent（未解锁）
            var before = c.Current.SnapshotId;
            var ok = c.SubmitRing();
            report.Check("invalid-nonexistent-draft-rejected-atomically", !ok && c.Current.SnapshotId == before && c.Engine.Timeline.Count == 1 && c.LastIssues.Count > 0,
                "codes=" + string.Join(",", c.LastIssues.Select(i => i.Code)));
            // 超过 2 个条件（触发占 1 个 + 条件 2 个）也会被 DraftValidator 拒绝。
            c.ClearSlot(1);
            c.AddBaselineSlot(1);
            c.EnsureSlotField(1, SlotField.Cond1, RuleCatalog.CondSeatEmpty);
            c.EnsureSlotField(1, SlotField.Cond2, 2);
            var ok2 = c.SubmitRing();
            report.Check("condition-limit-draft-rejected", !ok2 && c.Current.SnapshotId == before, "codes=" + string.Join(",", c.LastIssues.Select(i => i.Code)));
        }

        private static void TestComboA(GameAssets assets, CheckReport report)
        {
            // 独立第二次运行（同目录组装同 ID/标签）作为确定性对照；夹具原始 A.Rn ID 的哈希另由 fixture-operation-hashes-in-unity 核对。
            var reference = NewComboAController(assets);
            reference.SubmitRing();
            reference.SubmitRing();
            var ref2 = reference.Current;
            var ref1 = reference.Engine.GetSnapshot(reference.Current.ParentId);

            var c = NewComboAController(assets);
            var issues = c.ValidateDraftNow();
            report.Check("combo-a-controller-draft-valid", issues.Count == 0, "issues=" + issues.Count);
            var ok1 = c.SubmitRing();
            var first = c.Current;
            var h1 = ref1.ResultHash;
            var raise1 = PoseMath.RaiseEventCupOrder(first.Trace);
            var seat06 = first.World.Objects["seat.06"];
            var seatedSelf = first.World.Relations.SeatedAt.TryGetValue("seat.06", out var seatedVal) && seatedVal == "seat.06";
            var cupOwned = first.World.Relations.Belongs.TryGetValue("cup.06", out var ownerVal) && ownerVal == "seat.06";
            var desc1 = PoseMath.DescribeWorldCup(first.World, first.Round, "cup.06");
            report.Check("combo-a-first-ring-5of6", ok1 && first.Round == 1 && first.Goal.Completion == 5,
                $"ok={ok1} round={first.Round} completion={first.Goal.Completion} snapshot={first.SnapshotId}");
            report.Check("combo-a-first-ring-hash-deterministic", first.ResultHash == h1 && ref1.Goal.Completion == 5, $"hash={first.ResultHash.Substring(0, 12)} reference={h1.Substring(0, 12)}");
            report.Check("combo-a-first-ring-state-facts", seat06.Identities.Contains("Guest") && seatedSelf && cupOwned && first.World.RoundStats.RaiseRecords.Count == 5 && raise1.Count == 5 && !desc1.Anomaly && !desc1.Raised,
                $"seat06Guest={seat06.Identities.Contains("Guest")} seatedSelf={seatedSelf} cup06Owner={ownerVal ?? "null"} raises={raise1.Count} records={first.World.RoundStats.RaiseRecords.Count} anomaly={desc1.Anomaly}");

            var ok2 = c.SubmitRing();
            var second = c.Current;
            var h2 = ref2.ResultHash;
            var raise2 = PoseMath.RaiseEventCupOrder(second.Trace);
            var desc2 = PoseMath.DescribeWorldCup(second.World, second.Round, "cup.06");
            var allRaised = PoseMath.CupIds.All(id => second.World.Objects[id].Raised);
            var seat06Resolved = second.Goal.SeatStatus.TryGetValue("seat.06", out var st2) && st2.Resolved && st2.Via == "Fulfillment";
            report.Check("combo-a-second-ring-6of6", ok2 && second.Round == 2 && second.Goal.Completion == 6 && second.ParentId == first.SnapshotId,
                $"ok={ok2} round={second.Round} completion={second.Goal.Completion} snapshot={second.SnapshotId}");
            report.Check("combo-a-second-ring-hash-deterministic", second.ResultHash == h2 && ref2.Goal.Completion == 6, $"hash={second.ResultHash.Substring(0, 12)} reference={h2.Substring(0, 12)}");
            report.Check("combo-a-second-ring-six-raises-incl-cup06", raise2.Count == 6 && raise2.Contains("cup.06") && allRaised && desc2.Raised && !desc2.Anomaly && seat06Resolved,
                $"raise={string.Join(",", raise2)} allRaised={allRaised} seat06Via={st2?.Via}");

            var okUndo = c.Undo();
            report.Check("combo-a-undo-back-to-5of6", okUndo && c.Current.SnapshotId == first.SnapshotId && c.Current.Goal.Completion == 5 && c.Current.Round == 1,
                $"now={c.Current.SnapshotId} completion={c.Current.Goal.Completion}");
            var slotsReloaded = c.Slots.All(s => s != null) && c.Slots[0].Subject == 0 && c.Slots[0].Trigger == 1 && c.Slots[1].Subject == RuleCatalog.SubjAnySeat
                && c.Slots[2].Subject == RuleCatalog.SubjGuestUnseatedSeat && c.Slots[3].Subject == RuleCatalog.SubjAnyCup;
            report.Check("combo-a-undo-reloads-active-rules-into-slots", slotsReloaded);
            report.Info("combo-a hashes: first=" + first.ResultHash + " second=" + second.ResultHash);
        }

        private static void TestAnimator(GameAssets assets, CheckReport report)
        {
            var engine = new RuleEngine(assets.InitialWorld, assets.EngineConfig);
            var s0 = engine.GetCurrent();
            var baseline = new[] { RuleCatalog.BuildRuleDef(0, SlotDraft.Baseline()), null, null, null };
            var bell = engine.Ring(baseline);
            var comboRules = new[]
            {
                RuleCatalog.BuildRuleDef(0, SlotDraft.Baseline()),
                RuleCatalog.BuildRuleDef(1, new SlotDraft { Subject = 1, Trigger = 0, Cond1 = 1, Action = 1 }),
                RuleCatalog.BuildRuleDef(2, new SlotDraft { Subject = 2, Trigger = 0, Action = 2 }),
                RuleCatalog.BuildRuleDef(3, new SlotDraft { Subject = 3, Trigger = 0, Cond1 = 3, Action = 3 }),
            };
            var firstA = engine.Ring(comboRules);
            var secondA = engine.Ring(comboRules);

            var anim = new CupViewAnimator(assets.Manifest);
            anim.ResetFromWorld(s0, 0);
            var s = anim.Sample(0);
            var rest06 = assets.Manifest.ById["cup.06"].Rest;
            var c6 = s["cup.06"];
            report.Check("initial-cup06-on-saucer-untilted", Math.Abs(c6.Position[0] - rest06[0]) < 1e-9 && Math.Abs(c6.Position[1] - rest06[1]) < 1e-9 && Math.Abs(c6.Position[2] - rest06[2]) < 1e-9
                && Math.Abs(c6.Quaternion[0]) < 1e-9 && Math.Abs(c6.Quaternion[1]) < 1e-9 && Math.Abs(c6.Quaternion[2]) < 1e-9 && Math.Abs(c6.Quaternion[3] - 1) < 1e-9 && !c6.Anomaly,
                $"pos=({c6.Position[0]:F3},{c6.Position[1]:F3},{c6.Position[2]:F3}) glbDefaultY=1.99");
            report.Check("initial-other-cups-retain-manifest-rotation", !s["cup.01"].Raised && !s["cup.01"].Anomaly && Math.Abs(s["cup.01"].Quaternion[1] - assets.Manifest.ById["cup.01"].RotationXYZW[1]) < 1e-9);

            // 真实首响：事件顺序错峰举杯，第六杯在开轮后无主悬空。
            anim.ApplySubmit(s0, bell, bell.Trace, 10.0);
            var early = anim.Sample(10.05);
            var mid = anim.Sample(10.30);
            var settled = anim.Sample(12.0);
            var early1 = early["cup.01"].Position[1] - assets.Manifest.ById["cup.01"].Rest[1];
            var early5 = early["cup.05"].Position[1] - assets.Manifest.ById["cup.05"].Rest[1];
            report.Check("animator-early-stagger-later-cups-not-started", early1 > 0 && early1 < 0.02 && Math.Abs(early5) < 1e-9,
                $"at t+0.05s cup01Lift={early1:F5} cup05Lift={early5:F5}（cup.05 延迟 0.36s 由举杯事件顺序决定）");
            var mid1 = mid["cup.01"].Position[1] - assets.Manifest.ById["cup.01"].Rest[1];
            var mid5 = mid["cup.05"].Position[1] - assets.Manifest.ById["cup.05"].Rest[1];
            report.Check("animator-stagger-follows-raise-event-order", mid1 > 0.01 && mid5 < 1e-6, $"cup.01 lift={mid1:F3} cup.05 lift={mid5:F3}");
            var lifted1 = settled["cup.01"].Position[1] - assets.Manifest.ById["cup.01"].Rest[1];
            var lifted5 = settled["cup.05"].Position[1] - assets.Manifest.ById["cup.05"].Rest[1];
            var c6s = settled["cup.06"];
            var hoverFromRest = c6s.Position[1] - rest06[1];
            report.Check("animator-first-ring-five-cups-lifted-0.385", Math.Abs(lifted1 - 0.385) < 1e-6 && Math.Abs(lifted5 - 0.385) < 1e-6 && settled["cup.06"].HoverWeight > 0.999 && !settled["cup.06"].Raised,
                $"cup01={lifted1:F4} cup05={lifted5:F4} cup06Hover={c6s.HoverWeight:F3}");
            report.Check("animator-cup06-anomaly-hover-and-bob", c6s.Anomaly && Math.Abs(hoverFromRest - 0.34) <= 0.052, $"cup06 y-rest={hoverFromRest:F4} anomaly={c6s.Anomaly}");

            // 组合 A 首响：cup.06 获得主人 seat.06，不再悬空，落回碟上（未举起）。
            anim.ApplySubmit(bell, firstA, firstA.Trace, 20.0);
            var a1 = anim.Sample(22.0);
            report.Check("animator-combo-a-first-ring-cup06-lands-owned", Math.Abs(a1["cup.06"].Position[1] - rest06[1]) < 1e-9 && Math.Abs(a1["cup.06"].HoverWeight) < 1e-9 && !a1["cup.06"].Anomaly && !a1["cup.06"].Raised,
                $"y={a1["cup.06"].Position[1]:F4} hover={a1["cup.06"].HoverWeight:F3}");
            // 组合 A 再响：第六席举杯事件驱动 cup.06 升起 +0.385。
            anim.ApplySubmit(firstA, secondA, secondA.Trace, 30.0);
            var a2 = anim.Sample(32.0);
            var lift06 = a2["cup.06"].Position[1] - rest06[1];
            report.Check("animator-combo-a-second-ring-cup06-raised-0.385", Math.Abs(lift06 - 0.385) < 1e-6 && a2["cup.06"].Raised && !a2["cup.06"].Anomaly,
                $"cup06 y-rest={lift06:F4} raised={a2["cup.06"].Raised}");
            // 撤销/复位：直接按快照世界复位（cup.06 回到落碟/未举），generation 递增，旧动画丢弃。
            var genBefore = anim.Generation;
            anim.ResetFromWorld(firstA, 33.0);
            var resetA1 = anim.Sample(33.0);
            report.Check("animator-reset-discards-animations", anim.Generation == genBefore + 1 && !anim.IsAnimating() && Math.Abs(resetA1["cup.06"].Position[1] - rest06[1]) < 1e-9 && !resetA1["cup.06"].Raised,
                $"generation {genBefore}->{anim.Generation}");
            var bells = PoseMath.BellEventTimes(secondA.Trace, 100.0);
            report.Check("bell-event-times-from-trace", bells.Count == 1 && Math.Abs(bells[0] - 100.0) < 1e-9, "pulses=" + bells.Count);
        }

        private static PickHit Hit(string id, string name, double dist) => new PickHit { EngineId = id, Name = name, Distance = dist };

        private static void TestPickLogic(CheckReport report)
        {
            var saucer = Hit(null, "RT_Saucer_06", 0.5);
            var cup1 = Hit("cup.01", "RT_Cup_01", 1.0);
            var guest = Hit("guest.01", "RT_Guest_01", 1.5);
            var cup2 = Hit("cup.02", "RT_Cup_02", 2.0);
            var bell = Hit("bell.01", "RT_Bell", 0.8);
            var cup3 = Hit("cup.03", "RT_Cup_03", 1.2);

            var r1 = PickLogic.PickFromHits(new[] { cup2, guest, cup1, saucer }, null);
            report.Check("pick-saucer-ignored-and-guest-blocks", r1.Status == "pick" && r1.Total == 1 && r1.Target.EngineId == "cup.01" && r1.Action == "select" && r1.Blocker != null && r1.Blocker.Kind == "guest",
                $"target={r1.Target?.EngineId} blocker={r1.Blocker?.Kind}:{r1.Blocker?.Label}");

            var stack = new[] { cup3, bell };
            var r2a = PickLogic.PickFromHits(stack, null);
            var r2b = PickLogic.PickFromHits(stack, new LastPick { Signature = r2a.Signature, Index = r2a.Index });
            var r2c = PickLogic.PickFromHits(stack, new LastPick { Signature = r2b.Signature, Index = r2b.Index });
            report.Check("pick-bell-through-glass-then-cycle-to-cup", r2a.Action == "ring" && r2a.Target.EngineId == "bell.01" && r2a.Total == 2 && !r2a.Cycle
                && r2b.Action == "select" && r2b.Target.EngineId == "cup.03" && r2b.Cycle && r2c.Action == "ring" && r2c.Target.EngineId == "bell.01" && r2c.Cycle,
                $"{r2a.Target?.EngineId}->{r2b.Target?.EngineId}->{r2c.Target?.EngineId}");

            var guestClose = Hit("guest.01", "RT_Guest_01", 0.5);
            var r3 = PickLogic.PickFromHits(new[] { guestClose, bell }, null);
            report.Check("pick-blocked-by-guest", r3.Status == "blocked" && r3.Target == null && r3.Total == 0 && r3.Action == "none");
            var r4 = PickLogic.PickFromHits(new[] { saucer }, null);
            report.Check("pick-only-saucer-is-none", r4.Status == "none" && r4.Target == null);

            var gate = new BellTriggerGate();
            var g1 = gate.Begin(1000);
            var g2 = gate.Begin(1100);
            gate.Finish(true, 1100, g1.Token);
            var g3 = gate.Begin(1200);
            var g4 = gate.Begin(1600);
            gate.Finish(false, 1600, g4.Token);
            var g5 = gate.Begin(1601);
            gate.Cancel();
            var g6 = gate.Begin(1602);
            report.Check("bell-gate-cooldown-and-cancel", g1.Accept && !g2.Accept && g2.Reason == "in-flight" && !g3.Accept && g3.Reason == "double-click" && g4.Accept && g5.Accept && g6.Accept,
                $"inFlightReason={g2.Reason} cooldownReason={g3.Reason}");
        }
    }
}
