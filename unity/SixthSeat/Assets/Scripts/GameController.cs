using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Mixiang.Rules;

namespace MixiangUnity
{
    public sealed class TransitionInfo
    {
        public Snapshot Prev;
        public Snapshot Next;
        public IReadOnlyList<StepTrace> Trace;
        public bool Animate;
        public string Reason;
    }

    public sealed class PreviewInfo
    {
        public bool Ok;
        public bool SilentOpen;
        public string Error = "";
        public string BaseSnapshotId = "";
        public string BaseResultHash = "";
        public int BaseRound;
        public int BaseCompletion;
        public int PreviewRound;
        public int PreviewCompletion;
        public bool WouldBeSix;
        public bool WouldBeEnding;
        public bool WouldBeDangerous;
        public string WouldStageId = "";
        public string WouldStageTitle = "";
        public List<string> DiffLines = new List<string>();
        public string Headline => Ok
            ? $"预演（未提交）：第 {PreviewRound} 轮 · 完成度 {BaseCompletion}/6 → {PreviewCompletion}/6"
            : "预演未通过（时间线、手记与槽位均未改变）";
    }

    /// <summary>
    /// 玩法控制器：持有一个真实 Mixiang.Rules.RuleEngine，把四槽结构化草稿、预演、注视、敲钟/静默开轮、
    /// 异常保留、灰规/解锁开关、撤销/重开/时间线回溯、章节与十条路线手记全部转成引擎输入。
    /// 得分、事件、杯姿态、哈希、章节阶段与发现都只从引擎快照/历史读取，不在表现层写死任何结果。
    /// </summary>
    public sealed class GameController
    {
        private readonly WorldState _initialWorld;
        private readonly EngineConfig _config;
        public RuleEngine Engine { get; private set; }
        public readonly SlotDraft[] Slots = new SlotDraft[RuleCatalog.SlotCount];
        public string SelectedId;
        public string LastMessage = "";
        public string LastError = "";
        public List<ValidationIssue> LastIssues { get; private set; } = new List<ValidationIssue>();
        public readonly List<string> EventLog = new List<string>();
        public int RingCount { get; private set; }
        public int FocusSubmitCount { get; private set; }
        public int UndoCount { get; private set; }
        public int RestartCount { get; private set; }
        public int JumpCount { get; private set; }
        public int PreviewCount { get; private set; }

        public event Action<TransitionInfo> OnTransition;
        public event Action<Snapshot> OnRestart;

        // 章节、手记、预演与演出事件
        public ChapterView Chapter { get; private set; }
        public DiscoveryState Discoveries { get; private set; }
        public PreviewInfo LastPreview { get; private set; }
        public readonly PresentationCueLog Cues = new PresentationCueLog();
        public bool GrayLNActive { get; private set; }
        public bool NonexistentUnlocked { get; private set; }
        public bool NotebookUnread { get; private set; }
        public string NewDiscoveryNotice { get; private set; } = "";
        public HashSet<string> FreshDiscoveryIds { get; private set; } = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> FreshHintIds { get; private set; } = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> _seenDiscoveries = new HashSet<string>(StringComparer.Ordinal);
        private Dictionary<string, int> _seenHints = new Dictionary<string, int>(StringComparer.Ordinal);
        private string _lastStageId = "prologue";

        public GameController(WorldState initialWorld, EngineConfig config)
        {
            _initialWorld = initialWorld;
            _config = config;
            Engine = new RuleEngine(initialWorld, config);
            ResetDraftsToBaseline();
            InitializeStory();
            LastMessage = "初态 S0：第 0 轮，完成度 0/6。点击玻璃钟敲响第一轮，或先编辑四槽规则。";
        }

        public Snapshot Current => Engine.GetCurrent();

        public void SetSelected(string id)
        {
            SelectedId = id;
        }

        public void Notice(string message)
        {
            LastMessage = message;
            LastError = "";
            LastIssues.Clear();
        }

        private void AddLog(string line)
        {
            EventLog.Add(line);
            while (EventLog.Count > 8) EventLog.RemoveAt(0);
        }

        private void SetError(string message, IEnumerable<ValidationIssue> issues = null)
        {
            LastError = message;
            LastMessage = "";
            LastIssues = issues == null ? new List<ValidationIssue>() : issues.ToList();
            AddLog("未提交：" + message);
        }

        /* ----------------------------- 章节、手记与演出事件 ----------------------------- */

        private void InitializeStory()
        {
            LastPreview = null;
            RefreshStory(emitStageCue: false, isNewSnapshot: false);
            NotebookUnread = false;
            NewDiscoveryNotice = "";
            FreshDiscoveryIds.Clear();
            FreshHintIds.Clear();
            _seenDiscoveries = new HashSet<string>(Discoveries.Entries.Where(e => e.Discovered).Select(e => e.Id), StringComparer.Ordinal);
            _seenHints = Discoveries.Entries.ToDictionary(e => e.Id, e => e.HintsUnlocked, StringComparer.Ordinal);
            _lastStageId = Chapter.StageId;
        }

