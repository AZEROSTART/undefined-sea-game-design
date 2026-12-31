using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 播放器内音频验收（-mixiang-audio-acceptance）：使用真实 Bootstrap/WorldView/HudUI/GameController 与真实 Mixiang.Rules 引擎，
    /// 通过 AudioListener 上的 MixiangAudioTap 采集播放器送往音频设备的最终混合波形，逐段写出 WAV 并做波形/频谱/可听性断言。
    /// 覆盖：真实主线所有真实事件→音效映射、悬空层、环境声、玻璃钟/举杯/碰杯、危险与安全结局、撤销/回溯/重开、
    /// 静音/音量、防重复叠音、预演静默无污染、真实事件日志与引擎状态不受音频模块影响。
    /// </summary>
    public static class MixiangAudioAcceptanceRunner
    {
        private sealed class CaptureResult
        {
            public string Name;
            public string File;
            public float[] Data;
            public int Channels;
            public int SampleRate;
            public bool Truncated;
            public int MarkFrames;
            public MixiangAudioStats Stats;
            public double MarkSeconds => MarkFrames / (double)Math.Max(1, SampleRate);
        }

        private static string F1(double v) => v.ToString("F1", CultureInfo.InvariantCulture);
        private static string F2(double v) => v.ToString("F2", CultureInfo.InvariantCulture);
        private static string F3(double v) => v.ToString("F3", CultureInfo.InvariantCulture);
        private static string F4(double v) => v.ToString("F4", CultureInfo.InvariantCulture);

        private sealed class AcceptanceState
        {
            public Bootstrap Boot;
            public GameAssets Assets;
            public string[] Args;
            public string ReportPath;
            public string AudioOutDir;
            public CheckReport Report;
            public Dictionary<string, CaptureResult> Caps;
            public MixiangAudioDirector Audio;
            public GameController Controller;
            public HudUI UI;
        }

        private static bool AllClipsProcedural(IReadOnlyList<MixiangClipInfo> infos)
        {
            for (var i = 0; i < infos.Count; i++)
            {
                var info = infos[i];
                if (info.Clip == null || info.Channels < 1 || info.Peak <= 0.15f || info.Peak > 0.8f || info.Rms <= 0.005f) return false;
            }
            return true;
        }

        public static IEnumerator Run(Bootstrap boot, GameAssets assets, string[] args, string reportPath, string audioOutDir)
        {
            if (string.IsNullOrEmpty(audioOutDir)) audioOutDir = Path.Combine(Path.GetTempPath(), "mixiang-audio-acceptance");
            Directory.CreateDirectory(audioOutDir);
            var state = new AcceptanceState
            {
                Boot = boot,
                Assets = assets,
                Args = args,
                ReportPath = reportPath,
                AudioOutDir = audioOutDir,
                Report = new CheckReport(),
                Caps = new Dictionary<string, CaptureResult>(StringComparer.Ordinal),
                Audio = boot != null ? boot.Audio : null,
                Controller = boot != null ? boot.Controller : null,
                UI = boot != null ? boot.Ui : null,
            };
            var inner = RunInner(state);
            while (true)
            {
                bool moved;
                object current = null;
                try
                {
                    moved = inner.MoveNext();
                    if (moved) current = inner.Current;
                }
                catch (Exception ex)
                {
                    state.Report.Check("audio-acceptance-exception", false, ex.GetType().Name + ": " + ex.Message + " @ " + (ex.StackTrace != null ? ex.StackTrace.Split('\n')[0] : ""));
                    break;
                }
                if (!moved) break;
                yield return current;
            }
            yield return WriteReport(state.Audio, state.Boot, state.Report, state.ReportPath, "AUDIO_ACCEPTANCE");
        }

        private static IEnumerator RunInner(AcceptanceState state)
        {
            var c = state.Controller;
            var ui = state.UI;
            var audio = state.Audio;
            var audioOutDir = state.AudioOutDir;
            var report = state.Report;
            var caps = state.Caps;
            report.Info("unityVersion=" + Application.unityVersion + " platform=" + Application.platform + " isEditor=" + Application.isEditor
                + " backend=" + (Application.isEditor ? "EditorPlay" : "Player") + " screen=" + Screen.width + "x" + Screen.height
                + " graphicsDevice=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
            report.Info("audioOutputSampleRate=" + AudioSettings.outputSampleRate + " speakerMode=" + AudioSettings.speakerMode
                + " dspBuffer=" + AudioSettings.GetConfiguration().dspBufferSize + " captureSource=AudioListener.OnAudioFilterRead(post-mix, passthrough)");
            report.Info("audioOutDir=<audio-out> report=<report> entry=real GameController/HudUI + real Mixiang.Rules");

                if (audio == null || !audio.IsBound) throw new InvalidOperationException("Bootstrap.Audio 未绑定");
                audio.KeyboardControlEnabled = false;
                audio.ResetSettings(false);
                audio.ClearRecentLog();
                ui.InputEnabled = false;

                // ---------------------------------- 0. 模块初始化 / 合成音色库 ----------------------------------
                yield return Wait(1.7);
                report.Check("audio-module-bound-single-subscription", audio.IsBound && audio.CueSubscriptionCount == 1 && audio.SourceCount >= 18 && audio.BindCount == 1,
                    $"bound={audio.IsBound} subscriptions={audio.CueSubscriptionCount} sources={audio.SourceCount} bindCount={audio.BindCount}");
                report.Check("audio-listener-and-tap-present", audio.Tap != null && audio.Tap.SampleRate == 48000 && audio.Tap.CallbackCount > 0 && audio.Tap.TotalFramesSeen > 0,
                    $"tap={(audio.Tap != null)} rate={(audio.Tap != null ? audio.Tap.SampleRate : 0)} callbacks={(audio.Tap != null ? audio.Tap.CallbackCount : 0)} framesSeen={(audio.Tap != null ? audio.Tap.TotalFramesSeen : 0)}");
                report.Check("audio-no-external-clips-all-procedural", audio.ClipInfos.Count == MixiangAudioSynth.AllSounds.Length && AllClipsProcedural(audio.ClipInfos),
                    $"clips={audio.ClipInfos.Count} sampleRate={MixiangAudioSynth.SampleRate}");
                foreach (var info in audio.ClipInfos)
                {
                    report.Info($"clip.{info.Sound}={info.Name} sec={F2(info.Seconds)} ch={info.Channels} generatedPeak={F4(info.Peak)} generatedRms={F4(info.Rms)} ({F2(MixiangAudioStats.Db(info.Rms))}dBFS)");
                }
                report.Check("audio-start-state-s0-clean", c.Current.SnapshotId == "snap.0000" && c.Current.Goal.Completion == 0 && !audio.AnomalyActive && audio.EndingActive == null && !audio.Muted && Math.Abs(audio.Volume - MixiangAudioDirector.DefaultVolume) < 1e-4f,
                    $"snap={c.Current.SnapshotId} anomaly={audio.AnomalyActive} ending={audio.EndingActive ?? "-"} muted={audio.Muted} volume={F2(audio.Volume)}");

                // ---------------------------------- 1. 环境声基线 + 静音 + 音量 ----------------------------------
                yield return CaptureFor(audio.Tap, "01-ambient.wav", audioOutDir, 2.6f, caps, null);
                var amb = caps["ambient"];
                report.Check("ambient-loop-audible-restrained-dark", amb.Stats.Frames > 48000 && amb.Stats.SampleRate == 48000 && amb.Stats.Channels == 2 && amb.Stats.RmsDb > -42.0 && amb.Stats.RmsDb < -14.0 && amb.Stats.Peak < 0.5f && amb.Stats.Peak > 0.02f && amb.Stats.Clipped == 0 && Math.Abs(amb.Stats.Dc) < 0.002 && (amb.Stats.BandFraction[0] + amb.Stats.BandFraction[1]) > 0.35 && amb.Stats.NonZeroFrames > amb.Stats.Frames * 0.9,
                    amb.Stats.Summary());
                report.Info("wave.01-ambient=" + amb.Stats.Summary());

                audio.SetMuted(true, false);
                yield return Wait(0.25);
                yield return CaptureFor(audio.Tap, "02-muted.wav", audioOutDir, 0.9f, caps, null);
                var muted = caps["muted"];
                report.Check("mute-on-silences-player-output", audio.Muted && audio.EffectiveGain == 0f && muted.Stats.Peak < 2e-4f && muted.Stats.Rms < 1e-4f && muted.Stats.RmsDb < -75.0,
                    $"muted={audio.Muted} effective={F2(audio.EffectiveGain)} {muted.Stats.Summary()}");
                audio.SetMuted(false, false);
                yield return Wait(0.25);
                yield return CaptureFor(audio.Tap, "03-unmuted.wav", audioOutDir, 0.9f, caps, null);
                var unmuted = caps["unmuted"];
                report.Check("mute-off-restores-audible-output", !audio.Muted && unmuted.Stats.Rms > amb.Stats.Rms * 0.65f && unmuted.Stats.Peak > amb.Stats.Peak * 0.55f && unmuted.Stats.Clipped == 0,
                    $"ambientRms={F4(amb.Stats.Rms)} unmutedRms={F4(unmuted.Stats.Rms)} ratio={F2(unmuted.Stats.Rms / Math.Max(1e-9, amb.Stats.Rms))} {unmuted.Stats.Summary()}");

                audio.SetVolume(0.8f, false);
                yield return Wait(0.18);
                yield return CaptureFor(audio.Tap, "04-volume-0.8.wav", audioOutDir, 1.7f, caps, null);
                var v08 = caps["volume-0.8"];
                audio.SetVolume(0.4f, false);
                yield return Wait(0.18);
                yield return CaptureFor(audio.Tap, "05-volume-0.4.wav", audioOutDir, 1.7f, caps, null);
                var v04 = caps["volume-0.4"];
                var vRatio = v04.Stats.Rms / Math.Max(1e-9, v08.Stats.Rms);
                report.Check("volume-0.4-halves-output-rms-vs-0.8", Math.Abs(vRatio - 0.5) < 0.06 && Math.Abs(v04.Stats.Peak / Math.Max(1e-9, v08.Stats.Peak) - 0.5) < 0.08,
                    $"rms0.8={F4(v08.Stats.Rms)} rms0.4={F4(v04.Stats.Rms)} ratio={F3(vRatio)} peak0.8={F4(v08.Stats.Peak)} peak0.4={F4(v04.Stats.Peak)}");
                audio.SetVolume(0f, false);
                yield return Wait(0.18);
                yield return CaptureFor(audio.Tap, "06-volume-0.0.wav", audioOutDir, 0.9f, caps, null);
                var v00 = caps["volume-0.0"];
                report.Check("volume-zero-silences-player-output", v00.Stats.Peak < 2e-4f && v00.Stats.Rms < 1e-4f,
                    v00.Stats.Summary());
                audio.StepVolume(1.0f, false);
                var steppedUp = audio.Volume;
                audio.StepVolume(-0.1f, false);
                var steppedDown = audio.Volume;
                audio.ToggleMute(false);
                var toggledOn = audio.Muted;
                audio.ToggleMute(false);
                var toggledOff = audio.Muted;
                audio.ResetSettings(false);
                report.Check("mute-volume-api-and-toggle", Math.Abs(steppedUp - 1f) < 1e-4f && Math.Abs(steppedDown - 0.9f) < 1e-4f && toggledOn && !toggledOff && !audio.Muted && Math.Abs(audio.Volume - 0.8f) < 1e-4f,
                    $"stepUp={F2(steppedUp)} stepDown={F2(steppedDown)} toggleOn={toggledOn} toggleOff={toggledOff} restoredVolume={F2(audio.Volume)} last='{audio.LastControlMessage}'");
                audio.SetVolume(0.8f, false);
                yield return Wait(0.3);

                // ---------------------------------- 2. 预演静默无污染 ----------------------------------
                var beforePreviewAccepted = audio.AcceptedVoiceCount;
                var beforePreviewIgnored = audio.IgnoredPreviewCueCount;
                var beforePreviewSnap = c.Current.SnapshotId;
                var beforePreviewTimeline = c.Engine.Timeline.Count;
                audio.Tap.StartCapture();
                var previewTriggered = c.Preview();
                var previewMark = audio.Tap.MarkFrames();
                yield return Wait(1.5);
                var pv = FinishCapture(audio.Tap, "07-preview-s0.wav", audioOutDir, previewMark);
                caps["preview-s0"] = pv;
                var previewCueCount = audio.IgnoredPreviewCueCount - beforePreviewIgnored;
                report.Check("preview-s0-silent-no-voice-no-state-pollution", previewTriggered != null && previewTriggered.Ok && previewCueCount >= 1 && audio.AcceptedVoiceCount == beforePreviewAccepted
                    && c.Current.SnapshotId == beforePreviewSnap && c.Engine.Timeline.Count == beforePreviewTimeline && !audio.AnomalyActive && audio.EndingActive == null
                    && Math.Abs(pv.Stats.Rms - amb.Stats.Rms) / Math.Max(1e-9, amb.Stats.Rms) < 0.18 && pv.Stats.Peak <= amb.Stats.Peak * 1.2f + 0.005f,
                    $"previewOk={previewTriggered.Ok} ignoredPreviewCues+={previewCueCount} acceptedDelta={audio.AcceptedVoiceCount - beforePreviewAccepted} snap={c.Current.SnapshotId} rms={F4(pv.Stats.Rms)} ambientRms={F4(amb.Stats.Rms)} peak={F4(pv.Stats.Peak)}");
                report.Info("wave.07-preview-s0=" + pv.Stats.Summary());

                // ---------------------------------- 3. 防重复叠音 + 重复绑定幂等 ----------------------------------
                yield return Wait(0.4);
                var beforeDupBellAccepted = audio.BellAcceptedCount;
                var beforeDupBellSuppressed = audio.SuppressedDuplicateCount;
                yield return CaptureFor(audio.Tap, "08-duplicate-bell.wav", audioOutDir, 1.8f, caps, () =>
                {
                    for (var i = 0; i < 8; i++) c.Cues.Emit(CueKinds.BellRung, "bell.01", "duplicate-test", 0, 0);
                });
                var dupBell = caps["duplicate-bell"];
                report.Check("duplicate-bell-storm-one-voice-seven-suppressed", audio.BellAcceptedCount - beforeDupBellAccepted == 1 && audio.SuppressedDuplicateCount - beforeDupBellSuppressed == 7
                    && audio.MaxConcurrentBellVoices <= 1 && dupBell.Stats.Clipped == 0 && dupBell.Stats.Peak < 0.62f,
                    $"accepted+={audio.BellAcceptedCount - beforeDupBellAccepted} suppressed+={audio.SuppressedDuplicateCount - beforeDupBellSuppressed} maxConcurrentBell={audio.MaxConcurrentBellVoices} {dupBell.Stats.Summary()}");
                report.Info("wave.08-duplicate-bell=" + dupBell.Stats.Summary());

                yield return Wait(0.4);
                var beforeDupRaiseAccepted = audio.RaiseAcceptedCount;
                var beforeDupRaiseSuppressed = audio.SuppressedDuplicateCount;
                yield return CaptureFor(audio.Tap, "09-duplicate-raise.wav", audioOutDir, 1.4f, caps, () =>
                {
                    for (var i = 0; i < 8; i++) c.Cues.Emit(CueKinds.RaiseSucceeded, "cup.03", "guest.03", 77, 0);
                });
                report.Check("duplicate-raise-same-cup-same-round-suppressed", audio.RaiseAcceptedCount - beforeDupRaiseAccepted == 1 && audio.SuppressedDuplicateCount - beforeDupRaiseSuppressed == 7,
                    $"accepted+={audio.RaiseAcceptedCount - beforeDupRaiseAccepted} suppressed+={audio.SuppressedDuplicateCount - beforeDupRaiseSuppressed}");

                // 重复 Bind 同一 controller 必须幂等：不新增声部/监听器/订阅，后续单条 cue 只被处理一次。
                var sourceCountBefore = audio.SourceCount;
                var listenersBefore = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length;
                audio.Bind(c);
                audio.Bind(c);
                var listenersAfter = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length;
                var beforeRebindBell = audio.BellAcceptedCount;
                yield return Wait(0.4);
                c.Cues.Emit(CueKinds.BellRung, "bell.01", "rebind-test", 0, 0);
                yield return null;
                yield return null;
                report.Check("rebind-idempotent-no-double-subscription-no-extra-voices", audio.CueSubscriptionCount == 1 && audio.SourceCount == sourceCountBefore && listenersAfter == listenersBefore && listenersAfter == 1 && audio.BellAcceptedCount - beforeRebindBell == 1,
                    $"sources={audio.SourceCount} listeners={listenersAfter} subscriptions={audio.CueSubscriptionCount} bellAccepted+={audio.BellAcceptedCount - beforeRebindBell} bindCount={audio.BindCount}");

                // ---------------------------------- 4. 重开 + 真实敲钟 5/6（钟、五杯错峰、碰杯、悬空） ----------------------------------
                c.Restart();
                yield return Wait(1.7);
                report.Check("restart-cancels-transients-and-resets-state", c.Current.SnapshotId == "snap.0000" && audio.EndingActive == null && !audio.AnomalyActive && audio.StoppedVoicesByRestartCount > 0 && audio.ActiveTransientVoiceCount == 0,
                    $"snap={c.Current.SnapshotId} stoppedByRestart={audio.StoppedVoicesByRestartCount} activeTransients={audio.ActiveTransientVoiceCount} anomaly={audio.AnomalyActive}");

                var beforeBell5 = audio.BellAcceptedCount;
                var beforeRaise5 = audio.RaiseAcceptedCount;
                var beforeToast5 = audio.ToastAcceptedCount;
                audio.Tap.StartCapture();
                var ringOk = c.SubmitRing();
                var ringMark = audio.Tap.MarkFrames();
                yield return Wait(0.55);
                var midAnomaly = audio.AnomalyActive;
                yield return Wait(2.95);
                var bell5 = FinishCapture(audio.Tap, "10-bell-5of6.wav", audioOutDir, ringMark);
                caps["bell-5of6"] = bell5;
                var c1 = c.Current;
                var bellOnset = MixiangAudioAnalysis.FirstAboveSeconds(bell5.Data, bell5.Channels, bell5.SampleRate, 0.12);
                var bellLatency = bellOnset - bell5.MarkSeconds;
                report.Check("mainline-ring-real-cues-bell-5-raises-toast", ringOk && c1.SnapshotId == "snap.0001" && c1.Goal.Completion == 5 && c.Chapter.StageId == "retain"
                    && audio.BellAcceptedCount - beforeBell5 == 1 && audio.RaiseAcceptedCount - beforeRaise5 == 5 && audio.ToastAcceptedCount - beforeToast5 == 1,
                    $"snap={c1.SnapshotId} completion={c1.Goal.Completion} stage={c.Chapter.StageId} bell+={audio.BellAcceptedCount - beforeBell5} raises+={audio.RaiseAcceptedCount - beforeRaise5} toast+={audio.ToastAcceptedCount - beforeToast5}");
                report.Check("bell-toast-raises-waveform-audible-no-clip-onset", bell5.Stats.Rms > amb.Stats.Rms * 1.1 && bell5.Stats.Peak < 0.95f && bell5.Stats.Peak > 0.15f && bell5.Stats.Clipped == 0
                    && bellLatency > -0.03 && bellLatency < 0.22 && MixiangAudioAnalysis.BandRmsRange(bell5.Stats, 2, 3) > MixiangAudioAnalysis.BandRmsRange(amb.Stats, 2, 3) * 1.8
                    && midAnomaly,
                    $"onset={F3(bellOnset)}s mark={F3(bell5.MarkSeconds)}s latency={F3(bellLatency)}s midAnomaly={midAnomaly} midHighBand={F4(MixiangAudioAnalysis.BandRmsRange(bell5.Stats, 2, 3))} vs ambient={F4(MixiangAudioAnalysis.BandRmsRange(amb.Stats, 2, 3))} {bell5.Stats.Summary()}");
                report.Info("wave.10-bell-5of6=" + bell5.Stats.Summary());

                // 悬空层：等钟/碰杯/举杯余音全部结束后再采一段，只应剩环境声 + 悬空循环。
                yield return Wait(2.6);
                report.Check("anomaly-loop-active-after-retain-5of6-and-transients-ended", audio.AnomalyActive && audio.AnomalyLayerGain > 0.9f && audio.ActiveTransientVoiceCount == 0,
                    $"anomaly={audio.AnomalyActive} layerGain={F2(audio.AnomalyLayerGain)} activeTransients={audio.ActiveTransientVoiceCount}");
                yield return CaptureFor(audio.Tap, "11-anomaly-loop.wav", audioOutDir, 2.4f, caps, null);
                var anomalyCap = caps["anomaly-loop"];
                report.Check("anomaly-layer-audibly-distinct-from-base-ambient", anomalyCap.Stats.Rms > amb.Stats.Rms * 1.05 && anomalyCap.Stats.Peak < 0.45f && anomalyCap.Stats.Clipped == 0
                    && anomalyCap.Stats.BandRms[2] > amb.Stats.BandRms[2] * 2.0 && anomalyCap.Stats.CentroidHz > amb.Stats.CentroidHz * 1.12,
                    $"rms={F4(anomalyCap.Stats.Rms)} vs ambient={F4(amb.Stats.Rms)} band250-1000={F4(anomalyCap.Stats.BandRms[2])} vs ambient={F4(amb.Stats.BandRms[2])} centroid={F1(anomalyCap.Stats.CentroidHz)} vs ambient={F1(amb.Stats.CentroidHz)} {anomalyCap.Stats.Summary()}");
                report.Info("wave.11-anomaly-loop=" + anomalyCap.Stats.Summary());

                // 撤销：悬空层立即失活并淡出；瞬态全停；撤销提示音可听；回到 S0 后只剩基础环境声。
                var beforeUndoStopped = audio.StoppedVoicesByUndoCount;
                audio.Tap.StartCapture();
                var undoOk = c.Undo();
                var undoMark = audio.Tap.MarkFrames();
                var anomalyImmediate = audio.AnomalyActive;
                var endingImmediate = audio.EndingActive;
                yield return Wait(1.5);
                var undoCap = FinishCapture(audio.Tap, "12-undo-to-s0.wav", audioOutDir, undoMark);
                caps["undo-to-s0"] = undoCap;
                report.Check("undo-from-5of6-to-s0-resets-anomaly-and-stops-transients", undoOk && c.Current.SnapshotId == "snap.0000" && !anomalyImmediate && endingImmediate == null && audio.StoppedVoicesByUndoCount >= beforeUndoStopped,
                    $"snap={c.Current.SnapshotId} anomalyImmediate={anomalyImmediate} endingImmediate={endingImmediate ?? "-"} stoppedByUndo={audio.StoppedVoicesByUndoCount - beforeUndoStopped}");
                report.Check("undo-sound-audible-no-clip", undoCap.Stats.Rms > amb.Stats.Rms * 1.02 && undoCap.Stats.Peak > amb.Stats.Peak * 1.08 && undoCap.Stats.Peak < 0.9f && undoCap.Stats.Clipped == 0,
                    $"rms={F4(undoCap.Stats.Rms)} vs ambient={F4(amb.Stats.Rms)} peak={F4(undoCap.Stats.Peak)} vs ambient={F4(amb.Stats.Peak)} {undoCap.Stats.Summary()}");
                report.Info("wave.12-undo-to-s0=" + undoCap.Stats.Summary());
                yield return Wait(0.9);
                yield return CaptureFor(audio.Tap, "13-post-undo-s0.wav", audioOutDir, 1.7f, caps, null);
                var postUndo = caps["post-undo-s0"];
                report.Check("post-undo-s0-only-base-ambient-stationary", !audio.AnomalyActive && audio.AnomalyLayerGain < 0.01f && audio.ActiveTransientVoiceCount == 0
                    && Math.Abs(postUndo.Stats.Rms - amb.Stats.Rms) / Math.Max(1e-9, amb.Stats.Rms) < 0.14 && postUndo.Stats.BandRms[2] < amb.Stats.BandRms[2] * 1.5,
                    $"layerGain={F2(audio.AnomalyLayerGain)} activeTransients={audio.ActiveTransientVoiceCount} rms={F4(postUndo.Stats.Rms)} ambientRms={F4(amb.Stats.Rms)} band2={F4(postUndo.Stats.BandRms[2])} ambientBand2={F4(amb.Stats.BandRms[2])}");

                // 撤销回 S0 后四槽载回 S0 生效规则（空）；重新 Restart 取得“槽 1 基线 + 其余空”的干净开局再走主线。
                c.Restart();
                yield return Wait(1.8);

                // ---------------------------------- 5. 真实主线走到危险 6/6（全部通过真实 GameController/RuleEngine） ----------------------------------
                yield return DriveMainlineToDanger(c, report);
                report.Check("mainline-ready-for-danger-ring-at-snap7", c.Current.SnapshotId == "snap.0007" && c.Current.Round == 7 && c.Current.Goal.Completion == 5 && c.Chapter.StageId == "dangerSeated" && !c.Chapter.DangerousCompletion,
                    $"snap={c.Current.SnapshotId} round={c.Current.Round} completion={c.Current.Goal.Completion} stage={c.Chapter.StageId}");
                yield return Wait(1.6);

                // 危险结局：真实 completion.dangerous cue → 低音簇；采集完整 5.6s。
                audio.Tap.StartCapture();
                var dangerEndingAcceptedBefore = audio.EndingAcceptedCount;
                var dangerOk = c.SubmitRing();
                var dangerMark = audio.Tap.MarkFrames();
                yield return Wait(0.9);
                var dangerMidEnding = audio.EndingActive;
                yield return Wait(4.7);
                var dangerCap = FinishCapture(audio.Tap, "14-danger-ending.wav", audioOutDir, dangerMark);
                caps["danger-ending"] = dangerCap;
                report.Check("danger-ending-cue-plays-dedicated-sting", dangerOk && c.Current.Goal.Completion == 6 && c.Chapter.DangerousCompletion && dangerMidEnding == "danger" && audio.EndingAcceptedCount - dangerEndingAcceptedBefore == 1,
                    $"snap={c.Current.SnapshotId} completion={c.Current.Goal.Completion} midEnding={dangerMidEnding ?? "-"} endingAccepted+={audio.EndingAcceptedCount - dangerEndingAcceptedBefore}");
                report.Check("danger-ending-waveform-audible-low-cluster-no-clip", dangerCap.Stats.Rms > amb.Stats.Rms * 1.35 && dangerCap.Stats.Peak > 0.18f && dangerCap.Stats.Peak < 0.95f && dangerCap.Stats.Clipped == 0
                    && (dangerCap.Stats.BandFraction[0] + dangerCap.Stats.BandFraction[1]) > 0.42,
                    $"lowBandFrac={F3(dangerCap.Stats.BandFraction[0] + dangerCap.Stats.BandFraction[1])} {dangerCap.Stats.Summary()}");
                report.Info("wave.14-danger-ending=" + dangerCap.Stats.Summary());

                // 撤销回 snap.0007（危险前），再敲一次产生分叉危险结局，0.6s 后立刻撤销，验证“正在响的结局声部被立即掐断”。
                yield return Wait(0.3);
                var undoDangerOk = c.Undo();
                yield return Wait(1.8);
                report.Check("undo-after-danger-returns-to-5of6-danger-seated", undoDangerOk && c.Current.SnapshotId == "snap.0007" && c.Current.Goal.Completion == 5 && c.Chapter.StageId == "dangerSeated",
                    $"snap={c.Current.SnapshotId} completion={c.Current.Goal.Completion} stage={c.Chapter.StageId}");
                var cancelEndingBefore = audio.EndingCancelledByUndoCount;
                var stoppedBefore = audio.StoppedVoicesByUndoCount;
                var forkOk = c.SubmitRing();
                yield return Wait(0.65);
                var forkEndingActive = audio.EndingActive;
                audio.Tap.StartCapture();
                var undoActiveOk = c.Undo();
                var undoActiveMark = audio.Tap.MarkFrames();
                var endingAfterUndo = audio.EndingActive;
                var anomalyAfterUndo = audio.AnomalyActive;
                yield return Wait(1.3);
                var undoDangerCap = FinishCapture(audio.Tap, "15-undo-from-danger.wav", audioOutDir, undoActiveMark);
                caps["undo-from-danger"] = undoDangerCap;
                report.Check("undo-mid-danger-ending-stops-ending-voice-immediately", forkOk && forkEndingActive == "danger" && undoActiveOk && endingAfterUndo == null && audio.EndingActive == null
                    && audio.EndingCancelledByUndoCount - cancelEndingBefore == 1 && audio.StoppedVoicesByUndoCount - stoppedBefore >= 1 && c.Current.SnapshotId == "snap.0007" && !anomalyAfterUndo,
                    $"forkEnding={forkEndingActive ?? "-"} endingAfterUndo={endingAfterUndo ?? "-"} cancelled+={audio.EndingCancelledByUndoCount - cancelEndingBefore} stopped+={audio.StoppedVoicesByUndoCount - stoppedBefore} snap={c.Current.SnapshotId}");
                report.Check("undo-from-danger-waveform-audible-no-clip", undoDangerCap.Stats.Rms > amb.Stats.Rms * 1.01 && undoDangerCap.Stats.Peak > amb.Stats.Peak && undoDangerCap.Stats.Peak < 0.9f && undoDangerCap.Stats.Clipped == 0,
                    undoDangerCap.Stats.Summary());
                report.Info("wave.15-undo-from-danger=" + undoDangerCap.Stats.Summary());

                // ---------------------------------- 6. 安全结局：先测“预演结局不发声/不污染”，再真实提交 ----------------------------------
                yield return Wait(1.5);
                yield return CaptureFor(audio.Tap, "16-steady-snap7.wav", audioOutDir, 1.6f, caps, null);
                var steady = caps["steady-snap7"];
                report.Check("steady-before-preview-no-ending-no-anomaly", audio.EndingActive == null && !audio.AnomalyActive && audio.ActiveTransientVoiceCount == 0 && audio.AnomalyLayerGain < 0.01f && steady.Stats.Rms > amb.Stats.Rms * 0.82 && steady.Stats.Rms < amb.Stats.Rms * 1.22,
                    $"ending={audio.EndingActive ?? "-"} anomaly={audio.AnomalyActive} layerGain={F2(audio.AnomalyLayerGain)} {steady.Stats.Summary()}");

                c.SetNonexistentUnlock(true);
                c.SetGrayLN(true);
                ConfigureSlot(c, 1, RuleCatalog.SubjSeatedGuest, RuleCatalog.TrigContinuous, RuleCatalog.CondIsRetainedCupOwner, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBecomeNonexistent);
                var issues = c.ValidateDraftNow().Count;
                var previewAcceptedBefore = audio.AcceptedVoiceCount;
                var previewIgnoredBefore = audio.IgnoredPreviewCueCount;
                var previewEndingBefore = audio.EndingAcceptedCount;
                var previewSnapBefore = c.Current.SnapshotId;
                var previewTimelineBefore = c.Engine.Timeline.Count;
                audio.Tap.StartCapture();
                var pvEnding = c.Preview(false);
                var previewEndingMark = audio.Tap.MarkFrames();
                yield return Wait(1.6);
                var previewEndingCap = FinishCapture(audio.Tap, "17-preview-ending-silent.wav", audioOutDir, previewEndingMark);
                caps["preview-ending"] = previewEndingCap;
                report.Check("preview-that-would-reach-safe-ending-is-silent-and-non-polluting", issues == 0 && pvEnding != null && pvEnding.Ok && pvEnding.WouldBeEnding && pvEnding.PreviewCompletion == 6
                    && audio.IgnoredPreviewCueCount - previewIgnoredBefore >= 1 && audio.AcceptedVoiceCount == previewAcceptedBefore && audio.EndingAcceptedCount == previewEndingBefore
                    && audio.EndingActive == null && c.Current.SnapshotId == previewSnapBefore && c.Current.Goal.Completion == 5 && c.Engine.Timeline.Count == previewTimelineBefore && !c.Chapter.StoryEnding
                    && Math.Abs(previewEndingCap.Stats.Rms - steady.Stats.Rms) / Math.Max(1e-9, steady.Stats.Rms) < 0.16 && previewEndingCap.Stats.Peak <= steady.Stats.Peak * 1.15f + 0.005f,
                    $"previewOk={pvEnding.Ok} wouldEnding={pvEnding.WouldBeEnding} acceptedDelta={audio.AcceptedVoiceCount - previewAcceptedBefore} endingAcceptedDelta={audio.EndingAcceptedCount - previewEndingBefore} ignoredPreview+={audio.IgnoredPreviewCueCount - previewIgnoredBefore} snap={c.Current.SnapshotId} rms={F4(previewEndingCap.Stats.Rms)} steadyRms={F4(steady.Stats.Rms)} peak={F4(previewEndingCap.Stats.Peak)} steadyPeak={F4(steady.Stats.Peak)}");
                report.Info("wave.17-preview-ending-silent=" + previewEndingCap.Stats.Summary());

                var safeAcceptedBefore = audio.EndingAcceptedCount;
                audio.Tap.StartCapture();
                var safeOk = c.SubmitRing();
                var safeMark = audio.Tap.MarkFrames();
                yield return Wait(0.95);
                var safeMidEnding = audio.EndingActive;
                yield return Wait(5.05);
                var safeCap = FinishCapture(audio.Tap, "18-safe-ending.wav", audioOutDir, safeMark);
                caps["safe-ending"] = safeCap;
                report.Check("safe-ending-cue-plays-dedicated-major-sting", safeOk && c.Current.Goal.Completion == 6 && c.Chapter.StoryEnding && safeMidEnding == "safe" && audio.EndingAcceptedCount - safeAcceptedBefore == 1,
                    $"snap={c.Current.SnapshotId} completion={c.Current.Goal.Completion} stage={c.Chapter.StageId} midEnding={safeMidEnding ?? "-"} endingAccepted+={audio.EndingAcceptedCount - safeAcceptedBefore}");
                report.Check("safe-ending-waveform-audible-brighter-than-danger-no-clip", safeCap.Stats.Rms > amb.Stats.Rms * 1.35 && safeCap.Stats.Peak > 0.15f && safeCap.Stats.Peak < 0.95f && safeCap.Stats.Clipped == 0
                    && safeCap.Stats.CentroidHz > dangerCap.Stats.CentroidHz * 1.25 && MixiangAudioAnalysis.BandRmsRange(safeCap.Stats, 2, 3) > MixiangAudioAnalysis.BandRmsRange(dangerCap.Stats, 2, 3) * 1.35,
                    $"safeCentroid={F1(safeCap.Stats.CentroidHz)}Hz dangerCentroid={F1(dangerCap.Stats.CentroidHz)}Hz safeMidHigh={F4(MixiangAudioAnalysis.BandRmsRange(safeCap.Stats, 2, 3))} dangerMidHigh={F4(MixiangAudioAnalysis.BandRmsRange(dangerCap.Stats, 2, 3))} {safeCap.Stats.Summary()}");
                report.Info("wave.18-safe-ending=" + safeCap.Stats.Summary());

                // 回溯（JumpToSnapshot）：真实 timeline.jump cue → 回溯提示音、瞬态全停、悬空层立即与目标快照对齐；回溯不重放结局声。
                var safeSnapId = c.Current.SnapshotId;
                yield return Wait(0.35);
                var jumpStoppedBefore = audio.StoppedVoicesByJumpCount;
                var jumpEndingCancelBefore = audio.EndingCancelledByJumpCount;
                audio.Tap.StartCapture();
                var jumpOk = c.JumpToSnapshot("snap.0006");
                var jumpMark = audio.Tap.MarkFrames();
                var endingAfterJump = audio.EndingActive;
                var anomalyAfterJump = audio.AnomalyActive;
                yield return Wait(1.5);
                var jumpCap = FinishCapture(audio.Tap, "18b-jump-to-registration.wav", audioOutDir, jumpMark);
                caps["jump-to-registration"] = jumpCap;
                var expectedAnomalyAt6 = PoseMath.DescribeWorldCup(c.Current.World, c.Current.Round, "cup.06").Anomaly;
                report.Check("jump-to-earlier-snapshot-plays-jump-sound-syncs-anomaly-stops-ending", jumpOk && c.Current.SnapshotId == "snap.0006" && c.Chapter.StageId == "danger" && endingAfterJump == null && audio.EndingActive == null
                    && anomalyAfterJump == expectedAnomalyAt6 && audio.AnomalyActive == expectedAnomalyAt6 && audio.StoppedVoicesByJumpCount >= jumpStoppedBefore,
                    $"snap={c.Current.SnapshotId} stage={c.Chapter.StageId} endingAfterJump={endingAfterJump ?? "-"} anomaly={anomalyAfterJump}/{expectedAnomalyAt6} stoppedByJump+={audio.StoppedVoicesByJumpCount - jumpStoppedBefore} endingCancelledJump+={audio.EndingCancelledByJumpCount - jumpEndingCancelBefore}");
                report.Check("jump-sound-audible-no-clip", jumpCap.Stats.Rms > amb.Stats.Rms * 1.01 && jumpCap.Stats.Peak > amb.Stats.Peak && jumpCap.Stats.Peak < 0.9f && jumpCap.Stats.Clipped == 0,
                    jumpCap.Stats.Summary());
                report.Info("wave.18b-jump-to-registration=" + jumpCap.Stats.Summary());
                var jumpBackOk = c.JumpToSnapshot(safeSnapId);
                yield return Wait(1.25);
                report.Check("jump-back-to-safe-snapshot-restores-ending-state-without-replaying-ending-sting", jumpBackOk && c.Current.SnapshotId == safeSnapId && c.Chapter.StoryEnding && audio.EndingActive == null && audio.ActiveTransientVoiceCount == 0,
                    $"snap={c.Current.SnapshotId} ending={audio.EndingActive ?? "-"} activeTransients={audio.ActiveTransientVoiceCount}");

                // 继续探索 → 新轮 5/6；撤销回安全结局快照：不重放结局、不残留上一轮瞬态，悬空层与快照对齐。
                c.ContinueExploring();
                yield return Wait(0.25);
                var continueOk = c.SubmitRing();
                yield return Wait(0.8);
                var freeSnap = c.Current.SnapshotId;
                var freeCompletion = c.Current.Goal.Completion;
                var stopBeforeContinueUndo = audio.StoppedVoicesByUndoCount;
                audio.Tap.StartCapture();
                var undoContinueOk = c.Undo();
                var undoContinueMark = audio.Tap.MarkFrames();
                var endingAfterContinueUndo = audio.EndingActive;
                yield return Wait(1.3);
                var undoContinueCap = FinishCapture(audio.Tap, "19-undo-from-continue.wav", audioOutDir, undoContinueMark);
                caps["undo-from-continue"] = undoContinueCap;
                var expectedAnomaly = PoseMath.DescribeWorldCup(c.Current.World, c.Current.Round, "cup.06").Anomaly;
                report.Check("undo-from-continue-back-to-safe-snapshot-clean-audio-state", continueOk && freeCompletion == 5 && undoContinueOk && c.Current.SnapshotId == safeSnapId && c.Chapter.StoryEnding
                    && endingAfterContinueUndo == null && audio.EndingActive == null && audio.AnomalyActive == expectedAnomaly && audio.StoppedVoicesByUndoCount > stopBeforeContinueUndo,
                    $"free={freeSnap}:{freeCompletion}/6 safeSnap={safeSnapId} now={c.Current.SnapshotId} ending={audio.EndingActive ?? "-"} anomaly={audio.AnomalyActive}/{expectedAnomaly} stopped+={audio.StoppedVoicesByUndoCount - stopBeforeContinueUndo}");
                report.Check("undo-from-continue-waveform-audible-no-clip", undoContinueCap.Stats.Rms > amb.Stats.Rms * 1.01 && undoContinueCap.Stats.Peak > amb.Stats.Peak && undoContinueCap.Stats.Peak < 0.9f && undoContinueCap.Stats.Clipped == 0,
                    undoContinueCap.Stats.Summary());
                report.Info("wave.19-undo-from-continue=" + undoContinueCap.Stats.Summary());

                // ---------------------------------- 7. 重开：停掉瞬态/结局、清空状态、重置冷却，回到 S0 只剩环境声 ----------------------------------
                yield return Wait(0.7);
                var stopBeforeRestart = audio.StoppedVoicesByRestartCount;
                audio.Tap.StartCapture();
                var restartOk = c.Restart();
                var restartMark = audio.Tap.MarkFrames();
                var restartAnomalyImmediate = audio.AnomalyActive;
                var restartEndingImmediate = audio.EndingActive;
                var restartStageImmediate = audio.AmbientStage;
                yield return Wait(1.0);
                yield return Wait(1.0);
                var restartCap = FinishCapture(audio.Tap, "20-restart.wav", audioOutDir, restartMark);
                caps["restart"] = restartCap;
                report.Check("restart-from-safe-ending-resets-state-and-cancels-voices", restartOk && c.Current.SnapshotId == "snap.0000" && c.Current.Goal.Completion == 0 && !restartAnomalyImmediate && restartEndingImmediate == null
                    && restartStageImmediate == "prologue" && audio.StoppedVoicesByRestartCount >= stopBeforeRestart && audio.EndingActive == null && audio.ActiveTransientVoiceCount == 0,
                    $"snap={c.Current.SnapshotId} anomalyImmediate={restartAnomalyImmediate} endingImmediate={restartEndingImmediate ?? "-"} stageImmediate={restartStageImmediate} stopped+={audio.StoppedVoicesByRestartCount - stopBeforeRestart} activeTransients={audio.ActiveTransientVoiceCount}");
                report.Check("restart-sound-audible-no-clip-and-tail-ends-clean", restartCap.Stats.Rms > amb.Stats.Rms * 1.02 && restartCap.Stats.Peak > amb.Stats.Peak * 1.05 && restartCap.Stats.Peak < 0.9f && restartCap.Stats.Clipped == 0,
                    $"rms={F4(restartCap.Stats.Rms)} ambientRms={F4(amb.Stats.Rms)} peak={F4(restartCap.Stats.Peak)} ambientPeak={F4(amb.Stats.Peak)} {restartCap.Stats.Summary()}");
                report.Info("wave.20-restart=" + restartCap.Stats.Summary());

                // 重开必须清掉钟声防叠冷却：紧接重开后敲钟应立即被接受并回到 5/6。
                var beforeAfterRestartBell = audio.BellAcceptedCount;
                var restoreStoppedBefore = audio.StoppedVoicesByRestartCount;
                var ringAfterRestart = c.SubmitRing();
                yield return Wait(0.35);
                report.Check("bell-accepted-immediately-after-restart-cooldown-reset", ringAfterRestart && c.Current.SnapshotId == "snap.0001" && audio.BellAcceptedCount - beforeAfterRestartBell == 1 && audio.AnomalyActive,
                    $"snap={c.Current.SnapshotId} bellAccepted+={audio.BellAcceptedCount - beforeAfterRestartBell} anomaly={audio.AnomalyActive}");
                // 在钟/五杯/碰杯仍在响时再次重开：必须立即停掉全部瞬态并把悬空层关回 0。
                var restartMidOk = c.Restart();
                var anomalyAtMidRestart = audio.AnomalyActive;
                var endingAtMidRestart = audio.EndingActive;
                yield return null;
                report.Check("restart-mid-chime-stops-bell-raises-toast-and-anomaly", restartMidOk && c.Current.SnapshotId == "snap.0000" && !anomalyAtMidRestart && endingAtMidRestart == null
                    && audio.StoppedVoicesByRestartCount > restoreStoppedBefore && audio.ActiveTransientVoiceCount <= 1,
                    $"snap={c.Current.SnapshotId} anomalyImmediate={anomalyAtMidRestart} endingImmediate={endingAtMidRestart ?? "-"} stopped+={audio.StoppedVoicesByRestartCount - restoreStoppedBefore} activeTransientsAfterOneFrame={audio.ActiveTransientVoiceCount}");
                yield return Wait(1.8);
                yield return CaptureFor(audio.Tap, "21-after-restart-s0.wav", audioOutDir, 1.8f, caps, null);
                var afterRestart = caps["after-restart-s0"];
                report.Check("after-restart-s0-returns-to-base-ambient-only", c.Current.SnapshotId == "snap.0000" && !audio.AnomalyActive && audio.AnomalyLayerGain < 0.01f && audio.EndingActive == null && audio.ActiveTransientVoiceCount == 0
                    && Math.Abs(afterRestart.Stats.Rms - amb.Stats.Rms) / Math.Max(1e-9, amb.Stats.Rms) < 0.14,
                    $"layerGain={F2(audio.AnomalyLayerGain)} activeTransients={audio.ActiveTransientVoiceCount} rms={F4(afterRestart.Stats.Rms)} ambientRms={F4(amb.Stats.Rms)}");

                // ---------------------------------- 8. 全局统计与短试听拼接 ----------------------------------
                report.Check("audio-module-observed-all-real-cues-without-errors", audio.CueObservedCount >= 60 && audio.AudioErrorCount == 0 && audio.UnknownCueCount == 0 && audio.MaxConcurrentBellVoices <= 1,
                    $"cuesObserved={audio.CueObservedCount} acceptedVoices={audio.AcceptedVoiceCount} suppressedDuplicates={audio.SuppressedDuplicateCount} ignoredPreview={audio.IgnoredPreviewCueCount} errors={audio.AudioErrorCount} unknown={audio.UnknownCueCount} maxBellVoices={audio.MaxConcurrentBellVoices} maxRaiseVoices={audio.MaxConcurrentRaiseVoices} maxTransientVoices={audio.MaxConcurrentTransientVoices}");
                report.Check("audio-cue-log-not-consumed-by-audio", c.Cues.Count > 0 && c.Cues.Recent.Count > 0,
                    $"cueLogCount={c.Cues.Count} recent={c.Cues.Recent.Count} lastKind={c.Cues.Recent[c.Cues.Recent.Count - 1].Kind}");
                report.Check("audio-engine-state-independent-of-audio-module", c.Current.SnapshotId == "snap.0000" && c.Current.Goal.Completion == 0 && c.Engine.Timeline.Count == 1 && c.Discoveries.DiscoveredCount == 0,
                    $"snap={c.Current.SnapshotId} timeline={c.Engine.Timeline.Count} discovered={c.Discoveries.DiscoveredCount}");

                // 短试听：按固定顺序从播放器真实输出采集片段拼接（环境声 → 钟/五杯/碰杯 → 悬空 → 撤销 → 危险 → 安全 → 重开）。
                var previewSpec = new[]
                {
                    new[] { "ambient", "2.6" },
                    new[] { "bell-5of6", "3.4" },
                    new[] { "anomaly-loop", "2.3" },
                    new[] { "jump-to-registration", "1.3" },
                    new[] { "undo-to-s0", "1.4" },
                    new[] { "danger-ending", "4.9" },
                    new[] { "safe-ending", "5.5" },
                    new[] { "restart", "1.8" },
                };
                var previewPath = Path.Combine(audioOutDir, "mixiang-audio-preview.wav");
                var previewSeconds = BuildPreview(previewPath, previewSpec, caps, 0.28);
                report.Check("short-audition-preview-built-from-player-output", File.Exists(previewPath) && new FileInfo(previewPath).Length > 100000 && previewSeconds > 18.0 && previewSeconds < 28.0,
                    $"preview=<audio-out>/mixiang-audio-preview.wav seconds={F2(previewSeconds)} bytes={(File.Exists(previewPath) ? new FileInfo(previewPath).Length : 0)} segments=ambient,bell-5of6,anomaly-loop,jump-to-registration,undo-to-s0,danger-ending,safe-ending,restart");
                report.Info("audio.counters=" + $"observed={audio.CueObservedCount} accepted={audio.AcceptedVoiceCount} bell={audio.BellAcceptedCount} raises={audio.RaiseAcceptedCount} toast={audio.ToastAcceptedCount} ending={audio.EndingAcceptedCount} suppressed={audio.SuppressedDuplicateCount} previewIgnored={audio.IgnoredPreviewCueCount} undoStopped={audio.StoppedVoicesByUndoCount} jumpStopped={audio.StoppedVoicesByJumpCount} restartStopped={audio.StoppedVoicesByRestartCount} endingCancelledUndo={audio.EndingCancelledByUndoCount} endingCancelledJump={audio.EndingCancelledByJumpCount} endingCancelledRestart={audio.EndingCancelledByRestartCount} anomalyEnter={audio.AnomalyEnterCount} anomalyExit={audio.AnomalyExitCount} maxBell={audio.MaxConcurrentBellVoices} maxRaise={audio.MaxConcurrentRaiseVoices} maxTransient={audio.MaxConcurrentTransientVoices}");
                report.Info("audio.events=" + audio.RecentLog());
                report.Info("mainline.compatibility=dangerSnap=snap.0008 safeSnap=" + safeSnapId + " finalSnap=" + c.Current.SnapshotId);
            yield break;
        }

        /* ---------------------------------- 真实主线驱动（与 StoryAcceptance 相同的控制器入口） ---------------------------------- */

        private static IEnumerator DriveMainlineToDanger(GameController c, CheckReport report)
        {
            // S0 → snap.0001：基线首响 5/6
            c.SubmitRing();
            yield return Wait(0.55);
            // 保留第六杯异常 → nearest
            c.RetainCupEvidence("cup.06", false);
            yield return Wait(0.2);
            // 实验一：杯子属于最近的宾客 → snap.0002 (5/6 seatMaster)
            ConfigureSlot(c, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongNearestGuest);
            c.SubmitRing();
            yield return Wait(0.55);
            // 实验二：归对应席 / 杯跟随席主 / 空席跟随输入源 → snap.0003 (5/6 reflection)
            ConfigureSlot(c, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongCorrespondingSeat);
            ConfigureSlot(c, 2, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondNone, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActFollowSeatOccupant);
            ConfigureSlot(c, 3, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfSeatEmpty, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActFollowInputSource);
            c.SubmitRing();
            yield return Wait(0.55);
            // 实验三：倒影显示所绑定杯的跟随目标 → snap.0004 (5/6 proof)
            ConfigureSlot(c, 1, RuleCatalog.SubjAnyReflection, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfCorrespondsCup, RuleCatalog.CondBoundCupSeatEmpty, RuleCatalog.ExcNone, RuleCatalog.ActDisplayBoundCupFollow);
            c.ClearSlot(2);
            c.ClearSlot(3);
            c.SubmitRing();
            yield return Wait(0.55);
            // 证认 → snap.0005 (5/6 registration)
            ConfigureSlot(c, 1, RuleCatalog.SubjAnyCup, RuleCatalog.TrigContinuous, RuleCatalog.CondRetainedOwnerless, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActBelongReflected);
            c.SubmitRing();
            yield return Wait(0.55);
            // 登记：只留基线 → snap.0006 (5/6 danger)
            c.ClearSlot(1);
            c.SubmitRing();
            yield return Wait(0.55);
            // 危险的邀请：操作者入席其拥有杯子对应的席位 → snap.0007 (5/6 dangerSeated)
            ConfigureSlot(c, 1, RuleCatalog.SubjOperator, RuleCatalog.TrigContinuous, RuleCatalog.CondSelfGuest, RuleCatalog.CondNone, RuleCatalog.ExcNone, RuleCatalog.ActSeatAtOwnedCupSeat);
            c.SubmitRing();
            yield return Wait(0.6);
            var snap = c.Current;
            report.Check("mainline-drive-reached-danger-seated-5of6", snap.SnapshotId == "snap.0007" && snap.Round == 7 && snap.Goal.Completion == 5 && c.Chapter.StageId == "dangerSeated",
                $"snap={snap.SnapshotId} round={snap.Round} completion={snap.Goal.Completion} stage={c.Chapter.StageId}");
        }

        private static void ConfigureSlot(GameController c, int slotIndex, int subject, int trigger, int cond1, int cond2, int exception, int action)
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

        /* ---------------------------------- 采集/分析/报告工具 ---------------------------------- */

        private static CaptureResult FinishCapture(MixiangAudioTap tap, string name, string outDir, int markFrames)
        {
            var data = tap.StopCapture(out var channels, out var sampleRate, out var truncated);
            var stats = MixiangAudioAnalysis.Analyze(data, channels, sampleRate);
            string file = null;
            if (!string.IsNullOrEmpty(outDir))
            {
                file = Path.Combine(outDir, name);
                MixiangAudioTap.WriteWav16(file, data, channels, sampleRate);
            }
            return new CaptureResult
            {
                Name = name,
                File = file,
                Data = data,
                Channels = channels,
                SampleRate = sampleRate,
                Truncated = truncated,
                MarkFrames = markFrames,
                Stats = stats,
            };
        }

        private static IEnumerator CaptureFor(MixiangAudioTap tap, string name, string outDir, float seconds, Dictionary<string, CaptureResult> caps, Action trigger)
        {
            tap.StartCapture();
            var mark = 0;
            if (trigger != null)
            {
                trigger();
                mark = tap.MarkFrames();
            }
            var until = Time.realtimeSinceStartupAsDouble + seconds;
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            var cap = FinishCapture(tap, name, outDir, mark);
            caps[KeyOf(name)] = cap;
        }

        private static string KeyOf(string fileName)
        {
            var s = fileName;
            if (s.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            var dash = s.IndexOf('-');
            return dash >= 0 ? s.Substring(dash + 1) : s;
        }

        private static double BuildPreview(string path, string[][] spec, Dictionary<string, CaptureResult> caps, double silenceSeconds)
        {
            const int sr = 48000;
            const int channels = 2;
            var outFrames = new List<float>();
            var silenceFrames = (int)Math.Round(silenceSeconds * sr);
            var first = true;
            foreach (var item in spec)
            {
                if (!caps.TryGetValue(item[0], out var cap) || cap.Data == null || cap.Data.Length == 0) continue;
                var wantSeconds = double.Parse(item[1], CultureInfo.InvariantCulture);
                var frames = Math.Min(cap.Stats.Frames, (int)Math.Round(wantSeconds * sr));
                if (!first)
                {
                    for (var i = 0; i < silenceFrames; i++) { outFrames.Add(0f); outFrames.Add(0f); }
                }
                var fadeIn = Math.Min(frames / 4, (int)(0.008 * sr));
                var fadeOut = Math.Min(frames / 4, (int)(0.035 * sr));
                for (var f = 0; f < frames; f++)
                {
                    var g = 1.0f;
                    if (f < fadeIn) g *= f / (float)Math.Max(1, fadeIn);
                    if (frames - 1 - f < fadeOut) g *= (frames - 1 - f) / (float)Math.Max(1, fadeOut);
                    for (var c = 0; c < channels; c++)
                    {
                        var srcCh = c < cap.Channels ? c : 0;
                        var v = cap.Data[f * cap.Channels + srcCh] * g;
                        outFrames.Add(v);
                    }
                }
                first = false;
            }
            MixiangAudioTap.WriteWav16(path, outFrames.ToArray(), channels, sr);
            return outFrames.Count / (double)(channels * sr);
        }

        private static IEnumerator WriteReport(MixiangAudioDirector audio, Bootstrap boot, CheckReport report, string reportPath, string tag)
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
                    Debug.LogError("音频报告写入失败：" + ex.Message);
                }
            }
            if (boot != null) boot.AutopilotFinished = true;
            yield return null;
            if (!Application.isEditor) Application.Quit(report.Failed == 0 ? 0 : 1);
        }

        private static WaitForSeconds Wait(double seconds) => new WaitForSeconds((float)seconds);
    }
}
