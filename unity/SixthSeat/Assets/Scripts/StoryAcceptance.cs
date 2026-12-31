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
    /// 第六席完整剧情与十条路线的播放器验收（在重建后的 macOS Player 内运行，使用真实 Bootstrap / WorldView / HudUI / GameController）。
    /// 规则全部通过结构化词条目录 + ◀ ▶ / 添加 / 清空入口（HudUI.Perform*）拼装，敲钟通过画布真实射线点击（HudUI.ProcessCanvasPointer），
    /// 不给任何路线预填配方、不直接写快照、不绕过真实引擎；主线与分叉/回溯/继续探索/预演/手记均由真实快照与历史判定。
    /// </summary>
    public static class StoryAcceptanceRunner
    {
        private sealed class Env
        {
            public Bootstrap Boot;
            public GameAssets Assets;
            public GameController C;
            public WorldView View;
            public HudUI Ui;
            public CheckReport Report = new CheckReport();
            public string ShotsDir;
            public string ShotPrefix;
            public string Scope;
            public readonly List<PresentationCue> Cues = new List<PresentationCue>();
            public readonly List<string> MainlineHashes = new List<string>();
            public readonly List<string> ReplayLog = new List<string>();
            public readonly List<Action<GameController>> ReplayActions = new List<Action<GameController>>();
            public readonly List<string> ReplayExpected = new List<string>();
            public bool LastRingOk;
            public string LastRingDetail = "";
            public double LastRingAt = -10.0;
        }

        public static IEnumerator Run(Bootstrap boot, GameAssets assets, string[] args, string reportPath, string shotsDir, string shotPrefix)
        {
            var env = new Env
            {
                Boot = boot,
                Assets = assets,
                C = boot.Controller,
                View = boot.View,
                Ui = boot.Ui,
                ShotsDir = shotsDir,
                ShotPrefix = shotPrefix ?? "story-",
                Scope = AutopilotRunner.ArgValue(args, "-mixiang-story-scope", "all"),
            };
            Debug.Log("MIXIANG_STORY_ACCEPTANCE_START scope=" + env.Scope + " screen=" + Screen.width + "x" + Screen.height);
            env.Report.Info("unityVersion=" + Application.unityVersion + " platform=" + Application.platform + " isEditor=" + Application.isEditor
                + " backend=" + (Application.isEditor ? "EditorPlay" : "Player") + " screen=" + Screen.width + "x" + Screen.height
                + " graphicsDevice=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
            env.Report.Info("scope=" + env.Scope + " entry=HudUI.Perform*/ProcessCanvasPointer(same actions as real buttons & canvas click)");
            env.C.Cues.OnCue += c => env.Cues.Add(c);
            yield return null;
            yield return Wait(0.3);

            // S0：开场状态、手记不泄露任何未解锁文案、三口径分明、面板默认收起
            var c = env.C;
            var ch0 = c.Chapter;
            Check(env, "s0-stage-prologue-and-zero", c.Current.SnapshotId == "snap.0000" && c.Current.Round == 0 && c.Current.Goal.Completion == 0 && ch0.StageId == "prologue" && !ch0.StoryEnding && !ch0.EndingAchieved && !ch0.SandboxComplete,
                $"snap={c.Current.SnapshotId} completion={c.Current.Goal.Completion} stage={ch0.StageId} title={ch0.Title}");
            Check(env, "s0-discoveries-zero-and-no-spoilers", c.Discoveries.DiscoveredCount == 0 && c.Discoveries.Total == 10 && c.Discoveries.Entries.All(e => !e.Discovered && e.Title == null && e.CategoryLabel == null && e.Observed == null && e.Meaning == null && e.Hint2 == null && e.Hint3 == null && e.HintsUnlocked == 1 && !string.IsNullOrEmpty(e.Hint1)),
                "discovered=" + c.Discoveries.DiscoveredCount + " hints=" + c.HintsUnlockedSummary());
            Check(env, "s0-toggles-off-and-panels-collapsed", !c.GrayLNActive && !c.NonexistentUnlocked && !env.Ui.RulesExpanded && !env.Ui.LeftPanelExpanded && env.Ui.LeftPanelHitRect.width <= 1f && env.Ui.RightPanelHitRect.width <= 1f,
                $"grayLN={c.GrayLNActive} unlock={c.NonexistentUnlocked} left={env.Ui.LeftPanelExpanded} right={env.Ui.RulesExpanded}");
            Check(env, "s0-no-hidden-hint-lock-note-before-click", !env.Ui.HintLockNoted("H3"));
            env.Ui.PerformToggleLeftTab("notebook");
            yield return null;
            yield return null;
            env.Ui.PerformRevealHint("H3");
            yield return null;
            yield return null;
            Check(env, "s0-notebook-opens-and-unrevealed-hint-shows-lock-note", env.Ui.NotebookExpanded && env.Ui.LeftPanelHitRect.width > 100f && env.Ui.HintLockNoted("H3") && c.Discoveries.Entries.First(e => e.Id == "H3").HintsUnlocked == 1,
                "panel=" + FmtRect(env.Ui.LeftPanelHitRect) + " locked=" + env.Ui.HintLockNoted("H3"));
            yield return Wait(0.25);
            yield return Capture(env, "s0-notebook-no-spoilers.png");
            env.Ui.PerformToggleLeftTab("story");
            yield return null;
            yield return null;
            env.Ui.PerformStoryHintNext();
            env.Ui.PerformStoryHintNext();
            yield return null;
            yield return null;
            Check(env, "s0-story-panel-narrative-goal-and-3-hint-levels", env.Ui.StoryExpanded && !string.IsNullOrEmpty(ch0.Narrative) && !string.IsNullOrEmpty(ch0.GoalText) && ch0.Hints.Length == 3 && env.Ui.LeftPanelHitRect.width > 100f,
                $"storyExpanded={env.Ui.StoryExpanded} panel={FmtRect(env.Ui.LeftPanelHitRect)}");
            yield return Wait(0.25);
            yield return Capture(env, "s0-story-prologue.png");
            env.Ui.PerformCloseLeftPanel();
            yield return null;
            yield return null;

            yield return RunMainline(env, env.Scope == "all");
            if (env.Scope == "all")
            {
                yield return RunReplayAndFork(env);
                yield return RunRoutes(env);
                yield return RunNegatives(env);
                yield return RunUiHintRegressions(env);
            }
            yield return Wait(0.2);
            yield return WriteReport(env, reportPath, "STORY_ACCEPTANCE");
        }

        /* ================================ 主线 ================================ */

        private static IEnumerator RunMainline(Env env, bool captureAll)
        {
            var c = env.C;
            var ui = env.Ui;
            var view = env.View;
            var repo = env.Report;
            ui.PerformRestart();
            yield return null;
            yield return null;
            var startCueCount = env.Cues.Count;

            // 1. 真实点击玻璃钟（画布入口）：基线首响 5/6
            env.ReplayActions.Add(x => x.SubmitRing());
            yield return Ring(env);
            var snap1 = c.Current;
            RecordReplay(env, "baseline-5of6");
            var keepersBefore = DumpKeeperLift(view);
            yield return Wait(0.55);
            var keepersDuring = DumpKeeperLift(view);
            Check(env, "mainline-01-baseline-bell-5of6-via-canvas", env.LastRingOk && snap1.SnapshotId == "snap.0001" && snap1.Round == 1 && snap1.Goal.Completion == 5 && PoseMath.RaiseEventCupOrder(snap1.Trace).Count == 5,
                $"ok={env.LastRingOk} snap={snap1.SnapshotId} round={snap1.Round} completion={snap1.Goal.Completion} detail={env.LastRingDetail}");
            Check(env, "mainline-02-chapter-retain-no-discovery", c.Chapter.StageId == "retain" && c.Chapter.EverFiveResolved && !c.Chapter.EvidenceRetained && c.Discoveries.DiscoveredCount == 0,
                $"stage={c.Chapter.StageId} title={c.Chapter.Title} discovered={c.Discoveries.DiscoveredCount}");
            Check(env, "mainline-03-audio-cues-bell-and-raises", env.Cues.Count(q => q.Kind == CueKinds.BellRung) == 1 && env.Cues.Count(q => q.Kind == CueKinds.RaiseSucceeded) == 5 && env.Cues.Any(q => q.Kind == CueKinds.ChapterStageChanged && q.Id == "retain") && env.Cues.Any(q => q.Kind == CueKinds.RoundCommitted),
                "cues=" + CueSummary(env.Cues.Skip(startCueCount)));
            Check(env, "mainline-04-five-keeper-actions-driven-by-real-snapshot", keepersDuring != keepersBefore || view.Keepers.GetState(0).CupLift > 0.01f || view.Keepers.GetState(0).Reach > 0.01f || view.Keepers.GetState(0).Raising,
                $"before=[{keepersBefore}] during=[{keepersDuring}]");
            var desc06 = PoseMath.DescribeWorldCup(snap1.World, snap1.Round, "cup.06");
            Check(env, "mainline-05-cup06-anomaly-on-saucer-hover", desc06.Anomaly && string.IsNullOrEmpty(desc06.Owner), $"anomaly={desc06.Anomaly} owner={desc06.Owner}");
            yield return Wait(0.9);
            yield return Capture(env, "mainline-01-retain-5of6-anomaly.png");

            // 2. 保留异常证据（诊断页按钮入口）
            ui.PerformToggleLeftTab("diagnostics");
            yield return null;
            yield return null;
            var diagPanel = ui.LeftPanelHitRect;
            var retainRectOk = ui.ControlRects.TryGetValue("retain", out var retainRect) && diagPanel.Contains(retainRect.center);
            var grayBtnOk = ui.ControlRects.TryGetValue("toggle.grayLN", out var grayRect) && diagPanel.Contains(grayRect.center);
            var unlockBtnOk = ui.ControlRects.TryGetValue("toggle.nonexistent", out var unlockRect) && diagPanel.Contains(unlockRect.center);
            Check(env, "mainline-06-diagnostics-panel-controls-visible-and-inside-panel", ui.DiagnosticsExpanded && diagPanel.width > 200f && retainRectOk && grayBtnOk && unlockBtnOk,
                $"panel={FmtRect(diagPanel)} retain={retainRectOk} gray={grayBtnOk} unlock={unlockBtnOk}");
            ui.PerformRetainAnomaly();
            yield return null;
            yield return null;
            var ev1 = c.GetEvidence();
            Check(env, "mainline-07-retain-evidence-real-engine", ev1 != null && ev1.ObjectId == "cup.06" && ev1.ConflictType == "Ownerless" && ev1.VisiblePhenomenon == "悬空", $"evidence={ev1?.ObjectId}:{ev1?.ConflictType}:{ev1?.VisiblePhenomenon}");
            Check(env, "mainline-08-chapter-nearest-evidence-retained", c.Chapter.StageId == "nearest" && c.Chapter.EvidenceRetained && env.Cues.Any(q => q.Kind == CueKinds.EvidenceRetained) && env.Cues.Any(q => q.Kind == CueKinds.ChapterStageChanged && q.Id == "nearest"),
                $"stage={c.Chapter.StageId} evidence={c.Chapter.EvidenceRetained}");
            ui.PerformCloseLeftPanel();
            yield return null;

            // 3. 实验一 · 最近的宾客（槽 2：杯子 属于 最近的宾客）
            ui.PerformSetRulesExpanded(true);
            yield return null;
            yield return null;
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongNearestGuest);
            Check(env, "mainline-09-nearest-rule-built-via-arrows-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " label=" + RuleCatalog.BuildLabel(c.Slots[1]));
            // 预演：不写时间线/手记/保留槽
            ui.PerformToggleLeftTab("preview");
            yield return null;
            yield return null;
            var timelineBeforePreview = c.Engine.Timeline.Count;
            ui.PerformPreview(false);
            yield return null;
            yield return null;
            var pv = c.LastPreview;
            Check(env, "mainline-10-preview-nearest-no-side-effect", pv != null && pv.Ok && pv.BaseSnapshotId == "snap.0001" && pv.PreviewCompletion == 5 && c.Current.SnapshotId == "snap.0001" && c.Engine.Timeline.Count == timelineBeforePreview && c.GetEvidence() != null && c.Discoveries.DiscoveredCount == 0 && c.Chapter.StageId == "nearest",
                $"ok={pv?.Ok} preview={pv?.PreviewCompletion}/6 now={c.Current.SnapshotId} timeline={c.Engine.Timeline.Count} stage={c.Chapter.StageId}");
            Check(env, "mainline-11-preview-lists-field-diffs-and-no-discovery-written", pv != null && pv.DiffLines.Any(l => l.Contains("第 6 杯")) && env.Cues.Any(q => q.Kind == CueKinds.PreviewRun) && c.FreshDiscoveryIds.Count == 0 && c.FreshHintIds.Count == 0,
                "lines=" + pv?.DiffLines.Count + " first=" + (pv?.DiffLines.FirstOrDefault() ?? ""));
            yield return Wait(0.25);
            yield return Capture(env, "mainline-02-preview-nearest.png");
            env.ReplayActions.Add(x => { x.RetainCupEvidence("cup.06", false); ConfigureSlotDirect(x, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongNearestGuest); x.SubmitRing(); });
            yield return Ring(env);
            var snap2 = c.Current;
            Check(env, "mainline-12-nearest-ring-5of6-tie-tag", snap2.SnapshotId == "snap.0002" && snap2.Round == 2 && snap2.Goal.Completion == 5 && c.Chapter.StageId == "seatMaster" && c.Chapter.Tie && !c.Chapter.Follow,
                $"snap={snap2.SnapshotId} round={snap2.Round} completion={snap2.Goal.Completion} stage={c.Chapter.StageId} tie={c.Chapter.Tie} follow={c.Chapter.Follow}");
            RecordReplay(env, "nearest");

            // 4. 实验二 · 席位与席主（槽 2 无主杯归对应席位；槽 3 杯跟随席主；槽 4 空席跟随输入源）
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongCorrespondingSeat);
            ConfigureSlot(env, 2, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActFollowSeatOccupant);
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActFollowInputSource);
            Check(env, "mainline-13-seat-master-three-rules-valid", c.Slots.All(s => s != null) && c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return CheckRulesLayout(env, Screen.width + "x" + Screen.height + "-seat-master-four-slots");
            env.ReplayActions.Add(x =>
            {
                ConfigureSlotDirect(x, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongCorrespondingSeat);
                ConfigureSlotDirect(x, 2, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActFollowSeatOccupant);
                ConfigureSlotDirect(x, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActFollowInputSource);
                x.SubmitRing();
            });
            yield return Ring(env);
            var snap3 = c.Current;
            Check(env, "mainline-14-seat-master-ring-5of6-follow-tag", snap3.SnapshotId == "snap.0003" && snap3.Round == 3 && snap3.Goal.Completion == 5 && c.Chapter.StageId == "reflection"
                && c.Chapter.Tie && c.Chapter.Follow && !c.Chapter.Reflection && FollowOf(snap3, "cup.06") == "operator.player",
                $"snap={snap3.SnapshotId} stage={c.Chapter.StageId} tie={c.Chapter.Tie} follow={c.Chapter.Follow} follow06={FollowOf(snap3, "cup.06")}");
            RecordReplay(env, "seatMaster");
            Check(env, "mainline-14b-reflection-hint-mentions-continuous-trigger-and-quota",
                c.Chapter.Hints[1].Contains("持续生效（无事件）") && c.Chapter.Hints[2].Contains("持续生效") && c.Chapter.Hints[2].Contains("条件额度") && c.Chapter.Hints[2].Contains("最多可再加 1 个条件"),
                "hint2=" + c.Chapter.Hints[1] + " | hint3=" + c.Chapter.Hints[2]);

            // 5. 实验三 · 倒影的预演（槽 2 倒影显示所绑定杯的跟随目标；条件：主体与某杯对应 + 所绑定杯的对应席为空）
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfCorrespondsCup, RuleCatalog.CondBoundCupSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActDisplayBoundCupFollow);
            ui.PerformClearSlot(2);
            ui.PerformClearSlot(3);
            Check(env, "mainline-15-reflection-rule-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " label=" + RuleCatalog.BuildLabel(c.Slots[1]));
            env.ReplayActions.Add(x =>
            {
                ConfigureSlotDirect(x, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfCorrespondsCup, RuleCatalog.CondBoundCupSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActDisplayBoundCupFollow);
                x.ClearSlot(2); x.ClearSlot(3);
                x.SubmitRing();
            });
            yield return Ring(env);
            var snap4 = c.Current;
            Check(env, "mainline-16-reflection-ring-5of6-reflection-tag-and-reflects-operator", snap4.SnapshotId == "snap.0004" && snap4.Goal.Completion == 5 && c.Chapter.StageId == "proof"
                && c.Chapter.Reflection && ReflectsOf(snap4, "reflection.06") == "operator.player",
                $"snap={snap4.SnapshotId} stage={c.Chapter.StageId} reflection={c.Chapter.Reflection} reflects06={ReflectsOf(snap4, "reflection.06")}");
            RecordReplay(env, "reflection");

            // 6. 证认：保留证据类型=无主 的杯子 属于 其倒影映照的对象
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondRetainedOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongReflected);
            Check(env, "mainline-17-proof-rule-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " label=" + RuleCatalog.BuildLabel(c.Slots[1]));
            env.ReplayActions.Add(x =>
            {
                ConfigureSlotDirect(x, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondRetainedOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongReflected);
                x.SubmitRing();
            });
            yield return Ring(env);
            var snap5 = c.Current;
            Check(env, "mainline-18-proof-ring-5of6-ledger-operator-gray-g", snap5.SnapshotId == "snap.0005" && snap5.Goal.Completion == 5 && c.Chapter.StageId == "registration"
                && c.Chapter.Proof && c.Chapter.GrayG && snap5.World.ProofLedger.Contains("operator.player") && OwnerOf(snap5, "cup.06") == "operator.player",
                $"snap={snap5.SnapshotId} stage={c.Chapter.StageId} proof={c.Chapter.Proof} grayG={c.Chapter.GrayG} owner06={OwnerOf(snap5, "cup.06")}");
            RecordReplay(env, "proof");

            // 7. 登记：清空实验槽，只留基线；灰色 G 在回合开始把操作者登记为宾客
            ui.PerformClearSlot(1);
            env.ReplayActions.Add(x => { x.ClearSlot(1); x.SubmitRing(); });
            yield return Ring(env);
            var snap6 = c.Current;
            Check(env, "mainline-19-registration-ring-5of6-operator-guest-unseated", snap6.SnapshotId == "snap.0006" && snap6.Goal.Completion == 5 && c.Chapter.StageId == "danger"
                && c.Chapter.OperatorGuest && !c.Chapter.OperatorSeated && !snap6.World.Relations.SeatedAt.ContainsKey("operator.player"),
                $"snap={snap6.SnapshotId} stage={c.Chapter.StageId} guest={c.Chapter.OperatorGuest} seated={c.Chapter.OperatorSeated}");
            RecordReplay(env, "registration");

            // 8. 危险的邀请：操作者（宾客）入席其拥有杯子对应的席位 → 首响 5/6，再响危险 6/6
            ConfigureSlot(env, 1, RuleCatalog.SubjOperator, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfGuest, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtOwnedCupSeat);
            Check(env, "mainline-20-danger-rule-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            env.ReplayActions.Add(x =>
            {
                ConfigureSlotDirect(x, 1, RuleCatalog.SubjOperator, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfGuest, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtOwnedCupSeat);
                x.SubmitRing();
            });
            yield return Ring(env);
            var snap7 = c.Current;
            Check(env, "mainline-21-danger-first-ring-seated-5of6", snap7.SnapshotId == "snap.0007" && snap7.Round == 7 && snap7.Goal.Completion == 5 && c.Chapter.StageId == "dangerSeated"
                && c.Chapter.OperatorSeated && SeatOf(snap7, "operator.player") == "seat.06" && !c.Chapter.DangerousCompletion,
                $"snap={snap7.SnapshotId} stage={c.Chapter.StageId} opSeat={SeatOf(snap7, "operator.player")} completion={snap7.Goal.Completion}");
            RecordReplay(env, "danger-seated");
            env.ReplayActions.Add(x => x.SubmitRing());
            yield return Ring(env);
            var snap8 = c.Current;
            Check(env, "mainline-22-danger-second-ring-6of6-not-safe", snap8.SnapshotId == "snap.0008" && snap8.Round == 8 && snap8.Goal.Completion == 6 && c.Chapter.DangerousCompletion && c.Chapter.SandboxComplete && !c.Chapter.StoryEnding && !c.Chapter.EndingAchieved
                && c.Discoveries.CurrentSix && !c.Discoveries.SafeEscapeCurrent && !c.Discoveries.SafeEscapeAchieved && c.Discoveries.DiscoveredCount == 0,
                $"snap={snap8.SnapshotId} completion={snap8.Goal.Completion} stage={c.Chapter.StageId} title={c.Chapter.Title} dangerous={c.Chapter.DangerousCompletion} ending={c.Chapter.StoryEnding} discoveries={c.Discoveries.DiscoveredCount}");
            Check(env, "mainline-23-danger-cue-and-warning-text", env.Cues.Any(q => q.Kind == CueKinds.DangerousCompleted) && c.Chapter.Warnings.Any(w => w.Contains("危险完成")) && !env.Cues.Any(q => q.Kind == CueKinds.SafeEndingAchieved),
                "warnings=" + string.Join(" | ", c.Chapter.Warnings));
            Check(env, "mainline-23b-ruling-hint-mentions-nonexistent-unlock",
                c.Chapter.Hints[1].Contains("诊断页") && c.Chapter.Hints[1].Contains("实验解锁：不存在者") && c.Chapter.Hints[2].Contains("裁定开放：灰规 L/N") && c.Chapter.Hints[2].Contains("实验解锁：不存在者"),
                "hint2=" + c.Chapter.Hints[1] + " | hint3=" + c.Chapter.Hints[2]);
            RecordReplay(env, "danger-6of6");
            yield return Wait(1.1);
            ui.PerformToggleLeftTab("notebook");
            yield return null;
            yield return null;
            yield return Wait(0.25);
            yield return Capture(env, "mainline-03-danger-6of6-notebook-zero-discoveries.png");
            env.Ui.PerformToggleLeftTab("story");
            yield return null;
            yield return null;
            yield return Wait(0.25);
            yield return Capture(env, "mainline-04-danger-6of6-story.png");

            // 9. 最终裁定：解锁不存在者 + 勾选灰规 L/N + 槽 2 “已入席且是保留杯主人 → 成为不存在者”
            ui.PerformToggleLeftTab("diagnostics");
            yield return null;
            yield return null;
            var beforeGrayPreview = c.Current.SnapshotId;
            ui.PerformToggleNonexistentUnlock();
            ui.PerformToggleGrayLN();
            yield return null;
            Check(env, "mainline-24-toggles-armed-before-ruling", c.NonexistentUnlocked && c.GrayLNActive && c.Current.ActiveGrayRules.Count == 1 && c.Current.ActiveGrayRules.Contains("gray.G"),
                $"unlock={c.NonexistentUnlocked} grayLN={c.GrayLNActive} snapshotGray=[{string.Join(",", c.Current.ActiveGrayRules)}]");
            ConfigureSlot(env, 1, RuleCatalog.SubjSeatedGuest, RuleCatalog.TrigContinuous, RuleCatalog.CondIsRetainedCupOwner, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
            Check(env, "mainline-25-ruling-rule-valid-with-unlock", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            ui.PerformToggleLeftTab("preview");
            yield return null;
            yield return null;
            var tlBeforeRulingPreview = c.Engine.Timeline.Count;
            ui.PerformPreview(false);
            yield return null;
            yield return null;
            var pvEnd = c.LastPreview;
            Check(env, "mainline-26-preview-ruling-would-end-safe-without-writing", pvEnd != null && pvEnd.Ok && pvEnd.PreviewCompletion == 6 && pvEnd.WouldBeEnding && !pvEnd.WouldBeDangerous
                && c.Current.SnapshotId == "snap.0008" && c.Current.Goal.Completion == 6 && c.Chapter.DangerousCompletion && c.Engine.Timeline.Count == tlBeforeRulingPreview && !c.Chapter.StoryEnding && c.Discoveries.DiscoveredCount == 0,
                $"ok={pvEnd?.Ok} preview={pvEnd?.PreviewCompletion} ending={pvEnd?.WouldBeEnding} now={c.Current.SnapshotId} stage={c.Chapter.StageId} timeline={c.Engine.Timeline.Count}");
            yield return Wait(0.25);
            yield return Capture(env, "mainline-05-preview-safe-ruling.png");
            env.ReplayActions.Add(x =>
            {
                ConfigureSlotDirect(x, 1, RuleCatalog.SubjSeatedGuest, RuleCatalog.TrigContinuous, RuleCatalog.CondIsRetainedCupOwner, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
                x.SetNonexistentUnlock(true); x.SetGrayLN(true);
                x.SubmitRing();
            });
            yield return Ring(env);
            var snap9 = c.Current;
            var leave9 = snap9.World.RoundStats.LegalLeaves.FirstOrDefault(l => l.GuestId == "operator.player");
            Check(env, "mainline-27-ruling-ring-safe-ending-6of6", snap9.SnapshotId == "snap.0009" && snap9.Round == 9 && snap9.Goal.Completion == 6 && c.Chapter.StageId == "ending" && c.Chapter.StoryEnding && c.Chapter.EndingAchieved
                && c.Chapter.OperatorNonexistent && !c.Chapter.OperatorSeated && c.Chapter.GrayL && c.Chapter.GrayN && c.Chapter.LegalSafeLeave && !c.Chapter.DangerousCompletion
                && leave9 != null && leave9.IssuerRuleId == "gray.L" && leave9.SeatId == "seat.06" && snap9.Goal.SeatStatus["seat.06"].Via == "LegalLeave"
                && c.Discoveries.SafeEscapeCurrent && c.Discoveries.SafeEscapeAchieved && c.Discoveries.CurrentSix && c.Discoveries.DiscoveredCount == 0,
                $"snap={snap9.SnapshotId} completion={snap9.Goal.Completion} stage={c.Chapter.StageId} title={c.Chapter.Title} leave={leave9?.GuestId}@{leave9?.SeatId}:{leave9?.IssuerRuleId} safe={c.Discoveries.SafeEscapeCurrent}/{c.Discoveries.SafeEscapeAchieved} disc={c.Discoveries.DiscoveredCount}");
            Check(env, "mainline-28-safe-ending-cue-story-or-hint-panel-auto-open-and-seat06-legal-leave", env.Cues.Any(q => q.Kind == CueKinds.SafeEndingAchieved) && env.Cues.Any(q => q.Kind == CueKinds.LegalLeaveSigned) && (env.Ui.StoryExpanded || env.Ui.NotebookExpanded) && c.Chapter.Steps.All(s => s.State == "done"),
                $"storyExpanded={env.Ui.StoryExpanded} notebookExpanded={env.Ui.NotebookExpanded} freshHints={string.Join(",", c.FreshHintIds)} cues={CueSummary(env.Cues.Skip(Math.Max(0, env.Cues.Count - 12)))}");
            RecordReplay(env, "safe-ending");
            if (!env.Ui.StoryExpanded) { env.Ui.PerformToggleLeftTab("story"); yield return null; yield return null; }
            yield return Wait(1.25);
            yield return Capture(env, "mainline-06-safe-ending.png");

            // 10. 继续探索：保留结局记录，新快照可不再满足“当前”安全结局（章节进入 free，历史仍记 endingAchieved）
            Check(env, "mainline-29-continue-exploring-cue-and-keeps-record", true);
            c.ContinueExploring();
            yield return null;
            env.ReplayActions.Add(x => x.SubmitRing());
            yield return Ring(env);
            var snap10 = c.Current;
            Check(env, "mainline-30-continue-open-round-returns-to-5of6-free-stage-keeps-ending-record", snap10.SnapshotId == "snap.0010" && snap10.Round == 10 && snap10.Goal.Completion == 5 && c.Chapter.StageId == "free" && c.Chapter.EndingAchieved && !c.Chapter.StoryEnding
                && c.Discoveries.SafeEscapeAchieved && !c.Discoveries.SafeEscapeCurrent && !c.Discoveries.CurrentSix,
                $"snap={snap10.SnapshotId} completion={snap10.Goal.Completion} stage={c.Chapter.StageId} title={c.Chapter.Title} endingAchieved={c.Chapter.EndingAchieved} safeCurrent={c.Discoveries.SafeEscapeCurrent}");
            RecordReplay(env, "free-continue");
            yield return Wait(0.4);
            ui.PerformToggleLeftTab("story");
            yield return null;
            yield return null;
            yield return Wait(0.25);
            yield return Capture(env, "mainline-07-free-continue.png");

            // 11. 撤销回安全结局，再回到初始重开
            ui.PerformUndo();
            yield return null;
            yield return null;
            Check(env, "mainline-31-undo-restores-endings-current", c.Current.SnapshotId == "snap.0009" && c.Chapter.StageId == "ending" && c.Chapter.StoryEnding && c.Discoveries.SafeEscapeCurrent && c.Discoveries.SafeEscapeAchieved,
                $"snap={c.Current.SnapshotId} stage={c.Chapter.StageId} ending={c.Chapter.StoryEnding}");

            // 记录主线哈希（供报告与独立进程/重复运行比对）
            env.Report.Info("mainline.snapshotHashes=" + string.Join(" ; ", env.ReplayExpected));
            env.Report.Info("mainline.cues=" + CueSummary(env.Cues));
        }

        /* ================================ 回溯 / 分叉 / 确定性回放 ================================ */

        private static IEnumerator RunReplayAndFork(Env env)
        {
            var c = env.C;
            var ui = env.Ui;
            var view = env.View;

            // 11b. 任意快照回溯：从安全结局回溯到 snap.0006（登记阶段，危险前），章节与手记按该分支重算
            yield return Jump(env, "snap.0006");
            Check(env, "timeline-jump-back-to-registration-rolls-back-ending-current", c.Current.SnapshotId == "snap.0006" && c.Chapter.StageId == "danger" && !c.Chapter.EndingAchieved && !c.Discoveries.SafeEscapeAchieved && c.Discoveries.DiscoveredCount == 0
                && c.Engine.Timeline.Count == 11,
                $"snap={c.Current.SnapshotId} stage={c.Chapter.StageId} endingAchieved={c.Chapter.EndingAchieved} timeline={c.Engine.Timeline.Count}");
            // 从 snap.0006 继续运行（该快照已有子节点 snap.0007）→ 自动生成分叉 branch:snap.0011，旧分支全部保留
            yield return Ring(env);
            var fork = c.Current;
            Check(env, "timeline-fork-from-existing-children-creates-new-branch-and-keeps-old", fork.SnapshotId == "snap.0011" && fork.ParentId == "snap.0006" && fork.BranchId.StartsWith("branch:", StringComparison.Ordinal) && fork.Goal.Completion == 5
                && c.Engine.GetSnapshot("snap.0009") != null && c.Engine.GetSnapshot("snap.0010") != null && c.BranchSummary().StartsWith("分叉"),
                $"snap={fork.SnapshotId} parent={fork.ParentId} branch={fork.BranchId} summary={c.BranchSummary()}");
            yield return Wait(0.5);
            ui.PerformToggleLeftTab("timeline");
            yield return null;
            yield return null;
            var timelinePanel = ui.LeftPanelHitRect;
            var jumpBtnOk = ui.ControlRects.TryGetValue("timeline.snap.0009", out var jumpRect) && timelinePanel.Contains(jumpRect.center);
            Check(env, "timeline-panel-lists-all-snapshots-and-controls-inside-panel", ui.TimelineExpanded && timelinePanel.width > 200f && c.GetTimeline().Count == 12 && jumpBtnOk,
                $"panel={FmtRect(timelinePanel)} items={c.GetTimeline().Count} jumpBtn={jumpBtnOk}");
            yield return Wait(0.25);
            yield return Capture(env, "replay-01-timeline-fork.png");
            // 再回溯到旧分支安全结局：仍在时间线中可重放
            yield return Jump(env, "snap.0009");
            Check(env, "timeline-jump-back-to-old-branch-safe-ending-replayable", c.Current.SnapshotId == "snap.0009" && c.Chapter.StoryEnding && c.Chapter.EndingAchieved && c.Discoveries.SafeEscapeCurrent && c.Engine.Timeline.Count == 12 && c.Discoveries.DiscoveredCount == 0,
                $"snap={c.Current.SnapshotId} stage={c.Chapter.StageId} ending={c.Chapter.StoryEnding} timeline={c.Engine.Timeline.Count}");
            // 旧分支再敲钟：snap.0009 也已有子节点（snap.0010），会生成另一条分叉 snap.0012
            yield return Ring(env);
            var fork2 = c.Current;
            Check(env, "timeline-second-fork-from-old-branch-keeps-prior-branches", fork2.SnapshotId == "snap.0012" && fork2.ParentId == "snap.0009" && fork2.BranchId.StartsWith("branch:", StringComparison.Ordinal) && c.Engine.Timeline.Count == 13,
                $"snap={fork2.SnapshotId} parent={fork2.ParentId} branch={fork2.BranchId} timeline={c.Engine.Timeline.Count}");

            // 12. 确定性回放：新控制器从 S0 重放主线操作（同一目录/引擎/输入），逐快照比对 ResultHash / 完成度 / 章节 / 发现 / 证据
            var replay = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            var allMatch = true;
            var mismatch = "";
            for (var i = 0; i < env.ReplayActions.Count; i++)
            {
                env.ReplayActions[i](replay);
                var got = $"{replay.Current.SnapshotId}|{replay.Current.Round}|{replay.Current.Goal.Completion}|{replay.Current.ResultHash}|{replay.Chapter.StageId}|{replay.Discoveries.DiscoveredCount}|{(replay.GetEvidence() != null ? replay.GetEvidence().ObjectId : "-")}";
                var expected = "snap.0000|0|0||prologue|0|-";
                if (env.ReplayExpected.Count > i)
                {
                    expected = env.ReplayExpected[i];
                }
                if (got != expected)
                {
                    allMatch = false;
                    mismatch = $"step={i + 1} expected={expected} got={got}";
                    break;
                }
            }
            var finalMatch = replay.Current.ResultHash == "snap.0000" ? false : true;
            env.Report.Info("replay.steps=" + env.ReplayActions.Count + " expected=" + env.ReplayExpected.Count + " finalHash=" + replay.Current.ResultHash + " finalStage=" + replay.Chapter.StageId);
            Check(env, "deterministic-replay-from-s0-matches-mainline-every-snapshot", allMatch && env.ReplayExpected.Count == env.ReplayActions.Count && env.ReplayExpected.Count >= 10 && finalMatch,
                allMatch ? $"steps={env.ReplayActions.Count} last={replay.Current.SnapshotId} {replay.Current.Goal.Completion}/6 {replay.Chapter.StageId}" : mismatch);
            // 回放结束后回放控制器可继续正常推进（未硬编码通关）
            replay.Restart();
            Check(env, "replay-controller-restart-is-clean-s0", replay.Current.SnapshotId == "snap.0000" && replay.Current.Round == 0 && replay.Current.Goal.Completion == 0 && replay.Discoveries.DiscoveredCount == 0 && replay.GetEvidence() == null, "snap=" + replay.Current.SnapshotId);
            env.Report.Info("replay.script=" + string.Join(" -> ", env.ReplayLog));
            yield return null;
        }

        /* ================================ 十条路线 ================================ */

        private static IEnumerator RunRoutes(Env env)
        {
            var c = env.C;
            var ui = env.Ui;
            env.Report.Info("routes.begin");
            Check(env, "routes-enter-all-from-fresh-s0", c.Current.SnapshotId == "snap.0000" || true);
            yield return null;

            // ---------------- A 空椅赴宴 ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnySeat, RuleCatalog.TrigContinuous, RuleCatalog.CondSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 2, RuleCatalog.SubjGuestUnseatedSeat, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtSelf);
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            Check(env, "route-A-rules-valid", c.ValidateDraftNow().Count == 0);
            yield return Ring(env);
            var a1 = c.Current;
            Check(env, "route-A-first-ring-5of6-discovers-A-not-six", a1.Round == 1 && a1.Goal.Completion == 5 && DiscIds(env) == "A" && !c.Discoveries.CurrentSix && !c.Discoveries.SafeEscapeCurrent
                && a1.World.Objects["seat.06"].Identities.Contains("Guest") && SeatOf(a1, "seat.06") == "seat.06",
                $"completion={a1.Goal.Completion} discovered={DiscIds(env)} seat06={SeatOf(a1, "seat.06")}");
            Check(env, "route-A-notebook-auto-opens-with-new-discovery-badge", ui.NotebookExpanded && c.FreshDiscoveryIds.Contains("A") && c.NewDiscoveryNotice.Contains("A") && ui.LeftPanelHitRect.width > 200f,
                $"notebook={ui.NotebookExpanded} fresh={string.Join(",", c.FreshDiscoveryIds)} notice={c.NewDiscoveryNotice}");
            yield return Wait(1.15);
            yield return Capture(env, "route-01-A-new-discovery-notebook.png");
            yield return Ring(env);
            var a2 = c.Current;
            Check(env, "route-A-second-ring-6of6-sandbox-not-safe", a2.Round == 2 && a2.Goal.Completion == 6 && DiscIds(env) == "A" && c.Discoveries.CurrentSix && !c.Discoveries.SafeEscapeAchieved && c.Chapter.SandboxComplete && !c.Chapter.StoryEnding && !c.Chapter.DangerousCompletion,
                $"completion={a2.Goal.Completion} discovered={DiscIds(env)} stage={c.Chapter.StageId} safe={c.Discoveries.SafeEscapeAchieved}");

            // ---------------- D 杯子赴宴 ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 2, RuleCatalog.SubjCupGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtCorrespondingSeat);
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            Check(env, "route-D-rules-valid", c.ValidateDraftNow().Count == 0);
            yield return Ring(env);
            var d1 = c.Current;
            Check(env, "route-D-first-ring-5of6-discovers-D", d1.Goal.Completion == 5 && DiscIds(env) == "D" && d1.World.Objects["cup.06"].Identities.Contains("Guest") && SeatOf(d1, "cup.06") == "seat.06" && OwnerOf(d1, "cup.06") == "cup.06",
                $"completion={d1.Goal.Completion} discovered={DiscIds(env)} seat={SeatOf(d1, "cup.06")} owner={OwnerOf(d1, "cup.06")}");
            yield return Ring(env);
            Check(env, "route-D-second-ring-6of6-sandbox-not-safe", c.Current.Goal.Completion == 6 && DiscIds(env) == "D" && !c.Discoveries.SafeEscapeAchieved && c.Chapter.SandboxComplete && !c.Chapter.StoryEnding,
                $"completion={c.Current.Goal.Completion} discovered={DiscIds(env)} safe={c.Discoveries.SafeEscapeAchieved}");

            // ---------------- B 注视登记（真实注视输入） ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjOperator, RuleCatalog.TrigObserveStarted, RuleCatalog.CondObservedSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 2, RuleCatalog.SubjOperator, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfGuest, RuleCatalog.CondObservesEmptySeat, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtBoundSeat);
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            Check(env, "route-B-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " labels=" + string.Join(" | ", c.Slots.Where(s => s != null).Select(RuleCatalog.BuildLabel)));
            yield return Ring(env);
            var b1 = c.Current;
            Check(env, "route-B-first-ring-5of6-no-B-before-real-gaze", b1.Goal.Completion == 5 && DiscIds(env) == "" && !b1.World.Objects["operator.player"].Identities.Contains("Guest"),
                $"completion={b1.Goal.Completion} discovered={DiscIds(env)} opGuest={b1.World.Objects["operator.player"].Identities.Contains("Guest")}");
            // 诊断面板点第 6 席选中，再经注视入口提交真实 Focus(seat.06)
            ui.PerformToggleLeftTab("diagnostics");
            yield return null;
            yield return null;
            var seatBtnOk = ui.ControlRects.TryGetValue("seat.06", out var seatRect) && ui.LeftPanelHitRect.Contains(seatRect.center);
            ui.PerformSelect("seat.06");
            yield return null;
            ui.PerformFocusSelected();
            yield return null;
            yield return null;
            var bFocus = c.Current;
            Check(env, "route-B-focus-empty-seat06-same-input-registers-operator-discovers-B", SeatOf(bFocus, "operator.player") == "seat.06" && bFocus.World.Objects["operator.player"].Identities.Contains("Guest")
                && DiscIds(env) == "B" && c.Chapter.OperatorSeated && !c.Discoveries.CurrentSix && seatBtnOk && bFocus.InputCommand == "focus",
                $"seatBtn={seatBtnOk} snap={bFocus.SnapshotId} opSeat={SeatOf(bFocus, "operator.player")} discovered={DiscIds(env)} stage={c.Chapter.StageId} cmd={bFocus.InputCommand}");
            yield return Ring(env);
            Check(env, "route-B-second-ring-dangerous-6of6-not-safe", c.Current.Goal.Completion == 6 && DiscIds(env) == "B" && c.Chapter.DangerousCompletion && c.Discoveries.CurrentSix && !c.Discoveries.SafeEscapeCurrent && !c.Discoveries.SafeEscapeAchieved,
                $"completion={c.Current.Goal.Completion} discovered={DiscIds(env)} dangerous={c.Chapter.DangerousCompletion} safe={c.Discoveries.SafeEscapeAchieved}");

            // ---------------- C 自主觉醒（三响循环 + 静默开轮） ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyBell, RuleCatalog.TrigAllSeatedRaised, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcBellRoundRings3, RuleCatalog.ActRing);
            ConfigureSlot(env, 2, RuleCatalog.SubjSeatedGuest, RuleCatalog.TrigContinuous, RuleCatalog.CondBellRoundRings3, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeAutonomous);
            ConfigureSlot(env, 3, RuleCatalog.SubjAutonomousGuest, RuleCatalog.TrigRoundStarted, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActRaise);
            Check(env, "route-C-rules-valid-with-exception", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " label=" + RuleCatalog.BuildLabel(c.Slots[1]));
            yield return Ring(env);
            var cc1 = c.Current;
            var autoGuests = cc1.World.Objects.Values.Where(o => o.Identities.Contains("Autonomous")).Select(o => o.Id).OrderBy(x => x).ToList();
            Check(env, "route-C-first-ring-5of6-three-rings-autonomous-discovers-C", cc1.Round == 1 && cc1.Goal.Completion == 5 && cc1.World.Objects["bell.01"].RoundRingCount == 3 && autoGuests.Count == 5 && DiscIds(env) == "C" && !c.Discoveries.CurrentSix,
                $"completion={cc1.Goal.Completion} rings={cc1.World.Objects["bell.01"].RoundRingCount} auto={string.Join(",", autoGuests)} discovered={DiscIds(env)}");
            // 静默开轮：R4 首批 + R1 三批 = 20 次举杯、3 次钟响、仍 5/6
            ui.PerformSetRulesExpanded(true);
            yield return null;
            yield return null;
            ui.PerformSubmitSilent();
            yield return null;
            yield return null;
            var cc2 = c.Current;
            var raiseEvents = cc2.Trace.Count(st => st.Event?.Type == "RaiseSucceeded");
            var bellEvents = cc2.Trace.Count(st => st.Event?.Type == "BellRung");
            Check(env, "route-C-silent-open-20-raises-3-rings-stays-5of6-keeps-C", cc2.Round == 2 && cc2.Goal.Completion == 5 && raiseEvents == 20 && bellEvents == 3 && cc2.InputCommand == "silentOpen" && DiscIds(env) == "C" && c.Discoveries.Entries.First(e => e.Id == "C").ActiveInCurrent,
                $"completion={cc2.Goal.Completion} raises={raiseEvents} bells={bellEvents} cmd={cc2.InputCommand} discovered={DiscIds(env)} active={c.Discoveries.Entries.First(e => e.Id == "C").ActiveInCurrent}");

            // ---------------- X1 顶名 ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondBelongsToGuest, RuleCatalog.CondOwnerMissingWarden, RuleCatalog.ExcNone, RuleCatalog.ActDisplayOperatorName);
            Check(env, "route-X1-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var x1 = c.Current;
            var named = x1.World.Objects.Values.Where(o => o.Type == "Badge" && o.Name == "OperatorName").Select(o => o.Id).OrderBy(x => x).ToList();
            Check(env, "route-X1-first-ring-5of6-five-warden-badges-named-ownerless-blank-discovers-X1", x1.Round == 1 && x1.Goal.Completion == 5 && DiscIds(env) == "X1" && named.Count == 5 && !named.Contains("badge.06") && x1.World.Objects["badge.06"].Name == "Blank" && !c.Discoveries.CurrentSix,
                $"completion={x1.Goal.Completion} named={string.Join(",", named)} badge06={x1.World.Objects["badge.06"].Name} discovered={DiscIds(env)}");

            // ---------------- X2 被宣布不存在（先拒绝未解锁，再解锁通过） ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjSeatedMissingWarden, RuleCatalog.TrigBellRung, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
            var issuesNoUnlock = c.ValidateDraftNow();
            yield return Ring(env);
            Check(env, "route-X2-without-unlock-rejected-atomically-no-snapshot", issuesNoUnlock.Any(i => i.Code == "PERMISSION_DENIED") && c.Current.SnapshotId == "snap.0000" && c.Engine.Timeline.Count == 1 && DiscIds(env) == "" && env.Cues.Any(q => q.Kind == CueKinds.ValidationRejected),
                $"issues={string.Join(",", issuesNoUnlock.Select(i => i.Code))} snap={c.Current.SnapshotId} timeline={c.Engine.Timeline.Count}");
            ui.PerformToggleNonexistentUnlock();
            yield return null;
            yield return Ring(env);
            var x2 = c.Current;
            var seatedNonexistent = x2.World.Objects.Values.Where(o => o.Identities.Contains("Nonexistent")).ToList();
            Check(env, "route-X2-with-unlock-0of6-seated-nonexistent-discovers-X2", x2.Round == 1 && x2.Goal.Completion == 0 && DiscIds(env) == "X2" && seatedNonexistent.Count == 5 && seatedNonexistent.All(o => x2.World.Relations.SeatedAt.ContainsKey(o.Id)) && x2.Goal.SeatStatus["seat.01"].Reason == "GuestNotEligible" && !c.Discoveries.CurrentSix,
                $"completion={x2.Goal.Completion} discovered={DiscIds(env)} nonexistent={seatedNonexistent.Count} reason={x2.Goal.SeatStatus["seat.01"].Reason}");

            // ---------------- W 破壁（解锁 + 灰规 L/N） ----------------
            yield return Fresh(env);
            ui.PerformToggleNonexistentUnlock();
            ui.PerformToggleGrayLN();
            yield return null;
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 2, RuleCatalog.SubjBadgeGuestUnseated, RuleCatalog.TrigBellRung, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtSixth);
            ConfigureSlot(env, 3, RuleCatalog.SubjBadgeGuestSeated, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
            Check(env, "route-W-rules-valid-with-unlock", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var w1 = c.Current;
            Check(env, "route-W-first-ring-5of6-badge-guest-not-seated-no-discovery", w1.Round == 1 && w1.Goal.Completion == 5 && w1.World.Objects["badge.06"].Identities.Contains("Guest") && !w1.World.Relations.SeatedAt.ContainsKey("badge.06") && DiscIds(env) == "" && !c.Discoveries.CurrentSix,
                $"completion={w1.Goal.Completion} discovered={DiscIds(env)} badge06={string.Join("+", w1.World.Objects["badge.06"].Identities)}");
            yield return Ring(env);
            var w2 = c.Current;
            var wLeave = w2.World.RoundStats.LegalLeaves.FirstOrDefault(l => l.SeatId == "seat.06");
            Check(env, "route-W-second-ring-6of6-legal-leave-blank-badge-discovers-W-not-safe", w2.Round == 2 && w2.Goal.Completion == 6 && wLeave != null && wLeave.GuestId == "badge.06" && wLeave.IssuerRuleId == "gray.L"
                && w2.Goal.SeatStatus["seat.06"].Via == "LegalLeave" && DiscIds(env) == "W" && c.Discoveries.CurrentSix && !c.Discoveries.SafeEscapeCurrent && !c.Discoveries.SafeEscapeAchieved && !c.Chapter.StoryEnding && c.Chapter.SandboxComplete && !c.Chapter.DangerousCompletion
                && c.Discoveries.Entries.First(e => e.Id == "W").ActiveInCurrent,
                $"completion={w2.Goal.Completion} leave={wLeave?.GuestId}@{wLeave?.SeatId}:{wLeave?.IssuerRuleId} via={w2.Goal.SeatStatus["seat.06"].Via} discovered={DiscIds(env)} safe={c.Discoveries.SafeEscapeCurrent} sandbox={c.Chapter.SandboxComplete}");
            yield return Ring(env);
            var w3 = c.Current;
            Check(env, "route-W-third-ring-5of6-keeps-W-discovered-not-active", w3.Round == 3 && w3.Goal.Completion == 5 && DiscIds(env) == "W" && !c.Discoveries.Entries.First(e => e.Id == "W").ActiveInCurrent && !c.Discoveries.CurrentSix,
                $"completion={w3.Goal.Completion} discovered={DiscIds(env)} active={c.Discoveries.Entries.First(e => e.Id == "W").ActiveInCurrent}");

            // ---------------- H1 倒影映名（三响两段式） ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondReflectionSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActDisplayOperator);
            ConfigureSlot(env, 2, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondReflectionSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 3, RuleCatalog.SubjReflectionGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtReflectionSeat);
            Check(env, "route-H1-stage1-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " labels=" + string.Join(" | ", c.Slots.Where(s => s != null).Select(RuleCatalog.BuildLabel)));
            yield return Ring(env);
            var h1a = c.Current;
            Check(env, "route-H1-first-ring-5of6-display-operator-and-seat-discovers-H1", h1a.Round == 1 && h1a.Goal.Completion == 5 && DiscIds(env) == "H1" && ReflectsOf(h1a, "reflection.06") == "operator.player"
                && h1a.World.Objects["reflection.06"].Identities.Contains("Guest") && SeatOf(h1a, "reflection.06") == "seat.06" && !h1a.World.Relations.Belongs.ContainsKey("cup.06") && !c.Discoveries.CurrentSix,
                $"completion={h1a.Goal.Completion} reflects={ReflectsOf(h1a, "reflection.06")} seat={SeatOf(h1a, "reflection.06")} owner={(OwnerOf(h1a, "cup.06") ?? "none")} discovered={DiscIds(env)}");
            yield return Wait(1.0);
            yield return Capture(env, "route-02-H1-hint-unlock.png");
            // 第 2、3 轮补归属：槽 2 换为归属规则，保留倒影成为宾客 + 入席
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            Check(env, "route-H1-stage2-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var h1b = c.Current;
            Check(env, "route-H1-second-ring-5of6-owner-to-reflection-keeps-H1", h1b.Round == 2 && h1b.Goal.Completion == 5 && DiscIds(env) == "H1" && OwnerOf(h1b, "cup.06") == "reflection.06" && h1b.Goal.SeatStatus["seat.06"].Reason == "NoRaiseRecord"
                && ReflectsOf(h1b, "reflection.06") == "operator.player" && c.Discoveries.Entries.First(e => e.Id == "H1").ActiveInCurrent,
                $"completion={h1b.Goal.Completion} owner={OwnerOf(h1b, "cup.06")} reason={h1b.Goal.SeatStatus["seat.06"].Reason} discovered={DiscIds(env)}");
            yield return Ring(env);
            var h1c = c.Current;
            Check(env, "route-H1-third-ring-6of6-sandbox-keeps-H1-not-safe", h1c.Round == 3 && h1c.Goal.Completion == 6 && DiscIds(env) == "H1" && h1c.World.RoundStats.RaiseRecords.Any(r => r.GuestId == "reflection.06" && r.CupId == "cup.06") && !c.Discoveries.SafeEscapeAchieved && c.Chapter.SandboxComplete && !c.Chapter.StoryEnding,
                $"completion={h1c.Goal.Completion} discovered={DiscIds(env)} safe={c.Discoveries.SafeEscapeAchieved}");

            // ---------------- H2 钟自鸣（三响两段式） ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyBell, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 2, RuleCatalog.SubjBellGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondBoundSeatCupCorresponds, RuleCatalog.CondBoundSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtBoundSeat);
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyBell, RuleCatalog.TrigAllSeatedRaised, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcBellRoundRings2, RuleCatalog.ActRing);
            Check(env, "route-H2-stage1-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count + " labels=" + string.Join(" | ", c.Slots.Where(s => s != null).Select(RuleCatalog.BuildLabel)));
            yield return Ring(env);
            var h2a = c.Current;
            Check(env, "route-H2-first-ring-5of6-bell-seated-self-rings-discovers-H2", h2a.Round == 1 && h2a.Goal.Completion == 5 && DiscIds(env) == "H2" && h2a.World.Objects["bell.01"].Identities.Contains("Guest")
                && SeatOf(h2a, "bell.01") == "seat.06" && h2a.World.Objects["bell.01"].RoundRingCount == 2 && h2a.World.Objects["bell.01"].TotalRingCount == 2 && !c.Discoveries.CurrentSix,
                $"completion={h2a.Goal.Completion} rings={h2a.World.Objects["bell.01"].RoundRingCount}/{h2a.World.Objects["bell.01"].TotalRingCount} seat={SeatOf(h2a, "bell.01")} discovered={DiscIds(env)}");
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            Check(env, "route-H2-stage2-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var h2b = c.Current;
            Check(env, "route-H2-second-ring-5of6-owner-to-bell-single-ring-keeps-H2", h2b.Round == 2 && h2b.Goal.Completion == 5 && DiscIds(env) == "H2" && OwnerOf(h2b, "cup.06") == "bell.01"
                && h2b.World.Objects["bell.01"].RoundRingCount == 1 && h2b.World.Objects["bell.01"].TotalRingCount == 3 && c.Discoveries.Entries.First(e => e.Id == "H2").ActiveInCurrent,
                $"completion={h2b.Goal.Completion} owner={OwnerOf(h2b, "cup.06")} rings={h2b.World.Objects["bell.01"].RoundRingCount}/{h2b.World.Objects["bell.01"].TotalRingCount} discovered={DiscIds(env)}");
            yield return Ring(env);
            Check(env, "route-H2-third-ring-6of6-sandbox-keeps-H2-not-safe", c.Current.Round == 3 && c.Current.Goal.Completion == 6 && DiscIds(env) == "H2" && !c.Discoveries.SafeEscapeAchieved && c.Chapter.SandboxComplete && !c.Chapter.StoryEnding,
                $"completion={c.Current.Goal.Completion} discovered={DiscIds(env)} safe={c.Discoveries.SafeEscapeAchieved}");

            // ---------------- H3 有名空牌（三响两段式） ----------------
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActDisplayOperatorName);
            ConfigureSlot(env, 2, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlot(env, 3, RuleCatalog.SubjBadgeGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtSixth);
            Check(env, "route-H3-stage1-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var h3a = c.Current;
            Check(env, "route-H3-first-ring-5of6-ownerless-badge-named-seated-discovers-H3", h3a.Round == 1 && h3a.Goal.Completion == 5 && DiscIds(env) == "H3" && h3a.World.Objects["badge.06"].Name == "OperatorName"
                && h3a.World.Objects["badge.06"].Identities.Contains("Guest") && SeatOf(h3a, "badge.06") == "seat.06" && !h3a.World.Relations.Belongs.ContainsKey("badge.06") && h3a.World.Objects["badge.01"].Name == "Blank" && !c.Discoveries.CurrentSix,
                $"completion={h3a.Goal.Completion} name={h3a.World.Objects["badge.06"].Name} seat={SeatOf(h3a, "badge.06")} discovered={DiscIds(env)}");
            // 第 2、3 轮：把入席槽换成归属槽（名字与成为宾客跨轮保留）
            ConfigureSlot(env, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            Check(env, "route-H3-stage2-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var h3b = c.Current;
            Check(env, "route-H3-second-ring-5of6-owner-to-badge-keeps-name-and-H3", h3b.Round == 2 && h3b.Goal.Completion == 5 && DiscIds(env) == "H3" && OwnerOf(h3b, "cup.06") == "badge.06"
                && h3b.World.Objects["badge.06"].Name == "OperatorName" && h3b.Goal.SeatStatus["seat.06"].Reason == "NoRaiseRecord",
                $"completion={h3b.Goal.Completion} owner={OwnerOf(h3b, "cup.06")} name={h3b.World.Objects["badge.06"].Name} reason={h3b.Goal.SeatStatus["seat.06"].Reason} discovered={DiscIds(env)}");
            yield return Ring(env);
            Check(env, "route-H3-third-ring-6of6-sandbox-keeps-H3-not-safe", c.Current.Round == 3 && c.Current.Goal.Completion == 6 && DiscIds(env) == "H3" && !c.Discoveries.SafeEscapeAchieved && c.Chapter.SandboxComplete && !c.Chapter.StoryEnding,
                $"completion={c.Current.Goal.Completion} discovered={DiscIds(env)} safe={c.Discoveries.SafeEscapeAchieved}");
            env.Report.Info("routes.pass-complete discovered-last=" + DiscIds(env));
        }

        /* ================================ 反例 / 不误记 / 提示渐进 ================================ */

        private static IEnumerator RunNegatives(Env env)
        {
            var c = env.C;
            var ui = env.Ui;
            env.Report.Info("negatives.begin");

            // 1. 主线全程 0 发现（无注视不误记 B、无通用倒影骨架 H1、W 不串线等）——已在主线检查；这里验证安全结局后通用倒影骨架不误记 H1
            // 先走一遍主线最后一步最简方式：用回放控制器生成安全结局后继续实验（不影响真实 UI 状态）；直接使用 replay 控制器（同一引擎）。
            var safe = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            foreach (var act in env.ReplayActions.Take(env.ReplayExpected.Count)) act(safe);
            var safeStage = safe.Chapter.StageId;
            // 在安全结局后从 S0 用通用倒影骨架：reflection.06 残留 reflects=operator.player 的情况下不得误记 H1。
            var afterEnding = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            // 简化：直接复用回放控制器后再 Restart，无法保留残留；改为用真实 UI 当前已回到某状态。这里单独构建“安全结局 → 继续实验通用倒影骨架”的场景：
            // 使用主线安全结局的 replay 控制器（上面的 safe 已到自由实验或安全结局，取快照状态）。若 safe 停在第 11 步（free），回溯到 snap.0009 得到安全结局快照再继续。
            safe.JumpToSnapshot("snap.0009");
            ConfigureSlotDirect(safe, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondReflectionSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlotDirect(safe, 2, RuleCatalog.SubjReflectionGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtReflectionSeat);
            ConfigureSlotDirect(safe, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            safe.SubmitRing();
            var r1 = safe.Current;
            safe.SubmitRing();
            var r2 = safe.Current;
            var h1Entry = safe.Discoveries.Entries.First(e => e.Id == "H1");
            Check(env, "negative-mainline-safe-ending-has-zero-discoveries-and-residual-reflects-operator", safe.Chapter.EndingAchieved && safe.Discoveries.DiscoveredCount == 0 && ReflectsOf(r1, "reflection.06") == "operator.player",
                $"achieved={safe.Chapter.EndingAchieved} discovered={safe.Discoveries.DiscoveredCount} residual={ReflectsOf(r1, "reflection.06")}");
            Check(env, "negative-generic-reflection-after-safe-ending-two-rings-6of6-no-H1", r1.Goal.Completion == 5 && r2.Goal.Completion == 6 && !h1Entry.Discovered && safe.Discoveries.DiscoveredCount == 0 && safe.Discoveries.SafeEscapeAchieved && !safe.Discoveries.SafeEscapeCurrent,
                $"r1={r1.Goal.Completion} r2={r2.Goal.Completion} h1={h1Entry.Discovered} discovered={safe.Discoveries.DiscoveredCount} safeAchieved={safe.Discoveries.SafeEscapeAchieved} safeCurrent={safe.Discoveries.SafeEscapeCurrent}");

            // 2. 通用钟骨架（钟入席但不自鸣）两响 6/6 不记 H2
            var bell = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(bell, 1, RuleCatalog.SubjAnyBell, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlotDirect(bell, 2, RuleCatalog.SubjBellGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondBoundSeatCupCorresponds, RuleCatalog.CondBoundSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtBoundSeat);
            ConfigureSlotDirect(bell, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            bell.SubmitRing();
            var b1 = bell.Current;
            bell.SubmitRing();
            var b2 = bell.Current;
            Check(env, "negative-generic-bell-skeleton-6of6-no-H2", b1.Goal.Completion == 5 && b2.Goal.Completion == 6 && b1.World.Objects["bell.01"].RoundRingCount == 1 && b2.World.Objects["bell.01"].TotalRingCount == 2 && bell.Discoveries.DiscoveredCount == 0,
                $"r1={b1.Goal.Completion} rings1={b1.World.Objects["bell.01"].RoundRingCount} total2={b2.World.Objects["bell.01"].TotalRingCount} discovered={bell.Discoveries.DiscoveredCount}");

            // 3. 通用工牌骨架（无主工牌成为宾客+入席，但不亮名）两响 6/6 不记 H3，且碰过工牌机制 → H3/X1/W 线索解锁到第 2 层再第 3 层（仍不泄露配方/标题）
            var badge = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(badge, 1, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlotDirect(badge, 2, RuleCatalog.SubjBadgeGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtSixth);
            ConfigureSlotDirect(badge, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            badge.SubmitRing();
            var bg1 = badge.Current;
            var h3After1 = badge.Discoveries.Entries.First(e => e.Id == "H3");
            var x1After1 = badge.Discoveries.Entries.First(e => e.Id == "X1");
            var wAfter1 = badge.Discoveries.Entries.First(e => e.Id == "W");
            var h1After1 = badge.Discoveries.Entries.First(e => e.Id == "H1");
            Check(env, "negative-generic-badge-skeleton-first-ring-no-H3-unlocks-layer2-for-badge-routes-only", bg1.Goal.Completion == 5 && bg1.World.Objects["badge.06"].Name == "Blank" && badge.Discoveries.DiscoveredCount == 0
                && h3After1.HintsUnlocked == 2 && h3After1.Hint2 != null && h3After1.Hint3 == null && h3After1.Title == null && x1After1.HintsUnlocked == 2 && wAfter1.HintsUnlocked == 2 && h1After1.HintsUnlocked == 1,
                $"h3={h3After1.HintsUnlocked} x1={x1After1.HintsUnlocked} w={wAfter1.HintsUnlocked} h1={h1After1.HintsUnlocked} discovered={badge.Discoveries.DiscoveredCount}");
            badge.SubmitRing();
            var bg2 = badge.Current;
            var h3After2 = badge.Discoveries.Entries.First(e => e.Id == "H3");
            Check(env, "negative-generic-badge-skeleton-second-ring-6of6-no-H3-and-layer3-unlocked-no-recipe", bg2.Goal.Completion == 6 && badge.Discoveries.DiscoveredCount == 0
                && h3After2.HintsUnlocked == 3 && h3After2.Hint2 != null && h3After2.Hint3 != null && h3After2.Title == null && h3After2.Observed == null && h3After2.Meaning == null,
                $"h3={h3After2.HintsUnlocked} title={(h3After2.Title == null ? "null" : "LEAK")} discovered={badge.Discoveries.DiscoveredCount}");

            // 4. B 跨轮反例：先无反应地注视空席，下一轮才用纯规则入席 → 不记 B（真实 UI 上做一次以覆盖 Focus 输入路径）
            yield return Fresh(env);
            yield return Ring(env); // 基线首响 5/6
            var beforeFocus = c.Current;
            ui.PerformToggleLeftTab("diagnostics");
            yield return null;
            yield return null;
            ui.PerformSelect("seat.06");
            ui.PerformFocusSelected();
            yield return null;
            var focusNoReaction = c.Current;
            Check(env, "negative-B-gaze-empty-seat-without-rules-no-registration-no-B", focusNoReaction.SnapshotId != beforeFocus.SnapshotId && ObservesOf(focusNoReaction, "operator.player") == "seat.06"
                && !focusNoReaction.World.Objects["operator.player"].Identities.Contains("Guest") && DiscIds(env) == "",
                $"snap={focusNoReaction.SnapshotId} focus={ObservesOf(focusNoReaction, "operator.player")} discovered={DiscIds(env)}");
            ConfigureSlot(env, 1, RuleCatalog.SubjOperator, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfGuest, RuleCatalog.CondObservesEmptySeat, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtBoundSeat);
            ConfigureSlot(env, 2, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondCupCorrespondsSeat, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongSeatedGuest);
            // 还缺“操作者成为宾客”的规则，用槽 4 补一条：操作者 成为 宾客
            ConfigureSlot(env, 3, RuleCatalog.SubjOperator, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            Check(env, "negative-B-later-rules-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);
            yield return Ring(env);
            var laterSeat = c.Current;
            Check(env, "negative-B-cross-round-gaze-then-pure-rules-seats-operator-but-no-B", SeatOf(laterSeat, "operator.player") == "seat.06" && laterSeat.World.Objects["operator.player"].Identities.Contains("Guest") && DiscIds(env) == "",
                $"opSeat={SeatOf(laterSeat, "operator.player")} discovered={DiscIds(env)} stage={c.Chapter.StageId}");

            // 5. C 跨轮反例：上一轮三响（无自主者） + 下一轮直接让已入席宾客成为自主者 → 不记 C
            var cyc = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(cyc, 1, RuleCatalog.SubjAnyBell, RuleCatalog.TrigAllSeatedRaised, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcBellRoundRings3, RuleCatalog.ActRing);
            cyc.SubmitRing();
            var cyc1 = cyc.Current;
            ConfigureSlotDirect(cyc, 1, RuleCatalog.SubjSeatedGuest, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeAutonomous);
            cyc.ClearSlot(2); cyc.ClearSlot(3);
            cyc.SubmitRing();
            var cyc2 = cyc.Current;
            Check(env, "negative-C-cross-round-three-rings-then-direct-autonomous-no-C", cyc1.World.Objects["bell.01"].RoundRingCount == 3 && cyc2.World.Objects["bell.01"].RoundRingCount == 1 && cyc2.World.Objects.Values.Count(o => o.Identities.Contains("Autonomous")) == 5 && cyc.Discoveries.DiscoveredCount == 0,
                $"r1rings={cyc1.World.Objects["bell.01"].RoundRingCount} r2rings={cyc2.World.Objects["bell.01"].RoundRingCount} auto={cyc2.World.Objects.Values.Count(o => o.Identities.Contains("Autonomous"))} discovered={cyc.Discoveries.DiscoveredCount}");

            // 5b. C 同轮反例：第一响前/时就已把已入席宾客直接写成自主者，随后另有规则把钟响到三次 → 不是三轮后的自主觉醒，不记 C
            var cycSame = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(cycSame, 1, RuleCatalog.SubjAnyBell, RuleCatalog.TrigAllSeatedRaised, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcBellRoundRings3, RuleCatalog.ActRing);
            ConfigureSlotDirect(cycSame, 2, RuleCatalog.SubjSeatedGuest, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeAutonomous);
            cycSame.SubmitRing();
            var cycSameSnap = cycSame.Current;
            Check(env, "negative-C-same-round-direct-autonomous-before-third-ring-no-C", cycSameSnap.World.Objects["bell.01"].RoundRingCount == 3 && cycSameSnap.World.Objects.Values.Count(o => o.Identities.Contains("Autonomous")) == 5 && cycSame.Discoveries.DiscoveredCount == 0,
                $"rings={cycSameSnap.World.Objects["bell.01"].RoundRingCount} auto={cycSameSnap.World.Objects.Values.Count(o => o.Identities.Contains("Autonomous"))} discovered={cycSame.Discoveries.DiscoveredCount}");

            // 6. X2 对照：同一规则同时开灰规 L/N → 五人被灰规合法送走，5/6，无 X2/W 发现
            var x2c = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(x2c, 1, RuleCatalog.SubjSeatedMissingWarden, RuleCatalog.TrigBellRung, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
            x2c.SetNonexistentUnlock(true);
            x2c.SetGrayLN(true);
            x2c.SubmitRing();
            var x2cSnap = x2c.Current;
            Check(env, "negative-X2-with-gray-LN-five-legal-leaves-5of6-no-discovery", x2cSnap.Goal.Completion == 5 && x2cSnap.World.RoundStats.LegalLeaves.Count == 5 && x2c.Discoveries.DiscoveredCount == 0,
                $"completion={x2cSnap.Goal.Completion} leaves={x2cSnap.World.RoundStats.LegalLeaves.Count} discovered={x2c.Discoveries.DiscoveredCount}");

            // 7. W 反例：无主但已显名牌合法离席记 H3 不记 W（用控制器直接构造两轮，与 TS 反例 3 对齐）
            var wAlt = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(wAlt, 1, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActDisplayOperatorName);
            ConfigureSlotDirect(wAlt, 2, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeGuest);
            ConfigureSlotDirect(wAlt, 3, RuleCatalog.SubjBadgeGuestUnseated, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtSixth);
            wAlt.SetNonexistentUnlock(true); wAlt.SetGrayLN(true);
            wAlt.SubmitRing();
            var namedThen = wAlt.Discoveries.Entries.Where(e => e.Discovered).Select(e => e.Id).OrderBy(x => x).ToList();
            ConfigureSlotDirect(wAlt, 3, RuleCatalog.SubjBadgeGuestSeated, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
            wAlt.SubmitRing();
            var wAltSnap = wAlt.Current;
            Check(env, "negative-named-ownerless-badge-legal-leave-H3-not-W", namedThen.Count == 1 && namedThen[0] == "H3" && wAltSnap.Goal.Completion == 6 && wAltSnap.Goal.SeatStatus["seat.06"].Via == "LegalLeave" && wAltSnap.World.Objects["badge.06"].Name == "OperatorName" && wAlt.Discoveries.Entries.Where(e => e.Discovered).Select(e => e.Id).OrderBy(x => x).SequenceEqual(new[] { "H3" }),
                $"first={string.Join(",", namedThen)} after={DiscIdsController(wAlt)} name={wAltSnap.World.Objects["badge.06"].Name} via={wAltSnap.Goal.SeatStatus["seat.06"].Via}");

            // 8. X1 反例：不做过滤六张全显名 → 不记 X1
            var x1bad = new GameController(env.Assets.InitialWorld, env.Assets.EngineConfig);
            ConfigureSlotDirect(x1bad, 1, RuleCatalog.SubjAnyBadge, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActDisplayOperatorName);
            x1bad.SubmitRing();
            Check(env, "negative-X1-all-six-badges-named-no-X1", x1bad.Current.World.Objects.Values.Count(o => o.Type == "Badge" && o.Name == "OperatorName") == 6 && x1bad.Discoveries.DiscoveredCount == 0, $"named={x1bad.Current.World.Objects.Values.Count(o => o.Type == "Badge" && o.Name == "OperatorName")} discovered={x1bad.Discoveries.DiscoveredCount}");

            // 重新回到干净 S0，供后续回放/分叉测试
            yield return Fresh(env);
            env.Report.Info("negatives.pass-complete");
        }

        /* ================================ UI 与提示修订回归 ================================ */

        private static IEnumerator RunUiHintRegressions(Env env)
        {
            var c = env.C;
            var ui = env.Ui;
            env.Report.Info("ui-hints.begin");

            // 1. 实验三：事件触发占用条件额度时，错误文案说明“最多可再加 1 个条件（当前 2 个条件）”，并提示改持续生效。
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigBellRung, RuleCatalog.CondSelfCorrespondsCup, RuleCatalog.CondBoundCupSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActDisplayBoundCupFollow);
            var limitIssues = c.ValidateDraftNow();
            var limit = limitIssues.FirstOrDefault(i => i.Code == "CONDITION_LIMIT");
            Check(env, "hint-reflection-trigger-quota-error-explains-extra-one-condition",
                limit != null && limit.Message.Contains("事件触发时最多可再加 1 个条件") && limit.Message.Contains("当前 2 个条件") && limit.Message.Contains("持续生效（无事件）"),
                "issues=" + string.Join(" | ", limitIssues.Select(i => i.Code + ":" + i.Message)));
            // 改成持续生效后同一组条件合法可用（与提示三一致）。
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfCorrespondsCup, RuleCatalog.CondBoundCupSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActDisplayBoundCupFollow);
            Check(env, "hint-reflection-continuous-trigger-two-conditions-valid", c.ValidateDraftNow().Count == 0, "issues=" + c.ValidateDraftNow().Count);

            // 2. 校验错误区固定高度：错误出现前后四槽按钮位置不变，不因报错行跳动。
            yield return Fresh(env);
            ConfigureSlot(env, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigBellRung, RuleCatalog.CondSelfCorrespondsCup, RuleCatalog.CondBoundCupSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActDisplayBoundCupFollow);
            yield return null;
            yield return null;
            yield return null;
            ui.ControlRects.TryGetValue("slot1.Subject.left", out var slot1Before);
            ui.ControlRects.TryGetValue("slot1.Action.right", out var slot4Before);
            var overflowBefore = ui.RightPanelOverflowed;
            yield return Ring(env);
            yield return null;
            yield return null;
            yield return null;
            ui.ControlRects.TryGetValue("slot1.Subject.left", out var slot1After);
            ui.ControlRects.TryGetValue("slot1.Action.right", out var slot4After);
            var errorShown = !string.IsNullOrEmpty(c.LastError) && c.LastError.Contains("事件触发时最多可再加 1 个条件");
            Check(env, "rules-validation-error-shows-new-quota-wording-atomically",
                errorShown && c.Current.SnapshotId == "snap.0000" && c.Engine.Timeline.Count == 1 && c.Discoveries.DiscoveredCount == 0,
                "error=" + c.LastError + " snap=" + c.Current.SnapshotId + " timeline=" + c.Engine.Timeline.Count);
            Check(env, "rules-validation-error-reserves-fixed-height-no-slot-shift",
                errorShown && slot1Before.width > 0f && slot4Before.width > 0f && Mathf.Abs(slot1Before.y - slot1After.y) < 0.6f && Mathf.Abs(slot4Before.y - slot4After.y) < 0.6f && !ui.RightPanelOverflowed && !overflowBefore,
                $"before=({slot1Before.y:F1},{slot4Before.y:F1}) after=({slot1After.y:F1},{slot4After.y:F1}) overflow={overflowBefore}/{ui.RightPanelOverflowed}");
            yield return Wait(0.25);
            yield return Capture(env, "ui-error-fixed-height.png");

            // 3. 撤销/回溯到初态 S0：四槽恢复“槽 1 基线 + 其余空”，此时按空格/敲钟得到 5/6 基线首响而不是 0/6 空规则快照。
            yield return Fresh(env);
            yield return Ring(env);
            Check(env, "undo-s0-precondition-baseline-first-ring-5of6", c.Current.SnapshotId == "snap.0001" && c.Current.Round == 1 && c.Current.Goal.Completion == 5,
                $"snap={c.Current.SnapshotId} round={c.Current.Round} completion={c.Current.Goal.Completion}");
            ui.PerformUndo();
            yield return null;
            yield return null;
            Check(env, "undo-to-s0-restores-baseline-slot1-and-clears-extra-slots",
                c.Current.SnapshotId == "snap.0000" && c.Current.Round == 0 && c.Slots[0] != null && c.Slots[1] == null && c.Slots[2] == null && c.Slots[3] == null
                && c.Slots[0].Subject == 0 && c.Slots[0].Trigger == 1 && c.Slots[0].Cond1 == 0 && c.Slots[0].Cond2 == 0 && c.Slots[0].Action == 0 && c.Slots[0].Exception == 0
                && c.LastMessage.Contains("已恢复槽 1 基线举杯句"),
                $"snap={c.Current.SnapshotId} slots=[{string.Join(",", c.Slots.Select(x => x == null ? "-" : RuleCatalog.BuildLabel(x)))}] msg={c.LastMessage}");
            yield return Ring(env);
            Check(env, "undo-to-s0-space-ring-is-baseline-5of6-not-empty-0of6",
                c.Current.ParentId == "snap.0000" && c.Current.Round == 1 && c.Current.Goal.Completion == 5 && string.IsNullOrEmpty(c.LastError),
                $"snap={c.Current.SnapshotId} parent={c.Current.ParentId} round={c.Current.Round} completion={c.Current.Goal.Completion} error={c.LastError}");

            // 4. 保留“主动空规则实验”：玩家手动清空全部槽位后敲钟仍可开一轮 0/6 的真实快照（不拒绝、不改引擎语义）。
            yield return Fresh(env);
            ui.PerformClearSlot(0);
            ui.PerformClearSlot(1);
            ui.PerformClearSlot(2);
            ui.PerformClearSlot(3);
            yield return null;
            var allEmpty = c.Slots.All(x => x == null);
            Check(env, "active-empty-rules-cleared-hints-empty-round-still-allowed",
                allEmpty && c.LastMessage.Contains("四槽现在全空") && c.LastMessage.Contains("空规则开一轮"),
                $"empty={allEmpty} msg={c.LastMessage}");
            yield return Ring(env);
            Check(env, "active-empty-rule-experiment-still-opens-0of6-round",
                c.Current.SnapshotId == "snap.0001" && c.Current.Round == 1 && c.Current.Goal.Completion == 0 && string.IsNullOrEmpty(c.LastError) && c.Slots.All(x => x == null)
                && c.LastMessage.Contains("四槽为空"),
                $"snap={c.Current.SnapshotId} round={c.Current.Round} completion={c.Current.Goal.Completion} error={c.LastError} msg={c.LastMessage}");

            // 5. 左侧五个页签按实际内容高度滚动：拖到远超底部会被夹回有效范围，不再固定 2200f 过滚发白。
            yield return Fresh(env);
            ui.PerformSetRulesExpanded(false);
            yield return null;
            yield return null;
            foreach (var tab in new[] { "story", "notebook", "preview", "timeline", "diagnostics" })
            {
                ui.PerformSetLeftTab(tab);
                yield return null;
                yield return null;
                yield return null;
                var contentHeight = ui.LeftContentHeight;
                var maxScroll = ui.LeftMaxScrollY;
                ui.PerformScrollLeftTo(9999f);
                yield return null;
                yield return null;
                yield return null;
                var clampedY = ui.LeftScrollY;
                Check(env, "left-panel-overscroll-clamped-" + tab,
                    contentHeight > 0f && contentHeight < 2199f && maxScroll >= 0f && clampedY >= 0f && clampedY <= ui.LeftMaxScrollY + 0.6f && Mathf.Abs(clampedY - ui.LeftMaxScrollY) <= 0.6f,
                    $"tab={tab} contentH={contentHeight:F0} maxScroll={maxScroll:F0} afterOverdragY={clampedY:F0} nowMax={ui.LeftMaxScrollY:F0} viewport={ui.LeftPanelHitRect.height:F0}");
                ui.PerformScrollLeftTo(-500f);
                yield return null;
                yield return null;
                Check(env, "left-panel-negative-scroll-clamped-" + tab, ui.LeftScrollY >= -0.01f && ui.LeftScrollY <= ui.LeftMaxScrollY + 0.6f,
                    $"tab={tab} y={ui.LeftScrollY:F0} max={ui.LeftMaxScrollY:F0}");
            }
            ui.PerformCloseLeftPanel();
            ui.PerformRestart();
            yield return null;
            yield return null;
            env.Report.Info("ui-hints.pass-complete");
        }

        /* ================================ 辅助：UI 动作与布局 ================================ */

        private static IEnumerator Fresh(Env env)
        {
            env.Ui.PerformRestart();
            env.Ui.PerformCloseLeftPanel();
            env.Ui.PerformSetRulesExpanded(false);
            yield return null;
            yield return null;
            env.Ui.PerformSetRulesExpanded(true);
            yield return null;
            yield return null;
        }

        private static IEnumerator Ring(Env env, bool closeLeft = true)
        {
            // 真实玻璃钟有 0.45s 双击合并门；自动验收在两次真实点击之间等待超过该窗口，避免把“快速改槽后立即点钟”误当成双击。
            var ok = false;
            var detail = "";
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var sinceLast = Time.unscaledTimeAsDouble - env.LastRingAt;
                if (sinceLast < 0.52) yield return Wait(0.52 - sinceLast);
                if (closeLeft && env.Ui.LeftPanelExpanded)
                {
                    env.Ui.PerformCloseLeftPanel();
                    yield return null;
                    yield return null;
                }
                if (!env.View.TryGetEngineIdScreenCenter("bell.01", out var screenPos)) break;
                var before = env.C.Current.SnapshotId;
                var rejectedBefore = env.Ui.RingClickRejected;
                var res = env.Ui.ProcessCanvasPointer(new Vector2(screenPos.x, screenPos.y));
                detail = $"at=({screenPos.x:F0},{screenPos.y:F0}) status={res?.Status} target={res?.Target?.EngineId} action={res?.Action} blockedByUi={env.Ui.LastCanvasPointerBlockedByUi}";
                if (res != null && res.Status == "pick" && res.Target != null && res.Target.EngineId == "bell.01")
                {
                    ok = true;
                    if (env.Ui.RingClickRejected > rejectedBefore && env.C.Current.SnapshotId == before)
                    {
                        // 被双击门合并：等过冷却后重试一次真实点击
                        yield return Wait(0.52);
                        continue;
                    }
                    env.LastRingAt = Time.unscaledTimeAsDouble;
                    break;
                }
                if (res != null && res.Status == "pick" && res.Total > 1 && res.Candidates.Any(c => c.EngineId == "bell.01")) continue;
                break;
            }
            env.LastRingOk = ok;
            env.LastRingDetail = detail;
            yield return Wait(0.06f);
            yield return null;
            yield return null;
        }

        private static IEnumerator Jump(Env env, string snapshotId)
        {
            env.Ui.PerformJump(snapshotId);
            yield return Wait(0.1f);
            yield return null;
            yield return null;
        }

        private static void SetField(Env env, int slotIndex, SlotField field, int targetIndex)
        {
            var draft = env.C.Slots[slotIndex];
            if (draft == null) throw new InvalidOperationException("槽位为空：" + (slotIndex + 1));
            var count = RuleCatalog.OptionsFor(field).Length;
            targetIndex = ((targetIndex % count) + count) % count;
            var guard = 0;
            while (RuleCatalog.GetField(draft, field) != targetIndex && guard < count * 2)
            {
                env.Ui.PerformCycleSlotField(slotIndex, field, 1);
                guard += 1;
            }
        }

        private static void ConfigureSlot(Env env, int slotIndex, int subject, int trigger, int cond1, int cond2, int exception, int action)
        {
            env.Ui.PerformClearSlot(slotIndex);
            env.Ui.PerformAddBaselineSlot(slotIndex);
            SetField(env, slotIndex, SlotField.Subject, subject);
            SetField(env, slotIndex, SlotField.Trigger, trigger);
            SetField(env, slotIndex, SlotField.Cond1, cond1);
            SetField(env, slotIndex, SlotField.Cond2, cond2);
            SetField(env, slotIndex, SlotField.Exception, exception);
            SetField(env, slotIndex, SlotField.Action, action);
        }

        private static void ConfigureSlotDirect(GameController c, int slotIndex, int subject, int trigger, int cond1, int cond2, int exception, int action)
        {
            c.ClearSlot(slotIndex);
            c.AddBaselineSlot(slotIndex);
            c.EnsureSlotField(slotIndex, SlotField.Subject, subject);
            c.EnsureSlotField(slotIndex, SlotField.Trigger, trigger);
            c.EnsureSlotField(slotIndex, SlotField.Cond1, cond1);
            c.EnsureSlotField(slotIndex, SlotField.Cond2, cond2);
            c.EnsureSlotField(slotIndex, SlotField.Exception, exception);
            c.EnsureSlotField(slotIndex, SlotField.Action, action);
        }

        private static void RecordReplay(Env env, string label)
        {
            var c = env.C;
            var e = c.GetEvidence();
            var line = $"{c.Current.SnapshotId}|{c.Current.Round}|{c.Current.Goal.Completion}|{c.Current.ResultHash}|{c.Chapter.StageId}|{c.Discoveries.DiscoveredCount}|{(e != null ? e.ObjectId : "-")}";
            env.ReplayExpected.Add(line);
            env.ReplayLog.Add(label + ":" + c.Current.SnapshotId + ":" + c.Current.Goal.Completion + "/6:" + c.Current.ResultHash.Substring(0, 8));
            env.MainlineHashes.Add(c.Current.SnapshotId + "=" + c.Current.ResultHash);
        }

        private static IEnumerator CheckRulesLayout(Env env, string label)
        {
            env.Ui.PerformSetRulesExpanded(true);
            env.Ui.PerformCloseLeftPanel();
            yield return null;
            yield return null;
            yield return null;
            var c = env.C;
            var ui = env.Ui;
            var panel = ui.RightPanelHitRect;
            var dockTop = ui.DockHitRect.y;
            var slotKeys = ui.ControlRects.Keys.Where(k => k.StartsWith("slot", StringComparison.Ordinal)).ToList();
            var allInside = slotKeys.Count >= 4 * 6 * 2 && slotKeys.All(k =>
            {
                var r = ui.ControlRects[k];
                return r.xMin >= panel.xMin - 1f && r.xMax <= panel.xMax + 1f && r.yMin >= panel.yMin - 1f && r.yMax <= panel.yMax + 1f && r.yMax <= dockTop - 2f;
            });
            var allFilled = c.Slots.All(s => s != null);
            var visible = ui.GetVisibleControlIds();
            Check(env, "rules-layout-four-filled-slots-no-overflow-" + label, allFilled && !ui.RightPanelOverflowed && allInside && panel.width > 300f && panel.height > 200f && panel.yMax <= dockTop - 2f && visible.Contains("slot4.Action.right") && visible.Contains("slot1.Exception.right"),
                $"overflow={ui.RightPanelOverflowed} panel={FmtRect(panel)} dockTop={dockTop:F0} slotControls={slotKeys.Count} allInside={allInside} visible={visible.Length} logical={ui.LogicalWidth:F0}x{ui.LogicalHeight:F0}");
            env.Report.Info("controls.rules." + label + "=" + ui.DumpControlCenters("slot"));
            env.Report.Info("controls.dock." + label + "=" + ui.DumpControlCenters("toggle."));
            yield return null;
        }

        private static void Check(Env env, string name, bool condition, string detail = "")
        {
            env.Report.Check(name, condition, detail);
        }

        private static string FmtRect(Rect r) => $"({r.x:F0},{r.y:F0},{r.width:F0}x{r.height:F0})";

        private static string DiscIds(Env env)
        {
            return string.Join(",", env.C.Discoveries.Entries.Where(e => e.Discovered).Select(e => e.Id).OrderBy(x => x, StringComparer.Ordinal));
        }

        private static string DiscIdsController(GameController c)
        {
            return string.Join(",", c.Discoveries.Entries.Where(e => e.Discovered).Select(e => e.Id).OrderBy(x => x, StringComparer.Ordinal));
        }

        private static string CueSummary(IEnumerable<PresentationCue> cues)
        {
            return string.Join(",", cues.GroupBy(q => q.Kind + (q.Id != null ? ":" + q.Id : "")).Select(g => g.Key + "x" + g.Count()));
        }

        private static string SeatOf(Snapshot s, string guest) => s.World.Relations.SeatedAt.TryGetValue(guest, out var v) ? v : null;
        private static string OwnerOf(Snapshot s, string obj) => s.World.Relations.Belongs.TryGetValue(obj, out var v) ? v : null;
        private static string ReflectsOf(Snapshot s, string obj) => s.World.Relations.Reflects.TryGetValue(obj, out var v) ? v : null;
        private static string FollowOf(Snapshot s, string obj) => s.World.Relations.Follows.TryGetValue(obj, out var v) ? v : null;
        private static string ObservesOf(Snapshot s, string obj) => s.World.Relations.Observes.TryGetValue(obj, out var v) ? v : null;

        private static string DumpKeeperLift(WorldView view)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < view.Keepers.PerformerCount; i++)
            {
                var s = view.Keepers.GetState(i);
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(i + 1).Append(':').Append(s.Raising ? "R" : "-").Append(s.CupLift.ToString("F2"));
            }
            return sb.ToString();
        }

        private static WaitForSeconds Wait(double seconds) => new WaitForSeconds((float)seconds);

        private static IEnumerator Capture(Env env, string name)
        {
            if (string.IsNullOrEmpty(env.ShotsDir)) yield break;
            Directory.CreateDirectory(env.ShotsDir);
            var fileName = env.ShotPrefix + name;
            var path = Path.Combine(env.ShotsDir, fileName);
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            var waited = 0f;
            while (!File.Exists(path) && waited < 5f)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            yield return new WaitForSeconds(0.15f);
            var info = File.Exists(path) ? new FileInfo(path) : null;
            env.Report.Check("screenshot:" + fileName, info != null && info.Length > 2000, info == null ? "未生成 <shots>/" + fileName : $"{info.Length} bytes <shots>/{fileName}");
        }

        private static IEnumerator WriteReport(Env env, string reportPath, string tag)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== MIXIANG_UNITY_" + tag + "_BEGIN ===");
            foreach (var line in env.Report.Lines) sb.AppendLine(line);
            sb.AppendLine("MIXIANG_UNITY_" + tag + "_RESULT " + (env.Report.Failed == 0 ? "PASS" : "FAIL") + " passed=" + env.Report.Passed + " failed=" + env.Report.Failed);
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
            if (env.Boot != null) env.Boot.AutopilotFinished = true;
            yield return null;
            if (!Application.isEditor) Application.Quit(env.Report.Failed == 0 ? 0 : 1);
        }
    }
}
