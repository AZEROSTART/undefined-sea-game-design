using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Mixiang.Rules;

namespace MixiangUnity
{
    public enum SlotField
    {
        Subject = 0,
        Trigger = 1,
        Cond1 = 2,
        Cond2 = 3,
        Action = 4,
    }

    public sealed class CatalogOption
    {
        public string Label;
        public string Json; // null 表示“无/持续生效”
    }

    /// <summary>一个规则槽的结构化选择：主体、触发事件、两个可选“且”条件、动作。数字为词条目录下标。</summary>
    public sealed class SlotDraft
    {
        public int Subject;
        public int Trigger;
        public int Cond1;
        public int Cond2;
        public int Action;

        public static SlotDraft Baseline() => new SlotDraft { Subject = 0, Trigger = 1, Cond1 = 0, Cond2 = 0, Action = 0 };

        public SlotDraft Clone() => new SlotDraft { Subject = Subject, Trigger = Trigger, Cond1 = Cond1, Cond2 = Cond2, Action = Action };
    }

    /// <summary>
    /// 受限白名单的结构化规则目录（对应技术设计 §7 “结构化规则选择，不提供自由文本输入”）。
    /// 四条槽里的规则完全由这些词条拼装成真实 RuleDef JSON，再交给 Mixiang.Rules 的 DraftValidator/RuleEngine 校验和推演；
    /// 这里不包含任何对结果（5/6、6/6、哈希或具体对象）的预设。
    /// </summary>
    public static class RuleCatalog
    {
        public const int SlotCount = 4;

        public static readonly CatalogOption[] Subjects =
        {
            Option("已入席的宾客", "{\"kind\":\"type\",\"identity\":\"Guest\",\"seated\":\"seated\"}"),
            Option("任一席位", "{\"kind\":\"type\",\"type\":\"Seat\"}"),
            Option("具有宾客身份且未入席的席位", "{\"kind\":\"type\",\"type\":\"Seat\",\"identity\":\"Guest\",\"seated\":\"unseated\"}"),
            Option("任一杯子", "{\"kind\":\"type\",\"type\":\"Cup\"}"),
            Option("任一宾客", "{\"kind\":\"type\",\"type\":\"Guest\"}"),
            Option("任一工牌", "{\"kind\":\"type\",\"type\":\"Badge\"}"),
            Option("任一钟", "{\"kind\":\"type\",\"type\":\"Bell\"}"),
            Option("操作者", "{\"kind\":\"id\",\"id\":\"operator.player\"}"),
        };

        public static readonly CatalogOption[] Triggers =
        {
            Option("持续生效（无事件）", null),
            Option("每当钟响起", "{\"event\":\"BellRung\"}"),
            Option("每当回合开始", "{\"event\":\"RoundStarted\"}"),
            Option("每当有人举杯成功", "{\"event\":\"RaiseSucceeded\"}"),
            Option("每当目光注视", "{\"event\":\"ObserveStarted\"}"),
        };

        public static readonly CatalogOption[] Conditions =
        {
            Option("无", null),
            Option("该席位没有入席者", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"self\"}},\"exists\":false}"),
            Option("该席位已有入席者", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"self\"}},\"exists\":true}"),
            Option("杯子与席位对应（绑定 seat）", "{\"kind\":\"Relation\",\"relation\":\"CorrespondsTo\",\"left\":{\"kind\":\"self\"},\"right\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"}}"),
            Option("该杯子没有主人", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"ownerOf\",\"of\":{\"kind\":\"self\"}},\"exists\":false}"),
        };

