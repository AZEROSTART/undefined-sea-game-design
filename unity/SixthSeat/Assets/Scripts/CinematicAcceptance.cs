using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using static MixiangUnity.RuleCatalog;
using Film = MixiangUnity.StoryCinematics.Sequence;

namespace MixiangUnity
{
    /// <summary>Opt-in player run. Drive the controller; never manufacture cues or chapter flags.</summary>
    internal static class CinematicAcceptance
    {
        private static void Rule(GameController c, int slot, int subject, int condition, int action, int second = CondNone)
        {
            c.ClearSlot(slot);
            c.AddBaselineSlot(slot);
            c.EnsureSlotField(slot, SlotField.Subject, subject);
            c.EnsureSlotField(slot, SlotField.Trigger, TrigContinuous);
            c.EnsureSlotField(slot, SlotField.Cond1, condition);
            c.EnsureSlotField(slot, SlotField.Cond2, second);
            c.EnsureSlotField(slot, SlotField.Action, action);
        }

        internal static IEnumerator Run(Bootstrap boot, string output, int fps)
        {
            Directory.CreateDirectory(output);
            Time.captureFramerate = fps;
            var end = new WaitForEndOfFrame();
            var report = new CheckReport();
            var film = boot.GetComponent<StoryCinematics>();
            var c = boot.Controller;
            var view = boot.View;
            var audio = boot.Audio;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var badge = view.Glb.ObjectsByEngineId["badge.06"].transform;
            var initial = badge.localRotation;
            int endingAcceptedBeforeDanger = 0, endingAcceptedBeforeEscape = 0;
            var acceptedAtOpeningStart = audio != null ? audio.AcceptedVoiceCount : 0;

            void Check(string name, bool ok) => report.Check(name, ok,
                $"{c.Current.SnapshotId} {c.Current.Goal.Completion}/6 {c.Chapter.StageId} film={film.Playing} hash={c.Current.ResultHash.Substring(0,12)}" +
                $"{ (audio != null ? $" audioEnding={audio.EndingActive ?? "-"} endingAccepted={audio.EndingAcceptedCount} bellAccepted={audio.BellAcceptedCount}" : " audio=null") }");
            void Ring() => Check("commit", c.SubmitRing());
            bool Restored() => boot.Ui.enabled && film.Playing == Film.None && view.ActiveCamera.enabled &&
                !view.Keepers.ExternalAttentionActive && badge.localRotation == initial && Camera.allCamerasCount == 1;
            IEnumerator Keypress(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }

            void SaveFrame(string path)
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (!tex)
                {
                    Debug.LogError("Cinematic capture requires a windowed Player.");
                    Application.Quit(2);
                    return;
                }
                File.WriteAllBytes(path, tex.EncodeToJPG(97));
                UnityEngine.Object.Destroy(tex);
            }

            IEnumerator Record(Film expected)
            {
                var snapshot = c.Current;
                var camera = view.ActiveCamera;
                int count = 0;
                string folder = Path.Combine(output, expected.ToString());
                Directory.CreateDirectory(folder);
                yield return end;
                Check("start-" + expected, film.Playing == expected && !boot.Ui.enabled && !camera.enabled);
                if (expected == Film.Opening)
                    Check("opening-audio-ambient-only-no-bell-no-ending", audio != null && audio.AcceptedVoiceCount == acceptedAtOpeningStart && audio.BellAcceptedCount == 0
                        && audio.EndingAcceptedCount == 0 && audio.EndingActive == null && audio.Tap != null && audio.Tap.CallbackCount > 0);
                else if (expected == Film.Danger)
                    Check("danger-audio-sting-synced-with-film-start", audio != null && audio.EndingActive == "danger" && audio.EndingAcceptedCount == endingAcceptedBeforeDanger + 1 && audio.AcceptedVoiceCount > 0);
                else if (expected == Film.Escape)
                    Check("escape-audio-sting-synced-with-film-start", audio != null && audio.EndingActive == "safe" && audio.EndingAcceptedCount == endingAcceptedBeforeEscape + 1 && audio.AcceptedVoiceCount > 0);
                float seconds = film.Duration;
                while (film.Playing == expected && count < fps * 8)
                {
                    SaveFrame(Path.Combine(folder, $"{count:D4}.jpg"));
                    count++;
                    yield return end;
                }
                report.Info($"{expected} {count} frames at {fps} fps");
                Check("restore-" + expected, count > 0 && Mathf.Abs(count - seconds*fps) <= 1 &&
                    Restored() && camera == view.ActiveCamera && snapshot.SnapshotId == c.Current.SnapshotId &&
                    snapshot.ResultHash == c.Current.ResultHash);
                yield return end;
                SaveFrame(Path.Combine(output, expected + "-restored.jpg"));
                yield return null;
            }

