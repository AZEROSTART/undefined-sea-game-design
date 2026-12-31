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
        Exception = 5,
    }

    public sealed class CatalogOption
    {
        public string Label;
        public string Json; // null 表示“无/持续生效”
    }

    /// <summary>一个规则槽的结构化选择：主体、触发事件、两个可选“且”条件、动作、可选例外。数字为词条目录下标。</summary>
    public sealed class SlotDraft
    {
        public int Subject;
        public int Trigger;
        public int Cond1;
        public int Cond2;
        public int Action;
        public int Exception;

        public static SlotDraft Baseline() => new SlotDraft { Subject = 0, Trigger = 1, Cond1 = 0, Cond2 = 0, Action = 0, Exception = 0 };

        public SlotDraft Clone() => new SlotDraft { Subject = Subject, Trigger = Trigger, Cond1 = Cond1, Cond2 = Cond2, Action = Action, Exception = Exception };
    }

    /// <summary>
    /// 受限白名单的结构化规则目录：词条对齐 rule-engine/src/vocabulary.ts 与 04 设计文档的八类动作/六类条件/六类关系，
    /// 只作为可组合的积木，不包含任何对特定路线、结果（5/6、6/6、哈希、发现或具体对象）的预设；
    /// 每条规则拼成真实 RuleDef JSON 后交由 Mixiang.Rules 的 DraftValidator/RuleEngine 校验和推演。
    /// </summary>
    public static class RuleCatalog
    {
        public const int SlotCount = 4;

        public static readonly CatalogOption[] Subjects =
        {
            // 0-7：既有词条（保持下标稳定，兼容既有回归与验收）
            Option("已入席的宾客", "{\"kind\":\"type\",\"identity\":\"Guest\",\"seated\":\"seated\"}"),
            Option("任一席位", "{\"kind\":\"type\",\"type\":\"Seat\"}"),
            Option("具有宾客身份且未入席的席位", "{\"kind\":\"type\",\"type\":\"Seat\",\"identity\":\"Guest\",\"seated\":\"unseated\"}"),
            Option("任一杯子", "{\"kind\":\"type\",\"type\":\"Cup\"}"),
            Option("任一宾客", "{\"kind\":\"type\",\"type\":\"Guest\"}"),
            Option("任一工牌", "{\"kind\":\"type\",\"type\":\"Badge\"}"),
            Option("任一钟", "{\"kind\":\"type\",\"type\":\"Bell\"}"),
            Option("操作者", "{\"kind\":\"id\",\"id\":\"operator.player\"}"),
            // 8+：为完整章节、十条路线与等价写法补齐的结构化词条
            Option("已入席的失踪守界员", "{\"kind\":\"type\",\"type\":\"Guest\",\"identity\":\"MissingWarden\",\"seated\":\"seated\"}"),
            Option("任一倒影", "{\"kind\":\"type\",\"type\":\"Reflection\"}"),
            Option("倒影·宾客且未入席", "{\"kind\":\"type\",\"type\":\"Reflection\",\"identity\":\"Guest\",\"seated\":\"unseated\"}"),
            Option("杯子·宾客且未入席", "{\"kind\":\"type\",\"type\":\"Cup\",\"identity\":\"Guest\",\"seated\":\"unseated\"}"),
            Option("钟·宾客且未入席", "{\"kind\":\"type\",\"type\":\"Bell\",\"identity\":\"Guest\",\"seated\":\"unseated\"}"),
            Option("工牌·宾客且未入席", "{\"kind\":\"type\",\"type\":\"Badge\",\"identity\":\"Guest\",\"seated\":\"unseated\"}"),
            Option("工牌·宾客且已入席", "{\"kind\":\"type\",\"type\":\"Badge\",\"identity\":\"Guest\",\"seated\":\"seated\"}"),
            Option("宾客且含自主者身份", "{\"kind\":\"type\",\"identity\":\"Guest\",\"alsoIdentity\":\"Autonomous\"}"),
        };

        public static readonly CatalogOption[] Triggers =
        {
            Option("持续生效（无事件）", null),
            Option("每当钟响起", "{\"event\":\"BellRung\"}"),
            Option("每当回合开始", "{\"event\":\"RoundStarted\"}"),
            Option("每当有人举杯成功", "{\"event\":\"RaiseSucceeded\"}"),
            Option("每当目光注视", "{\"event\":\"ObserveStarted\"}"),
            Option("每当全员举杯完成", "{\"event\":\"AllSeatedRaised\"}"),
        };

        public static readonly CatalogOption[] Conditions =
        {
            // 0-4：既有词条（保持下标稳定）
            Option("无", null),
            Option("该席位没有入席者", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"self\"}},\"exists\":false}"),
            Option("该席位已有入席者", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"self\"}},\"exists\":true}"),
            Option("杯子与席位对应（绑定 seat）", "{\"kind\":\"Relation\",\"relation\":\"CorrespondsTo\",\"left\":{\"kind\":\"self\"},\"right\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"}}"),
            Option("该杯子没有主人", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"ownerOf\",\"of\":{\"kind\":\"self\"}},\"exists\":false}"),
            // 5+
            Option("主体没有主人（无主）", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"ownerless\",\"op\":\"=\",\"value\":true}"),
            Option("主体身份含宾客", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"identity\",\"op\":\"contains\",\"value\":\"Guest\"}"),
            Option("主体身份含失踪守界员", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"identity\",\"op\":\"contains\",\"value\":\"MissingWarden\"}"),
            Option("主体是保留杯的主人", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"isRetainedCupOwner\",\"op\":\"=\",\"value\":true}"),
            Option("保留证据类型为无主", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"retainedEvidenceType\",\"op\":\"=\",\"value\":\"Ownerless\"}"),
            Option("主体注视空席（绑定 seat）", "{\"kind\":\"Relation\",\"relation\":\"Observes\",\"left\":{\"kind\":\"self\"},\"right\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\",\"filters\":[{\"kind\":\"EmptySeat\"}]}}"),
            Option("被注视的席位没有入席者", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"event\",\"field\":\"targetId\"}},\"exists\":false}"),
            Option("主体对应席位为空", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Seat\"}},\"exists\":false}"),
            Option("倒影对应杯的席位为空", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Cup\"},\"targetType\":\"Seat\"}},\"exists\":false}"),
            Option("主体与某杯对应（绑定 cup）", "{\"kind\":\"Relation\",\"relation\":\"CorrespondsTo\",\"left\":{\"kind\":\"self\"},\"right\":{\"kind\":\"binding\",\"name\":\"cup\",\"targetType\":\"Cup\"}}"),
            Option("所绑定杯的对应席为空", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"binding\",\"name\":\"cup\",\"targetType\":\"Cup\"},\"targetType\":\"Seat\"}},\"exists\":false}"),
            Option("钟本轮鸣响 ≥2 次", "{\"kind\":\"Property\",\"target\":{\"kind\":\"ofType\",\"type\":\"Bell\"},\"property\":\"roundRingCount\",\"op\":\"≥\",\"value\":2}"),
            Option("钟本轮鸣响 ≥3 次", "{\"kind\":\"Property\",\"target\":{\"kind\":\"ofType\",\"type\":\"Bell\"},\"property\":\"roundRingCount\",\"op\":\"≥\",\"value\":3}"),
            Option("主体属于某宾客（绑定 owner）", "{\"kind\":\"Relation\",\"relation\":\"BelongsTo\",\"left\":{\"kind\":\"self\"},\"right\":{\"kind\":\"binding\",\"name\":\"owner\",\"targetType\":\"Guest\"}}"),
            Option("所绑定宾客是失踪守界员", "{\"kind\":\"Property\",\"target\":{\"kind\":\"binding\",\"name\":\"owner\",\"targetType\":\"Guest\"},\"property\":\"identity\",\"op\":\"contains\",\"value\":\"MissingWarden\"}"),
            Option("所绑定席位没有入席者", "{\"kind\":\"Existence\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"}},\"exists\":false}"),
            Option("所绑定席位与某杯对应", "{\"kind\":\"Relation\",\"relation\":\"CorrespondsTo\",\"left\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"},\"right\":{\"kind\":\"binding\",\"name\":\"cup\",\"targetType\":\"Cup\"}}"),
        };

        public static readonly CatalogOption[] Actions =
        {
            // 0-7：既有词条（保持下标稳定）
            Option("举起 与其席位对应且属于自己的杯子", "{\"kind\":\"Raise\",\"polarity\":\"add\",\"target\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"seatOf\",\"of\":{\"kind\":\"self\"}},\"targetType\":\"Cup\"}}"),
            Option("成为 宾客", "{\"kind\":\"Become\",\"polarity\":\"add\",\"identity\":\"Guest\"}"),
            Option("入席 自己", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"self\"}}"),
            Option("属于 入席该席位的宾客", "{\"kind\":\"Belong\",\"polarity\":\"add\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"}}}"),
            Option("成为 不存在者", "{\"kind\":\"Become\",\"polarity\":\"add\",\"identity\":\"Nonexistent\"}"),
            Option("入席 第六席", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"const\",\"id\":\"seat.06\"}}"),
            Option("响起 钟声", "{\"kind\":\"Ring\",\"polarity\":\"add\"}"),
            Option("不再入席（离开所在席位）", "{\"kind\":\"SeatAt\",\"polarity\":\"remove\",\"target\":{\"kind\":\"seatOf\",\"of\":{\"kind\":\"self\"}}}"),
            // 8+
            Option("成为 自主者", "{\"kind\":\"Become\",\"polarity\":\"add\",\"identity\":\"Autonomous\"}"),
            Option("属于 最近的宾客", "{\"kind\":\"Belong\",\"polarity\":\"add\",\"target\":{\"kind\":\"nearestGuests\",\"of\":{\"kind\":\"self\"}}}"),
            Option("属于 对应的席位", "{\"kind\":\"Belong\",\"polarity\":\"add\",\"target\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Seat\"}}"),
            Option("跟随 对应席位的席主", "{\"kind\":\"Follow\",\"polarity\":\"add\",\"target\":{\"kind\":\"occupantOf\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Seat\"}}}"),
            Option("跟随 输入源", "{\"kind\":\"Follow\",\"polarity\":\"add\",\"target\":{\"kind\":\"const\",\"id\":\"operator.player\"}}"),
            Option("属于 其倒影映照的对象", "{\"kind\":\"Belong\",\"polarity\":\"add\",\"target\":{\"kind\":\"reflectTarget\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Reflection\"}}}"),
            Option("显示 所绑定杯的跟随目标", "{\"kind\":\"Display\",\"polarity\":\"add\",\"target\":{\"kind\":\"followTarget\",\"of\":{\"kind\":\"binding\",\"name\":\"cup\",\"targetType\":\"Cup\"}}}"),
            Option("显示 操作者", "{\"kind\":\"Display\",\"polarity\":\"add\",\"target\":{\"kind\":\"const\",\"id\":\"operator.player\"}}"),
            Option("显示 操作者名", "{\"kind\":\"Display\",\"polarity\":\"add\",\"target\":{\"kind\":\"token\",\"value\":\"OperatorName\"}}"),
            Option("入席 对应杯的席位（倒影）", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Cup\"},\"targetType\":\"Seat\"}}"),
            Option("入席 对应的席位（杯子）", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"self\"},\"targetType\":\"Seat\"}}"),
            Option("入席 绑定的席位（条件 seat）", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"binding\",\"name\":\"seat\",\"targetType\":\"Seat\"}}"),
            Option("入席 自己杯子对应的席位", "{\"kind\":\"SeatAt\",\"polarity\":\"add\",\"target\":{\"kind\":\"corresponding\",\"of\":{\"kind\":\"ownedBy\",\"of\":{\"kind\":\"self\"}},\"targetType\":\"Seat\"}}"),
        };

        public static readonly CatalogOption[] Exceptions =
        {
            Option("无", null),
            Option("钟本轮鸣响 ≥2 次时例外", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"roundRingCount\",\"op\":\"≥\",\"value\":2}"),
            Option("钟本轮鸣响 ≥3 次时例外", "{\"kind\":\"Property\",\"target\":{\"kind\":\"self\"},\"property\":\"roundRingCount\",\"op\":\"≥\",\"value\":3}"),
        };

        // 语义命名（既有下标保持稳定；新增的用于自动化与自检引用，玩法本身不依赖这些下标的具体值）。
        public const int SubjSeatedGuest = 0;
        public const int SubjAnySeat = 1;
        public const int SubjGuestUnseatedSeat = 2;
        public const int SubjAnyCup = 3;
        public const int SubjAnyGuest = 4;
        public const int SubjAnyBadge = 5;
        public const int SubjAnyBell = 6;
        public const int SubjOperator = 7;
        public const int SubjSeatedMissingWarden = 8;
        public const int SubjAnyReflection = 9;
        public const int SubjReflectionGuestUnseated = 10;
        public const int SubjCupGuestUnseated = 11;
        public const int SubjBellGuestUnseated = 12;
        public const int SubjBadgeGuestUnseated = 13;
        public const int SubjBadgeGuestSeated = 14;
        public const int SubjAutonomousGuest = 15;

        public const int TrigContinuous = 0;
        public const int TrigBellRung = 1;
        public const int TrigRoundStarted = 2;
        public const int TrigRaiseSucceeded = 3;
        public const int TrigObserveStarted = 4;
        public const int TrigAllSeatedRaised = 5;

        public const int CondNone = 0;
        public const int CondSeatEmpty = 1;
        public const int CondSeatOccupied = 2;
        public const int CondCupCorrespondsSeat = 3;
        public const int CondCupNoOwner = 4;
        public const int CondOwnerless = 5;
        public const int CondSelfGuest = 6;
        public const int CondSelfMissingWarden = 7;
        public const int CondIsRetainedCupOwner = 8;
        public const int CondRetainedOwnerless = 9;
        public const int CondObservesEmptySeat = 10;
        public const int CondObservedSeatEmpty = 11;
        public const int CondSelfSeatEmpty = 12;
        public const int CondReflectionSeatEmpty = 13;
        public const int CondSelfCorrespondsCup = 14;
        public const int CondBoundCupSeatEmpty = 15;
        public const int CondBellRoundRings2 = 16;
        public const int CondBellRoundRings3 = 17;
        public const int CondBelongsToGuest = 18;
        public const int CondOwnerMissingWarden = 19;
        public const int CondBoundSeatEmpty = 20;
        public const int CondBoundSeatCupCorresponds = 21;

        public const int ActRaise = 0;
        public const int ActBecomeGuest = 1;
        public const int ActSeatAtSelf = 2;
        public const int ActBelongSeatedGuest = 3;
        public const int ActBecomeNonexistent = 4;
        public const int ActSeatAtSixth = 5;
        public const int ActRing = 6;
        public const int ActLeaveSeat = 7;
        public const int ActBecomeAutonomous = 8;
        public const int ActBelongNearestGuest = 9;
        public const int ActBelongCorrespondingSeat = 10;
        public const int ActFollowSeatOccupant = 11;
        public const int ActFollowInputSource = 12;
        public const int ActBelongReflected = 13;
        public const int ActDisplayBoundCupFollow = 14;
        public const int ActDisplayOperator = 15;
        public const int ActDisplayOperatorName = 16;
        public const int ActSeatAtReflectionSeat = 17;
        public const int ActSeatAtCorrespondingSeat = 18;
        public const int ActSeatAtBoundSeat = 19;
        public const int ActSeatAtOwnedCupSeat = 20;

        public const int ExcNone = 0;
        public const int ExcBellRoundRings2 = 1;
        public const int ExcBellRoundRings3 = 2;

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
                case SlotField.Exception: return Exceptions;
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
                case SlotField.Exception: return d.Exception;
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
                case SlotField.Exception: d.Exception = value; break;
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
            if (!string.IsNullOrEmpty(Exceptions[d.Exception].Json)) pieces.Add("例外：" + Exceptions[d.Exception].Label);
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
            var exception = Payload(Exceptions[d.Exception]);
            if (exception != null) rule["exception"] = exception;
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

            var excNode = raw["exception"] as JsonObject;
            if (excNode == null)
            {
                outDraft.Exception = 0;
            }
            else
            {
                if (!MatchOption(Exceptions.Skip(1).ToArray(), excNode, out var excIdx)) return false;
                outDraft.Exception = excIdx + 1;
            }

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
