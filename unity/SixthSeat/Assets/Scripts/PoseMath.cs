using System;
using System.Collections.Generic;
using System.Linq;
using Mixiang.Rules;

namespace MixiangUnity
{
    public sealed class CupPose
    {
        public double[] Position;
        public double[] Quaternion; // x,y,z,w (glTF 空间)

        public CupPose Clone() => new CupPose { Position = (double[])Position.Clone(), Quaternion = (double[])Quaternion.Clone() };
    }

    public sealed class CupDescription
    {
        public string Id;
        public bool Exists;
        public bool Raised;
        public string Owner;
        public string OwnerLabel;
        public string SeatId;
        public string Occupant;
        public bool Anomaly;
    }

    public sealed class CupSample
    {
        public string Id;
        public double[] Position;
        public double[] Quaternion;
        public double[] BasePosition;
        public double[] BaseQuaternion;
        public bool Raised;
        public bool Anomaly;
        public double HoverWeight;
        public bool Animating;
    }

    /// <summary>
    /// 杯位姿/事件动画核心，逐函数对齐既有 rule-engine/editor/public/three3d-core.js：
    /// - 基准姿态取 nodes.json 的 rest + rotationXYZW；举起 y + 0.385；cup.06 未举起时清除倾斜；
    /// - 无主悬空只在开轮后、cup.06 无主且未举起时成立；初态 S0 杯 06 落碟；
    /// - 真实提交按 StepTrace 里的 RaiseSucceeded 事件顺序与 BellRung 事件时间表驱动；
    /// - 撤销/重开/回溯调用 ResetFromWorld 丢弃旧动画。
    /// </summary>
    public static class PoseMath
    {
        public static readonly string[] CupIds = { "cup.01", "cup.02", "cup.03", "cup.04", "cup.05", "cup.06" };
        public const double RaiseLift = 0.385;
        public const double AnomalyLift = 0.34;
        public const double AnomalyBob = 0.05;
        public const double AnomalySwayX = 0.03;
        public const double AnomalySwayZ = 0.025;

        public static double[] QuatMul(double[] a, double[] b)
        {
            var ax = a[0]; var ay = a[1]; var az = a[2]; var aw = a[3];
            var bx = b[0]; var by = b[1]; var bz = b[2]; var bw = b[3];
            return new[]
            {
                aw * bx + ax * bw + ay * bz - az * by,
                aw * by - ax * bz + ay * bw + az * bx,
                aw * bz + ax * by - ay * bx + az * bw,
                aw * bw - ax * bx - ay * by - az * bz,
            };
        }

        public static double[] QuatNormalize(double[] q)
        {
            var len = Math.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
            if (len <= 0) len = 1;
            return new[] { q[0] / len, q[1] / len, q[2] / len, q[3] / len };
        }

        public static double[] QuatFromEulerXyz(double x, double y, double z)
        {
            var cx = Math.Cos(x / 2); var sx = Math.Sin(x / 2);
            var cy = Math.Cos(y / 2); var sy = Math.Sin(y / 2);
            var cz = Math.Cos(z / 2); var sz = Math.Sin(z / 2);
            return QuatNormalize(new[]
            {
                sx * cy * cz + cx * sy * sz,
                cx * sy * cz - sx * cy * sz,
                cx * cy * sz + sx * sy * cz,
                cx * cy * cz - sx * sy * sz,
            });
        }

        public static double[] QuatSlerp(double[] a, double[] b, double t)
        {
            var bx = b[0]; var by = b[1]; var bz = b[2]; var bw = b[3];
            var dot = a[0] * bx + a[1] * by + a[2] * bz + a[3] * bw;
            if (dot < 0)
            {
                dot = -dot; bx = -bx; by = -by; bz = -bz; bw = -bw;
            }
            if (dot > 0.9995)
            {
                return QuatNormalize(new[]
                {
                    a[0] + (bx - a[0]) * t,
                    a[1] + (by - a[1]) * t,
                    a[2] + (bz - a[2]) * t,
                    a[3] + (bw - a[3]) * t,
                });
            }
            var theta = Math.Acos(Math.Min(1, Math.Max(-1, dot)));
            var sinTheta = Math.Sin(theta);
            var wa = Math.Sin((1 - t) * theta) / sinTheta;
            var wb = Math.Sin(t * theta) / sinTheta;
            return new[] { a[0] * wa + bx * wb, a[1] * wa + by * wb, a[2] * wa + bz * wb, a[3] * wa + bw * wb };
        }

        public static double[] Lerp3(double[] a, double[] b, double t)
        {
            return new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };
        }

