using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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

    /// <summary>
    /// 玩法控制器：持有一个真实 Mixiang.Rules.RuleEngine，把四槽结构化草稿、注视、敲钟、撤销、重开与保留异常
    /// 全部转成引擎输入。得分、事件、杯姿态和哈希都只从引擎快照读取，不在表现层写死任何结果。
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

        public event Action<TransitionInfo> OnTransition;
        public event Action<Snapshot> OnRestart;

        public GameController(WorldState initialWorld, EngineConfig config)
        {
            _initialWorld = initialWorld;
            _config = config;
            Engine = new RuleEngine(initialWorld, config);
            ResetDraftsToBaseline();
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
            while (EventLog.Count > 7) EventLog.RemoveAt(0);
        }

        private void SetError(string message, IEnumerable<ValidationIssue> issues = null)
        {
            LastError = message;
            LastMessage = "";
            LastIssues = issues == null ? new List<ValidationIssue>() : issues.ToList();
            AddLog("未提交：" + message);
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
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"槽 {slotIndex + 1} 新建草稿（预填基线举杯句，可逐项替换；敲钟后生效）";
        }

        public void ClearSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length) return;
            Slots[slotIndex] = null;
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"槽 {slotIndex + 1} 已清空（敲钟后生效）";
        }

        public void CycleSlotField(int slotIndex, SlotField field, int delta)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Length || Slots[slotIndex] == null) return;
            RuleCatalog.CycleField(Slots[slotIndex], field, delta);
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

        public List<ValidationIssue> ValidateDraftNow()
        {
            return DraftValidator.ValidateDraft(BuildDraftJsonArray(), Current.World, Current.Unlocks);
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
            for (var i = 0; i < Slots.Length; i++)
            {
                var rule = snap.ActivePlayerRules[i];
                if (rule?.Raw is JsonObject raw && RuleCatalog.TryFromRule(raw, out var draft)) Slots[i] = draft;
                else Slots[i] = null;
            }
        }

        /* ----------------------------- 引擎输入 ----------------------------- */

        public bool SubmitRing()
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
            return SubmitRuleDefs(rules, "ring");
        }

        /// <summary>
        /// 外部规则输入桥：把同一批 RuleDef 交给同一个 Engine.Ring，经同一个 AfterNewSnapshot/OnTransition 广播。
        /// 供规则目录之外的真实规则（如“任一宾客只能举起自己席位的杯子”→单人举杯、其余被拒）接入表现层；
        /// 不修改四槽草稿，不另设事件或驱动，界面与玩法仍只走 SubmitRing。
        /// </summary>
        public bool SubmitRuleDefs(RuleDef[] rules, string reason = "external")
        {
            if (rules == null)
            {
                SetError("规则输入为空。");
                return false;
            }
            var prev = Current;
            try
            {
                var next = Engine.Ring(rules);
                RingCount += 1;
                return AfterNewSnapshot(prev, next, reason);
            }
            catch (RuleValidationException ex)
            {
                SetError("规则草稿未通过校验（规则不进入槽位，不触发世界变化）：" + string.Join("；", ex.Issues.Select(i => i.Code + " " + i.Message)), ex.Issues);
                return false;
            }
            catch (SimulationAbortException ex)
            {
                SetError($"程序保护中止，已回滚本次输入（{ex.Code}）：{ex.Message}");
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
                Notice("先在场景或六杯列表中选中一个对象，再注视。");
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
            Snapshot next;
            try
            {
                next = Engine.Backtrack(cur.ParentId);
            }
            catch (Exception ex)
            {
                SetError("撤销失败：" + ex.Message);
                return false;
            }
            UndoCount += 1;
            LoadSlotsFromSnapshot(next);
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"已撤销到 {next.SnapshotId}（第 {next.Round} 轮 · 完成度 {next.Goal.Completion}/6）；草稿已载入该快照的生效规则。";
            AddLog(LastMessage);
            OnTransition?.Invoke(new TransitionInfo { Prev = cur, Next = next, Trace = null, Animate = false, Reason = "undo" });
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
            LastMessage = "已重开：回到 S0 初态（第 0 轮，完成度 0/6），时间线与保留槽已清空。";
            AddLog(LastMessage);
            OnRestart?.Invoke(Engine.GetCurrent());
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
            var raiseOrder = PoseMath.RaiseEventCupOrder(next.Trace);
            var bellPulses = PoseMath.BellEventTimes(next.Trace, 0);
            var completion = next.Goal.Completion;
            var prefix = reason == "focus" ? "注视" : reason == "external" ? "规则" : "钟响";
            LastError = "";
            LastIssues.Clear();
            LastMessage = $"{prefix} → 第 {next.Round} 轮 · 完成度 {completion}/6 · 举杯事件 {raiseOrder.Count} 只（{string.Join("、", raiseOrder)}）· 钟响事件 {bellPulses.Count} 次 · 快照 {next.SnapshotId} · 哈希 {next.ResultHash.Substring(0, Math.Min(8, next.ResultHash.Length))}";
            AddLog(LastMessage);
            OnTransition?.Invoke(new TransitionInfo
            {
                Prev = prev,
                Next = next,
                Trace = next.Trace,
                Animate = true,
                Reason = reason,
            });
            return true;
        }

        /* ----------------------------- 保留异常 ----------------------------- */

        private static void SetInitProperty(object target, string name, object value)
        {
            var prop = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null) throw new MissingMemberException(target.GetType().Name, name);
            prop.SetValue(target, value);
        }

        public EvidenceOutcome RetainSixthCupAnomaly()
        {
            var desc = PoseMath.DescribeWorldCup(Current.World, Current.Round, "cup.06");
            if (!desc.Anomaly)
            {
                Notice("当前没有可保留的第六杯悬空异常（初态落碟或第六杯已有主人/已举起）。");
                return null;
            }
            try
            {
                // EvidenceInput 的 required/init 成员在 Unity C# 9 中无法用对象初始化器构造，运行时用反射填入同一组真实属性。
                var input = (EvidenceInput)Activator.CreateInstance(typeof(EvidenceInput));
                SetInitProperty(input, "ObjectId", "cup.06");
                SetInitProperty(input, "ConflictType", "Ownerless");
                SetInitProperty(input, "VisiblePhenomenon", "悬空");
                var outcome = Engine.RetainEvidence(input, false);
                if (outcome.Ok)
                {
                    LastError = "";
                    LastIssues.Clear();
                    LastMessage = $"已保留异常：{outcome.Evidence.ObjectId} · {outcome.Evidence.VisiblePhenomenon}（来源 {outcome.Evidence.SourceSnapshotId}）";
                    AddLog(LastMessage);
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

        public bool ClearEvidence()
        {
            var cleared = Engine.ClearEvidence();
            LastError = "";
            LastIssues.Clear();
            LastMessage = cleared ? "保留槽已清空；历史快照与时间线不受影响。" : "保留槽本来就是空的。";
            if (cleared) AddLog(LastMessage);
            return cleared;
        }

        public EvidenceSlot GetEvidence() => Engine.GetEvidence();
    }
}