        public static readonly CatalogOption[] Actions =
        {
            Option("举起 与其席位对应且属于自己的杯子", "{\"kind\":\"Raise\",\"polarity\":\"add\",\"target\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"seatOf\",\"of\":{\"kind\":\"self\"}},\"targetType\":\"Cup\"}}"),
            Option("成为 宾客", "{\"kind\":\"Become\",\"polarity\":\"add\",\"identity\":\"Guest\"}"),
            Option("入席 自己", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"self\"}}"),
            Option("属于 入席该席位的宾客", "{\"kind\":\"Belong\",\"polarity\":\"add\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"}}}"),
            Option("成为 不存在者", "{\"kind\":\"Become\",\"polarity\":\"add\",\"identity\":\"Nonexistent\"}"),
            Option("入席 第六席", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"const\",\"id\":\"seat.06\"}}"),
            Option("响起 钟声", "{\"kind\":\"Ring\",\"polarity\":\"add\"}"),
            Option("不再入席（离开所在席位）", "{\"kind\":\"SeatAt\",\"polarity\":\"remove\",\"target\":{\"kind\":\"seatOf\",\"of\":{\"kind\":\"self\"}}}"),
        };

        // 语义命名（供测试与自动化操作引用；玩法本身不依赖这些下标的具体值）。
        public const int SubjSeatedGuest = 0;
        public const int SubjAnySeat = 1;
        public const int SubjGuestUnseatedSeat = 2;
        public const int SubjAnyCup = 3;
        public const int TrigContinuous = 0;
        public const int TrigBellRung = 1;
        public const int CondNone = 0;
        public const int CondSeatEmpty = 1;
        public const int CondCupCorrespondsSeat = 3;
        public const int ActRaise = 0;
        public const int ActBecomeGuest = 1;
        public const int ActSeatAtSelf = 2;
        public const int ActBelongSeatedGuest = 3;

        private static CatalogOption Option(string label, string json) => new CatalogOption { Label = label, Json = json };

        public static CatalogOption[] OptionsFor(SlotField field)
        {
            switch (field)
            {
                case SlotField.Subject: return Subjects;
                case SlotField.Trigger: return Triggers;
                case SlotField.Cond1: return Conditions;
                case SlotField.Cond2: return Conditions;
                case SlotField.Action: return Actions;
                default: throw new ArgumentOutOfRangeException(nameof(field));
            }
        }

        public static int GetField(SlotDraft d, SlotField field)
        {
            switch (field)
            {
                case SlotField.Subject: return d.Subject;
                case SlotField.Trigger: return d.Trigger;
                case SlotField.Cond1: return d.Cond1;
                case SlotField.Cond2: return d.Cond2;
                case SlotField.Action: return d.Action;
                default: throw new ArgumentOutOfRangeException(nameof(field));
            }
        }

        public static void SetField(SlotDraft d, SlotField field, int value)
        {
            switch (field)
            {
                case SlotField.Subject: d.Subject = value; break;
                case SlotField.Trigger: d.Trigger = value; break;
                case SlotField.Cond1: d.Cond1 = value; break;
                case SlotField.Cond2: d.Cond2 = value; break;
                case SlotField.Action: d.Action = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(field));
            }
        }

        public static int CycleField(SlotDraft d, SlotField field, int delta)
        {
            var options = OptionsFor(field);
            var current = GetField(d, field);
            var next = ((current + delta) % options.Length + options.Length) % options.Length;
            SetField(d, field, next);
            return next;
        }

        public static JsonNode Payload(CatalogOption option) => option.Json == null ? null : JsonNode.Parse(option.Json);

        public static string RuleIdForSlot(int slotIndex) => "u.slot" + (slotIndex + 1);

        public static string BuildLabel(SlotDraft d)
        {
            var pieces = new List<string>();
            var trigger = Triggers[d.Trigger];
            if (!string.IsNullOrEmpty(trigger.Json)) pieces.Add(trigger.Label);
            var conds = new List<string>();
            if (!string.IsNullOrEmpty(Conditions[d.Cond1].Json)) conds.Add(Conditions[d.Cond1].Label);
            if (!string.IsNullOrEmpty(Conditions[d.Cond2].Json)) conds.Add(Conditions[d.Cond2].Label);
            if (conds.Count > 0) pieces.Add("若" + string.Join("且", conds));
            var prefix = pieces.Count > 0 ? string.Join("，", pieces) + "：" : "";
            return prefix + Subjects[d.Subject].Label + " → " + Actions[d.Action].Label + "。";
        }

        /// <summary>把槽位草稿转成真实引擎接受的规则 JSON（ownerKind=player，稳定 ID）。</summary>
        public static JsonObject BuildRuleJson(int slotIndex, SlotDraft d)
        {
            var conditions = new JsonArray();
            var c1 = Payload(Conditions[d.Cond1]);
            var c2 = Payload(Conditions[d.Cond2]);
            if (c1 != null) conditions.Add(c1);
            if (c2 != null) conditions.Add(c2);
            var rule = new JsonObject
            {
                ["id"] = RuleIdForSlot(slotIndex),
                ["ownerKind"] = "player",
                ["label"] = BuildLabel(d),
                ["subject"] = Payload(Subjects[d.Subject]),
                ["conditions"] = conditions,
                ["action"] = Payload(Actions[d.Action]),
            };
            var trigger = Payload(Triggers[d.Trigger]);
            if (trigger != null) rule["trigger"] = trigger;
            return rule;
        }

        public static RuleDef BuildRuleDef(int slotIndex, SlotDraft d)
        {
            return RuleParser.Parse(BuildRuleJson(slotIndex, d));
        }

        private static bool JsonEquals(JsonNode a, JsonNode b)
        {
            if (a == null || b == null) return a == null && b == null;
            return StableJson.Stringify(a) == StableJson.Stringify(b);
        }

        /// <summary>从快照中的生效规则反解回槽位草稿（撤销/回溯后把生效规则载回四槽）。仅支持本目录组装的规则。</summary>
        public static bool TryFromRule(JsonObject raw, out SlotDraft draft)
        {
            draft = null;
            if (raw == null) return false;
            var outDraft = new SlotDraft();
            var subject = raw["subject"] as JsonObject;
            if (subject == null) return false;
            if (!MatchOption(Subjects, subject, out var subjectIdx)) return false;
            outDraft.Subject = subjectIdx;

            var triggerNode = raw["trigger"] as JsonObject;
            if (triggerNode == null)
            {
                outDraft.Trigger = 0;
            }
            else
            {
                if (!MatchOption(Triggers.Skip(1).ToArray(), triggerNode, out var triggerIdx)) return false;
                outDraft.Trigger = triggerIdx + 1;
            }

            var conds = raw["conditions"] as JsonArray;
            var mapped = new List<int>();
            if (conds != null)
            {
                foreach (var c in conds)
                {
                    if (c is not JsonObject co) return false;
                    if (!MatchOption(Conditions.Skip(1).ToArray(), co, out var condIdx)) return false;
                    mapped.Add(condIdx + 1);
                }
            }
            if (mapped.Count > 2) return false;
            outDraft.Cond1 = mapped.Count >= 1 ? mapped[0] : 0;
            outDraft.Cond2 = mapped.Count >= 2 ? mapped[1] : 0;

            var action = raw["action"] as JsonObject;
            if (action == null) return false;
            if (!MatchOption(Actions, action, out var actionIdx)) return false;
            outDraft.Action = actionIdx;
            draft = outDraft;
            return true;
        }

        private static bool MatchOption(CatalogOption[] options, JsonObject payload, out int index)
        {
            for (var i = 0; i < options.Length; i++)
            {
                var candidate = Payload(options[i]);
                if (candidate != null && JsonEquals(candidate, payload))
                {
                    index = i;
                    return true;
                }
            }
            index = -1;
            return false;
        }
    }
}