        public static double EaseInOutCubic(double t)
        {
            return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
        }

        public static bool SamePose(CupPose a, CupPose b, double eps = 1e-4)
        {
            if (a == null || b == null) return false;
            for (var i = 0; i < 3; i++) if (Math.Abs(a.Position[i] - b.Position[i]) > eps) return false;
            var dot = Math.Abs(
                a.Quaternion[0] * b.Quaternion[0] + a.Quaternion[1] * b.Quaternion[1] +
                a.Quaternion[2] * b.Quaternion[2] + a.Quaternion[3] * b.Quaternion[3]);
            return Math.Abs(dot - 1) < 1e-4;
        }

        public static CupPose ComputeBasePose(ManifestData manifest, string cupId, bool raised)
        {
            if (!manifest.ById.TryGetValue(cupId, out var spec)) throw new KeyNotFoundException("nodes.json 缺少杯子节点：" + cupId);
            var pose = new CupPose
            {
                Position = (double[])spec.Rest.Clone(),
                Quaternion = (double[])spec.RotationXYZW.Clone(),
            };
            if (cupId == "cup.06" && !raised)
            {
                pose.Quaternion[0] = 0; pose.Quaternion[1] = 0; pose.Quaternion[2] = 0; pose.Quaternion[3] = 1;
            }
            if (raised) pose.Position[1] += RaiseLift;
            return pose;
        }

        public static CupDescription DescribeWorldCup(WorldState world, int round, string cupId)
        {
            WorldObject obj = null;
            world?.Objects.TryGetValue(cupId, out obj);
            string owner = null;
            if (world != null) world.Relations.Belongs.TryGetValue(cupId, out owner);
            string seatId = null;
            if (world != null && world.Relations.Corresponds.TryGetValue(cupId, out var corr))
            {
                foreach (var x in corr)
                {
                    if (world.Objects.TryGetValue(x, out var so) && so.Type == "Seat") { seatId = x; break; }
                }
            }
            string occupant = null;
            if (seatId != null && world != null)
            {
                foreach (var key in world.Relations.SeatedAt.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    if (world.Relations.SeatedAt[key] == seatId) { occupant = key; break; }
                }
            }
            var exists = obj != null && obj.Exists;
            var raised = obj != null && obj.Raised;
            var anomaly = exists && cupId == "cup.06" && !raised && owner == null && round > 0;
            return new CupDescription
            {
                Id = cupId,
                Exists = exists,
                Raised = raised,
                Owner = owner,
                OwnerLabel = owner ?? "无主",
                SeatId = seatId,
                Occupant = occupant,
                Anomaly = anomaly,
            };
        }

        public static string CupPhaseLabel(CupDescription desc)
        {
            if (!desc.Exists) return "不存在";
            if (desc.Anomaly) return "悬空异常（无主）";
            if (desc.Raised) return "已举杯";
            if (!string.IsNullOrEmpty(desc.Owner)) return "已落碟";
            return "初态落碟";
        }

        public static CupPose ComputeDisplayPose(CupPose basePose, double anomalyWeight, double time, double phase = 0)
        {
            var w = Math.Max(0, Math.Min(1, anomalyWeight));
            if (w <= 0) return basePose.Clone();
            var position = new[]
            {
                basePose.Position[0] + w * AnomalySwayX * Math.Sin(time * 0.7 + phase),
                basePose.Position[1] + w * (AnomalyLift + AnomalyBob * Math.Sin(time * 2.1 + phase)),
                basePose.Position[2] + w * AnomalySwayZ * Math.Cos(time * 0.6 + phase),
            };
            var sway = QuatFromEulerXyz(
                w * 0.1 * Math.Sin(time * 1.3 + phase),
                w * 0.22 * Math.Sin(time * 0.8 + phase),
                w * 0.09 * Math.Cos(time * 1.1 + phase));
            var quaternion = QuatNormalize(QuatMul(sway, basePose.Quaternion));
            return new CupPose { Position = position, Quaternion = quaternion };
        }

        public static List<string> RaiseEventCupOrder(IReadOnlyList<StepTrace> trace)
        {
            var order = new List<string>();
            if (trace == null) return order;
            void PushEvent(EventInstance ev)
            {
                if (ev == null || ev.Type != "RaiseSucceeded") return;
                var id = !string.IsNullOrEmpty(ev.CupId) ? ev.CupId : ev.TargetId;
                if (id != null && Array.IndexOf(CupIds, id) >= 0 && !order.Contains(id)) order.Add(id);
            }
            foreach (var step in trace)
            {
                if (step == null) continue;
                PushEvent(step.Event);
                if (step.EventsDispatched != null) foreach (var ev in step.EventsDispatched) PushEvent(ev);
            }
            return order;
        }

