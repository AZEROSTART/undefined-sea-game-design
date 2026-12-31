using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mixiang.Rules;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 播放器/编辑器自动巡检：在与玩家完全相同的 Bootstrap、WorldView、HudUI、GameController 上，
    /// 用真实屏幕坐标射线拾取点击杯子与玻璃钟、用同一组控制器方法拼四槽组合 A，逐帧等待真实动画并截屏、写报告。
    /// 不绕过渲染、不直接写快照、不硬编码结果（哈希与 5/6、6/6 由引擎快照和夹具预期比对）。
    /// </summary>
    public static class AutopilotRunner
    {
        public static string ArgValue(string[] args, string name, string fallback = null)
        {
            if (args == null) return fallback;
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return fallback;
        }

        public static bool HasFlag(string[] args, string name)
        {
            return args != null && Array.IndexOf(args, name) >= 0;
        }

        public static IEnumerator Run(Bootstrap boot, GameAssets assets, string[] args, string reportPath, string shotsDir, string shotPrefix)
        {
            var report = new CheckReport();
            var controller = boot.Controller;
            var view = boot.View;
            _captureView = view;
            _captureUi = boot.Ui;
            var ui = boot.Ui;
            Debug.Log("MIXIANG_AUTOPILOT_START batchMode=" + Application.isBatchMode + " editor=" + Application.isEditor);
            report.Info("unityVersion=" + Application.unityVersion + " platform=" + Application.platform + " isEditor=" + Application.isEditor
                + " isBatchMode=" + Application.isBatchMode + " backend=" + (Application.isEditor ? "EditorPlay" : "Player"));
            report.Info("screen=" + Screen.width + "x" + Screen.height + " graphicsDevice=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            report.Info("renderPipeline=" + (pipeline == null ? "<built-in>" : pipeline.GetType().FullName + " " + pipeline.name));
            report.Info("streamingDir=Assets/StreamingAssets/Mixiang");
            if (!string.IsNullOrEmpty(shotsDir)) report.Info("screenshotsDir=<shots> (" + shotPrefix + "*.png)");

            // 同一个 Unity 进程内先跑纯逻辑/核心集成自检（含 24774 项回放字段比对）。
            var selfTest = MixiangSelfTest.Run(assets.Dir);
            foreach (var line in selfTest.Lines) report.Lines.Add("SELFTEST  " + line);
            report.Check("selftest-in-process", selfTest.Failed == 0, "passed=" + selfTest.Passed + " failed=" + selfTest.Failed);

            yield return null;
            yield return null;
            yield return Wait(0.25);

            // 0. URP 与加载结果
            report.Check("urp-pipeline-active", pipeline != null && pipeline.GetType().FullName.Contains("Universal"), pipeline == null ? "null" : pipeline.GetType().Name);
            report.Check("assets-loaded-in-runtime", view.Loaded && view.Glb != null && view.Glb.MeshNodes.Count == 31 && view.Glb.Cameras.Count == 2 && view.Glb.Materials.Count == 42,
                $"meshes={view.Glb?.MeshNodes.Count} cameras={view.Glb?.Cameras.Count} materials={view.Glb?.Materials.Count}");
            report.Check("two-cameras-hero-survey", view.Cameras.ContainsKey("Hero") && view.Cameras.ContainsKey("Survey") && view.ActiveCameraName == "Hero",
                $"active={view.ActiveCameraName} heroFov={view.Cameras["Hero"].fieldOfView:F1} surveyFov={view.Cameras["Survey"].fieldOfView:F1}");
            report.Check("glb-materials-use-urp-lit", view.Glb.UnityMaterials.Count == 42 && view.Glb.UnityMaterials.All(m => m != null && m.shader != null && m.shader.name.Contains("Universal Render Pipeline")),
                view.Glb.UnityMaterials[0]?.shader?.name ?? "null");
            var camInfo = view.ActiveCamera;
            var visibleRenderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Count(r => r.isVisible);
            report.Check("scene-renderers-visible-after-camera-render", visibleRenderers >= 6,
                $"visibleRenderers={visibleRenderers} cameraPos={camInfo.transform.position} fwd={(camInfo.transform.rotation * Vector3.forward).ToString("F2")} graphics={SystemInfo.graphicsDeviceType}");
            report.Info("layout=screen" + Screen.width + "x" + Screen.height + " scale=" + (Screen.height / 900f).ToString("F3")
                + " leftPanel=" + FmtRect(ui.LeftPanelHitRect) + " rightPanel=" + FmtRect(ui.RightPanelHitRect));
            report.Info("controls.s0=" + ui.DumpControlCenters());
            yield return null;
            yield return new WaitForEndOfFrame();

            // 1. 初态 S0：第六杯落碟（清倾斜），无异常，0/6。
            var s0 = controller.Current;
            var cup06Node = view.Glb.ObjectsByEngineId["cup.06"];
            var rest06 = GltfToUnity.Position(assets.Manifest.ById["cup.06"].Rest);
            var cup01Node = view.Glb.ObjectsByEngineId["cup.01"];
            var rest01 = GltfToUnity.Position(assets.Manifest.ById["cup.01"].Rest);
            report.Check("s0-initial-snapshot", s0.SnapshotId == "snap.0000" && s0.Round == 0 && s0.Goal.Completion == 0 && s0.ResultHash == assets.Fixture["initialState"]!["resultHash"]!.GetValue<string>(),
                $"snap={s0.SnapshotId} round={s0.Round} completion={s0.Goal.Completion} hash={s0.ResultHash.Substring(0, 12)}");
            report.Check("s0-cup06-landed-on-saucer-in-render", Vector3.Distance(cup06Node.transform.localPosition, rest06) < 1e-4f
                && Quaternion.Angle(cup06Node.transform.localRotation, Quaternion.identity) < 0.05f
                && Mathf.Abs(cup01Node.transform.localPosition.y - rest01.y) < 1e-4f,
                $"cup06={cup06Node.transform.localPosition} (glb default y=1.99 → rest y={rest06.y}) cup01.y={cup01Node.transform.localPosition.y:F4}");
            report.Check("s0-no-anomaly-indicator", !view.AnomalyOn && !view.TryGetAnomalyTagScreenPosition(out _));
            yield return FrameCheck(report, "s0-frame-rendered-not-blank", "初态 S0");
            yield return Capture(report, shotsDir, shotPrefix + "01-s0-initial.png");

            // 2. 双机位六杯：走真实输入路径（投影屏幕坐标 → HudUI.ProcessCanvasPointer 的可见面板命中区检查 → 射线拾取 → HandlePick → HUD 动作入口 Focus）。
            yield return VerifyCupsInCamera(report, view, ui, controller, assets, "Hero", true, shotsDir, shotPrefix);
            yield return VerifyCupsInCamera(report, view, ui, controller, assets, "Survey", false, shotsDir, shotPrefix);

            // 2b. Survey 机位点击玻璃钟：同样走 ProcessCanvasPointer（可见面板命中区 + 射线拾取 + HandleRingRequest）。
            var surveyBell = ClickViaUi(ui, view, "bell.01", out var surveyBellPick, out var surveyBellPos, out var surveyBellBlocked);
            report.Check("survey-glass-bell-click-real-path", surveyBell && surveyBellPick != null && surveyBellPick.Action == "ring",
                surveyBellPick == null ? $"blockedByUi={surveyBellBlocked} at=({surveyBellPos.x:F0},{surveyBellPos.y:F0})" : $"at=({surveyBellPos.x:F0},{surveyBellPos.y:F0}) action={surveyBellPick.Action} target={surveyBellPick.Target?.EngineId}");
            var surveyBellSnap = controller.Current;
            report.Check("survey-first-bell-5of6", surveyBellSnap.Round == 1 && surveyBellSnap.Goal.Completion == 5 && PoseMath.RaiseEventCupOrder(surveyBellSnap.Trace).Count == 5,
                $"snap={surveyBellSnap.SnapshotId} completion={surveyBellSnap.Goal.Completion} raise={PoseMath.RaiseEventCupOrder(surveyBellSnap.Trace).Count}");
            yield return Wait(1.35);
            report.Check("survey-first-bell-anomaly-rendered", view.ActiveCameraName == "Survey" && view.AnomalyOn && Math.Abs(CupLift(view, assets, "cup.06")) > 0.28f,
                $"cup06Lift={CupLift(view, assets, "cup.06"):F4} anomalyOn={view.AnomalyOn}");
            yield return FrameCheck(report, "survey-bell-5of6-frame-rendered", "Survey 机位首响 5/6");
            yield return Capture(report, shotsDir, shotPrefix + "11-survey-bell-5of6.png");

            // 3. 重开回到 S0（槽 1 预填基线，其余空）并切回 Hero。
            ui.PerformRestart();
            ui.PerformSetCamera("Hero");
            yield return Wait(0.4);
            report.Check("restart-s0-ready-for-bell", controller.Current.SnapshotId == "snap.0000" && controller.Current.Goal.Completion == 0
                && controller.Slots[0] != null && controller.Slots[1] == null && controller.Slots[2] == null && controller.Slots[3] == null && view.ActiveCameraName == "Hero",
                "slots=" + string.Join(",", controller.Slots.Select(s => s == null ? "空" : "草稿")));

            // 4. Hero 点击玻璃钟 → 仅基线规则 → 5/6，前五杯真实事件驱动举杯，第六杯无主悬空异常。
            var bellPicked = ClickViaUi(ui, view, "bell.01", out var bellPick, out var bellScreen, out var bellBlocked);
            report.Check("click-glass-bell-raycast-pick", bellPicked && bellPick.Action == "ring" && bellPick.Target.EngineId == "bell.01",
                bellPick == null ? $"blockedByUi={bellBlocked} at=({bellScreen.x:F0},{bellScreen.y:F0})" : $"at=({bellScreen.x:F0},{bellScreen.y:F0}) status={bellPick.Status} action={bellPick.Action} target={bellPick.Target?.EngineId} candidates={bellPick.Total}");
            var bellSnap = controller.Current;
            // 独立第二次引擎运行（同四槽同 ID/标签）核对确定性；夹具原始 F.base ID 的哈希已由进程内 SELFTEST 直接核对。
            var referenceBell = new GameController(assets.InitialWorld, assets.EngineConfig);
            referenceBell.SubmitRing();
            var referenceBellHash = referenceBell.Current.ResultHash;
            var raise1 = PoseMath.RaiseEventCupOrder(bellSnap.Trace);
            report.Check("first-bell-ring-event-driven-5of6", bellSnap.SnapshotId == "snap.0001" && bellSnap.Round == 1 && bellSnap.Goal.Completion == 5 && bellSnap.ResultHash == referenceBellHash
                && raise1.Count == 5 && raise1.SequenceEqual(new[] { "cup.01", "cup.02", "cup.03", "cup.04", "cup.05" }),
                $"snap={bellSnap.SnapshotId} round={bellSnap.Round} completion={bellSnap.Goal.Completion} hash={bellSnap.ResultHash.Substring(0, 12)} repeat={referenceBellHash.Substring(0, 12)} raise={string.Join(",", raise1)}");
            report.Check("first-ring-no-anomaly-before-open-is-false", bellSnap.Goal.SeatStatus.TryGetValue("seat.06", out var seat06St) && !seat06St.Resolved && seat06St.Reason == "EmptySeatNoLegalLeave",
                $"seat.06 resolved={seat06St?.Resolved} reason={seat06St?.Reason}");
            // 伸手握柄后采样真实 transform，第一杯已升、第五杯仍在碟上。
            yield return Wait(0.65);
            report.Check("raise-animation-staggered-in-player", CupLift(view, assets, "cup.01") > 0.005f && CupLift(view, assets, "cup.05") < 1e-4f,
                $"t+0.65s cup01Lift={CupLift(view, assets, "cup.01"):F4} cup05Lift={CupLift(view, assets, "cup.05"):F4}");
            yield return Wait(0.90);
            var lifts = PoseMath.CupIds.Select(id => CupLift(view, assets, id)).ToArray();
            var firstFiveLifted = lifts.Take(5).All(v => Math.Abs(v - 0.385f) < 0.002f);
            var cup06Hover = lifts[5];
            report.Check("settled-after-first-ring-cups-raised-cup06-anomaly", firstFiveLifted && cup06Hover > 0.28f && cup06Hover < 0.40f && view.AnomalyOn && view.TryGetAnomalyTagScreenPosition(out _),
                $"lifts=[{string.Join(",", lifts.Select(v => v.ToString("F3")))}] anomalyOn={view.AnomalyOn} tagProjected={view.TryGetAnomalyTagScreenPosition(out _)}");
            yield return FrameCheck(report, "first-ring-5of6-frame-rendered", "5/6 第六杯悬空");
            yield return Capture(report, shotsDir, shotPrefix + "03-bell-5of6-anomaly.png");

            // 保留/清空异常（按钮/键盘与巡检共用的 HudUI 动作入口 → 真实 Engine.RetainEvidence 桥接）
            ui.PerformRetainAnomaly();
            var evRetained = controller.GetEvidence();
            ui.PerformClearEvidence();
            var evCleared = controller.GetEvidence() == null;
            report.Check("player-retain-and-clear-evidence", evRetained != null && evRetained.ObjectId == "cup.06" && evRetained.VisiblePhenomenon == "悬空" && evCleared,
                $"retained={evRetained?.ObjectId}:{evRetained?.VisiblePhenomenon} cleared={evCleared}");

            // 5. 撤销回首响前 → S0 复位（instant reset，不保留旧动画）。
            ui.PerformUndo();
            yield return Wait(0.35);
            report.Check("undo-resets-to-s0-cup06-back-on-saucer", controller.Current.SnapshotId == "snap.0000" && controller.Current.Goal.Completion == 0
                && Vector3.Distance(cup06Node.transform.localPosition, rest06) < 1e-4f && Quaternion.Angle(cup06Node.transform.localRotation, Quaternion.identity) < 0.05f
                && Math.Abs(CupLift(view, assets, "cup.01")) < 1e-4f && !view.AnomalyOn,
                $"snap={controller.Current.SnapshotId} cup06Pos={cup06Node.transform.localPosition} cup01Lift={CupLift(view, assets, "cup.01"):F4} anomalyOn={view.AnomalyOn}");
            yield return FrameCheck(report, "undo-s0-frame-rendered", "撤销回 S0");
            yield return Capture(report, shotsDir, shotPrefix + "04-undo-s0.png");

            // 撤销回 S0 后草稿按引擎语义载入 S0 生效规则（全空）；先在空槽 1 点“添加规则”恢复基线句，再立即点击玻璃钟：
            // 生成分叉新快照并回到 5/6，同时证明玻璃钟节流门在撤销后被重置。
            ui.PerformAddBaselineSlot(0);
            yield return Wait(0.15);
            var branchBell = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var branchSnap = controller.Current;
            report.Check("re-ring-after-undo-branches-from-s0", branchBell && branchSnap.SnapshotId != "snap.0000" && branchSnap.ParentId == "snap.0000" && branchSnap.BranchId.StartsWith("branch:", StringComparison.Ordinal) && branchSnap.Goal.Completion == 5,
                $"snap={branchSnap.SnapshotId} parent={branchSnap.ParentId} branch={branchSnap.BranchId} completion={branchSnap.Goal.Completion}");
            yield return Wait(1.25);
            ui.PerformUndo();
            yield return Wait(0.25);
            report.Check("undo-again-back-to-s0", controller.Current.SnapshotId == "snap.0000" && controller.Current.Goal.Completion == 0);

            // 6. 四槽拼出组合 A（经 HudUI.PerformAddBaselineSlot / PerformCycleSlotField，与界面 ◀ ▶ / 添加规则按钮同一入口）。
            // 规则四槽默认收起，这里模拟玩家点开“规则编辑”，再拼四槽。
            ui.PerformSetRulesExpanded(true);
            yield return null;
            yield return null;
            ui.PerformRestart();
            yield return null;
            ui.PerformAddBaselineSlot(1);
            SetSlotViaUi(ui, controller, 1, SlotField.Subject, RuleCatalog.SubjAnySeat);
            SetSlotViaUi(ui, controller, 1, SlotField.Trigger, RuleCatalog.TrigContinuous);
            SetSlotViaUi(ui, controller, 1, SlotField.Cond1, RuleCatalog.CondSeatEmpty);
            SetSlotViaUi(ui, controller, 1, SlotField.Action, RuleCatalog.ActBecomeGuest);
            ui.PerformAddBaselineSlot(2);
            SetSlotViaUi(ui, controller, 2, SlotField.Subject, RuleCatalog.SubjGuestUnseatedSeat);
            SetSlotViaUi(ui, controller, 2, SlotField.Trigger, RuleCatalog.TrigContinuous);
            SetSlotViaUi(ui, controller, 2, SlotField.Action, RuleCatalog.ActSeatAtSelf);
            ui.PerformAddBaselineSlot(3);
            SetSlotViaUi(ui, controller, 3, SlotField.Subject, RuleCatalog.SubjAnyCup);
            SetSlotViaUi(ui, controller, 3, SlotField.Trigger, RuleCatalog.TrigContinuous);
            SetSlotViaUi(ui, controller, 3, SlotField.Cond1, RuleCatalog.CondCupCorrespondsSeat);
            SetSlotViaUi(ui, controller, 3, SlotField.Action, RuleCatalog.ActBelongSeatedGuest);
            var draftIssues = controller.ValidateDraftNow();
            var dirty = Enumerable.Range(0, 4).Select(controller.IsDraftDirty).ToArray();
            report.Check("four-slot-combo-a-assembled-valid", controller.Slots.All(s => s != null) && draftIssues.Count == 0 && dirty.All(d => d),
                "issues=" + draftIssues.Count + " labels=" + string.Join(" | ", controller.Slots.Select((s, i) => $"槽{i + 1}:{RuleCatalog.BuildLabel(s)}")));
            yield return Wait(0.3);
            report.Info("controls.comboA=" + ui.DumpControlCenters());
            yield return FrameCheck(report, "four-slot-combo-a-frame-rendered", "拼好四槽");
            yield return Capture(report, shotsDir, shotPrefix + "05-combo-a-four-slots-ready.png");

            // 7. 组合 A 首响：5/6（空席成为宾客、自坐、杯归席上宾客；第六杯落碟有主但尚未举杯）。
            // 独立第二次控制器运行（同目录词条、同 ID/标签）作为结果哈希对照。
            var refCombo = MixiangSelfTest.NewComboAController(assets);
            refCombo.SubmitRing();
            var hashA1 = refCombo.Current.ResultHash;
            refCombo.SubmitRing();
            var hashA2 = refCombo.Current.ResultHash;
            var comboBell1 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var firstA = controller.Current;
            var raiseA1 = PoseMath.RaiseEventCupOrder(firstA.Trace);
            var seat06 = firstA.World.Objects["seat.06"];
            var seatedSelf = firstA.World.Relations.SeatedAt.TryGetValue("seat.06", out var seatedAt06) && seatedAt06 == "seat.06";
            var cup06Owner = firstA.World.Relations.Belongs.TryGetValue("cup.06", out var owner06) ? owner06 : null;
            report.Check("combo-a-first-ring-5of6-and-hash", comboBell1 && firstA.Round == 1 && firstA.Goal.Completion == 5 && firstA.ResultHash == hashA1 && raiseA1.Count == 5,
                $"snap={firstA.SnapshotId} round={firstA.Round} completion={firstA.Goal.Completion} hash={firstA.ResultHash.Substring(0, 12)} reference={hashA1.Substring(0, 12)} raise={string.Join(",", raiseA1)}");
            report.Check("combo-a-first-ring-state-facts-in-player", seat06.Identities.Contains("Guest") && seatedSelf && cup06Owner == "seat.06" && firstA.World.RoundStats.RaiseRecords.Count == 5,
                $"seat06 guest={seat06.Identities.Contains("Guest")} seatedSelf={seatedSelf} cup06Owner={cup06Owner ?? "null"} raiseRecords={firstA.World.RoundStats.RaiseRecords.Count}");
            yield return Wait(1.35);
            report.Check("combo-a-first-ring-cup06-on-saucer-not-anomaly", Math.Abs(CupLift(view, assets, "cup.06")) < 1e-3f && !view.AnomalyOn
                && PoseMath.CupIds.Take(5).All(id => Math.Abs(CupLift(view, assets, id) - 0.385f) < 0.002f),
                $"cup06Lift={CupLift(view, assets, "cup.06"):F4} anomalyOn={view.AnomalyOn}");
            yield return FrameCheck(report, "combo-a-first-5of6-frame-rendered", "组合 A 首响 5/6");
            yield return Capture(report, shotsDir, shotPrefix + "06-combo-a-first-5of6.png");

            // 8. 组合 A 再响：第六席举杯，6/6。
            var comboBell2 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var secondA = controller.Current;
            var raiseA2 = PoseMath.RaiseEventCupOrder(secondA.Trace);
            var allRaised = PoseMath.CupIds.All(id => secondA.World.Objects[id].Raised);
            var seat06Done = secondA.Goal.SeatStatus.TryGetValue("seat.06", out var st06done) && st06done.Resolved && st06done.Via == "Fulfillment";
            report.Check("combo-a-second-ring-6of6-and-hash", comboBell2 && secondA.Round == 2 && secondA.Goal.Completion == 6 && secondA.ResultHash == hashA2
                && secondA.ParentId == firstA.SnapshotId && raiseA2.Count == 6 && raiseA2.Contains("cup.06") && allRaised && seat06Done,
                $"snap={secondA.SnapshotId} round={secondA.Round} completion={secondA.Goal.Completion} hash={secondA.ResultHash.Substring(0, 12)} raise={string.Join(",", raiseA2)} seat06Via={st06done?.Via}");
            yield return Wait(1.35);
            var lift06Raised = CupLift(view, assets, "cup.06");
            report.Check("combo-a-second-ring-cup06-raised-in-render", Math.Abs(lift06Raised - 0.385f) < 0.002f && view.AnomalyOn == false,
                $"cup06Lift={lift06Raised:F4} anomalyOn={view.AnomalyOn}");
            yield return FrameCheck(report, "combo-a-second-6of6-frame-rendered", "组合 A 再响 6/6");
            yield return Capture(report, shotsDir, shotPrefix + "07-combo-a-second-6of6.png");

            // 9. 两机位：经 HUD 入口切到 Survey（既有第二台相机）并截图。
            ui.PerformSetCamera("Survey");
            yield return Wait(0.4);
            report.Check("camera-survey-active", view.ActiveCameraName == "Survey" && view.Cameras["Survey"].enabled && !view.Cameras["Hero"].enabled);
            yield return FrameCheck(report, "survey-camera-frame-rendered", "Survey 机位 6/6");
            yield return Capture(report, shotsDir, shotPrefix + "08-survey-6of6.png");
            ui.PerformSetCamera("Hero");
            yield return Wait(0.3);

            // 10. 撤销一步回到 5/6：cup.06 由举起复位为落碟（未举），四槽草稿回载生效规则。
            ui.PerformUndo();
            yield return Wait(0.4);
            var slotsReloaded = controller.Slots.All(s => s != null);
            report.Check("undo-one-step-back-to-combo-a-5of6", controller.Current.SnapshotId == firstA.SnapshotId && controller.Current.Goal.Completion == 5
                && controller.Current.Round == 1 && Math.Abs(CupLift(view, assets, "cup.06")) < 1e-4f && slotsReloaded,
                $"snap={controller.Current.SnapshotId} completion={controller.Current.Goal.Completion} cup06Lift={CupLift(view, assets, "cup.06"):F4} slotsReloaded={slotsReloaded}");
            yield return FrameCheck(report, "undo-combo-a-frame-rendered", "撤销回 5/6");
            yield return Capture(report, shotsDir, shotPrefix + "09-undo-combo-a-5of6.png");

            // 11. 重开：回 S0，四槽恢复基线+空。
            ui.PerformRestart();
            yield return Wait(0.35);
            report.Check("restart-back-to-s0-from-combo-a", controller.Current.SnapshotId == "snap.0000" && controller.Current.Round == 0 && controller.Current.Goal.Completion == 0
                && controller.Slots[0] != null && controller.Slots[1] == null && controller.Slots[2] == null && controller.Slots[3] == null
                && controller.GetEvidence() == null && Math.Abs(CupLift(view, assets, "cup.06")) < 1e-4f && !view.AnomalyOn,
                $"slots={string.Join(",", controller.Slots.Select(s => s == null ? "空" : "草稿"))}");
            yield return FrameCheck(report, "restart-s0-frame-rendered", "重开回 S0");
            yield return Capture(report, shotsDir, shotPrefix + "10-restart-s0.png");

            // 12. 玻璃钟点击门：经真实画布入口连续两次点击玻璃钟，第二次应被双击门合并；随后重开清场。
            var rejectedBefore = ui.RingClickRejected;
            var gateA = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var gateB = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var gateSnap = controller.Current;
            report.Check("bell-double-click-gate-in-player", gateA && gateB && ui.RingClickRejected == rejectedBefore + 1 && gateSnap.Round == 1 && gateSnap.Goal.Completion == 5 && controller.Engine.Timeline.Count == 2,
                $"firstPick={gateA} secondPick={gateB} rejectedDelta={ui.RingClickRejected - rejectedBefore} round={gateSnap.Round} completion={gateSnap.Goal.Completion} timeline={controller.Engine.Timeline.Count}");
            yield return Wait(0.2);
            ui.PerformRestart();
            yield return null;

            // 收尾
            report.Info("clicks: bellAccepted=" + ui.RingClickAccepted + " bellRejected=" + ui.RingClickRejected + " uiButtons=" + ui.UiButtonClicks + " uiFields=" + ui.UiFieldClicks
                + " canvasPointers=" + ui.CanvasPointerCount + " uiActions=" + ui.UiActionCount + " lastAction=" + ui.LastUiAction
                + " pickCalls=" + view.PickCallCount + " ringSubmits=" + controller.RingCount + " focusSubmits=" + controller.FocusSubmitCount
                + " undo=" + controller.UndoCount + " restart=" + controller.RestartCount);
            yield return WriteReport(report, reportPath, "AUTOPLAY", boot);
        }

        private static string FmtRect(Rect r)
        {
            return $"({r.x:F1},{r.y:F1},{r.width:F1}x{r.height:F1})";
        }

        /// <summary>经 HudUI.ProcessCanvasPointer（含 IsPointerOverUi 可见面板命中区检查）在对象投影屏幕坐标上点击；多候选时重复点击切换。</summary>
        private static bool ClickViaUi(HudUI ui, WorldView view, string engineId, out PickResult lastResult, out Vector3 screenPos, out bool blockedByUi, int maxAttempts = 5)
        {
            lastResult = null;
            blockedByUi = false;
            if (!view.TryGetEngineIdScreenCenter(engineId, out screenPos)) return false;
            for (var attempt = 0; attempt < maxAttempts; attempt++)
            {
                var res = ui.ProcessCanvasPointer(new Vector2(screenPos.x, screenPos.y));
                lastResult = res;
                if (ui.LastCanvasPointerBlockedByUi)
                {
                    blockedByUi = true;
                    return false;
                }
                if (res == null) return false;
                if (res.Status == "pick" && res.Target != null && res.Target.EngineId == engineId) return true;
                if (res.Status == "pick" && res.Total > 1 && res.Candidates.Any(c => c.EngineId == engineId)) continue;
                return false;
            }
            return false;
        }

        private static void SetSlotViaUi(HudUI ui, GameController controller, int slotIndex, SlotField field, int targetIndex)
        {
            var draft = controller.Slots[slotIndex];
            if (draft == null) throw new InvalidOperationException("槽位为空：" + (slotIndex + 1));
            var count = RuleCatalog.OptionsFor(field).Length;
            targetIndex = ((targetIndex % count) + count) % count;
            var guard = 0;
            while (RuleCatalog.GetField(draft, field) != targetIndex && guard < count * 2)
            {
                ui.PerformCycleSlotField(slotIndex, field, 1);
                guard += 1;
            }
        }

        private static IEnumerator VerifyCupsInCamera(CheckReport report, WorldView view, HudUI ui, GameController controller, GameAssets assets,
            string cameraName, bool captureCup06, string shotsDir, string shotPrefix)
        {
            ui.PerformSetCamera(cameraName);
            // 等两帧让相机切换与 OnGUI Repaint 更新可见面板命中区（LeftPanelHitRect/RightPanelHitRect）。
            yield return null;
            yield return Wait(0.35);
            yield return null;
            var allOk = true;
            var detail = "";
            var positions = new List<string>();
            for (var i = 0; i < PoseMath.CupIds.Length; i++)
            {
                var cupId = PoseMath.CupIds[i];
                var picked = ClickViaUi(ui, view, cupId, out var pickRes, out var screenPos, out var blockedByUi);
                var pickDetail = blockedByUi ? "blockedByUi" : (pickRes == null ? "null" : $"{pickRes.Status}:{pickRes.Target?.EngineId}:total={pickRes.Total}");
                positions.Add($"{cupId}@({screenPos.x:F0},{screenPos.y:F0})");
                if (!picked)
                {
                    allOk = false;
                    detail = $"{cupId} click failed at screen({screenPos.x:F1},{screenPos.y:F1}) {pickDetail} panelL={FmtRect(ui.LeftPanelHitRect)} panelR={FmtRect(ui.RightPanelHitRect)}";
                    break;
                }
                if (controller.SelectedId != cupId)
                {
                    allOk = false;
                    detail = cupId + " not selected after pick, selected=" + controller.SelectedId;
                    break;
                }
                var prevFocusSnap = controller.Current;
                ui.PerformFocusSelected();
                var cur = controller.Current;
                var observeEvent = cur.Trace.Any(st => st.Event?.Type == "ObserveStarted" || (st.EventsDispatched != null && st.EventsDispatched.Any(e => e.Type == "ObserveStarted")));
                var observes = cur.World.Relations.Observes.TryGetValue("operator.player", out var obs) && obs == cupId;
                if (cur.World.FocusId != cupId || !observeEvent || !observes || cur.ParentId != prevFocusSnap.SnapshotId || cur.Goal.Completion != 0)
                {
                    allOk = false;
                    detail = $"{cupId}: focusId={cur.World.FocusId ?? "null"} observeEvent={observeEvent} observes={observes} parent={cur.ParentId} completion={cur.Goal.Completion} lastMsg={controller.LastMessage}";
                    break;
                }
                detail = $"{cupId} clicked@({screenPos.x:F0},{screenPos.y:F0}) → {cur.SnapshotId} focusId={cur.World.FocusId}";
                if (captureCup06 && cupId == "cup.06")
                {
                    yield return Wait(0.25);
                    yield return FrameCheck(report, "focus-cup06-frame-rendered", "注视 cup.06");
                    yield return Capture(report, shotsDir, shotPrefix + "02-focus-cup06.png");
                }
                yield return null;
            }
            report.Check("cups-pick-select-focus-all-" + cameraName.ToLowerInvariant(), allOk, allOk ? detail : detail);
            report.Info("camera=" + cameraName + " screen=" + Screen.width + "x" + Screen.height + " panelL=" + FmtRect(ui.LeftPanelHitRect) + " panelR=" + FmtRect(ui.RightPanelHitRect)
                + " cups=" + string.Join(" ", positions));

            // 可见面板命中区与控件拦截：默认收起时原面板列放行；按需展开后仅实际面板区域拦截、面板下方透明区域放行；顶栏/底栏/操作坞拦截。
            // 注：故事 HUD 在手记出现新线索解锁时会自动展开左侧手记；这里先收起左右面板再验证“默认收起”命中区语义。
            ui.PerformSetRulesExpanded(false);
            ui.PerformCloseLeftPanel();
            yield return null;
            yield return null;
            var scale = Mathf.Max(0.5f, Screen.height / 900f);
            var logicalW = Screen.width / scale;
            var logicalH = Screen.height / scale;
            Func<Vector2, Vector2> toScreen = logical => new Vector2(logical.x * scale, Screen.height - logical.y * scale);
            var collapsedDefault = ui.RightPanelHitRect.width <= 1f && ui.LeftPanelHitRect.width <= 1f;
            var formerRightColumnPasses = !ui.IsPointerOverUi(toScreen(new Vector2(logicalW - 120f, logicalH * 0.4f)));
            var formerLeftColumnPasses = !ui.IsPointerOverUi(toScreen(new Vector2(80f, logicalH * 0.4f)));
            ui.PerformSetRulesExpanded(true);
            yield return null;
            yield return null;
            var pr = ui.RightPanelHitRect;
            var inside = pr.width > 1f && pr.height > 1f && ui.IsPointerOverUi(toScreen(new Vector2(pr.x + 12f, pr.y + 12f)));
            var belowY = Mathf.Min(pr.yMax + 18f, logicalH - 110f);
            var below = new Vector2(pr.x + 12f, belowY);
            var belowInPanelColumn = below.y > pr.yMax && below.x >= pr.x && below.x <= pr.xMax;
            var belowPasses = belowInPanelColumn && !ui.IsPointerOverUi(toScreen(below));
            var topBlocks = ui.IsPointerOverUi(toScreen(new Vector2(logicalW * 0.5f, 20f)));
            var dockBlocks = ui.IsPointerOverUi(toScreen(new Vector2(logicalW * 0.5f, logicalH - 60f)));
            report.Check("ui-hit-area-visible-intercepts-and-transparent-passes-" + cameraName.ToLowerInvariant(),
                collapsedDefault && formerRightColumnPasses && formerLeftColumnPasses && inside && belowPasses && topBlocks && dockBlocks,
                $"collapsedDefault={collapsedDefault} formerColumnsPass={formerRightColumnPasses}/{formerLeftColumnPasses} rightPanel={FmtRect(pr)} insideBlocks={inside} belowPoint=({below.x:F0},{below.y:F0}) inPanelColumn={belowInPanelColumn} belowPasses={belowPasses} topBlocks={topBlocks} dockBlocks={dockBlocks} logical={logicalW:F0}x{logicalH:F0}");
            ui.PerformSetRulesExpanded(false);
            yield return null;
            yield return null;

            var beforeClear = controller.Current;
            ui.PerformClearFocus();
            report.Check("clear-focus-in-player-" + cameraName.ToLowerInvariant(), controller.Current.World.FocusId == null && controller.Current.ParentId == beforeClear.SnapshotId && controller.Current.Goal.Completion == 0,
                $"snap={controller.Current.SnapshotId} focus={(controller.Current.World.FocusId ?? "null")}");
        }

        private static float CupLift(WorldView view, GameAssets assets, string cupId)
        {
            var node = view.Glb.ObjectsByEngineId[cupId];
            var rest = GltfToUnity.Position(assets.Manifest.ById[cupId].Rest);
            return node.transform.localPosition.y - rest.y;
        }

        private static WaitForSeconds Wait(double seconds)
        {
            return new WaitForSeconds((float)seconds);
        }

        private static WorldView _captureView;
        private static HudUI _captureUi;

        /// <summary>批处理编辑器 Play 模式没有窗口/屏幕后备缓冲时，把当前相机渲染到离屏 RenderTexture 并读回像素。</summary>
        private static IEnumerator RenderToTexture(Action<Texture2D> deliver)
        {
            Texture2D result = null;
            var cam = _captureView != null ? _captureView.ActiveCamera : null;
            if (cam != null)
            {
                var rt = new RenderTexture(1500, 900, 24, RenderTextureFormat.ARGB32)
                {
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false,
                    name = "MixiangAutopilotCapture",
                };
                rt.Create();
                var previousTarget = cam.targetTexture;
                cam.targetTexture = rt;
                yield return null;
                yield return new WaitForSeconds(0.1f);
                var previousActive = RenderTexture.active;
                RenderTexture.active = rt;
                result = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                result.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                result.Apply();
                RenderTexture.active = previousActive;
                cam.targetTexture = previousTarget;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
            }
            deliver(result);
        }

        private static IEnumerator FrameCheck(CheckReport report, string name, string label)
        {
            Texture2D tex = null;
            if (Application.isBatchMode)
            {
                yield return RenderToTexture(t => tex = t);
            }
            else
            {
                yield return new WaitForEndOfFrame();
                try { tex = ScreenCapture.CaptureScreenshotAsTexture(); } catch (Exception) { tex = null; }
            }
            if (tex == null)
            {
                report.Check(name, false, label + "：截图纹理不可用");
                yield break;
            }
            var px = tex.GetPixels32();
            // 只统计左右可见面板之间、顶栏与底栏之间的 3D 画布区域（随实际面板矩形/窗口尺寸变化），避免把 UI 面板像素误当作场景画面。
            var s = Mathf.Max(0.5f, tex.height / 900f);
            var logicalW = tex.width / s;
            var leftX = _captureUi != null && _captureUi.LeftPanelHitRect.width > 1f ? _captureUi.LeftPanelHitRect.xMax : 316f;
            var rightX = _captureUi != null && _captureUi.RightPanelHitRect.width > 1f ? _captureUi.RightPanelHitRect.xMin : logicalW - 432f;
            var xMinLogical = leftX + 8f;
            var xMaxLogical = Mathf.Max(xMinLogical + 40f, rightX - 8f);
            var x0 = Mathf.Clamp(Mathf.RoundToInt(xMinLogical * s), 0, tex.width - 1);
            var x1 = Mathf.Clamp(Mathf.RoundToInt(xMaxLogical * s), x0 + 1, tex.width);
            var yTop = tex.height - Mathf.Clamp(Mathf.RoundToInt(60f * s), 0, tex.height - 1);
            var yBottom = Mathf.Clamp(Mathf.RoundToInt(40f * s), 0, tex.height - 1);
            var sampled = 0;
            var nonBackground = 0;
            var step = Math.Max(3, Mathf.RoundToInt(6f * s));
            for (var y = yBottom; y < yTop; y += step)
            {
                for (var x = x0; x < x1; x += step)
                {
                    sampled += 1;
                    var p = px[y * tex.width + x];
                    if (Math.Abs(p.r - 6) + Math.Abs(p.g - 17) + Math.Abs(p.b - 31) > 45 || p.r > 70 || p.g > 70 || p.b > 70) nonBackground += 1;
                }
            }
            report.Check(name, sampled > 200 && nonBackground > sampled * 0.06f, $"{label}：{nonBackground}/{sampled} 画布采样像素非背景（{tex.width}x{tex.height}，逻辑区域 x[{xMinLogical:F0},{xMaxLogical:F0})）");
            UnityEngine.Object.Destroy(tex);
        }

        private static IEnumerator Capture(CheckReport report, string shotsDir, string fileName)
        {
            if (string.IsNullOrEmpty(shotsDir)) yield break;
            Directory.CreateDirectory(shotsDir);
            var path = Path.Combine(shotsDir, fileName);
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
            if (Application.isBatchMode)
            {
                // 离屏 RT 只有 3D 画面（无 IMGUI 叠层）；由 RunEditorRenderVerify 额外合成/记录说明。
                yield return RenderToTexture(tex =>
                {
                    if (tex == null) return;
                    try { File.WriteAllBytes(path, tex.EncodeToPNG()); } catch (Exception) { }
                    UnityEngine.Object.Destroy(tex);
                });
            }
            else
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(path);
                var waited = 0f;
                while (!File.Exists(path) && waited < 4f)
                {
                    yield return null;
                    waited += Time.unscaledDeltaTime;
                }
                yield return new WaitForSeconds(0.15f);
            }
            var info = File.Exists(path) ? new FileInfo(path) : null;
            report.Check("screenshot:" + fileName, info != null && info.Length > 2000, info == null ? "未生成 <shots>/" + fileName : $"{info.Length} bytes <shots>/{fileName}");
        }

        private static IEnumerator WriteReport(CheckReport report, string reportPath, string tag, Bootstrap boot)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== MIXIANG_UNITY_" + tag + "_BEGIN ===");
            foreach (var line in report.Lines) sb.AppendLine(line);
            sb.AppendLine("MIXIANG_UNITY_" + tag + "_RESULT " + (report.Failed == 0 ? "PASS" : "FAIL") + " passed=" + report.Passed + " failed=" + report.Failed);
            sb.AppendLine("=== MIXIANG_UNITY_" + tag + "_END ===");
            var text = sb.ToString();
            Debug.Log(text);
            if (!string.IsNullOrEmpty(reportPath))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
                    var tmp = reportPath + ".tmp";
                    File.WriteAllText(tmp, text, Encoding.UTF8);
                    if (File.Exists(reportPath)) File.Delete(reportPath);
                    File.Move(tmp, reportPath);
                }
                catch (Exception ex)
                {
                    Debug.LogError("报告写入失败：" + ex.Message);
                }
            }
            if (boot != null) boot.AutopilotFinished = true;
            yield return null;
            if (!Application.isEditor)
            {
                Application.Quit(report.Failed == 0 ? 0 : 1);
            }
        }
    }
}