        private void RefreshStory(bool emitStageCue, bool isNewSnapshot)
        {
            Chapter = StoryContent.Build(Engine, Current, GetEvidence());
            Discoveries = Mixiang.Rules.Discoveries.Derive(Engine);
            var discoveredNow = new HashSet<string>(Discoveries.Entries.Where(e => e.Discovered).Select(e => e.Id), StringComparer.Ordinal);
            var newlyDiscovered = discoveredNow.Where(id => !_seenDiscoveries.Contains(id)).OrderBy(id => RouteOrder(id)).ToList();
            var newlyHints = Discoveries.Entries
                .Where(e => !e.Discovered && e.HintsUnlocked > (_seenHints.TryGetValue(e.Id, out var prev) ? prev : 1))
                .Select(e => e.Id)
                .OrderBy(id => RouteOrder(id))
                .ToList();
            _seenDiscoveries = discoveredNow;
            _seenHints = Discoveries.Entries.ToDictionary(e => e.Id, e => e.HintsUnlocked, StringComparer.Ordinal);
            FreshDiscoveryIds = new HashSet<string>(newlyDiscovered, StringComparer.Ordinal);
            FreshHintIds = new HashSet<string>(newlyHints, StringComparer.Ordinal);
            NewDiscoveryNotice = "";
            if (newlyDiscovered.Count > 0)
            {
                var names = newlyDiscovered.Select(id => Discoveries.Entries.First(e => e.Id == id)).Select(e => $"{e.Id} {e.Title}");
                NewDiscoveryNotice = "新发现：" + string.Join("；", names);
            }
            else if (newlyHints.Count > 0)
            {
                NewDiscoveryNotice = "新线索已解锁：" + string.Join("、", newlyHints);
            }
            if (newlyDiscovered.Count > 0 || newlyHints.Count > 0)
            {
                NotebookUnread = true;
                foreach (var id in newlyDiscovered) Cues.Emit(CueKinds.DiscoveryUnlocked, id, Discoveries.Entries.First(e => e.Id == id).Title, Current.Round, Current.Goal.Completion);
                foreach (var id in newlyHints) Cues.Emit(CueKinds.HintUnlocked, id, null, Current.Round, Current.Goal.Completion);
            }
            var stageChanged = _lastStageId != Chapter.StageId;
            if (emitStageCue && stageChanged)
            {
                Cues.Emit(CueKinds.ChapterStageChanged, Chapter.StageId, Chapter.Title, Current.Round, Current.Goal.Completion);
            }
            _lastStageId = Chapter.StageId;
            if (isNewSnapshot)
            {
                if (Chapter.StoryEnding) Cues.Emit(CueKinds.SafeEndingAchieved, "ending", Chapter.Title, Current.Round, Current.Goal.Completion);
                else if (Chapter.DangerousCompletion) Cues.Emit(CueKinds.DangerousCompleted, "danger", Chapter.Title, Current.Round, Current.Goal.Completion);
                else if (Chapter.SandboxComplete) Cues.Emit(CueKinds.SandboxCompleted, "sandbox", Chapter.Title, Current.Round, Current.Goal.Completion);
            }
        }

        private static int RouteOrder(string id)
        {
            var list = Mixiang.Rules.Discoveries.RouteIds;
            for (var i = 0; i < list.Length; i++) if (list[i] == id) return i;
            return 99;
        }

        public bool ConsumeNotebookAutoOpen()
        {
            if (!NotebookUnread) return false;
            NotebookUnread = false;
            return true;
        }

        public string HintsUnlockedSummary()
        {
            return string.Join(" ", Discoveries.Entries.Select(e => $"{e.Id}:{e.HintsUnlocked}"));
        }

        /* ----------------------------- 四槽草稿 ----------------------------- */

        public void ResetDraftsToBaseline()
        {
            Slots[0] = SlotDraft.Baseline();
            for (var i = 1; i < Slots.Length; i++) Slots[i] = null;
        }

