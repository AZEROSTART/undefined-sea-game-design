using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 独立音频模块：只订阅 GameController.Cues.OnCue 观察真实事件（不改 cue、不消费、不阻断其它订阅者、
    /// 不写引擎/手记/时间线），全部音色由 MixiangAudioSynth 运行时程序合成。
    /// 同时负责：环境声/悬空层循环增益、单声部玻璃钟与冷却、举杯错峰、防重复叠音、预演静默、
    /// 撤销/回溯/重开时立即停掉所有瞬态并按键位/快照重新对齐悬空层、静音与音量（API + M / [ / ] 键 + PlayerPrefs）。
    /// </summary>
    public sealed class MixiangAudioDirector : MonoBehaviour
    {
        public const float DefaultVolume = 0.8f;
        public const float AmbientSourceGain = 0.60f;
        public const float AnomalySourceGain = 0.32f;
        public const float BellMinInterval = 0.22f;
        public const int RaisePoolSize = 6;
        public const int EffectPoolSize = 4;

        private const string PrefMuted = "mixiang.audio.muted";
        private const string PrefVolume = "mixiang.audio.volume";

        private sealed class Voice
        {
            public string Name;
            public AudioSource Source;
            public MixiangSound Sound;
            public float BaseGain;
            public float Fade = 1f;
            public double StartAt = -1.0;
            public double EndAt = -1.0;
            public float Pitch = 1f;
            public string Tag;
            public bool Active;
            public bool Loop;
        }

        private GameController _controller;
        private bool _initialized;
        private bool _subscribed;
        private Dictionary<MixiangSound, MixiangClipInfo> _bank;
        private AudioListener _listener;
        private MixiangAudioTap _tap;

        private Voice _ambientVoice;
        private Voice _anomalyVoice;
        private Voice _bellVoice;
        private readonly List<Voice> _raiseVoices = new List<Voice>();
        private Voice _toastVoice;
        private Voice _endingVoice;
        private Voice _undoVoice;
        private Voice _jumpVoice;
        private Voice _restartVoice;
        private readonly List<Voice> _effectVoices = new List<Voice>();
        private readonly List<Voice> _allVoices = new List<Voice>();
        private readonly List<Voice> _transientVoices = new List<Voice>();

        private bool _muted;
        private float _volume = DefaultVolume;
        public bool KeyboardControlEnabled = true;

        private double _now;
        private float _ambientGain;
        private float _anomalyGain;
        private bool _anomalyTarget;
        private string _stageId = "prologue";
        private string _endingKind;

        private float _bellFade = 1f;
        private int _bellPhase; // 0 idle / 1 playing / 2 fading out before a queued retrigger
        private bool _bellQueued;
        private string _bellQueuedTag;
        private double _bellLastAcceptedWall = -100.0;

        private int _raiseRound = int.MinValue;
        private int _raiseIndex;
        private double _lastRaiseAcceptedWall = -100.0;

        private readonly Dictionary<string, double> _lastStartByKey = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly HashSet<string> _roundDedupeKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<long> _seenSequences = new HashSet<long>();
        private readonly List<string> _log = new List<string>(capacity: 128);

        /* ---------------------------------- 对外只读遥测 ---------------------------------- */
        public bool IsBound => _controller != null && _subscribed;
        public bool IsInitialized => _initialized;
        public MixiangAudioTap Tap => _tap;
        public bool Muted => _muted;
        public float Volume => _volume;
        public float EffectiveGain => _muted ? 0f : Mathf.Clamp01(_volume);
        public bool AnomalyActive => _anomalyTarget;
        public float AnomalyLayerGain => _anomalyGain;
        public float AmbientLayerGain => _ambientGain;
        public string EndingActive => _endingKind;
        public string AmbientStage => _stageId;
        public int CueObservedCount { get; private set; }
        public int AcceptedVoiceCount { get; private set; }
        public int SuppressedDuplicateCount { get; private set; }
        public int IgnoredPreviewCueCount { get; private set; }
        public int UnknownCueCount { get; private set; }
        public int AudioErrorCount { get; private set; }
        public int AudioErrorLoggedCount { get; private set; }
        public int BellAcceptedCount { get; private set; }
        public int BellStrikeStartedCount { get; private set; }
        public int RaiseAcceptedCount { get; private set; }
        public int ToastAcceptedCount { get; private set; }
        public int EndingAcceptedCount { get; private set; }
        public int EndingCancelledByUndoCount { get; private set; }
        public int EndingCancelledByJumpCount { get; private set; }
        public int EndingCancelledByRestartCount { get; private set; }
        public int StoppedVoicesByUndoCount { get; private set; }
        public int StoppedVoicesByJumpCount { get; private set; }
        public int StoppedVoicesByRestartCount { get; private set; }
        public int AnomalyEnterCount { get; private set; }
        public int AnomalyExitCount { get; private set; }
        public int MaxConcurrentBellVoices { get; private set; }
        public int MaxConcurrentRaiseVoices { get; private set; }
        public int MaxConcurrentTransientVoices { get; private set; }
        public int BindCount { get; private set; }
        public int CueSubscriptionCount => IsBound ? 1 : 0;
        public int SourceCount => _allVoices.Count;
        public string LastControlMessage { get; private set; } = "";
        public string LastCueKind { get; private set; } = "";
        public long LastCueSequence { get; private set; }
        public IReadOnlyList<MixiangClipInfo> ClipInfos => _clipInfos;
        private readonly List<MixiangClipInfo> _clipInfos = new List<MixiangClipInfo>();

        public int ActiveTransientVoiceCount
        {
            get
            {
                var n = 0;
                var now = Time.realtimeSinceStartupAsDouble;
                for (var i = 0; i < _transientVoices.Count; i++)
                {
                    var v = _transientVoices[i];
                    if (v.Active && v.EndAt > now) n += 1;
                }
                return n;
            }
        }

        public int ActiveBellVoices => (_bellVoice != null && _bellVoice.Active && _bellPhase != 0) ? 1 : 0;
        public int ActiveRaiseVoices
        {
            get
            {
                var n = 0;
                var now = Time.realtimeSinceStartupAsDouble;
                for (var i = 0; i < _raiseVoices.Count; i++)
                {
                    var v = _raiseVoices[i];
                    if (v.Active && v.EndAt > now) n += 1;
                }
                return n;
            }
        }

        public string RecentLog() => string.Join(" | ", _log);

        public void ClearRecentLog() => _log.Clear();

        private void Record(string line)
        {
            _log.Add(line);
            if (_log.Count > 160) _log.RemoveAt(0);
        }

        /* ---------------------------------- 生命周期与绑定 ---------------------------------- */

        public void Bind(GameController controller)
        {
            if (controller == null) return;
            if (_subscribed && ReferenceEquals(_controller, controller))
            {
                BindCount += 1; // 幂等：重复绑定不新增 AudioListener/AudioSource，也不重复订阅。
                return;
            }
            Unbind();
            if (!_initialized) InitializeAudioObjects();
            _controller = controller;
            _controller.Cues.OnCue += HandleCue;
            _subscribed = true;
            _seenSequences.Clear();
            BindCount += 1;
            LoadPersistedSettings();
            ResetTransientState();
            _stageId = controller.Chapter != null ? controller.Chapter.StageId : "prologue";
            _ambientGain = 0f;
            _anomalyGain = 0f;
            _anomalyTarget = false;
            _endingKind = null;
            _ambientVoice.Source.clip = ClipFor(MixiangSound.Ambient).Clip;
            _ambientVoice.Source.loop = true;
            _ambientVoice.Source.volume = 0f;
            _ambientVoice.Source.Play();
            _anomalyVoice.Source.clip = ClipFor(MixiangSound.Anomaly).Clip;
            _anomalyVoice.Source.loop = true;
            _anomalyVoice.Source.volume = 0f;
            _anomalyVoice.Source.Play();
            SyncAnomalyTargetFromController(withAccent: false);
            ApplyGains();
        }

        public void Unbind()
        {
            if (_controller != null && _subscribed)
            {
                _controller.Cues.OnCue -= HandleCue;
            }
            _subscribed = false;
            if (_allVoices != null)
            {
                for (var i = 0; i < _allVoices.Count; i++)
                {
                    var v = _allVoices[i];
                    if (v.Source != null) v.Source.Stop();
                    v.Active = false;
                    v.BaseGain = 0f;
                }
            }
            _endingKind = null;
            _anomalyTarget = false;
        }

        private void OnDestroy()
        {
            Unbind();
            if (_bank != null)
            {
                MixiangAudioSynth.DestroyBank(_bank);
                _bank = null;
            }
            if (_tap != null) Destroy(_tap);
        }

        private void InitializeAudioObjects()
        {
            _initialized = true;
            _bank = MixiangAudioSynth.BuildBank();
            _clipInfos.Clear();
            foreach (var sound in MixiangAudioSynth.AllSounds) _clipInfos.Add(_bank[sound]);
            // 场景原本没有任何 AudioListener；若未来别处已有，则复用它并在同一物体上挂抽头。
            _listener = FindAnyObjectByType<AudioListener>();
            if (_listener == null)
            {
                _listener = gameObject.AddComponent<AudioListener>();
            }
            AudioListener.volume = 1f;
            _tap = _listener.GetComponent<MixiangAudioTap>();
            if (_tap == null) _tap = _listener.gameObject.AddComponent<MixiangAudioTap>();
            _tap.ResetCounters();

            _ambientVoice = CreateVoice("Ambient", true, false);
            _anomalyVoice = CreateVoice("AnomalyLayer", true, false);
            _bellVoice = CreateVoice("Bell", false, true);
            for (var i = 0; i < RaisePoolSize; i++) _raiseVoices.Add(CreateVoice("CupRaise_" + (i + 1), false, true));
            _toastVoice = CreateVoice("Toast", false, true);
            _endingVoice = CreateVoice("Ending", false, true);
            _undoVoice = CreateVoice("Undo", false, true);
            _jumpVoice = CreateVoice("Jump", false, true);
            _restartVoice = CreateVoice("Restart", false, true);
            for (var i = 0; i < EffectPoolSize; i++) _effectVoices.Add(CreateVoice("Effect_" + (i + 1), false, true));
            _now = Time.realtimeSinceStartupAsDouble;
        }

        private Voice CreateVoice(string name, bool loop, bool transient)
        {
            var go = new GameObject("MixiangAudio_" + name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.volume = 0f;
            src.pitch = 1f;
            src.priority = 64;
            src.dopplerLevel = 0f;
            src.reverbZoneMix = 0f;
            src.ignoreListenerPause = true;
            src.mute = false;
            var v = new Voice { Name = name, Source = src, Loop = loop };
            _allVoices.Add(v);
            if (transient) _transientVoices.Add(v);
            return v;
        }

        private MixiangClipInfo ClipFor(MixiangSound sound)
        {
            if (_bank == null) _bank = MixiangAudioSynth.BuildBank();
            return _bank[sound];
        }

        /* ---------------------------------- 设置：静音 / 音量 ---------------------------------- */

        private void LoadPersistedSettings()
        {
            _muted = PlayerPrefs.GetInt(PrefMuted, 0) != 0;
            _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefVolume, DefaultVolume));
            LastControlMessage = $"loaded muted={_muted} volume={_volume:F2}";
        }

        public void SetMuted(bool muted, bool persist = true)
        {
            _muted = muted;
            if (persist)
            {
                PlayerPrefs.SetInt(PrefMuted, _muted ? 1 : 0);
                PlayerPrefs.Save();
            }
            LastControlMessage = $"muted={_muted} volume={_volume:F2}";
            Record("control:" + LastControlMessage);
            ApplyGains();
        }

        public void ToggleMute(bool persist = true) => SetMuted(!_muted, persist);

        public void SetVolume(float volume, bool persist = true)
        {
            _volume = Mathf.Clamp01(volume);
            if (persist)
            {
                PlayerPrefs.SetFloat(PrefVolume, _volume);
                PlayerPrefs.Save();
            }
            LastControlMessage = $"muted={_muted} volume={_volume:F2}";
            Record("control:" + LastControlMessage);
            ApplyGains();
        }

        public void StepVolume(float delta, bool persist = true) => SetVolume(_volume + delta, persist);

        public void ResetSettings(bool persist = true)
        {
            _muted = false;
            _volume = DefaultVolume;
            if (persist)
            {
                PlayerPrefs.SetInt(PrefMuted, 0);
                PlayerPrefs.SetFloat(PrefVolume, DefaultVolume);
                PlayerPrefs.Save();
            }
            LastControlMessage = $"reset muted={_muted} volume={_volume:F2}";
            Record("control:" + LastControlMessage);
            ApplyGains();
        }

        /* ---------------------------------- 每帧更新 ---------------------------------- */

        private void Update()
        {
            if (!_initialized) return;
            _now = Time.realtimeSinceStartupAsDouble;
            var dt = Mathf.Max(0f, Time.unscaledDeltaTime);

            if (KeyboardControlEnabled && Application.isFocused)
            {
                if (Input.GetKeyDown(KeyCode.M)) ToggleMute();
                if (Input.GetKeyDown(KeyCode.LeftBracket)) StepVolume(-0.1f);
                if (Input.GetKeyDown(KeyCode.RightBracket)) StepVolume(0.1f);
            }

            if (_subscribed && _controller != null)
            {
                try
                {
                    var stage = _controller.Chapter != null ? _controller.Chapter.StageId : _stageId;
                    if (!string.IsNullOrEmpty(stage)) _stageId = stage;
                }
                catch (Exception ex)
                {
                    NoteAudioError("stage", ex);
                }
                SyncAnomalyTargetFromController(withAccent: true);
            }

            // 环境声淡入；悬空层按目标淡入淡出（撤销/重开后也由同一目标驱动）。
            _ambientGain = Mathf.MoveTowards(_ambientGain, 1f, dt / 1.1f);
            var anomalyRate = _anomalyTarget ? dt / 0.35f : dt / 0.28f;
            _anomalyGain = Mathf.MoveTowards(_anomalyGain, _anomalyTarget ? 1f : 0f, anomalyRate);

            UpdateBellPhase(dt);
            ExpireFinishedVoices();
            ApplyGains();
            TrackConcurrency();
        }

        private void UpdateBellPhase(float dt)
        {
            if (_bellPhase == 2)
            {
                _bellFade = Mathf.MoveTowards(_bellFade, 0f, dt / 0.025f);
                _bellVoice.Fade = _bellFade;
                if (_bellFade <= 0.0001f)
                {
                    StopVoice(_bellVoice);
                    _bellPhase = 0;
                    if (_bellQueued)
                    {
                        _bellQueued = false;
                        StartBellNow(_bellQueuedTag);
                    }
                }
            }
            else if (_bellPhase == 1)
            {
                if (_bellVoice.EndAt <= _now)
                {
                    _bellVoice.Active = false;
                    _bellVoice.BaseGain = 0f;
                    _bellPhase = 0;
                    if (_bellQueued)
                    {
                        _bellQueued = false;
                        StartBellNow(_bellQueuedTag);
                    }
                }
            }
        }

        private void ExpireFinishedVoices()
        {
            for (var i = 0; i < _transientVoices.Count; i++)
            {
                var v = _transientVoices[i];
                if (!v.Active) continue;
                if (v.EndAt <= _now)
                {
                    v.Active = false;
                    v.BaseGain = 0f;
                    if (ReferenceEquals(v, _bellVoice) && _bellPhase == 1)
                    {
                        _bellPhase = 0;
                        if (_bellQueued)
                        {
                            _bellQueued = false;
                            StartBellNow(_bellQueuedTag);
                        }
                    }
                    if (ReferenceEquals(v, _endingVoice) && _endingKind != null)
                    {
                        _endingKind = null;
                    }
                }
            }
        }

        private void TrackConcurrency()
        {
            if (ActiveBellVoices > MaxConcurrentBellVoices) MaxConcurrentBellVoices = ActiveBellVoices;
            if (ActiveRaiseVoices > MaxConcurrentRaiseVoices) MaxConcurrentRaiseVoices = ActiveRaiseVoices;
            var active = 0;
            for (var i = 0; i < _transientVoices.Count; i++)
            {
                var v = _transientVoices[i];
                if (v.Active && v.EndAt > _now) active += 1;
            }
            if (active > MaxConcurrentTransientVoices) MaxConcurrentTransientVoices = active;
        }

        private void ApplyGains()
        {
            var master = EffectiveGain;
            if (_ambientVoice != null) _ambientVoice.Source.volume = Mathf.Clamp01(_ambientGain * AmbientSourceGain * master);
            if (_anomalyVoice != null) _anomalyVoice.Source.volume = Mathf.Clamp01(_anomalyGain * AnomalySourceGain * master);
            for (var i = 0; i < _transientVoices.Count; i++)
            {
                var v = _transientVoices[i];
                var g = v.Active ? v.BaseGain * v.Fade * master : 0f;
                v.Source.volume = Mathf.Clamp01(g);
            }
        }

        /* ---------------------------------- 真实事件观察入口 ---------------------------------- */

        private void HandleCue(PresentationCue cue)
        {
            if (cue == null) return;
            try
            {
                CueObservedCount += 1;
                LastCueKind = cue.Kind ?? "";
                LastCueSequence = cue.Sequence;
                if (cue.Sequence > 0 && !_seenSequences.Add(cue.Sequence))
                {
                    // 同一 cue（相同 Sequence）被重复投递：只可能是重复订阅/重复绑定，直接丢弃避免叠音。
                    SuppressedDuplicateCount += 1;
                    Record($"suppress-replayed-seq:{cue.Kind}#{cue.Sequence}");
                    return;
                }
                _now = Time.realtimeSinceStartupAsDouble;
                switch (cue.Kind)
                {
                    case CueKinds.PreviewRun:
                    case CueKinds.PreviewFailed:
                        // 预演只观察、不发声：不碰任何声部、冷却或悬空/结局状态，杜绝预演污染。
                        IgnoredPreviewCueCount += 1;
                        Record($"ignored-preview:{cue.Kind}:{cue.Id}");
                        return;
                    case CueKinds.BellRung: OnBellCue(cue); return;
                    case CueKinds.RaiseSucceeded: OnRaiseCue(cue); return;
                    case CueKinds.AllSeatedRaised: OnToastCue(cue); return;
                    case CueKinds.ObserveStarted:
                        if (AllowTimeGate("observe", 0.12)) PlayEffect(MixiangSound.Observe, 0.24f, tag: cue.Id);
                        return;
                    case CueKinds.LegalLeaveSigned:
                        if (AllowTimeGate("leave", 0.20)) PlayEffect(MixiangSound.LeaveAir, 0.28f, tag: cue.Id);
                        return;
                    case CueKinds.EvidenceRetained:
                        if (AllowTimeGate("evidence.retained", 0.20)) PlayEffect(MixiangSound.EvidenceRetain, 0.42f, tag: cue.Id);
                        return;
                    case CueKinds.EvidenceCleared:
                        if (AllowTimeGate("evidence.cleared", 0.20)) PlayEffect(MixiangSound.EvidenceClear, 0.30f);
                        return;
                    case CueKinds.ValidationRejected:
                        if (AllowTimeGate("validation.rejected", 0.15)) PlayEffect(MixiangSound.Deny, 0.42f, tag: cue.Id);
                        return;
                    case CueKinds.SimulationAborted:
                        if (AllowTimeGate("simulation.aborted", 0.30)) PlayEffect(MixiangSound.Warn, 0.45f, tag: cue.Id);
                        return;
                    case CueKinds.RoundCommitted:
                        Record($"round-committed:{cue.Id}:r{cue.Round}");
                        return;
                    case CueKinds.ChapterStageChanged:
                        OnStageCue(cue);
                        return;
                    case CueKinds.DiscoveryUnlocked:
                        if (AllowRoundKey(cue, "discovery", 0.25)) PlayEffect(MixiangSound.Discovery, 0.42f, tag: cue.Id);
                        return;
                    case CueKinds.HintUnlocked:
                        if (AllowRoundKey(cue, "hint", 0.18)) PlayEffect(MixiangSound.Hint, 0.26f, tag: cue.Id);
                        return;
                    case CueKinds.SafeEndingAchieved:
                        OnEndingCue(cue, "safe", MixiangSound.SafeEnding, 0.62f);
                        return;
                    case CueKinds.DangerousCompleted:
                        OnEndingCue(cue, "danger", MixiangSound.DangerEnding, 0.68f);
                        return;
                    case CueKinds.SandboxCompleted:
                        OnEndingCue(cue, "sandbox", MixiangSound.SandboxEnding, 0.44f);
                        return;
                    case CueKinds.ContinueExploring:
                        if (AllowTimeGate("continue", 0.25)) PlayEffect(MixiangSound.ContinueBreath, 0.34f, tag: cue.Id);
                        return;
                    case CueKinds.Undo:
                        OnTimelineCue("undo", cue);
                        return;
                    case CueKinds.Jump:
                        OnTimelineCue("jump", cue);
                        return;
                    case CueKinds.Restart:
                        OnTimelineCue("restart", cue);
                        return;
                    case CueKinds.GrayRuleActivated:
                    case CueKinds.UnlockGranted:
                        if (AllowTimeGate("rule", 0.15)) PlayEffect(MixiangSound.RuleChime, 0.38f, tag: cue.Id);
                        return;
                    default:
                        UnknownCueCount += 1;
                        Record($"ignored-unknown:{cue.Kind}");
                        return;
                }
            }
            catch (Exception ex)
            {
                // 只观察：音频侧任何异常都不能抛回玩法层/影响其它订阅者。
                NoteAudioError("cue:" + (cue?.Kind ?? "null"), ex);
            }
        }

        private bool AllowTimeGate(string key, double minInterval)
        {
            if (_lastStartByKey.TryGetValue(key, out var last) && _now - last < minInterval)
            {
                SuppressedDuplicateCount += 1;
                Record($"suppress-dup:{key}");
                return false;
            }
            _lastStartByKey[key] = _now;
            return true;
        }

        private bool AllowRoundKey(PresentationCue cue, string prefix, double minInterval)
        {
            var key = prefix + "|" + cue.Round + "|" + (cue.Id ?? "-");
            if (_roundDedupeKeys.Contains(key))
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:" + key);
                return false;
            }
            if (_lastStartByKey.TryGetValue(prefix, out var last) && _now - last < minInterval)
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:" + key);
                return false;
            }
            _roundDedupeKeys.Add(key);
            _lastStartByKey[prefix] = _now;
            return true;
        }

        private void OnBellCue(PresentationCue cue)
        {
            // 单声部玻璃钟：0.22s 内再次到达的钟响（同快照连锁多响/重复触发）只保留一次，避免叠音。
            if (_bellLastAcceptedWall > -50.0 && _now - _bellLastAcceptedWall < BellMinInterval)
            {
                SuppressedDuplicateCount += 1;
                Record($"suppress-dup:bell:r{cue.Round}#{cue.Sequence}");
                return;
            }
            _bellLastAcceptedWall = _now;
            BellAcceptedCount += 1;
            AcceptedVoiceCount += 1;
            Record($"bell:r{cue.Round}#{cue.Sequence}");
            _bellQueued = true;
            _bellQueuedTag = cue.Id ?? "bell.01";
            if (_bellPhase == 1 && _bellVoice.Active)
            {
                _bellPhase = 2; // 先 25ms 淡出旧声部再起新一击，始终只有 1 个钟声部。
                return;
            }
            if (_bellPhase == 2) return;
            _bellQueued = false;
            StartBellNow(_bellQueuedTag);
        }

        private void StartBellNow(string tag)
        {
            var info = ClipFor(MixiangSound.Bell);
            var src = _bellVoice.Source;
            src.Stop();
            src.clip = info.Clip;
            src.pitch = 1f;
            src.loop = false;
            _bellVoice.Sound = MixiangSound.Bell;
            _bellVoice.BaseGain = 0.58f;
            _bellVoice.Pitch = 1f;
            _bellVoice.Tag = tag;
            _bellVoice.Fade = 1f;
            _bellVoice.StartAt = _now;
            _bellVoice.EndAt = _now + info.Seconds;
            _bellVoice.Active = true;
            _bellFade = 1f;
            _bellPhase = 1;
            BellStrikeStartedCount += 1;
            src.Play();
        }

        private void OnRaiseCue(PresentationCue cue)
        {
            var key = "raise|" + cue.Round + "|" + (cue.Id ?? "-");
            // 同一轮内同一只杯只举一次；新的一轮（新 Round）立即允许再次举杯。
            if (_roundDedupeKeys.Contains(key))
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:" + key);
                return;
            }
            // 同一轮里不同杯最多 6 只，超过即视为重复风暴。
            var burstKey = "raiseburst|" + cue.Round;
            var burstCount = 0;
            if (_lastStartByKey.TryGetValue(burstKey, out var lastBurst) && _now - lastBurst < 0.9)
            {
                burstCount = _raiseBurstCount;
            }
            else
            {
                _raiseBurstCount = 0;
            }
            if (burstCount >= RaisePoolSize)
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:" + key);
                return;
            }
            _roundDedupeKeys.Add(key);
            _lastStartByKey[burstKey] = _now;
            if (_raiseRound != cue.Round || _now - _lastRaiseAcceptedWall > 1.2)
            {
                _raiseRound = cue.Round;
                _raiseIndex = 0;
            }
            var index = Mathf.Min(_raiseIndex, RaisePoolSize - 1);
            _raiseIndex += 1;
            _raiseBurstCount = burstCount + 1;
            _lastRaiseAcceptedWall = _now;
            var delay = index * 0.09f;
            var pitch = CupPitch(cue.Id);
            var voice = PickFreeVoice(_raiseVoices);
            PlayTransient(voice, MixiangSound.CupRaise, 0.24f, delay, pitch, cue.Id ?? "-");
            RaiseAcceptedCount += 1;
            AcceptedVoiceCount += 1;
            Record($"raise:{cue.Id}:r{cue.Round}:delay={delay:F2}");
        }

        private int _raiseBurstCount;

        private static float CupPitch(string cupId)
        {
            if (string.IsNullOrEmpty(cupId)) return 1f;
            var dot = cupId.LastIndexOf('.');
            if (dot >= 0 && dot + 1 < cupId.Length && int.TryParse(cupId.Substring(dot + 1), out var n))
            {
                return Mathf.Clamp(0.95f + (n - 1) * 0.021f, 0.9f, 1.12f);
            }
            return 1f;
        }

        private void OnToastCue(PresentationCue cue)
        {
            var key = "toast|" + cue.Round;
            if (_roundDedupeKeys.Contains(key))
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:" + key);
                return;
            }
            _roundDedupeKeys.Add(key);
            PlayTransient(_toastVoice, MixiangSound.Toast, 0.42f, 0.08f, 1f, "toast");
            ToastAcceptedCount += 1;
            AcceptedVoiceCount += 1;
            Record($"toast:r{cue.Round}");
        }

        private void OnEndingCue(PresentationCue cue, string kind, MixiangSound sound, float gain)
        {
            var key = "ending|" + kind + "|" + cue.Round;
            if (_roundDedupeKeys.Contains(key))
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:" + key);
                return;
            }
            // 结局声部独占一条单声部：新结局会先停旧结局，绝不叠加。
            if (_endingVoice.Active) StopVoice(_endingVoice);
            _roundDedupeKeys.Add(key);
            _endingKind = kind;
            PlayTransient(_endingVoice, sound, gain, 0f, 1f, kind, isEnding: true);
            EndingAcceptedCount += 1;
            AcceptedVoiceCount += 1;
            Record($"ending:{kind}:r{cue.Round}:completion={cue.Completion}");
        }

        private void OnStageCue(PresentationCue cue)
        {
            var stage = cue.Id ?? "";
            var previous = _stageId;
            _stageId = stage;
            if (stage == "ending") return; // 结局由专属声部承担，避免叠响
            if (previous == stage && _now - (_lastStartByKey.TryGetValue("stage", out var t) ? t : -100) < 0.3) return;
            if (previous == stage)
            {
                SuppressedDuplicateCount += 1;
                Record("suppress-dup:stage:" + stage);
                return;
            }
            if (AllowTimeGate("stage", 0.30))
            {
                PlayEffect(MixiangSound.StageSwell, 0.34f, tag: stage);
                AcceptedVoiceCount += 1;
            }
        }

        private void OnTimelineCue(string reason, PresentationCue cue)
        {
            var endingWasActive = _endingKind != null && _endingVoice.Active;
            var stopped = StopAllTransientVoices();
            if (endingWasActive)
            {
                if (reason == "undo") EndingCancelledByUndoCount += 1;
                else if (reason == "jump") EndingCancelledByJumpCount += 1;
                else EndingCancelledByRestartCount += 1;
            }
            if (reason == "undo") StoppedVoicesByUndoCount += stopped;
            else if (reason == "jump") StoppedVoicesByJumpCount += stopped;
            else StoppedVoicesByRestartCount += stopped;
            ResetTransientState();
            if (reason == "restart") _stageId = "prologue";
            // 撤销/回溯后 controller.Current 已指向目标快照：立即同步悬空层，不让旧状态残留。
            SyncAnomalyTargetFromController(withAccent: false);
            if (reason == "undo")
            {
                PlayTransient(_undoVoice, MixiangSound.Undo, 0.42f, 0f, 1f, cue.Id ?? "undo");
            }
            else if (reason == "jump")
            {
                PlayTransient(_jumpVoice, MixiangSound.Jump, 0.38f, 0f, 1f, cue.Id ?? "jump");
            }
            else
            {
                PlayTransient(_restartVoice, MixiangSound.Restart, 0.46f, 0f, 1f, "restart");
            }
            AcceptedVoiceCount += 1;
            Record($"timeline:{reason}:stopped={stopped}:endingCancelled={endingWasActive}:snapshot={cue.Id}");
        }

        private void ResetTransientState()
        {
            _bellPhase = 0;
            _bellQueued = false;
            _bellQueuedTag = null;
            _bellFade = 1f;
            _bellLastAcceptedWall = -100.0;
            _endingKind = null;
            _lastStartByKey.Clear();
            _roundDedupeKeys.Clear();
            _raiseRound = int.MinValue;
            _raiseIndex = 0;
            _raiseBurstCount = 0;
            _lastRaiseAcceptedWall = -100.0;
        }

        private int StopAllTransientVoices()
        {
            var stopped = 0;
            for (var i = 0; i < _transientVoices.Count; i++)
            {
                var v = _transientVoices[i];
                if (v.Active || (v.Source != null && v.Source.isPlaying)) stopped += 1;
                StopVoice(v);
            }
            _bellPhase = 0;
            _bellQueued = false;
            _bellFade = 1f;
            _endingKind = null;
            return stopped;
        }

        private void StopVoice(Voice v)
        {
            if (v?.Source != null) v.Source.Stop();
            if (v != null)
            {
                v.Active = false;
                v.BaseGain = 0f;
                v.Fade = 1f;
                v.EndAt = -1.0;
                if (v.Source != null) v.Source.volume = 0f;
            }
        }

        private Voice PickFreeVoice(List<Voice> pool)
        {
            Voice oldest = null;
            for (var i = 0; i < pool.Count; i++)
            {
                var v = pool[i];
                if (!v.Active || v.EndAt <= _now) return v;
                if (oldest == null || v.EndAt < oldest.EndAt) oldest = v;
            }
            return oldest ?? pool[0];
        }

        private Voice PickEffectVoice()
        {
            return PickFreeVoice(_effectVoices);
        }

        private void PlayEffect(MixiangSound sound, float baseGain, float delay = 0f, float pitch = 1f, string tag = null)
        {
            PlayTransient(PickEffectVoice(), sound, baseGain, delay, pitch, tag);
            AcceptedVoiceCount += 1;
        }

        private void PlayTransient(Voice v, MixiangSound sound, float baseGain, float delay, float pitch, string tag, bool isEnding = false)
        {
            var info = ClipFor(sound);
            var src = v.Source;
            src.Stop();
            src.clip = info.Clip;
            src.loop = false;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            v.Sound = sound;
            v.BaseGain = baseGain;
            v.Pitch = pitch;
            v.Fade = 1f;
            v.Tag = tag;
            v.StartAt = _now + delay;
            v.EndAt = v.StartAt + info.Seconds / Mathf.Max(0.01f, v.Pitch);
            v.Active = true;
            ApplyGains();
            if (delay > 0.001f) src.PlayDelayed(delay);
            else src.Play();
            if (isEnding) Record($"ending-voice-start:{sound}:gain={baseGain:F2}:seconds={info.Seconds:F2}");
        }

        private void SyncAnomalyTargetFromController(bool withAccent)
        {
            if (_controller == null) return;
            bool anomaly;
            try
            {
                anomaly = PoseMath.DescribeWorldCup(_controller.Current.World, _controller.Current.Round, "cup.06").Anomaly;
            }
            catch (Exception ex)
            {
                NoteAudioError("anomaly-sync", ex);
                return;
            }
            if (anomaly == _anomalyTarget) return;
            _anomalyTarget = anomaly;
            if (anomaly)
            {
                AnomalyEnterCount += 1;
                if (withAccent && _anomalyGain < 0.05f) PlayEffect(MixiangSound.AnomalyEnter, 0.34f, tag: "anomaly-enter");
            }
            else
            {
                AnomalyExitCount += 1;
            }
            Record($"anomaly:{(anomaly ? "on" : "off")}");
        }

        private void NoteAudioError(string where, Exception ex)
        {
            AudioErrorCount += 1;
            if (AudioErrorLoggedCount < 4)
            {
                AudioErrorLoggedCount += 1;
                Debug.LogWarning("MIXIANG_AUDIO_ERROR " + where + " " + ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
