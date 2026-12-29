using System;
using System.Collections.Generic;
using System.Linq;

namespace MixiangUnity
{
    public sealed class PickHit
    {
        public string EngineId;
        public string Name;
        public double Distance;
    }

    public sealed class PickCandidate
    {
        public string EngineId;
        public string Kind; // cup | bell
        public double Distance;
        public string Name;
    }

    public sealed class PickBlocker
    {
        public string EngineId;
        public string Name;
        public string Kind;
        public string Label;
    }

    public sealed class PickResult
    {
        public string Status; // pick | blocked | none
        public string Action; // select | ring | none
        public int Index;
        public int Total;
        public bool Cycle;
        public PickCandidate Target;
        public List<PickCandidate> Candidates = new List<PickCandidate>();
        public PickBlocker Blocker;
        public string Signature = "";
    }

    public sealed class LastPick
    {
        public string Signature;
        public int Index;
    }

    /// <summary>多命中解析与玻璃钟点击节流门，逐函数对齐 three3d-core.js 的 classifyHit / resolveHitStack / pickFromHits / createBellTriggerGate。</summary>
    public static class PickLogic
    {
        public const double BellRingCooldownMs = 450;

        public sealed class Classified
        {
            public string Kind;
            public bool Selectable;
            public bool Ignore;
            public string Label;
        }

        public static Classified Classify(PickHit hit)
        {
            var engineId = hit?.EngineId;
            var name = hit?.Name ?? "";
            if (!string.IsNullOrEmpty(engineId) && engineId.StartsWith("cup.", StringComparison.Ordinal))
                return new Classified { Kind = "cup", Selectable = true };
            if (engineId == "bell.01") return new Classified { Kind = "bell", Selectable = true };
            if (string.IsNullOrEmpty(engineId) && name.StartsWith("RT_Saucer_", StringComparison.Ordinal))
                return new Classified { Kind = "saucer", Ignore = true };
            if (engineId == "banquet.01") return new Classified { Kind = "table", Label = "桌面" };
            if (!string.IsNullOrEmpty(engineId) && engineId.StartsWith("guest.", StringComparison.Ordinal))
                return new Classified { Kind = "guest", Label = "人物" };
            if (!string.IsNullOrEmpty(engineId) && engineId.StartsWith("seat.", StringComparison.Ordinal))
                return new Classified { Kind = "seat", Label = "坐席" };
            if (!string.IsNullOrEmpty(engineId) && engineId.StartsWith("badge.", StringComparison.Ordinal))
                return new Classified { Kind = "badge", Label = "工牌" };
            return new Classified { Kind = "occluder", Label = string.IsNullOrEmpty(name) ? "其他物体" : name };
        }

        /// <summary>
        /// 碟子忽略；桌面/人物/坐席/工牌是实体遮挡；玻璃钟（透明）与杯子都是可选候选，
        /// 钟罩后方的杯子保留为次候选，重复点击可切换。
        /// </summary>
        public static PickResult ResolveHitStack(IEnumerable<PickHit> hitStack)
        {
            var hits = (hitStack ?? Enumerable.Empty<PickHit>()).Where(h => h != null).OrderBy(h => h.Distance).ToList();
            var candidates = new List<PickCandidate>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            PickBlocker blocker = null;
            foreach (var hit in hits)
            {
                var cls = Classify(hit);
                if (cls.Ignore) continue;
                if (cls.Selectable)
                {
                    if (!seen.Add(hit.EngineId)) continue;
                    candidates.Add(new PickCandidate { EngineId = hit.EngineId, Kind = cls.Kind, Distance = hit.Distance, Name = hit.Name ?? "" });
                    continue;
                }
                blocker = new PickBlocker { EngineId = hit.EngineId, Name = hit.Name ?? "", Kind = cls.Kind, Label = cls.Label };
                break;
            }
            return new PickResult
            {
                Status = candidates.Count > 0 ? "pick" : (blocker != null ? "blocked" : "none"),
                Candidates = candidates,
                Blocker = blocker,
                Total = candidates.Count,
            };
        }

        public static PickResult PickFromHits(IEnumerable<PickHit> hitStack, LastPick lastPick = null)
        {
            var resolved = ResolveHitStack(hitStack);
            var candidates = resolved.Candidates;
            if (candidates.Count == 0)
            {
                return new PickResult
                {
                    Status = resolved.Status,
                    Action = "none",
                    Index = 0,
                    Total = 0,
                    Cycle = false,
                    Target = null,
                    Candidates = candidates,
                    Blocker = resolved.Blocker,
                    Signature = "",
                };
            }
            var signature = string.Join("|", candidates.Select(c => c.EngineId));
            var index = 0;
            var cycle = false;
            if (lastPick != null && lastPick.Signature == signature && candidates.Count > 1)
            {
                index = (lastPick.Index + 1) % candidates.Count;
                cycle = true;
            }
            var target = candidates[index];
            return new PickResult
            {
                Status = "pick",
                Action = target.Kind == "bell" ? "ring" : "select",
                Index = index,
                Total = candidates.Count,
                Cycle = cycle,
                Target = target,
                Candidates = candidates,
                Blocker = resolved.Blocker,
                Signature = signature,
            };
        }
    }

    /// <summary>玻璃钟点击节流门：吸收极快双击，同时不拦截规则自身连锁钟声或撤销后的再次敲钟。</summary>
    public sealed class BellTriggerGate
    {
        private readonly double _cooldownMs;
        private bool _busy;
        private double _lastAcceptedAt = double.NegativeInfinity;
        private int _generation;

        public BellTriggerGate(double cooldownMs = PickLogic.BellRingCooldownMs)
        {
            _cooldownMs = cooldownMs;
        }

        public struct GateResult
        {
            public bool Accept;
            public string Reason;
            public int Token;
        }

        public GateResult Begin(double nowMs)
        {
            if (_busy) return new GateResult { Accept = false, Reason = "in-flight", Token = 0 };
            if (nowMs - _lastAcceptedAt < _cooldownMs) return new GateResult { Accept = false, Reason = "double-click", Token = 0 };
            _busy = true;
            _lastAcceptedAt = nowMs;
            _generation += 1;
            return new GateResult { Accept = true, Reason = "", Token = _generation };
        }

        public void Finish(bool ok, double nowMs = 0, int token = -1)
        {
            if (token >= 0 && token != _generation) return;
            _busy = false;
            if (!ok) _lastAcceptedAt = double.NegativeInfinity;
        }

        public void Cancel()
        {
            _generation += 1;
            _busy = false;
            _lastAcceptedAt = double.NegativeInfinity;
        }
    }
}