        public void AddBaselineSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length) return;
            if (Slots[slotIndex] == null) Slots[slotIndex] = SlotDraft.Baseline();
            LastPreview = null;
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"槽 {slotIndex + 1} 新建草稿（预填基线举杯句，可逐项替换；敲钟后生效）";
        }

        public void ClearSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length) return;
            Slots[slotIndex] = null;
            LastPreview = null;
            LastError = "";
            LastIssues.Clear();
            LastMessage = Slots.All(s => s == null)
                ? $"槽 {slotIndex + 1} 已清空（敲钟后生效）；四槽现在全空：再敲钟会按空规则开一轮（主动空规则实验仍可用，重开可恢复槽 1 基线）。"
                : $"槽 {slotIndex + 1} 已清空（敲钟后生效）";
        }

        public void CycleSlotField(int slotIndex, SlotField field, int delta)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length || Slots[slotIndex] == null) return;
            RuleCatalog.CycleField(Slots[slotIndex], field, delta);
            LastPreview = null;
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"槽 {slotIndex + 1} 草稿：{RuleCatalog.BuildLabel(Slots[slotIndex])}";
        }

        /// <summary>自动化/测试用：按与点击箭头相同的循环接口把字段调到目标下标。</summary>
        public void EnsureSlotField(int slotIndex, SlotField field, int targetIndex)
        {
            var draft = Slots[slotIndex];
            if (draft == null) throw new InvalidOperationException("槽位为空：" + (slotIndex + 1));
            var optionCount = RuleCatalog.OptionsFor(field).Length;
            targetIndex = ((targetIndex % optionCount) + optionCount) % optionCount;
            var guard = 0;
            while (RuleCatalog.GetField(draft, field) != targetIndex && guard < optionCount * 2)
            {
                CycleSlotField(slotIndex, field, 1);
                guard += 1;
            }
        }

        public JsonArray BuildDraftJsonArray()
        {
            var arr = new JsonArray();
            for (var i = 0; i < Slots.Length; i++)
            {
                arr.Add(Slots[i] == null ? null : (JsonNode)RuleCatalog.BuildRuleJson(i, Slots[i]));
            }
            return arr;
        }

        public RuleDef[] BuildDraftRuleDefs()
        {
            var rules = new RuleDef[RuleCatalog.SlotCount];
            for (var i = 0; i < Slots.Length; i++)
            {
                if (Slots[i] == null) { rules[i] = null; continue; }
                rules[i] = RuleCatalog.BuildRuleDef(i, Slots[i]);
            }
            return rules;
        }

        private List<string> EffectiveUnlocks()
        {
            var unlocks = new List<string>(Current.Unlocks);
            if (NonexistentUnlocked && !unlocks.Contains("become:Nonexistent")) unlocks.Add("become:Nonexistent");
            return unlocks;
        }

        private List<string> EffectiveGray()
        {
            var gray = new List<string>(Current.ActiveGrayRules);
            if (GrayLNActive)
            {
                if (!gray.Contains("gray.L")) gray.Add("gray.L");
                if (!gray.Contains("gray.N")) gray.Add("gray.N");
            }
            return gray;
        }

        public List<ValidationIssue> ValidateDraftNow()
        {
            return DraftValidator.ValidateDraft(BuildDraftJsonArray(), Current.World, EffectiveUnlocks());
        }

        public bool IsDraftDirty(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length) return false;
            var active = Current.ActivePlayerRules[slotIndex];
            var draft = Slots[slotIndex];
            if (active == null && draft == null) return false;
            if (active == null || draft == null) return true;
            return StableJson.Stringify(active.Raw) != StableJson.Stringify(RuleCatalog.BuildRuleJson(slotIndex, draft));
        }

        private void LoadSlotsFromSnapshot(Snapshot snap)
        {
            if (snap.ParentId == null)
            {
                // 撤销/回溯到最初状态 S0：恢复与“重开”一致的槽 1 基线教程举杯句，避免看起来已放好却四槽全空，
                // 让玩家按空格时误开一轮 0/6 的空规则快照。玩家主动清空全部槽位后敲钟的空规则实验仍然保留。
                ResetDraftsToBaseline();
            }
            else
            {
                for (var i = 0; i < Slots.Length; i++)
                {
                    var rule = snap.ActivePlayerRules[i];
                    if (rule?.Raw is JsonObject raw && RuleCatalog.TryFromRule(raw, out var draft)) Slots[i] = draft;
                    else Slots[i] = null;
                }
            }
            SyncTogglesFromSnapshot(snap);
        }

        private void SyncTogglesFromSnapshot(Snapshot snap)
        {
            GrayLNActive = snap.ActiveGrayRules.Contains("gray.L") && snap.ActiveGrayRules.Contains("gray.N");
            NonexistentUnlocked = snap.Unlocks.Contains("become:Nonexistent");
        }

        public void SetGrayLN(bool active)
        {
            var locked = Current.ActiveGrayRules.Contains("gray.L") && Current.ActiveGrayRules.Contains("gray.N");
            if (locked && !active)
            {
                Notice("灰规 L/N 已在本分支生效，激活后不可关闭（可回溯到生效前的快照或重开）。");
                return;
            }
            if (GrayLNActive == active) return;
            GrayLNActive = active;
            LastPreview = null;
            Notice(active ? "裁定开放：灰规 L/N 已勾选（下次敲钟/静默开轮生效）。" : "裁定开放：灰规 L/N 已取消（仅影响尚未提交的输入）。");
        }

        public void SetNonexistentUnlock(bool unlocked)
        {
            var locked = Current.Unlocks.Contains("become:Nonexistent");
            if (locked && !unlocked)
            {
                Notice("“不存在者”已在本分支解锁，解锁不会随轮次收回（可回溯或重开）。");
                return;
            }
            if (NonexistentUnlocked == unlocked) return;
            NonexistentUnlocked = unlocked;
            LastPreview = null;
            Notice(unlocked ? "实验解锁：不存在者已勾选（下次敲钟/静默开轮生效）。" : "实验解锁：不存在者已取消。");
        }

        /* ----------------------------- 引擎输入 ----------------------------- */

        public bool SubmitRing(bool silentOpen = false)
        {
            RuleDef[] rules;
            try
            {
                rules = BuildDraftRuleDefs();
            }
            catch (Exception ex)
            {
                SetError("规则草稿构造失败：" + ex.Message);
                return false;
            }
            return SubmitRuleDefs(rules, silentOpen ? "silentOpen" : "ring", silentOpen);
        }

        /// <summary>
        /// 外部规则输入桥：把同一批 RuleDef 交给同一个 Engine.Ring/SilentOpen，经同一个 AfterNewSnapshot/OnTransition 广播。
        /// 供规则目录之外的真实规则接入表现层；不修改四槽草稿，不另设事件或驱动。
        /// </summary>
        public bool SubmitRuleDefs(RuleDef[] rules, string reason = "external", bool silentOpen = false)
        {
            if (rules == null)
            {
                SetError("规则输入为空。");
                return false;
            }
            var prev = Current;
            try
            {
                var gray = GrayLNActive ? new List<string> { "gray.L", "gray.N" } : null;
                var unlock = NonexistentUnlocked ? new List<string> { "become:Nonexistent" } : null;
                var next = silentOpen ? Engine.SilentOpen(rules, gray, unlock) : Engine.Ring(rules, gray, unlock);
                RingCount += 1;
                return AfterNewSnapshot(prev, next, reason);
            }
            catch (RuleValidationException ex)
            {
                SetError("规则未通过校验（未提交，不写快照）：" + string.Join("；", ex.Issues.Select(i => i.Code + " " + i.Message)), ex.Issues);
                Cues.Emit(CueKinds.ValidationRejected, ex.Issues.FirstOrDefault()?.Code, null, prev.Round, prev.Goal.Completion);
                return false;
            }
            catch (SimulationAbortException ex)
            {
                SetError($"程序保护中止，已回滚本次输入（{ex.Code}）：{ex.Message}");
                Cues.Emit(CueKinds.SimulationAborted, ex.Code, ex.Message, prev.Round, prev.Goal.Completion);
                return false;
            }
            catch (Exception ex)
            {
                SetError("敲钟提交异常：" + ex.GetType().Name + " " + ex.Message);
                return false;
            }
        }

        public bool FocusSelected()
        {
            if (string.IsNullOrEmpty(SelectedId))
            {
                Notice("先在场景、席位或六杯列表中选中一个对象，再注视。");
                return false;
            }
            return FocusTarget(SelectedId);
        }

        public bool FocusTarget(string targetId)
        {
            var prev = Current;
            Snapshot next;
            try
            {
                next = Engine.Focus(targetId);
                FocusSubmitCount += 1;
            }
            catch (RuleValidationException ex)
            {
                SetError("注视输入被拒绝：" + string.Join("；", ex.Issues.Select(i => i.Code + " " + i.Message)), ex.Issues);
                Cues.Emit(CueKinds.ValidationRejected, ex.Issues.FirstOrDefault()?.Code, null, prev.Round, prev.Goal.Completion);
                return false;
            }
            catch (Exception ex)
            {
                SetError("注视输入异常：" + ex.Message);
                return false;
            }
            if (next.SnapshotId == prev.SnapshotId)
            {
                LastError = "";
                LastIssues.Clear();
                LastMessage = targetId == null ? "当前没有注视目标（视线已移开）。" : $"已注视 {targetId}（状态未变化，不新增快照）。";
                return true;
            }
            return AfterNewSnapshot(prev, next, "focus");
        }

        public bool ClearFocus()
        {
            if (Current.World.FocusId == null)
            {
                Notice("当前没有注视目标。");
                return false;
            }
            return FocusTarget(null);
        }

        public bool Undo()
        {
            var cur = Current;
            if (cur.ParentId == null)
            {
                Notice("已在最初快照 snap.0000，无法继续撤销。");
                return false;
            }
            return JumpToSnapshot(cur.ParentId, "undo");
        }

        /// <summary>回溯到时间线任意已有快照：只移动指针并复位表现，不删除旧分支；旧分支可继续回溯/重放。</summary>
        public bool JumpToSnapshot(string snapshotId, string reason = "jump")
        {
            var cur = Current;
            if (string.IsNullOrEmpty(snapshotId) || Engine.GetSnapshot(snapshotId) == null)
            {
                Notice("目标快照不存在。");
                return false;
            }
            Snapshot next;
            try
            {
                next = Engine.Backtrack(snapshotId);
            }
            catch (Exception ex)
            {
                SetError("回溯失败：" + ex.Message);
                return false;
            }
            if (cur.SnapshotId == next.SnapshotId)
            {
                Notice($"当前已在 {next.SnapshotId}。");
                return true;
            }
            if (reason == "undo") UndoCount += 1; else JumpCount += 1;
            LastPreview = null;
            LoadSlotsFromSnapshot(next);
            LastError = "";
            LastIssues.Clear();
            LastMessage = next.ParentId == null
                ? "已回溯到最初状态 S0（第 0 轮 · 完成度 0/6）；已恢复槽 1 基线举杯句，可直接敲钟。旧分支仍保留，可继续回溯或从此分叉。"
                : $"已回溯到 {next.SnapshotId}（第 {next.Round} 轮 · 完成度 {next.Goal.Completion}/6）；草稿已载入该快照的生效规则。旧分支仍保留，可继续回溯或从此分叉。";
            AddLog(LastMessage);
            Cues.Emit(reason == "undo" ? CueKinds.Undo : CueKinds.Jump, next.SnapshotId, null, next.Round, next.Goal.Completion);
            OnTransition?.Invoke(new TransitionInfo { Prev = cur, Next = next, Trace = null, Animate = false, Reason = reason });
            RefreshStory(emitStageCue: true, isNewSnapshot: false);
            return true;
        }

        public bool Restart()
        {
            try
            {
                Engine = new RuleEngine(_initialWorld, _config);
            }
            catch (Exception ex)
            {
                SetError("重开失败：" + ex.Message);
                return false;
            }
            RestartCount += 1;
            SelectedId = null;
            ResetDraftsToBaseline();
            EventLog.Clear();
            LastError = "";
            LastIssues.Clear();
            GrayLNActive = false;
            NonexistentUnlocked = false;
            LastMessage = "已重开：回到 S0 初态（第 0 轮，完成度 0/6），时间线与保留槽已清空。";
            AddLog(LastMessage);
            Cues.Emit(CueKinds.Restart, "snap.0000", null, 0, 0);
            OnRestart?.Invoke(Engine.GetCurrent());
            InitializeStory();
            return true;
        }

        private bool AfterNewSnapshot(Snapshot prev, Snapshot next, string reason)
        {
            if (next.SnapshotId == prev.SnapshotId)
            {
                LastError = "";
                LastIssues.Clear();
                LastMessage = "状态未变化（未新增快照）。";
                return true;
            }
            LastPreview = null;
            SyncTogglesFromSnapshot(next);
            var raiseOrder = PoseMath.RaiseEventCupOrder(next.Trace);
            var bellPulses = PoseMath.BellEventTimes(next.Trace, 0);
            var completion = next.Goal.Completion;
            var prefix = reason == "focus" ? "注视" : reason == "silentOpen" ? "静默开轮" : reason == "external" ? "规则" : "钟响";
            var emptyRuleNote = (reason == "ring" || reason == "silentOpen") && Slots.All(s => s == null) ? " · 四槽为空：本次按空规则开轮" : "";
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"{prefix} → 第 {next.Round} 轮 · 完成度 {completion}/6 · 举杯事件 {raiseOrder.Count} 只（{string.Join("、", raiseOrder)}）· 钟响事件 {bellPulses.Count} 次 · 快照 {next.SnapshotId} · 哈希 {next.ResultHash.Substring(0, Math.Min(8, next.ResultHash.Length))}{emptyRuleNote}";
            AddLog(LastMessage);
            // 演出/音效事件：按真实 trace 里被消费的事件逐个广播，外部表现层可据此播放，不参与逻辑判定。
            foreach (var step in next.Trace)
            {
                var ev = step.Event;
                if (ev == null) continue;
                switch (ev.Type)
                {
                    case "BellRung": Cues.Emit(CueKinds.BellRung, ev.SubjectId ?? ev.TargetId, ev.SourceRuleId, next.Round, completion); break;
                    case "RaiseSucceeded": Cues.Emit(CueKinds.RaiseSucceeded, ev.CupId ?? ev.TargetId, ev.GuestId, next.Round, completion); break;
                    case "AllSeatedRaised": Cues.Emit(CueKinds.AllSeatedRaised, null, null, next.Round, completion); break;
                    case "ObserveStarted": Cues.Emit(CueKinds.ObserveStarted, ev.TargetId ?? ev.SubjectId, null, next.Round, completion); break;
                    case "Leave":
                        if (ev.Legal == true) Cues.Emit(CueKinds.LegalLeaveSigned, ev.SeatId, ev.GuestId, next.Round, completion);
                        break;
                }
            }
            Cues.Emit(CueKinds.RoundCommitted, next.SnapshotId, reason, next.Round, completion);
            OnTransition?.Invoke(new TransitionInfo
            {
                Prev = prev,
                Next = next,
                Trace = next.Trace,
                Animate = true,
                Reason = reason,
            });
            RefreshStory(emitStageCue: true, isNewSnapshot: true);
            return true;
        }

        /* ----------------------------- 无副作用预演 ----------------------------- */

        public PreviewInfo Preview(bool silentOpen = false)
        {
            PreviewCount += 1;
            var baseSnap = Current;
            var info = new PreviewInfo
            {
                SilentOpen = silentOpen,
                BaseSnapshotId = baseSnap.SnapshotId,
                BaseResultHash = baseSnap.ResultHash,
                BaseRound = baseSnap.Round,
                BaseCompletion = baseSnap.Goal.Completion,
                PreviewRound = baseSnap.Round,
                PreviewCompletion = baseSnap.Goal.Completion,
                WouldStageId = Chapter?.StageId ?? "",
                WouldStageTitle = Chapter?.Title ?? "",
            };
            RuleDef[] rules;
            try
            {
                rules = BuildDraftRuleDefs();
            }
            catch (Exception ex)
            {
                info.Error = "规则草稿构造失败：" + ex.Message;
                LastPreview = info;
                Cues.Emit(CueKinds.PreviewFailed, "draft", info.Error, baseSnap.Round, baseSnap.Goal.Completion);
                return info;
            }
            PreviewOutcome outcome;
            try
            {
                outcome = Engine.Preview(rules, silentOpen, GrayLNActive ? new List<string> { "gray.L", "gray.N" } : null, NonexistentUnlocked ? new List<string> { "become:Nonexistent" } : null);
            }
            catch (Exception ex)
            {
                info.Error = "预演异常：" + ex.Message;
                LastPreview = info;
                Cues.Emit(CueKinds.PreviewFailed, "exception", info.Error, baseSnap.Round, baseSnap.Goal.Completion);
                return info;
            }
            if (!outcome.Ok)
            {
                if (outcome.Phase == "validation" && outcome.Issues.Count > 0)
                {
                    info.Error = "校验未通过：" + string.Join("；", outcome.Issues.Select(i => i.Code + " " + i.Message));
                }
                else
                {
                    info.Error = $"推演中止（{outcome.Code}）：{outcome.Message}";
                }
                LastPreview = info;
                Cues.Emit(CueKinds.PreviewFailed, outcome.Code, info.Error, baseSnap.Round, baseSnap.Goal.Completion);
                return info;
            }
            var previewSnap = outcome.PreviewSnapshot;
            var preChapter = StoryContent.Build(Engine, previewSnap, GetEvidence());
            info.Ok = true;
            info.PreviewRound = previewSnap.Round;
            info.PreviewCompletion = previewSnap.Goal.Completion;
            info.WouldBeSix = previewSnap.Goal.Completion == 6;
            info.WouldBeEnding = preChapter.StoryEnding;
            info.WouldBeDangerous = preChapter.DangerousCompletion;
            info.WouldStageId = preChapter.StageId;
            info.WouldStageTitle = preChapter.Title;
            info.DiffLines = BuildPreviewDiff(baseSnap, previewSnap, Chapter, preChapter);
            LastPreview = info;
            // 预演只广播事件，不写时间线/手记/线索/解锁/灰规，也不触发 OnTransition。
            Cues.Emit(CueKinds.PreviewRun, silentOpen ? "silentOpen" : "ring", null, baseSnap.Round, baseSnap.Goal.Completion);
            return info;
        }

        private static string CupTag(string id)
        {
            if (id != null && id.StartsWith("cup.", StringComparison.Ordinal)) return "第 " + id.Substring(4).TrimStart('0') + " 杯";
            return HumanizeObject(id);
        }

        private static string HumanizeObject(string id)
        {
            if (id == null) return "无";
            if (id == "operator.player") return "你";
            if (id == "bell.01") return "玻璃钟";
            if (id == "input.source") return "输入源";
            if (id.StartsWith("cup.", StringComparison.Ordinal)) return "第 " + id.Substring(4).TrimStart('0') + " 杯";
            if (id.StartsWith("seat.", StringComparison.Ordinal)) return "第 " + id.Substring(5).TrimStart('0') + " 席";
            if (id.StartsWith("guest.", StringComparison.Ordinal)) return "宾客 " + id.Substring(6).TrimStart('0');
            if (id.StartsWith("badge.", StringComparison.Ordinal)) return "第 " + id.Substring(6).TrimStart('0') + " 张工牌";
            if (id.StartsWith("reflection.", StringComparison.Ordinal)) return "第 " + id.Substring(11).TrimStart('0') + " 个倒影";
            if (id.StartsWith("dish.", StringComparison.Ordinal)) return "第 " + id.Substring(5).TrimStart('0') + " 只碟子";
            if (id.StartsWith("banquet.", StringComparison.Ordinal)) return "宴会";
            return id;
        }

        private static string HumanizeIdentity(string token)
        {
            switch (token)
            {
                case "Guest": return "宾客";
                case "MissingWarden": return "失踪守界员";
                case "Autonomous": return "自主者";
                case "Operator": return "操作者";
                case "Nonexistent": return "不存在者";
                default: return token;
            }
        }

        public static string SeatStatusLabel(SeatStatus st)
        {
            if (st == null) return "尚未达成";
            if (st.Resolved) return st.Via == "LegalLeave" ? "已合法离席" : "已举杯归位";
            switch (st.Reason)
            {
                case "EmptySeatNoLegalLeave": return "尚无入席者";
                case "NoRaiseRecord": return "尚未举杯";
                case "CupOwnerMismatch": return "对应杯主人不符";
                case "CupMissing": return "缺少对应杯";
                case "GuestNotEligible": return "宾客资格无效";
                case "BlockedByConflict": return "被冲突阻塞";
                case "Fulfilled": return "已举杯归位";
                case "LegalLeaveRecorded": return "已合法离席";
                default: return "尚未达成";
            }
        }

        private static string OwnerLabel(WorldState w, string id)
        {
            return w.Relations.Belongs.TryGetValue(id, out var owner) ? HumanizeObject(owner) : "无主";
        }

        private static List<string> BuildPreviewDiff(Snapshot baseSnap, Snapshot pre, ChapterView baseChapter, ChapterView preChapter)
        {
            var lines = new List<string>();
            var bw = baseSnap.World;
            var pw = pre.World;
            if (baseSnap.Round != pre.Round) lines.Add($"轮次：第 {baseSnap.Round} 轮 → 第 {pre.Round} 轮");
            if (baseSnap.Goal.Completion != pre.Goal.Completion) lines.Add($"完成度：{baseSnap.Goal.Completion}/6 → {pre.Goal.Completion}/6");
            if (baseSnap.Goal.Completion == pre.Goal.Completion) lines.Add($"完成度不变（{pre.Goal.Completion}/6），但下列状态可能变化");

            foreach (var seatId in pre.Goal.SeatStatus.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var after = pre.Goal.SeatStatus[seatId];
                baseSnap.Goal.SeatStatus.TryGetValue(seatId, out var before);
                var b = SeatStatusLabel(before);
                var a = SeatStatusLabel(after);
                if (b != a)
                {
                    var guest = after.GuestId != null ? $"（{HumanizeObject(after.GuestId)}）" : "";
                    lines.Add($"{HumanizeObject(seatId)}{guest}：{b} → {a}");
                }
            }

            foreach (var id in pw.Objects.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var po = pw.Objects[id];
                bw.Objects.TryGetValue(id, out var bo);
                var bIds = bo == null ? new HashSet<string>() : new HashSet<string>(bo.Identities);
                var aIds = new HashSet<string>(po.Identities);
                foreach (var added in aIds.Where(x => !bIds.Contains(x)).OrderBy(x => x, StringComparer.Ordinal))
                    lines.Add($"{HumanizeObject(id)} 获得身份：{HumanizeIdentity(added)}");
                foreach (var removed in bIds.Where(x => !aIds.Contains(x)).OrderBy(x => x, StringComparer.Ordinal))
                    lines.Add($"{HumanizeObject(id)} 失去身份：{HumanizeIdentity(removed)}");
                var bName = bo?.Name ?? "Blank";
                var aName = po.Name ?? "Blank";
                if (bName != aName) lines.Add($"{HumanizeObject(id)} 的名字：{HumanizeText(bName)} → {HumanizeText(aName)}");
                var bRaised = bo?.Raised ?? false;
                if (bRaised != po.Raised) lines.Add($"{HumanizeObject(id)}：{(po.Raised ? "举起" : "落回碟上")}");
            }

            var ownerIds = new HashSet<string>(bw.Relations.Belongs.Keys.Concat(pw.Relations.Belongs.Keys));
            foreach (var id in ownerIds.OrderBy(k => k, StringComparer.Ordinal))
            {
                var b = OwnerLabel(bw, id);
                var a = OwnerLabel(pw, id);
                if (b != a) lines.Add($"{HumanizeObject(id)} 的主人：{b} → {a}");
            }

            var seatedIds = new HashSet<string>(bw.Relations.SeatedAt.Keys.Concat(pw.Relations.SeatedAt.Keys));
            foreach (var guest in seatedIds.OrderBy(k => k, StringComparer.Ordinal))
            {
                var hasB = bw.Relations.SeatedAt.TryGetValue(guest, out var bSeat);
                var hasA = pw.Relations.SeatedAt.TryGetValue(guest, out var aSeat);
                if (hasB == hasA && bSeat == aSeat) continue;
                if (!hasB && hasA) lines.Add($"{HumanizeObject(guest)} 入席 {HumanizeObject(aSeat)}");
                else if (hasB && !hasA) lines.Add($"{HumanizeObject(guest)} 离开 {HumanizeObject(bSeat)}");
                else lines.Add($"{HumanizeObject(guest)} 的席位：{HumanizeObject(bSeat)} → {HumanizeObject(aSeat)}");
            }

            foreach (var id in bw.Relations.Follows.Keys.Concat(pw.Relations.Follows.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            {
                bw.Relations.Follows.TryGetValue(id, out var b);
                pw.Relations.Follows.TryGetValue(id, out var a);
                if (b != a) lines.Add($"{HumanizeObject(id)} 跟随：{HumanizeObject(b)} → {HumanizeObject(a)}");
            }
            foreach (var id in bw.Relations.Reflects.Keys.Concat(pw.Relations.Reflects.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            {
                bw.Relations.Reflects.TryGetValue(id, out var b);
                pw.Relations.Reflects.TryGetValue(id, out var a);
                if (b != a) lines.Add($"{HumanizeObject(id)} 映照：{HumanizeObject(b)} → {HumanizeObject(a)}");
            }
            foreach (var id in bw.Relations.Observes.Keys.Concat(pw.Relations.Observes.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            {
                bw.Relations.Observes.TryGetValue(id, out var b);
                pw.Relations.Observes.TryGetValue(id, out var a);
                if (b != a) lines.Add($"{HumanizeObject(id)} 的注视：{HumanizeObject(b)} → {HumanizeObject(a)}");
            }

            foreach (var cupId in pw.ProofTags.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var tags = pw.ProofTags[cupId];
                bw.ProofTags.TryGetValue(cupId, out var beforeTags);
                var bText = ProofTagText(beforeTags);
                var aText = ProofTagText(tags);
                if (bText != aText) lines.Add($"{HumanizeObject(cupId)} 的证明线索：{(bText.Length == 0 ? "无" : bText)} → {(aText.Length == 0 ? "无" : aText)}");
            }
            foreach (var added in pw.ProofLedger.Where(x => !bw.ProofLedger.Contains(x)))
                lines.Add($"证明成立：{HumanizeObject(added)} 被记入证明名册");
            foreach (var gid in pre.ActiveGrayRules.Where(g => !baseSnap.ActiveGrayRules.Contains(g)))
                lines.Add("灰色规则启用：" + (gid == "gray.G" ? "G（回合开始登记证明主人为宾客）" : gid == "gray.L" ? "L（已入席的不存在者合法离席）" : gid == "gray.N" ? "N（合法离席者成为不存在者）" : gid));
            foreach (var u in pre.Unlocks.Where(u => !baseSnap.Unlocks.Contains(u)))
                lines.Add("实验解锁生效：不存在者");
            foreach (var rec in pw.RoundStats.LegalLeaves)
            {
                if (bw.RoundStats.LegalLeaves.Any(r => r.SeatId == rec.SeatId && r.GuestId == rec.GuestId && r.IssuerRuleId == rec.IssuerRuleId)) continue;
                lines.Add($"合法离席记录：{HumanizeObject(rec.GuestId)} 离开 {HumanizeObject(rec.SeatId)}（签发：{GrayName(rec.IssuerRuleId)}）");
            }
            if (bw.Conflicts.Count != pw.Conflicts.Count) lines.Add($"规则冲突：{bw.Conflicts.Count} → {pw.Conflicts.Count}");
            if (bw.Anomalies.Count != pw.Anomalies.Count) lines.Add($"越界/异常提示：{bw.Anomalies.Count} → {pw.Anomalies.Count}");

            var bellCount = pre.Trace.Count(st => st.Event?.Type == "BellRung");
            var raiseCount = pre.Trace.Count(st => st.Event?.Type == "RaiseSucceeded");
            var allCount = pre.Trace.Count(st => st.Event?.Type == "AllSeatedRaised");
            var leaveCount = pre.Trace.Count(st => st.Event?.Type == "Leave");
            lines.Add($"本轮事件：钟响 {bellCount} 次 · 举杯 {raiseCount} 次 · 全员举杯 {allCount} 次 · 离席 {leaveCount} 次");
            if (baseChapter.StageId != preChapter.StageId)
                lines.Add($"章节阶段：{baseChapter.Title} → {preChapter.Title}（仅预演）");
            if (lines.Count == 0) lines.Add("结果与当前快照一致，没有字段差异。");
            return lines;
        }

        private static string ProofTagText(ProofTags tags)
        {
            if (tags == null) return "";
            var parts = new List<string>();
            if (tags.Tie) parts.Add("并列");
            if (tags.Follow) parts.Add("跟随");
            if (tags.Reflection) parts.Add("映照");
            return string.Join("、", parts);
        }

        private static string HumanizeText(string value)
        {
            switch (value)
            {
                case "Blank": return "空白";
                case "OperatorName": return "操作者名";
                default: return value;
            }
        }

        private static string GrayName(string ruleId)
        {
            switch (ruleId)
            {
                case "gray.G": return "灰规 G";
                case "gray.L": return "灰规 L";
                case "gray.N": return "灰规 N";
                default: return ruleId ?? "规则";
            }
        }

        public void ContinueExploring()
        {
            LastError = "";
            LastIssues.Clear();
            LastMessage = Chapter != null && Chapter.EndingAchieved
                ? "继续探索：保留已达成过的安全结局记录，在同一分支继续自由实验；新快照可能不再满足当前安全结局条件。"
                : "继续探索：当前尚未到达安全结局，可继续推进章节。";
            Cues.Emit(CueKinds.ContinueExploring, Chapter?.StageId, null, Current.Round, Current.Goal.Completion);
        }

        /* ----------------------------- 保留异常 ----------------------------- */

        private static void SetInitProperty(object target, string name, object value)
        {
            var prop = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null) throw new MissingMemberException(target.GetType().Name, name);
            prop.SetValue(target, value);
        }

        public List<string> RetainableOwnerlessCups()
        {
            var cur = Current;
            return PoseMath.CupIds.Where(cupId =>
                cur.World.Objects.TryGetValue(cupId, out var obj) && obj.Exists && !cur.World.Relations.Belongs.ContainsKey(cupId)).ToList();
        }

        /// <summary>保留当前世界里任意无主杯的“无主/悬空”异常作为证据；保留槽跨回溯保留、不改变世界状态。</summary>
        public EvidenceOutcome RetainCupEvidence(string cupId, bool confirmReplace = false)
        {
            var cur = Current;
            if (string.IsNullOrEmpty(cupId) || !cur.World.Objects.TryGetValue(cupId, out var obj) || !obj.Exists)
            {
                Notice("目标杯子不存在，无法保留。");
                return null;
            }
            if (cur.World.Relations.Belongs.ContainsKey(cupId))
            {
                Notice("这只杯子已有主人，不是无主异常。");
                return null;
            }
            var desc = PoseMath.DescribeWorldCup(cur.World, cur.Round, cupId);
            var phenomenon = desc.Anomaly ? "悬空" : "无主";
            try
            {
                // EvidenceInput 的 required/init 成员在 Unity C# 9 中无法用对象初始化器构造，运行时用反射填入同一组真实属性。
                var input = (EvidenceInput)Activator.CreateInstance(typeof(EvidenceInput));
                SetInitProperty(input, "ObjectId", cupId);
                SetInitProperty(input, "ConflictType", "Ownerless");
                SetInitProperty(input, "VisiblePhenomenon", phenomenon);
                var outcome = Engine.RetainEvidence(input, confirmReplace);
                if (outcome.Ok)
                {
                    LastPreview = null;
                    LastError = "";
                    LastIssues.Clear();
                    LastMessage = $"已保留异常：{outcome.Evidence.ObjectId} · {outcome.Evidence.VisiblePhenomenon}（来源 {outcome.Evidence.SourceSnapshotId}）";
                    AddLog(LastMessage);
                    Cues.Emit(CueKinds.EvidenceRetained, cupId, outcome.Evidence.VisiblePhenomenon, cur.Round, cur.Goal.Completion);
                    RefreshStory(emitStageCue: true, isNewSnapshot: false);
                }
                else if (outcome.Code == "EVIDENCE_REPLACE_CONFIRM")
                {
                    Notice("保留槽已有证据；若确认替换，请再点“替换保留槽”。");
                }
                else
                {
                    Notice("保留异常失败：" + outcome.Code + " " + outcome.Message);
                }
                return outcome;
            }
            catch (Exception ex)
            {
                SetError("保留异常异常：" + ex.Message);
                return null;
            }
        }

        public EvidenceOutcome RetainSixthCupAnomaly()
        {
            var cur = Current;
            var desc = PoseMath.DescribeWorldCup(cur.World, cur.Round, "cup.06");
            if (!desc.Anomaly)
            {
                Notice("当前没有可保留的第六杯悬空异常（初态落碟或第六杯已有主人/已举起）。");
                return null;
            }
            return RetainCupEvidence("cup.06", false);
        }

        public bool ClearEvidence()
        {
            var cur = Current;
            var cleared = Engine.ClearEvidence();
            LastError = "";
            LastIssues.Clear();
            LastMessage = cleared ? "保留槽已清空；历史快照与时间线不受影响。" : "保留槽本来就是空的。";
            if (cleared)
            {
                LastPreview = null;
                AddLog(LastMessage);
                Cues.Emit(CueKinds.EvidenceCleared, null, null, cur.Round, cur.Goal.Completion);
                RefreshStory(emitStageCue: true, isNewSnapshot: false);
            }
            return cleared;
        }

        public EvidenceSlot GetEvidence() => Engine.GetEvidence();

        /* ----------------------------- 时间线视图 ----------------------------- */

        public sealed class TimelineItem
        {
            public string SnapshotId;
            public string ParentId;
            public string BranchId;
            public int Round;
            public int Completion;
            public string Command;
            public bool Current;
            public bool OnCurrentBranch;
        }

        public List<TimelineItem> GetTimeline()
        {
            var current = Current;
            var chain = new HashSet<string>(Engine.GetHistory(current).Select(s => s.SnapshotId), StringComparer.Ordinal);
            return Engine.Timeline.Values
                .OrderBy(s => s.SnapshotId, StringComparer.Ordinal)
                .Select(s => new TimelineItem
                {
                    SnapshotId = s.SnapshotId,
                    ParentId = s.ParentId,
                    BranchId = s.BranchId,
                    Round = s.Round,
                    Completion = s.Goal.Completion,
                    Command = s.InputCommand ?? "initial",
                    Current = s.SnapshotId == current.SnapshotId,
                    OnCurrentBranch = chain.Contains(s.SnapshotId),
                })
                .ToList();
        }

        public string BranchSummary()
        {
            var cur = Current;
            return cur.BranchId == "main" ? "主线" : "分叉 " + cur.BranchId;
        }
    }
}
