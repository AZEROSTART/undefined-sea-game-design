using System;
using System.Collections.Generic;

namespace MixiangUnity
{
    /// <summary>
    /// 音效 / 演出事件（不含任何音频资源或美术资产）：玩法层只广播“发生了什么”，
    /// 由外部表现层订阅 OnCue 后自行播放音效、震动、粒子或字幕。
    /// </summary>
    public sealed class PresentationCue
    {
        public string Kind;
        public string Id;
        public string Text;
        public int Round;
        public int Completion;
        public long Sequence;
        public double TimeSeconds;
    }

    /// <summary>音效演出事件的稳定名称（供外部音频系统按字符串分发）。</summary>
    public static class CueKinds
    {
        public const string BellRung = "bell.rung";
        public const string RaiseSucceeded = "cup.raised";
        public const string AllSeatedRaised = "all.seated.raised";
        public const string ObserveStarted = "observe.started";
        public const string LegalLeaveSigned = "seat.legal.leave";
        public const string EvidenceRetained = "evidence.retained";
        public const string EvidenceCleared = "evidence.cleared";
        public const string PreviewRun = "preview.run";
        public const string PreviewFailed = "preview.failed";
        public const string ValidationRejected = "validation.rejected";
        public const string SimulationAborted = "simulation.aborted";
        public const string RoundCommitted = "round.committed";
        public const string ChapterStageChanged = "chapter.stage.changed";
        public const string DiscoveryUnlocked = "discovery.unlocked";
        public const string HintUnlocked = "hint.unlocked";
        public const string SafeEndingAchieved = "ending.safe";
        public const string DangerousCompleted = "completion.dangerous";
        public const string SandboxCompleted = "completion.sandbox";
        public const string ContinueExploring = "chapter.continue";
        public const string Undo = "timeline.undo";
        public const string Restart = "timeline.restart";
        public const string Jump = "timeline.jump";
        public const string GrayRuleActivated = "gray.activated";
        public const string UnlockGranted = "unlock.granted";
    }

    public sealed class PresentationCueLog
    {
        private readonly List<PresentationCue> _cues = new List<PresentationCue>();
        private long _sequence;
        public event Action<PresentationCue> OnCue;
        public IReadOnlyList<PresentationCue> Recent => _cues;
        public int Count => (int)_sequence;

        public void Emit(string kind, string id = null, string text = null, int round = 0, int completion = 0)
        {
            var cue = new PresentationCue
            {
                Kind = kind,
                Id = id,
                Text = text,
                Round = round,
                Completion = completion,
                Sequence = ++_sequence,
                TimeSeconds = UnityEngine.Time.realtimeSinceStartupAsDouble,
            };
            _cues.Add(cue);
            while (_cues.Count > 400) _cues.RemoveAt(0);
            OnCue?.Invoke(cue);
        }

        public void Clear()
        {
            _cues.Clear();
        }

        public int CountOf(string kind)
        {
            var n = 0;
            for (var i = 0; i < _cues.Count; i++) if (_cues[i].Kind == kind) n += 1;
            return n;
        }

        public bool Has(string kind, string id = null)
        {
            for (var i = 0; i < _cues.Count; i++)
            {
                if (_cues[i].Kind != kind) continue;
                if (id == null || _cues[i].Id == id) return true;
            }
            return false;
        }
    }
}
