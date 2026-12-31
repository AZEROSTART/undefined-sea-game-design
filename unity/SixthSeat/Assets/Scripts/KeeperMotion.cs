using System;
using System.IO;
using Mixiang.Rules;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>只读诊断快照：读取 KeeperMotion 实际驱动的姿势值，不写入、不触发任何动作。</summary>
    public struct KeeperPoseState
    {
        public string CupId;
        public bool Recorded;
        public bool Raising;
        public float Selection;
        public float Gaze;
        public float Unease;
        public float Reach;
        public float Lift;
        public float CupLift;
    }

    /// <summary>Five seated performers. Owns only the visual pose, never the rule state or input.</summary>
    public sealed class KeeperMotion
    {
        private readonly Performer[] _cast = new Performer[5];
        private double _lastTime;
        private bool _externalAttention;
        private string _selected, _focused;

        /// <summary>Seconds after full extension. PositiveInfinity holds until release or a missing record.</summary>
        public float HoldSeconds { get; set; } = 3f;

        internal KeeperMotion(GlbLoadResult glb, ManifestData manifest)
        {
            var asset = Resources.Load<TextAsset>("KeeperMotion");
            using var reader = new BinaryReader(new MemoryStream(asset.bytes));
            if (reader.ReadUInt32() != 0x3252504b) throw new InvalidDataException("Invalid keeper bindings");
            for (int i = 0; i < _cast.Length; ++i)
                _cast[i] = new Performer(i, glb, manifest, reader);
        }

        /// <summary>Override selection and gaze together. Pass null to clear either one.</summary>
        public void SetAttention(string selectedId, string focusId)
        {
            _externalAttention = true;
            _selected = selectedId;
            _focused = focusId;
        }

        public void FollowController() => _externalAttention = false;

        /// <summary>只读核对入口：固定五席，不含 cup.06 / badge.06。</summary>
        public int PerformerCount => _cast.Length;
        public bool ExternalAttentionActive => _externalAttention;

        public KeeperPoseState GetState(int index)
        {
            if (index < 0 || index >= _cast.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return _cast[index].GetState();
        }

        /// <summary>Land and release the cups currently held. Does not play an input or change Raised.</summary>
        public void ReleaseCups(double now)
        {
            foreach (var actor in _cast) actor.Land(now);
        }

        internal void Reset(Snapshot snapshot, double now)
        {
            _lastTime = now;
            FollowController();
            foreach (var actor in _cast) actor.Reset(snapshot, now, HoldSeconds);
        }

        internal void Transition(TransitionInfo change, double now)
        {
            var order = PoseMath.RaiseEventCupOrder(change.Trace);
            foreach (var actor in _cast)
                actor.Transition(change.Next, now, order.IndexOf(actor.Cup), HoldSeconds);
        }

        internal void Sample(double now, string selected, string focused, bool anomaly)
        {
            float dt = Mathf.Max(0, (float)(now - _lastTime));
            _lastTime = now;
            foreach (var actor in _cast)
                actor.Sample(now, dt, _externalAttention ? _selected : selected,
                    _externalAttention ? _focused : focused, anomaly);
        }

        private sealed class Performer
        {
            // Prosthesis, temple, upright, pendant, invitation. Durations are in seconds.
            private static readonly float[] Breath = { 3.9f, 5.2f, 4.7f, 3.43f, 4.22f };
            private static readonly float[] Depth = { .012f, .019f, .010f, .018f, .014f };
            private static readonly float[] Reach = { .465f, .535f, .54f, .57f, .614f };
            private static readonly float[] Raise = { .45f, .496f, .477f, .517f, .485f };
            private static readonly float[] Incline = { -10, -6, 3, 6, 11 };
            private static readonly float[] ReturnLook = { 11, -10, -6, 12, -11 };
            private static readonly float[] Tilt = { 3, -6, -2, 6, -4 };
            private readonly int _index;
            private readonly KeeperRig _rig;
            private readonly Transform _cup, _badge;
            private readonly Vector3 _cupRest, _badgeRest;
            private readonly Quaternion _frame;
            private readonly string _guest, _seat;
            public readonly string Cup;
            private float _selection, _gaze, _unease, _reach, _lift;
            private double _watch, _start, _land;
            private float _fromReach, _fromLift;
            private bool _raising, _hasRecord;

            public Performer(int i, GlbLoadResult glb, ManifestData manifest, BinaryReader data)
            {
                _index = i;
                var suffix = (i+1).ToString("00");
                _guest = "guest." + suffix;
                _seat = "seat." + suffix;
                Cup = PoseMath.CupIds[i];
                _rig = new KeeperRig(data, glb.MeshByEngineId[_guest]);
                _badge = glb.ObjectsByEngineId["badge." + suffix].transform;
                _badgeRest = _badge.localPosition;
                _cup = glb.ObjectsByEngineId[Cup].transform;
                _cupRest = GltfToUnity.Position(manifest.ById[Cup].Rest);
                _frame = _cup.localRotation;
            }

            private bool Recorded(Snapshot snapshot)
            {
                var stats = snapshot?.World?.RoundStats;
                if (stats == null) return false;
                foreach (var r in stats.RaiseRecords)
                    if (r.GuestId == _guest && r.SeatId == _seat && r.CupId == Cup) return true;
                return false;
            }

            public KeeperPoseState GetState() => new KeeperPoseState
            {
                CupId = Cup,
                Recorded = _hasRecord,
                Raising = _raising,
                Selection = _selection,
                Gaze = _gaze,
                Unease = _unease,
                Reach = _reach,
                Lift = _lift,
                CupLift = (float)PoseMath.RaiseLift * _lift,
            };

            public void Reset(Snapshot snapshot, double now, float hold)
            {
                _selection = _gaze = _unease = 0;
                _watch = now;
                _hasRecord = Recorded(snapshot);
                _raising = _hasRecord;
                _reach = _lift = _fromReach = _fromLift = _raising ? 1 : 0;
                _start = now;
                _land = now + hold;
            }

            public void Transition(Snapshot snapshot, double now, int order, float hold)
            {
                // Focus-only snapshots can retain existing records. Never restart on those.
                _hasRecord = Recorded(snapshot);
                if (!_hasRecord) { Land(now); return; }
                if (order < 0) return;
                Evaluate(now);
                _fromReach = _reach;
                _fromLift = _lift;
                _raising = true;
                _start = now + order * .054;
                _land = _start + Reach[_index]*(1-_reach) + Raise[_index]*(1-_lift)
                        + Mathf.Max(0, hold) + .085 * ((_index*3)%5);
            }

            public void Land(double now)
            {
                Evaluate(now);
                if (!_raising) return;
                _raising = false;
                _start = now;
                _fromReach = _reach;
                _fromLift = _lift;
            }

            private static float Ease(double t, float duration) =>
                duration <= 0 ? 1 : Mathf.SmoothStep(0, 1, (float)t/duration);

            private void Evaluate(double now)
            {
                if (_raising && now >= _land)
                {
                    _raising = false;
                    _fromReach = _fromLift = 1;
                    _start = _land;
                }
                double elapsed = now - _start;
                if (_raising)
                {
                    float grab = Reach[_index]*(1-_fromReach);
                    _reach = Mathf.Lerp(_fromReach, 1, Ease(elapsed, grab));
                    _lift = Mathf.Lerp(_fromLift, 1, Ease(elapsed-grab, Raise[_index]*(1-_fromLift)));
                }
                else
                {
                    float place = (Raise[_index]+.08f)*_fromLift;
                    _lift = _fromLift*(1-Ease(elapsed, place));
                    _reach = _fromReach*(1-Ease(elapsed-place-.086, Reach[_index]*_fromReach));
                }
            }

            private static float Follow(float current, bool target, float dt, float lag) =>
                Mathf.Lerp(current, target ? 1 : 0, 1-Mathf.Exp(-dt/lag));

            public void Sample(double now, float dt, string selected, string focused, bool anomaly)
            {
                Evaluate(now);
                int i = _index;
                bool watched = focused == Cup || focused == _guest || focused == _seat;
                if (!watched) _watch = now;
                _gaze = Follow(_gaze, watched && now-_watch > .43+i*.073, dt, .22f);
                _selection = Follow(_selection, selected == Cup, dt, .14f+i*.028f);
                bool empty = selected == "cup.06" || selected == "seat.06" ||
                             focused == "cup.06" || focused == "seat.06" || anomaly;
                _unease = Follow(_unease, empty, dt, .27f+.087f*i);
                float phase = (float)(now * (2*Math.PI/Breath[i])) + 2.44f*i;
                float pulse = Mathf.Sin(phase)+.19f*Mathf.Sin(phase*2-.51f);
                float air = pulse*Depth[i]*(1-.95f*_gaze);
                float look = _selection*(1-_gaze);
                float flinch = _unease*(1-look)*(1-_gaze);
                float shift = Mathf.Sin(phase*.62f+.42f*i);
                var chest = _frame * new Vector3(shift*air*.36f, air + .014f*flinch,
                    air*.66f + _reach*(i==0 ? .102f : .058f) - .012f*flinch);
                float yaw = Incline[i]*look + ReturnLook[i]*_gaze
                            + (2-i)*flinch*(4.8f+shift) + shift*(1-_gaze)*1.34f;
                float pitch = (5.4f+shift)*look - (i==1 || i==3 ? 9 : 4)*_gaze
                              + 4.5f*_reach-3*_lift + flinch*(i==2 ? -4 : 2) + air*55;
                float roll = Tilt[i]*(look + .6f*_gaze) + shift*(1-_gaze)*1.05f;
                var head = _frame * Quaternion.Euler(pitch,yaw,roll) * Quaternion.Inverse(_frame);
                _rig.Pose(chest, head, _reach, _lift);
                _badge.localPosition = _badgeRest + chest*.9f;
                // Grip and cup use the same displacement. Never touch cup.06 or badge.06.
                _cup.localPosition = _cupRest + Vector3.up * ((float)PoseMath.RaiseLift*_lift);
            }
        }
    }
}
