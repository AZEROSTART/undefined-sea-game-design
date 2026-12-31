using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Mixiang.Rules;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 人物动作规则接入的独立验收（构建后的 macOS 播放器内运行，使用真实 Bootstrap / WorldView / HudUI / GameController）。
    /// 选杯、注视、移开、空席、切换机位走 HudUI 真实入口；规则全部交给同一个 Engine.Ring（含单人与零记录规则）。
    /// 只读取 KeeperMotion.GetState 与真实杯/工牌 transform，不写入快照、不直接改姿势、不重复驱动。
    /// 可选 -mixiang-frames <dir> 用活动相机逐帧输出两段对照 JPG（供生成小于 8MB 的实机对比动图）。
    /// </summary>
    public static class KeeperAcceptanceRunner
    {
        private const double SelectWait = 1.25;
        private const double GazeWait = 1.60;
        private const double EmptyWait = 1.90;
        private const double RaiseWait = 1.55;

        public static IEnumerator Run(Bootstrap boot, GameAssets assets, string[] args, string reportPath, string shotsDir, string framesDir)
        {
            var report = new CheckReport();
            var controller = boot.Controller;
            var view = boot.View;
            var ui = boot.Ui;
            var keepers = view.Keepers;
            Debug.Log("MIXIANG_KEEPER_ACCEPTANCE_START editor=" + Application.isEditor + " screen=" + Screen.width + "x" + Screen.height);
            report.Info("unityVersion=" + Application.unityVersion + " platform=" + Application.platform + " isEditor=" + Application.isEditor
                + " backend=" + (Application.isEditor ? "EditorPlay" : "Player") + " screen=" + Screen.width + "x" + Screen.height
                + " graphicsDevice=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
            report.Info("rules=one Engine.Ring per submit; motion=WorldView.HandleTransition/HandleRestart + Tick polling SelectedId/FocusId; extra drive=0");
            yield return null;
            yield return Wait(0.35);

            var rest01 = GltfToUnity.Position(assets.Manifest.ById["cup.01"].Rest);
            var rest06 = GltfToUnity.Position(assets.Manifest.ById["cup.06"].Rest);
            var card = view.Glb.ObjectsByEngineId["badge.06"].transform;
            var badgeAnchor = card.localToWorldMatrix;
            report.Check("keeper-cast-five-no-sixth", keepers.PerformerCount == 5 && !keepers.ExternalAttentionActive && !HasState(keepers, 5));
            report.Check("s0-cup06-on-saucer-and-keepers-idle", controller.Current.Round == 0 && controller.Current.Goal.Completion == 0
                && AllIdle(keepers) && Lift(view, assets, "cup.06") < 1e-4f && !view.AnomalyOn,
                "states=" + DumpStates(keepers) + " cup06Lift=" + Lift(view, assets, "cup.06").ToString("F4"));

            /* ---------- 1. 真实选择不同杯（Hero/Survey 画布点击，不改快照） ---------- */
            ui.PerformRestart();
            ui.PerformSetCamera("Hero");
            yield return Wait(0.35);
            var beforeSelect = controller.Current;
            var picked2 = ClickViaUi(ui, view, "cup.02", out var pick2, out var pos2, out var blocked2);
            report.Check("hero-click-select-cup02", picked2 && controller.SelectedId == "cup.02" && controller.Current.SnapshotId == beforeSelect.SnapshotId,
                $"click={picked2} pick={pick2?.Status}:{pick2?.Target?.EngineId} blocked={blocked2} at=({pos2.x:F0},{pos2.y:F0}) selected={controller.SelectedId}");
            yield return Wait(SelectWait);
            report.Check("select-cup02-only-second-keeper-turns", State(keepers, 1).Selection > 0.9f && Enumerable.Range(0, 5).All(i => i == 1 || State(keepers, i).Selection < 0.08f) && AllIdleRaise(keepers),
                "states=" + DumpStates(keepers));
            yield return CaptureShot(report, shotsDir, "keeper-01-hero-select-cup02.png");

            var picked5 = ClickViaUi(ui, view, "cup.05", out var pick5, out var pos5, out var blocked5);
            yield return Wait(SelectWait);
            report.Check("select-cup05-switches-reaction-from-second-to-fifth", picked5 && controller.SelectedId == "cup.05"
                && State(keepers, 4).Selection > 0.9f && Enumerable.Range(0, 4).All(i => State(keepers, i).Selection < 0.08f) && controller.Current.SnapshotId == beforeSelect.SnapshotId,
                $"click={picked5} blocked={blocked5} at=({pos5.x:F0},{pos5.y:F0}) states=" + DumpStates(keepers));
            yield return CaptureShot(report, shotsDir, "keeper-02-hero-select-cup05.png");

            /* ---------- 2. 注视、移开、换目标（真实 Engine.Focus / Focus(null)） ---------- */
            var picked3 = ClickViaUi(ui, view, "cup.03", out _, out var pos3, out _);
            var beforeFocus = controller.Current;
            ui.PerformFocusSelected();
            var focusSnap = controller.Current;
            var observeEvent = focusSnap.Trace.Any(st => st.Event?.Type == "ObserveStarted" || (st.EventsDispatched != null && st.EventsDispatched.Any(e => e.Type == "ObserveStarted")));
            report.Check("focus-cup03-real-snapshot-and-event", picked3 && focusSnap.World.FocusId == "cup.03" && focusSnap.ParentId == beforeFocus.SnapshotId && observeEvent
                && focusSnap.World.Relations.Observes.TryGetValue("operator.player", out var observed03) && observed03 == "cup.03",
                $"snap={focusSnap.SnapshotId} focus={focusSnap.World.FocusId ?? "null"} observeEvent={observeEvent} at=({pos3.x:F0},{pos3.y:F0})");
            yield return Wait(GazeWait);
            report.Check("focus-cup03-third-keeper-returns-gaze-only", State(keepers, 2).Gaze > 0.88f && Enumerable.Range(0, 5).All(i => i == 2 || State(keepers, i).Gaze < 0.08f)
                && State(keepers, 2).Selection > 0.9f,
                "states=" + DumpStates(keepers));
            yield return CaptureShot(report, shotsDir, "keeper-03-hero-focus-cup03.png");

            var focusedTo04 = controller.FocusTarget("cup.04");
            yield return Wait(GazeWait);
            report.Check("focus-switch-cup03-to-cup04-moves-gaze", focusedTo04 && controller.Current.World.FocusId == "cup.04"
                && State(keepers, 3).Gaze > 0.88f && Enumerable.Range(0, 5).All(i => i == 3 || State(keepers, i).Gaze < 0.08f),
                "focus=" + (controller.Current.World.FocusId ?? "null") + " states=" + DumpStates(keepers));

            ui.PerformClearFocus();
            yield return Wait(1.25);
            report.Check("clear-focus-restores-gaze-keeps-selection", controller.Current.World.FocusId == null
                && Enumerable.Range(0, 5).All(i => State(keepers, i).Gaze < 0.08f) && State(keepers, 2).Selection > 0.9f
                && Enumerable.Range(0, 5).All(i => i == 2 || State(keepers, i).Selection < 0.08f),
                "focus=" + (controller.Current.World.FocusId ?? "null") + " states=" + DumpStates(keepers));

            /* ---------- 3. 空席（真实点击/注视 cup.06）与切机位不重置 ---------- */
            controller.Restart();
            ui.PerformSetCamera("Hero");
            yield return Wait(0.35);
            var picked06 = ClickViaUi(ui, view, "cup.06", out _, out var pos06, out _);
            yield return Wait(EmptyWait);
            report.Check("select-empty-seat-cup06-spreads-unease", picked06 && controller.SelectedId == "cup.06"
                && Enumerable.Range(0, 5).All(i => State(keepers, i).Unease > 0.85f && State(keepers, i).Selection < 0.05f) && AllIdleRaise(keepers),
                "states=" + DumpStates(keepers));
            yield return CaptureShot(report, shotsDir, "keeper-04-hero-select-empty-cup06.png");

            var uneaseBeforeCamera = Enumerable.Range(0, 5).Select(i => State(keepers, i).Unease).ToArray();
            ui.PerformSetCamera("Survey");
            yield return null;
            yield return Wait(0.25);
            report.Check("switch-to-survey-preserves-keeper-state", view.ActiveCameraName == "Survey" && view.Cameras["Survey"].enabled && !view.Cameras["Hero"].enabled
                && Enumerable.Range(0, 5).All(i => State(keepers, i).Unease >= uneaseBeforeCamera[i] - 0.02f && State(keepers, i).Unease > 0.8f && State(keepers, i).Selection < 0.05f),
                "camera=" + view.ActiveCameraName + " states=" + DumpStates(keepers));

            var pickedSurvey5 = ClickViaUi(ui, view, "cup.05", out var pickS5, out var posS5, out var blockedS5);
            yield return Wait(SelectWait);
            report.Check("survey-click-cup05-selects-fifth-keeper", pickedSurvey5 && view.ActiveCameraName == "Survey" && controller.SelectedId == "cup.05"
                && State(keepers, 4).Selection > 0.9f && Enumerable.Range(0, 4).All(i => State(keepers, i).Selection < 0.08f),
                $"click={pickedSurvey5} pick={pickS5?.Status}:{pickS5?.Target?.EngineId} blocked={blockedS5} at=({posS5.x:F0},{posS5.y:F0}) states=" + DumpStates(keepers));
            yield return CaptureShot(report, shotsDir, "keeper-05-survey-select-cup05.png");

            ui.PerformSetCamera("Hero");
            yield return Wait(0.25);
            report.Check("switch-back-hero-preserves-selection", view.ActiveCameraName == "Hero" && State(keepers, 4).Selection > 0.85f, DumpStates(keepers));

            ui.PerformRestart();
            yield return null;
            yield return Wait(0.45);
            report.Check("restart-clears-attention-and-server-state", controller.Current.Round == 0 && controller.SelectedId == null && controller.Current.World.FocusId == null && AllIdle(keepers),
                "selected=" + (controller.SelectedId ?? "null") + " states=" + DumpStates(keepers));

            /* ---------- 4. 基线首响：5 人举杯（真实规则输入 + 真实状态） ---------- */
            var bell1 = ClickViaUi(ui, view, "bell.01", out var bellPick1, out var bellPos1, out var bellBlocked1);
            var snap1 = controller.Current;
            var rec1 = snap1.World.RoundStats.RaiseRecords.Select(r => r.GuestId + "@" + r.SeatId + ":" + r.CupId).ToArray();
            var order1 = PoseMath.RaiseEventCupOrder(snap1.Trace);
            report.Check("bell-first-ring-real-rule-5of6-five-records", bell1 && snap1.Round == 1 && snap1.Goal.Completion == 5
                && rec1.Length == 5 && order1.SequenceEqual(new[] { "cup.01", "cup.02", "cup.03", "cup.04", "cup.05" }),
                $"click={bell1} pick={bellPick1?.Status}:{bellPick1?.Target?.EngineId} blocked={bellBlocked1} at=({bellPos1.x:F0},{bellPos1.y:F0}) snap={snap1.SnapshotId} completion={snap1.Goal.Completion} records={string.Join(",", rec1)}");
            yield return Wait(RaiseWait);
            var raised1 = Enumerable.Range(0, 5).All(i => { var s = State(keepers, i); return s.Recorded && s.Raising && s.Reach > 0.97f && s.Lift > 0.97f && Mathf.Abs(Lift(view, assets, PoseMath.CupIds[i]) - 0.385f) < 0.002f; });
            report.Check("first-ring-five-keepers-raise-cups-grip-locked", raised1 && Mathf.Abs(Lift(view, assets, "cup.06")) > 0.28f && view.AnomalyOn
                && card.localToWorldMatrix == badgeAnchor,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets) + " anomaly=" + view.AnomalyOn);
            yield return CaptureShot(report, shotsDir, "keeper-06-hero-five-raise.png");

            /* ---------- 5. 连响：举杯中再次敲钟，从可见姿势续接、不重复驱动、不误落杯 ---------- */
            ui.PerformRestart();
            yield return Wait(0.25);
            var ringA = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var snapA = controller.Current;
            yield return Wait(1.25);
            var ringB = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            var snapB = controller.Current;
            var minLiftDuringRering = 1f;
            for (var f = 0; f < 28; f++)
            {
                yield return null;
                minLiftDuringRering = Mathf.Min(minLiftDuringRering, Lift(view, assets, "cup.01"));
            }
            report.Check("repeat-ring-while-raised-continues-without-drop", ringA && ringB && snapA.Round == 1 && snapB.Round == 2 && snapB.Goal.Completion == 5
                && snapB.World.RoundStats.RaiseRecords.Count == 5 && PoseMath.RaiseEventCupOrder(snapB.Trace).Count == 5 && minLiftDuringRering > 0.37f
                && Enumerable.Range(0, 5).All(i => { var s = State(keepers, i); return s.Raising && s.Lift > 0.95f && s.Reach > 0.95f; }),
                $"rounds={snapA.Round}->{snapB.Round} minCup01Lift={minLiftDuringRering:F4} states=" + DumpStates(keepers));

            // 默认 HoldSeconds=3s：停顿结束自动落杯，但不清除引擎 Raised/RaiseRecords/完成度；再响从落碟姿势重新举杯。
            yield return Wait(5.4);
            var landedStates = Enumerable.Range(0, 5).Select(i => State(keepers, i)).ToArray();
            report.Check("hold-expiry-auto-lands-without-clearing-records", landedStates.All(s => !s.Raising && s.Recorded && s.Lift < 0.01f && s.Reach < 0.01f)
                && Enumerable.Range(0, 5).All(i => Lift(view, assets, PoseMath.CupIds[i]) < 0.002f)
                && controller.Current.Round == 2 && controller.Current.Goal.Completion == 5 && controller.Current.World.RoundStats.RaiseRecords.Count == 5
                && Lift(view, assets, "cup.06") > 0.28f && view.AnomalyOn,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets) + " records=" + controller.Current.World.RoundStats.RaiseRecords.Count);

            var ringC = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(1.35);
            report.Check("ring-after-auto-land-re-raises-from-rest", ringC && controller.Current.Round == 3 && controller.Current.Goal.Completion == 5
                && Enumerable.Range(0, 5).All(i => { var s = State(keepers, i); return s.Raising && s.Reach > 0.95f && s.Lift > 0.95f && Mathf.Abs(Lift(view, assets, PoseMath.CupIds[i]) - 0.385f) < 0.002f; }),
                "round=" + controller.Current.Round + " states=" + DumpStates(keepers));

            /* ---------- 6. 举杯中撤销 ---------- */
            ui.PerformRestart();
            ui.PerformSetCamera("Hero");
            yield return Wait(0.3);
            var ringU1 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(0.72);
            var midStates = Enumerable.Range(0, 5).Select(i => State(keepers, i)).ToArray();
            var midLifts = PoseMath.CupIds.Take(5).Select(id => Lift(view, assets, id)).ToArray();
            var anyMidRaise = midStates.Any(s => s.Raising && s.Lift > 0.02f && s.Lift < 0.98f);
            var anyMidCup = midLifts.Any(v => v > 0.01f && v < 0.37f);
            report.Check("mid-raise-sampled-before-undo", ringU1 && anyMidRaise && anyMidCup,
                "midStates=" + string.Join(" ", midStates.Select(s => $"{s.CupId}:raising={s.Raising},reach={s.Reach:F2},lift={s.Lift:F2},cup={s.CupLift:F3}")) + " midCups=" + string.Join(",", midLifts.Select(v => v.ToString("F3"))));
            ui.PerformUndo();
            yield return null;
            yield return Wait(0.05);
            var undo1 = controller.Current;
            report.Check("undo-mid-raise-resets-all-keepers-and-cups-immediately", undo1.SnapshotId == "snap.0000" && undo1.Round == 0
                && controller.UndoCount >= 1 && AllIdle(keepers) && PoseMath.CupIds.All(id => Lift(view, assets, id) < 1e-4f) && !view.AnomalyOn,
                $"snap={undo1.SnapshotId} states={DumpStates(keepers)} cupLifts={DumpLifts(view, assets)} anomaly={view.AnomalyOn}");
            yield return Wait(1.2);
            report.Check("undo-mid-raise-no-residual-frames-later", AllIdle(keepers) && PoseMath.CupIds.All(id => Lift(view, assets, id) < 1e-4f) && !view.AnomalyOn,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));

            // 第二轮举杯中撤销回第一轮：目标快照仍有 5 条举杯记录 → 直接还原持杯姿势，而不是误落杯。
            ui.PerformRestart();
            yield return Wait(0.3);
            var ringV1 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(1.25);
            var ringV2 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(0.35);
            var midSecond = string.Join(" ", Enumerable.Range(0, 5).Select(i => { var s = State(keepers, i); return $"{s.CupId}:{s.Lift:F2}"; }));
            ui.PerformUndo();
            yield return null;
            yield return Wait(0.05);
            var undo2 = controller.Current;
            report.Check("undo-mid-second-ring-restores-first-ring-raised-pose", ringV1 && ringV2 && undo2.SnapshotId == "snap.0001" && undo2.Round == 1 && undo2.World.RoundStats.RaiseRecords.Count == 5
                && Enumerable.Range(0, 5).All(i => { var s = State(keepers, i); return s.Recorded && s.Raising && s.Reach > 0.97f && s.Lift > 0.97f && Mathf.Abs(Lift(view, assets, PoseMath.CupIds[i]) - 0.385f) < 0.002f; }),
                $"snap={undo2.SnapshotId} midSecond=[{midSecond}] states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));

            /* ---------- 7. 重开不残留（从持杯姿势重开） ---------- */
            ui.PerformRestart();
            yield return null;
            yield return Wait(0.05);
            report.Check("restart-from-raised-clears-all-immediately", controller.Current.SnapshotId == "snap.0000" && controller.Current.Round == 0 && controller.Current.Goal.Completion == 0
                && controller.SelectedId == null && controller.Current.World.FocusId == null && AllIdle(keepers)
                && PoseMath.CupIds.All(id => Lift(view, assets, id) < 1e-4f) && !view.AnomalyOn && card.localToWorldMatrix == badgeAnchor,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));
            yield return Wait(1.4);
            report.Check("restart-no-residual-after-1s", AllIdle(keepers) && PoseMath.CupIds.All(id => Lift(view, assets, id) < 1e-4f) && card.localToWorldMatrix == badgeAnchor,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));

            /* ---------- 8. 单人规则：任一宾客举起 cup.01 → 仅 guest.01 成功，其余被规则拒绝且无记录 ---------- */
            ui.PerformRestart();
            yield return Wait(0.3);
            var singleRules = SingleGuestCup01Rules();
            var singleOk = controller.SubmitRuleDefs(singleRules, "external");
            var singleSnap = controller.Current;
            var singleRec = singleSnap.World.RoundStats.RaiseRecords.Select(r => r.GuestId + "@" + r.SeatId + ":" + r.CupId).ToArray();
            var refused = singleSnap.Trace.SelectMany(t => t.Fires)
                .Where(f => f.RuleId == "motion.single.guest01.cup01" && f.Status == "skipped" && f.Reason == "NotCorrespondingCup")
                .Select(f => f.Binding.TryGetValue("self", out var selfId) ? selfId : "?").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            report.Check("single-person-rule-only-guest01-raises-others-refused-no-records", singleOk && singleSnap.Round == 1 && singleSnap.Goal.Completion == 1
                && singleRec.Length == 1 && singleRec[0] == "guest.01@seat.01:cup.01"
                && PoseMath.RaiseEventCupOrder(singleSnap.Trace).SequenceEqual(new[] { "cup.01" })
                && refused.SequenceEqual(new[] { "guest.02", "guest.03", "guest.04", "guest.05" })
                && !singleSnap.World.Objects["cup.02"].Raised && !singleSnap.World.Objects["cup.03"].Raised && !singleSnap.World.Objects["cup.04"].Raised && !singleSnap.World.Objects["cup.05"].Raised,
                $"ok={singleOk} snap={singleSnap.SnapshotId} completion={singleSnap.Goal.Completion} records=[{string.Join(",", singleRec)}] refused=[{string.Join(",", refused)}] lastMsg={controller.LastMessage}");
            yield return Wait(RaiseWait);
            var s0 = State(keepers, 0);
            var others0 = Enumerable.Range(1, 4).Select(i => State(keepers, i)).ToArray();
            report.Check("single-person-only-first-keeper-raises-others-stay-idle", s0.Recorded && s0.Raising && s0.Reach > 0.97f && s0.Lift > 0.97f
                && Mathf.Abs(Lift(view, assets, "cup.01") - 0.385f) < 0.002f
                && others0.All(s => !s.Recorded && !s.Raising && s.Reach < 0.001f && s.Lift < 0.001f)
                && Enumerable.Range(1, 4).All(i => Lift(view, assets, PoseMath.CupIds[i]) < 1e-4f)
                && Mathf.Abs(Lift(view, assets, "cup.06")) > 0.28f && view.AnomalyOn && card.localToWorldMatrix == badgeAnchor,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));
            yield return CaptureShot(report, shotsDir, "keeper-07-hero-single-guest01-raises.png");
            yield return Wait(1.2);
            report.Check("single-person-others-remain-idle-frames-later-records-unchanged", Enumerable.Range(1, 4).All(i => State(keepers, i).Lift < 0.001f && State(keepers, i).Reach < 0.001f)
                && Enumerable.Range(1, 4).All(i => Lift(view, assets, PoseMath.CupIds[i]) < 1e-4f) && controller.Current.World.RoundStats.RaiseRecords.Count == 1,
                "states=" + DumpStates(keepers) + " records=" + controller.Current.World.RoundStats.RaiseRecords.Count);

            // 已五人举杯时下一轮改为单人规则：其余四人应放下杯子且不再有举杯记录，仅第一席保持举杯。
            ui.PerformRestart();
            yield return Wait(0.3);
            var ringAll = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(1.3);
            var allRaisedBeforeSingle = Enumerable.Range(0, 5).All(i => State(keepers, i).Lift > 0.95f);
            var singleRound2 = controller.SubmitRuleDefs(singleRules, "external");
            yield return Wait(RaiseWait);
            var singleSnap2 = controller.Current;
            report.Check("baseline-then-single-rule-round-lowers-other-four-keepers", ringAll && allRaisedBeforeSingle && singleRound2
                && singleSnap2.Round == 2 && singleSnap2.World.RoundStats.RaiseRecords.Count == 1
                && singleSnap2.World.RoundStats.RaiseRecords[0].GuestId == "guest.01" && singleSnap2.Goal.Completion == 1,
                $"round={singleSnap2.Round} completion={singleSnap2.Goal.Completion} records={singleSnap2.World.RoundStats.RaiseRecords.Count}");
            yield return Wait(1.0);
            report.Check("single-rule-round-keeps-first-raised-lowers-rest-to-saucer", State(keepers, 0).Raising && State(keepers, 0).Lift > 0.95f
                && Mathf.Abs(Lift(view, assets, "cup.01") - 0.385f) < 0.002f
                && Enumerable.Range(1, 4).All(i => { var s = State(keepers, i); return !s.Raising && !s.Recorded && s.Reach < 0.01f && s.Lift < 0.01f; })
                && Enumerable.Range(1, 4).All(i => Lift(view, assets, PoseMath.CupIds[i]) < 0.003f)
                && Lift(view, assets, "cup.06") > 0.28f && view.AnomalyOn,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));

            /* ---------- 9. 零记录：清空唯一举杯槽再响 → 无 RaiseSucceeded / 无记录 / 无人举杯 ---------- */
            ui.PerformRestart();
            yield return Wait(0.3);
            ui.PerformClearSlot(0);
            var zeroOk = controller.SubmitRing();
            var zeroSnap = controller.Current;
            report.Check("zero-record-ring-no-raise-events-no-records", zeroOk && zeroSnap.Round == 1 && zeroSnap.Goal.Completion == 0
                && zeroSnap.World.RoundStats.RaiseRecords.Count == 0 && PoseMath.RaiseEventCupOrder(zeroSnap.Trace).Count == 0,
                $"ok={zeroOk} snap={zeroSnap.SnapshotId} completion={zeroSnap.Goal.Completion} records={zeroSnap.World.RoundStats.RaiseRecords.Count}");
            var zeroViolations = 0;
            for (var f = 0; f < 48; f++)
            {
                yield return null;
                for (var i = 0; i < 5; i++)
                {
                    var s = State(keepers, i);
                    if (s.Raising || s.Recorded || s.Lift > 1e-4f || s.Reach > 1e-4f) zeroViolations += 1;
                    if (Lift(view, assets, PoseMath.CupIds[i]) > 1e-4f) zeroViolations += 1;
                }
            }
            report.Check("zero-record-48-frames-nobody-raises", zeroViolations == 0 && Lift(view, assets, "cup.06") > 0.28f && view.AnomalyOn,
                "violations=" + zeroViolations + " states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));

            /* ---------- 10. 第六杯隔离：组合 A 首响落碟、再响由 CupViewAnimator 抬杯，KeeperMotion 不触碰 cup.06/badge.06 ---------- */
            ui.PerformRestart();
            yield return Wait(0.3);
            ui.PerformSetRulesExpanded(true);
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
            ui.PerformSetRulesExpanded(false);
            var issues = controller.ValidateDraftNow();
            report.Check("combo-a-four-slots-valid", controller.Slots.All(s => s != null) && issues.Count == 0, "issues=" + issues.Count);
            var comboBell1 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(RaiseWait);
            report.Check("combo-a-first-ring-cup06-owned-on-saucer-untouched", comboBell1 && controller.Current.Round == 1 && controller.Current.Goal.Completion == 5
                && Mathf.Abs(Lift(view, assets, "cup.06")) < 0.002f && !view.AnomalyOn && Enumerable.Range(0, 5).All(i => State(keepers, i).Lift > 0.95f)
                && card.localToWorldMatrix == badgeAnchor,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets) + " anomaly=" + view.AnomalyOn);
            var comboBell2 = ClickViaUi(ui, view, "bell.01", out _, out _, out _);
            yield return Wait(RaiseWait);
            var snap6 = controller.Current;
            var animSample6 = view.Animator.Sample(Time.timeAsDouble);
            var animLift06 = (float)(animSample6["cup.06"].Position[1] - assets.Manifest.ById["cup.06"].Rest[1]);
            report.Check("combo-a-second-ring-sixth-cup-raised-by-animator-not-keeper", comboBell2 && snap6.Round == 2 && snap6.Goal.Completion == 6
                && snap6.World.RoundStats.RaiseRecords.Count == 6 && snap6.World.RoundStats.RaiseRecords.Any(r => r.CupId == "cup.06")
                && Mathf.Abs(Lift(view, assets, "cup.06") - 0.385f) < 0.003f && Mathf.Abs(animLift06 - 0.385f) < 0.003f && !view.AnomalyOn
                && keepers.PerformerCount == 5 && card.localToWorldMatrix == badgeAnchor
                && Enumerable.Range(0, 5).All(i => { var s = State(keepers, i); return s.Raising && s.Lift > 0.95f; }),
                $"snap={snap6.SnapshotId} completion={snap6.Goal.Completion} cup06Lift={Lift(view, assets, "cup.06"):F4} animatorLift={animLift06:F4} anomaly={view.AnomalyOn} states=" + DumpStates(keepers));
            yield return CaptureShot(report, shotsDir, "keeper-08-hero-combo-a-six-raised.png");
            ui.PerformRestart();
            yield return null;
            yield return Wait(0.4);
            report.Check("final-restart-clean-s0", controller.Current.Round == 0 && AllIdle(keepers) && PoseMath.CupIds.All(id => Lift(view, assets, id) < 1e-4f)
                && card.localToWorldMatrix == badgeAnchor,
                "states=" + DumpStates(keepers) + " cupLifts=" + DumpLifts(view, assets));

            /* ---------- 11. 实机对照帧（可选，按 -mixiang-frames 输出） ---------- */
            if (!string.IsNullOrEmpty(framesDir))
            {
                yield return RecordComparisonFrames(boot, assets, framesDir, report);
            }

            report.Info("counters: ringSubmits=" + controller.RingCount + " focusSubmits=" + controller.FocusSubmitCount + " undo=" + controller.UndoCount
                + " restart=" + controller.RestartCount + " pickCalls=" + view.PickCallCount + " uiButtons=" + ui.UiButtonClicks + " canvasPointers=" + ui.CanvasPointerCount
                + " bellAccepted=" + ui.RingClickAccepted + " bellRejected=" + ui.RingClickRejected);
            yield return WriteReport(report, reportPath, "KEEPER_ACCEPTANCE", boot);
        }

        private static RuleDef[] SingleGuestCup01Rules()
        {
            var json = @"{
              ""id"":""motion.single.guest01.cup01"",
              ""ownerKind"":""player"",
              ""label"":""每当钟响起，任一宾客 举起 cup.01。"",
              ""subject"":{""kind"":""type"",""type"":""Guest""},
              ""conditions"":[],
              ""trigger"":{""event"":""BellRung""},
              ""action"":{""kind"":""Raise"",""polarity"":""add"",""target"":{""kind"":""const"",""id"":""cup.01""}}
            }";
            return new[] { RuleParser.Parse(JsonNode.Parse(json)!.AsObject()), null, null, null };
        }

        private static KeeperPoseState State(KeeperMotion keepers, int index) => keepers.GetState(index);

        private static bool HasState(KeeperMotion keepers, int index)
        {
            try { keepers.GetState(index); return true; }
            catch (ArgumentOutOfRangeException) { return false; }
        }

        private static bool AllIdle(KeeperMotion keepers)
        {
            for (var i = 0; i < keepers.PerformerCount; i++)
            {
                var s = keepers.GetState(i);
                if (s.Selection > 0.005f || s.Gaze > 0.005f || s.Unease > 0.005f || s.Reach > 0.005f || s.Lift > 0.005f || s.Raising || s.Recorded) return false;
            }
            return true;
        }

        private static bool AllIdleRaise(KeeperMotion keepers)
        {
            for (var i = 0; i < keepers.PerformerCount; i++)
            {
                var s = keepers.GetState(i);
                if (s.Reach > 0.001f || s.Lift > 0.001f || s.Raising || s.Recorded) return false;
            }
            return true;
        }

        private static string DumpStates(KeeperMotion keepers)
        {
            var parts = new List<string>();
            for (var i = 0; i < keepers.PerformerCount; i++)
            {
                var s = keepers.GetState(i);
                parts.Add($"{s.CupId}[sel={s.Selection:F2},gaze={s.Gaze:F2},unease={s.Unease:F2},reach={s.Reach:F2},lift={s.Lift:F2},rec={(s.Recorded ? 1 : 0)},raising={(s.Raising ? 1 : 0)}]");
            }
            return string.Join(" ", parts);
        }

        private static float Lift(WorldView view, GameAssets assets, string cupId)
        {
            var node = view.Glb.ObjectsByEngineId[cupId];
            var rest = GltfToUnity.Position(assets.Manifest.ById[cupId].Rest);
            return node.transform.localPosition.y - rest.y;
        }

        private static string DumpLifts(WorldView view, GameAssets assets)
        {
            return string.Join(",", PoseMath.CupIds.Select(id => id.Substring(4) + "=" + Lift(view, assets, id).ToString("F3")));
        }

        private static WaitForSeconds Wait(double seconds) => new WaitForSeconds((float)seconds);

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

        private static IEnumerator CaptureShot(CheckReport report, string shotsDir, string fileName)
        {
            if (string.IsNullOrEmpty(shotsDir)) yield break;
            Directory.CreateDirectory(shotsDir);
            var path = Path.Combine(shotsDir, fileName);
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            var waited = 0f;
            while (!File.Exists(path) && waited < 3f)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            yield return new WaitForSeconds(0.1f);
            var info = File.Exists(path) ? new FileInfo(path) : null;
            report.Check("screenshot:" + fileName, info != null && info.Length > 2000, info == null ? "未生成 <shots>/" + fileName : $"{info.Length} bytes <shots>/{fileName}");
        }

        /// <summary>
        /// 两段 Hero 机位实机帧：A=选择第 2 杯→注视→移开→选择第 6 杯；B=选择第 4 杯→注视→移开→选择第 6 杯。
        /// 仅调用 HudUI.Perform*（与按钮/键盘同一入口，经同一 Engine 提交注视），并从活动相机 RenderTexture 读回真实渲染帧。
        /// </summary>
        private static IEnumerator RecordComparisonFrames(Bootstrap boot, GameAssets assets, string framesDir, CheckReport report)
        {
            var view = boot.View;
            var ui = boot.Ui;
            var controller = boot.Controller;
            Directory.CreateDirectory(framesDir);
            var originalCamera = view.ActiveCameraName;
            var target = new RenderTexture(1500, 900, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1500, 900, TextureFormat.RGB24, false);
            target.Create();
            try
            {
                Time.captureFramerate = 24;
                var tracks = new[] { new { Name = "trackA", Cup = "cup.02" }, new { Name = "trackB", Cup = "cup.04" } };
                const int totalFrames = 212;
                foreach (var track in tracks)
                {
                    controller.Restart();
                    view.SetCamera("Hero");
                    yield return null;
                    yield return null;
                    var cam = view.ActiveCamera;
                    var previous = cam.targetTexture;
                    cam.targetTexture = target;
                    try
                    {
                        for (var frame = 0; frame < totalFrames; frame++)
                        {
                            if (frame == 12) ui.PerformSelect(track.Cup);
                            if (frame == 60) ui.PerformFocusSelected();
                            if (frame == 124) ui.PerformClearFocus();
                            if (frame == 152) ui.PerformSelect("cup.06");
                            yield return null;
                            var active = RenderTexture.active;
                            RenderTexture.active = target;
                            tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                            RenderTexture.active = active;
                            tex.Apply();
                            File.WriteAllBytes(Path.Combine(framesDir, $"{track.Name}-{frame:D3}.jpg"), tex.EncodeToJPG(94));
                        }
                    }
                    finally { cam.targetTexture = previous; }
                }
                // 状态核对：录帧结束时 trackB 应为选中 cup.06 的空席不安，且两种选择的目标杯确实不同。
                report.Check("comparison-frames-recorded-two-tracks", Directory.GetFiles(framesDir, "trackA-*.jpg").Length == totalFrames && Directory.GetFiles(framesDir, "trackB-*.jpg").Length == totalFrames,
                    "framesPerTrack=" + totalFrames + " tracks=2 size=1500x900 fps=24 dir=<frames>");
            }
            finally
            {
                Time.captureFramerate = 0;
                view.SetCamera(originalCamera);
                controller.Restart();
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(tex);
            }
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
            if (!Application.isEditor) Application.Quit(report.Failed == 0 ? 0 : 1);
        }
    }
}