        /// <summary>按真实 StepTrace 中的 BellRung 事件（按 serial 去重）返回相对提交时刻的脉冲时间。</summary>
        public static List<double> BellEventTimes(IReadOnlyList<StepTrace> trace, double startTime, double stagger = 0.26)
        {
            var times = new List<double>();
            if (trace == null) return times;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            void PushEvent(EventInstance ev)
            {
                if (ev == null || ev.Type != "BellRung") return;
                var key = "serial:" + ev.Serial;
                if (!seen.Add(key)) return;
                times.Add(startTime + times.Count * stagger);
            }
            foreach (var step in trace) if (step != null) PushEvent(step.Event);
            foreach (var step in trace)
            {
                if (step?.EventsDispatched == null) continue;
                foreach (var ev in step.EventsDispatched) PushEvent(ev);
            }
            return times;
        }
    }

    public sealed class CupViewAnimator
    {
        private sealed class Anim
        {
            public int Generation;
            public double Start;
            public double Duration;
            public CupPose FromBase;
            public CupPose ToBase;
            public double FromWeight;
            public double ToWeight;
        }

        private sealed class CupState
        {
            public string Id;
            public double Phase;
            public CupPose BasePose;
            public CupPose FromBase;
            public CupPose ToBase;
            public Anim Anim;
            public double HoverWeight;
            public double FromWeight;
            public double ToWeight;
            public bool Raised;
            public bool Anomaly;
            public bool Animating;
            public CupPose Pose;
        }

        private readonly ManifestData _manifest;
        private readonly Dictionary<string, CupState> _cups = new Dictionary<string, CupState>(StringComparer.Ordinal);
        private readonly double _raiseDuration;
        private readonly double _lowerDuration;
        private readonly double _transitionDuration;
        private readonly double _stagger;

        public double Now { get; private set; }
        public int Generation { get; private set; }

        public CupViewAnimator(ManifestData manifest, double raiseDuration = 0.62, double lowerDuration = 0.46,
            double transitionDuration = 0.55, double stagger = 0.09)
        {
            _manifest = manifest;
            _raiseDuration = raiseDuration;
            _lowerDuration = lowerDuration;
            _transitionDuration = transitionDuration;
            _stagger = stagger;
            for (var idx = 0; idx < PoseMath.CupIds.Length; idx++)
            {
                var id = PoseMath.CupIds[idx];
                if (!_manifest.ById.ContainsKey(id)) continue;
                var basePose = PoseMath.ComputeBasePose(manifest, id, false);
                _cups[id] = new CupState
                {
                    Id = id,
                    Phase = idx * 1.37,
                    BasePose = basePose.Clone(),
                    FromBase = basePose.Clone(),
                    ToBase = basePose.Clone(),
                    Pose = PoseMath.ComputeDisplayPose(basePose, 0, 0, idx * 1.37),
                };
            }
        }

        private void Advance(CupState cup, double now)
        {
            var a = cup.Anim;
            if (a == null) { cup.Animating = false; return; }
            if (now <= a.Start)
            {
                cup.BasePose = a.FromBase.Clone();
                cup.HoverWeight = a.FromWeight;
                cup.Animating = true;
                return;
            }
            var t = (now - a.Start) / a.Duration;
            if (t >= 1)
            {
                cup.BasePose = a.ToBase.Clone();
                cup.HoverWeight = a.ToWeight;
                cup.Anim = null;
                cup.Animating = false;
                return;
            }
            var k = PoseMath.EaseInOutCubic(t);
            cup.BasePose = new CupPose
            {
                Position = PoseMath.Lerp3(a.FromBase.Position, a.ToBase.Position, k),
                Quaternion = PoseMath.QuatSlerp(a.FromBase.Quaternion, a.ToBase.Quaternion, k),
            };
            cup.HoverWeight = a.FromWeight + (a.ToWeight - a.FromWeight) * k;
            cup.Animating = true;
        }

        public int ResetFromWorld(Snapshot snapshot, double now)
        {
            Generation += 1;
            Now = now;
            var world = snapshot?.World;
            var round = snapshot?.Round ?? 0;
            foreach (var id in PoseMath.CupIds)
            {
                if (!_cups.TryGetValue(id, out var cup)) continue;
                var desc = PoseMath.DescribeWorldCup(world, round, id);
                var basePose = PoseMath.ComputeBasePose(_manifest, id, desc.Raised);
                cup.BasePose = basePose.Clone();
                cup.FromBase = basePose.Clone();
                cup.ToBase = basePose.Clone();
                cup.Anim = null;
                cup.HoverWeight = desc.Anomaly ? 1 : 0;
                cup.FromWeight = cup.HoverWeight;
                cup.ToWeight = cup.HoverWeight;
                cup.Raised = desc.Raised;
                cup.Anomaly = desc.Anomaly;
                cup.Animating = false;
                cup.Pose = PoseMath.ComputeDisplayPose(cup.BasePose, cup.HoverWeight, now, cup.Phase);
            }
            return Generation;
        }

        /// <summary>真实提交成功：保留当前可见姿态作为起点，按真实 trace 事件安排举杯/落杯/异常过渡。</summary>
        public int ApplySubmit(Snapshot prevSnapshot, Snapshot nextSnapshot, IReadOnlyList<StepTrace> trace, double now)
        {
            Generation += 1;
            var gen = Generation;
            Now = now;
            var prevWorld = prevSnapshot?.World;
            var nextWorld = nextSnapshot?.World;
            var prevRound = prevSnapshot?.Round ?? 0;
            var nextRound = nextSnapshot?.Round ?? 0;
            var raiseOrder = PoseMath.RaiseEventCupOrder(trace);

            foreach (var id in PoseMath.CupIds)
            {
                if (!_cups.TryGetValue(id, out var cup)) continue;
                Advance(cup, now);
                var fromBase = cup.BasePose.Clone();
                var fromWeight = cup.HoverWeight;
                var prevDesc = PoseMath.DescribeWorldCup(prevWorld, prevRound, id);
                var desc = PoseMath.DescribeWorldCup(nextWorld, nextRound, id);
                var toBase = PoseMath.ComputeBasePose(_manifest, id, desc.Raised);
                var toWeight = desc.Anomaly ? 1 : 0;
                var baseChanged = !PoseMath.SamePose(fromBase, toBase);
                var weightChanged = Math.Abs(fromWeight - toWeight) > 1e-4;

                var delay = 0.0;
                var duration = _transitionDuration;
                if (desc.Raised && raiseOrder.Contains(id))
                {
                    delay = raiseOrder.IndexOf(id) * _stagger;
                    duration = _raiseDuration;
                }
                else if (prevDesc.Raised && !desc.Raised)
                {
                    duration = _lowerDuration;
                }
                else if (prevDesc.Anomaly != desc.Anomaly)
                {
                    duration = _transitionDuration;
                }

                cup.Raised = desc.Raised;
                cup.Anomaly = desc.Anomaly;
                cup.FromBase = fromBase.Clone();
                cup.ToBase = toBase.Clone();
                cup.FromWeight = fromWeight;
                cup.ToWeight = toWeight;
                cup.HoverWeight = fromWeight;
                cup.BasePose = fromBase.Clone();

                if (baseChanged || weightChanged)
                {
                    cup.Anim = new Anim
                    {
                        Generation = gen,
                        Start = now + delay,
                        Duration = Math.Max(0.05, duration),
                        FromBase = fromBase.Clone(),
                        ToBase = toBase.Clone(),
                        FromWeight = fromWeight,
                        ToWeight = toWeight,
                    };
                    cup.Animating = true;
                }
                else
                {
                    cup.Anim = null;
                    cup.Animating = false;
                    cup.BasePose = toBase.Clone();
                    cup.HoverWeight = toWeight;
                }
            }
            return gen;
        }

        public Dictionary<string, CupSample> Sample(double now)
        {
            Now = now;
            var output = new Dictionary<string, CupSample>(StringComparer.Ordinal);
            foreach (var id in PoseMath.CupIds)
            {
                if (!_cups.TryGetValue(id, out var cup)) continue;
                Advance(cup, now);
                cup.Pose = PoseMath.ComputeDisplayPose(cup.BasePose, cup.HoverWeight, now, cup.Phase);
                output[id] = new CupSample
                {
                    Id = id,
                    Position = (double[])cup.Pose.Position.Clone(),
                    Quaternion = (double[])cup.Pose.Quaternion.Clone(),
                    BasePosition = (double[])cup.BasePose.Position.Clone(),
                    BaseQuaternion = (double[])cup.BasePose.Quaternion.Clone(),
                    Raised = cup.Raised,
                    Anomaly = cup.Anomaly,
                    HoverWeight = cup.HoverWeight,
                    Animating = cup.Animating,
                };
            }
            return output;
        }

        public bool IsAnimating()
        {
            foreach (var cup in _cups.Values) if (cup.Anim != null) return true;
            return false;
        }
    }
}