            report.Info($"Unity {Application.unityVersion} {Application.platform} {SystemInfo.graphicsDeviceType} {Screen.width}x{Screen.height}");
            yield return Record(Film.Opening);
            view.SetCamera("Survey");
            Ring();
            c.RetainCupEvidence("cup.06", false);
            Rule(c,1,SubjAnyCup,CondNone,ActBelongNearestGuest);
            Ring();
            Rule(c,1,SubjAnyCup,CondOwnerless,ActBelongCorrespondingSeat);
            Rule(c,2,SubjAnyCup,CondNone,ActFollowSeatOccupant);
            Rule(c,3,SubjAnyCup,CondSelfSeatEmpty,ActFollowInputSource);
            Ring();
            Rule(c,1,SubjAnyReflection,CondSelfCorrespondsCup,ActDisplayBoundCupFollow,CondBoundCupSeatEmpty);
            c.ClearSlot(2);
            c.ClearSlot(3);
            Ring();
            Rule(c,1,SubjAnyCup,CondRetainedOwnerless,ActBelongReflected);
            Ring();
            c.ClearSlot(1);
            Ring();
            Rule(c,1,SubjOperator,CondSelfGuest,ActSeatAtOwnedCupSeat);
            Ring();
            var seated = c.Current;
            var preview = c.Preview();
            yield return null;
            Check("seated-preview-only", preview.WouldBeDangerous && c.Current.Goal.Completion == 5 && Restored());
            c.SetSelected("cup.06");
            yield return new WaitForSeconds(6);
            endingAcceptedBeforeDanger = audio != null ? audio.EndingAcceptedCount : 0;
            Ring();
            Check("danger", c.Chapter.DangerousCompletion && !c.Chapter.StoryEnding);
            yield return Record(Film.Danger);
            var danger = c.Current;
            Rule(c,1,SubjSeatedGuest,CondIsRetainedCupOwner,ActBecomeNonexistent);
            c.SetNonexistentUnlock(true);
            c.SetGrayLN(true);
            preview = c.Preview();
            yield return null;
            Check("escape-preview-only", preview.WouldBeEnding && !c.Chapter.StoryEnding && Restored());
            endingAcceptedBeforeEscape = audio != null ? audio.EndingAcceptedCount : 0;
            Ring();
            Check("legal-leave", c.Chapter.StoryEnding && c.Chapter.LegalSafeLeave && !c.Chapter.OperatorSeated);
            yield return Record(Film.Escape);
            var safe = c.Current;
            boot.Ui.PerformContinueExploring();
            Check("explore", c.Chapter.EndingAchieved && c.Current == safe && boot.Ui.RulesExpanded && Restored());
            Ring();
            yield return null;
            Check("free", c.Chapter.EndingAchieved && !c.Chapter.StoryEnding && Restored());
            c.JumpToSnapshot(seated.SnapshotId);
            var endingAccBeforeReenterDanger = audio != null ? audio.EndingAcceptedCount : 0;
            Ring();
            yield return null;
            Check("reenter-danger", film.Playing == Film.Danger);
            Check("danger-reenter-audio-sting-synced", audio != null && audio.EndingActive == "danger" && audio.EndingAcceptedCount == endingAccBeforeReenterDanger + 1);
            var endingAccBeforeSkip = audio != null ? audio.EndingAcceptedCount : 0;
            yield return Keypress(Key.Escape);
            Check("escape-key", Restored() && c.Chapter.DangerousCompletion && view.ActiveCameraName == "Survey");
            Check("escape-skip-keeps-ending-audio-state", audio != null && audio.EndingActive == "danger" && audio.EndingAcceptedCount == endingAccBeforeSkip && audio.AudioErrorCount == 0);
            c.JumpToSnapshot(seated.SnapshotId);
            Ring();
            yield return null;
            var cancelledUndoBefore = audio != null ? audio.EndingCancelledByUndoCount : 0;
            var stoppedUndoBefore = audio != null ? audio.StoppedVoicesByUndoCount : 0;
            yield return Keypress(Key.Z);
            Check("undo-mid-shot", c.Current.SnapshotId == seated.SnapshotId && Restored());
            Check("undo-mid-shot-audio-stops-ending-synced", audio != null && film.Playing == Film.None && audio.EndingActive == null
                && audio.EndingCancelledByUndoCount > cancelledUndoBefore && audio.StoppedVoicesByUndoCount > stoppedUndoBefore);
            var endingAccAtJump = audio != null ? audio.EndingAcceptedCount : 0;
            c.JumpToSnapshot(danger.SnapshotId);
            yield return null;
            Check("jump-no-replay", Restored());
            Check("jump-no-replay-audio-no-ending-sting", audio != null && audio.EndingActive == null && audio.EndingAcceptedCount == endingAccAtJump);
            Rule(c,1,SubjSeatedGuest,CondIsRetainedCupOwner,ActBecomeNonexistent);
            c.SetNonexistentUnlock(true);
            c.SetGrayLN(true);
            var endingAccBeforeReenterEscape = audio != null ? audio.EndingAcceptedCount : 0;
            Ring();
            yield return null;
            Check("reenter-escape", film.Playing == Film.Escape);
            Check("escape-reenter-audio-sting-synced", audio != null && audio.EndingActive == "safe" && audio.EndingAcceptedCount == endingAccBeforeReenterEscape + 1);
            boot.Ui.PerformContinueExploring();
            Check("continue-mid-shot", c.Chapter.EndingAchieved && Restored());
            Check("continue-mid-shot-audio-no-errors", audio != null && audio.AudioErrorCount == 0 && audio.UnknownCueCount == 0);
            c.JumpToSnapshot(seated.SnapshotId);
            Ring();
            yield return null;
            var bellBeforeSpace = audio != null ? audio.BellAcceptedCount : 0;
            yield return Keypress(Key.Space);
            Check("space-no-extra-ring", Restored() && c.Current.Round == 8);
            Check("space-skip-no-extra-bell-sound", audio != null && audio.BellAcceptedCount == bellBeforeSpace);
            c.JumpToSnapshot(seated.SnapshotId);
            Ring();
            yield return null;
            var restartStoppedBefore = audio != null ? audio.StoppedVoicesByRestartCount : 0;
            yield return Keypress(Key.Backspace);
            Check("restart-mid-shot", c.Current.Round == 0 && Restored());
            Check("restart-mid-shot-audio-stops-ending-synced", audio != null && audio.EndingActive == null && !audio.AnomalyActive && audio.StoppedVoicesByRestartCount > restartStoppedBefore);
            Rule(c,1,SubjAnySeat,CondSeatEmpty,ActBecomeGuest);
            Rule(c,2,SubjGuestUnseatedSeat,CondNone,ActSeatAtSelf);
            Rule(c,3,SubjAnyCup,CondCupCorrespondsSeat,ActBelongSeatedGuest);
            Ring();
            Ring();
            yield return null;
            Check("sandbox-six", c.Chapter.SandboxComplete && !c.Chapter.StoryEnding && !c.Chapter.DangerousCompletion &&
                c.Cues.Has(CueKinds.SandboxCompleted) && Restored());
            Check("sandbox-audio-plays-without-cinematic-film", audio != null && film.Playing == Film.None && audio.EndingActive == "sandbox");
            yield return end;
            SaveFrame(Path.Combine(output, "Sandbox.jpg"));
            InputSystem.RemoveDevice(keyboard);
            report.Info($"CINEMATICS passed={report.Passed} failed={report.Failed}");
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report.Lines);
            Application.Quit(report.Failed == 0 ? 0 : 1);
        }
    }
}
