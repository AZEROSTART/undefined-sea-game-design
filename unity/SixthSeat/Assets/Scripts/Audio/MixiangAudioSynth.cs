using System;
using System.Collections.Generic;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>音频模块自有的程序合成音色（全部在运行时由数学公式生成，不依赖任何外部音频资源）。</summary>
    public enum MixiangSound
    {
        Ambient,
        Anomaly,
        AnomalyEnter,
        Bell,
        CupRaise,
        Toast,
        SafeEnding,
        DangerEnding,
        SandboxEnding,
        Undo,
        Jump,
        Restart,
        Observe,
        EvidenceRetain,
        EvidenceClear,
        Discovery,
        Hint,
        StageSwell,
        ContinueBreath,
        Deny,
        Warn,
        RuleChime,
        LeaveAir,
    }

    public sealed class MixiangClipInfo
    {
        public MixiangSound Sound;
        public string Name;
        public double Seconds;
        public int Channels;
        public float Peak;
        public float Rms;
        public AudioClip Clip;
    }

    /// <summary>
    /// 原创程序合成音色库：克制暗黑环境声（12s 无缝循环）、悬空层（6s 无缝循环）、玻璃钟、举杯/碰杯、
    /// 回溯/重开以及危险/安全/沙盒结局等。所有频率、包络、噪声、混响回声均由确定性公式计算，
    /// 同样的种子在任意机器生成同一条波形；不读取 StreamingAssets、Resources 或外部音频文件。
    /// </summary>
    public static class MixiangAudioSynth
    {
        public const int SampleRate = 48000;
        public const double AmbientLoopSeconds = 12.0;
        public const double AnomalyLoopSeconds = 6.0;

        public static readonly MixiangSound[] AllSounds = (MixiangSound[])Enum.GetValues(typeof(MixiangSound));

        public static string NameOf(MixiangSound sound)
        {
            switch (sound)
            {
                case MixiangSound.Ambient: return "empty-banquet-ambient";
                case MixiangSound.Anomaly: return "suspended-sixth-cup";
                case MixiangSound.AnomalyEnter: return "suspended-swell";
                case MixiangSound.Bell: return "glass-bell";
                case MixiangSound.CupRaise: return "porcelain-raise";
                case MixiangSound.Toast: return "toast-all-seated";
                case MixiangSound.SafeEnding: return "ending-safe-d-major";
                case MixiangSound.DangerEnding: return "ending-danger-cluster";
                case MixiangSound.SandboxEnding: return "ending-sandbox-unresolved";
                case MixiangSound.Undo: return "timeline-undo";
                case MixiangSound.Jump: return "timeline-jump";
                case MixiangSound.Restart: return "timeline-restart";
                case MixiangSound.Observe: return "observe-tick";
                case MixiangSound.EvidenceRetain: return "evidence-retain";
                case MixiangSound.EvidenceClear: return "evidence-clear";
                case MixiangSound.Discovery: return "discovery-chime";
                case MixiangSound.Hint: return "hint-tick";
                case MixiangSound.StageSwell: return "stage-swell";
                case MixiangSound.ContinueBreath: return "continue-breath";
                case MixiangSound.Deny: return "draft-deny";
                case MixiangSound.Warn: return "simulation-warn";
                case MixiangSound.RuleChime: return "rule-chime";
                case MixiangSound.LeaveAir: return "legal-leave-air";
                default: return sound.ToString();
            }
        }

        public static Dictionary<MixiangSound, MixiangClipInfo> BuildBank()
        {
            var bank = new Dictionary<MixiangSound, MixiangClipInfo>();
            foreach (var sound in AllSounds) bank[sound] = Build(sound);
            return bank;
        }

        public static void DestroyBank(Dictionary<MixiangSound, MixiangClipInfo> bank)
        {
            if (bank == null) return;
            foreach (var kv in bank)
            {
                var clip = kv.Value?.Clip;
                if (clip != null) UnityEngine.Object.Destroy(clip);
            }
            bank.Clear();
        }

        private static MixiangClipInfo Build(MixiangSound sound)
        {
            double[] stereoOrMono;
            int channels;
            switch (sound)
            {
                case MixiangSound.Ambient: stereoOrMono = BuildAmbient(); channels = 2; break;
                case MixiangSound.Anomaly: stereoOrMono = BuildAnomaly(); channels = 2; break;
                case MixiangSound.AnomalyEnter: stereoOrMono = BuildAnomalyEnter(); channels = 1; break;
                case MixiangSound.Bell: stereoOrMono = BuildBell(); channels = 1; break;
                case MixiangSound.CupRaise: stereoOrMono = BuildCupRaise(); channels = 1; break;
                case MixiangSound.Toast: stereoOrMono = BuildToast(); channels = 1; break;
                case MixiangSound.SafeEnding: stereoOrMono = BuildSafeEnding(); channels = 2; break;
                case MixiangSound.DangerEnding: stereoOrMono = BuildDangerEnding(); channels = 2; break;
                case MixiangSound.SandboxEnding: stereoOrMono = BuildSandboxEnding(); channels = 1; break;
                case MixiangSound.Undo: stereoOrMono = BuildUndo(); channels = 1; break;
                case MixiangSound.Jump: stereoOrMono = BuildJump(); channels = 1; break;
                case MixiangSound.Restart: stereoOrMono = BuildRestart(); channels = 1; break;
                case MixiangSound.Observe: stereoOrMono = BuildObserve(); channels = 1; break;
                case MixiangSound.EvidenceRetain: stereoOrMono = BuildEvidenceRetain(); channels = 1; break;
                case MixiangSound.EvidenceClear: stereoOrMono = BuildEvidenceClear(); channels = 1; break;
                case MixiangSound.Discovery: stereoOrMono = BuildDiscovery(); channels = 1; break;
                case MixiangSound.Hint: stereoOrMono = BuildHint(); channels = 1; break;
                case MixiangSound.StageSwell: stereoOrMono = BuildStageSwell(); channels = 1; break;
                case MixiangSound.ContinueBreath: stereoOrMono = BuildContinueBreath(); channels = 1; break;
                case MixiangSound.Deny: stereoOrMono = BuildDeny(); channels = 1; break;
                case MixiangSound.Warn: stereoOrMono = BuildWarn(); channels = 1; break;
                case MixiangSound.RuleChime: stereoOrMono = BuildRuleChime(); channels = 1; break;
                case MixiangSound.LeaveAir: stereoOrMono = BuildLeaveAir(); channels = 1; break;
                default: throw new ArgumentOutOfRangeException(nameof(sound), sound, null);
            }
            var frames = stereoOrMono.Length / channels;
            var data = new float[stereoOrMono.Length];
            double peak = 0.0, sumSq = 0.0;
            for (var i = 0; i < stereoOrMono.Length; i++)
            {
                var v = (float)stereoOrMono[i];
                data[i] = v;
                var a = Math.Abs((double)v);
                if (a > peak) peak = a;
                sumSq += (double)v * v;
            }
            var clip = AudioClip.Create("mixiang_" + NameOf(sound), frames, channels, SampleRate, false);
            clip.SetData(data, 0);
            return new MixiangClipInfo
            {
                Sound = sound,
                Name = NameOf(sound),
                Seconds = frames / (double)SampleRate,
                Channels = channels,
                Peak = (float)peak,
                Rms = (float)Math.Sqrt(sumSq / Math.Max(1, stereoOrMono.Length)),
                Clip = clip,
            };
        }

        /* ---------------------------------- 通用合成工具 ---------------------------------- */

        private static int N(double seconds) => (int)Math.Round(seconds * SampleRate);

        private static double SmoothStep(double x)
        {
            if (x <= 0.0) return 0.0;
            if (x >= 1.0) return 1.0;
            return x * x * (3.0 - 2.0 * x);
        }

        private static void AddTone(double[] buf, double freq, double amp, double start, double length, double attack, double decayTau,
            double release, double phase, double vibHz, double vibDepth)
        {
            var n = buf.Length;
            var i0 = (int)Math.Round(start * SampleRate);
            var count = (int)Math.Round(length * SampleRate);
            var atk = Math.Max(0.0005, attack);
            for (var i = 0; i < count; i++)
            {
                var idx = i0 + i;
                if (idx < 0) continue;
                if (idx >= n) break;
                var t = i / (double)SampleRate;
                var env = SmoothStep(t / atk);
                if (decayTau > 0.0 && decayTau < 1000.0) env *= Math.Exp(-t / decayTau);
                if (release > 0.0)
                {
                    var rem = length - t;
                    if (rem < release) env *= SmoothStep(rem / release);
                }
                var ph = 2.0 * Math.PI * freq * t + phase;
                if (vibDepth != 0.0 && vibHz > 0.0) ph += vibDepth * Math.Sin(2.0 * Math.PI * vibHz * t);
                buf[idx] += amp * env * Math.Sin(ph);
            }
        }

        private static void AddSwell(double[] buf, double freq, double amp, double start, double length, double attack, double hold, double decayTau,
            double release, double phase, double tremoloHz, double tremoloDepth)
        {
            var n = buf.Length;
            var i0 = (int)Math.Round(start * SampleRate);
            var count = (int)Math.Round(length * SampleRate);
            for (var i = 0; i < count; i++)
            {
                var idx = i0 + i;
                if (idx < 0) continue;
                if (idx >= n) break;
                var t = i / (double)SampleRate;
                var env = SmoothStep(t / Math.Max(0.0005, attack));
                if (t > hold) env *= Math.Exp(-(t - hold) / Math.Max(0.01, decayTau));
                var rem = length - t;
                if (rem < release) env *= SmoothStep(rem / release);
                if (tremoloDepth != 0.0) env *= 1.0 + tremoloDepth * Math.Sin(2.0 * Math.PI * tremoloHz * t) * SmoothStep(t / 1.2);
                buf[idx] += amp * env * Math.Sin(2.0 * Math.PI * freq * t + phase);
            }
        }

        private static void AddGlassPing(double[] buf, double freq, double amp, double start, double decayTau, double length, double phase = 0.0)
        {
            AddTone(buf, freq, amp * 0.72, start, length, 0.0025, decayTau, Math.Min(0.25, length * 0.4), phase, 0, 0);
            AddTone(buf, freq * 1.0035, amp * 0.20, start, length, 0.0025, decayTau * 0.9, Math.Min(0.25, length * 0.4), phase + 0.7, 0, 0);
            AddTone(buf, freq * 2.01, amp * 0.26, start, length, 0.002, decayTau * 0.55, Math.Min(0.18, length * 0.35), phase + 1.1, 0, 0);
            AddTone(buf, freq * 2.74, amp * 0.13, start, length, 0.002, decayTau * 0.36, Math.Min(0.12, length * 0.3), phase + 1.9, 0, 0);
            AddTone(buf, freq * 3.76, amp * 0.07, start, length, 0.0015, decayTau * 0.24, Math.Min(0.08, length * 0.25), phase + 2.4, 0, 0);
            AddTone(buf, freq * 5.41, amp * 0.035, start, length, 0.0015, decayTau * 0.16, Math.Min(0.06, length * 0.2), phase + 0.3, 0, 0);
        }

        private static void AddNoiseBurst(double[] buf, ref uint rng, double amp, double start, double tau, double length, double lowpassHz)
        {
            var n = buf.Length;
            var i0 = (int)Math.Round(start * SampleRate);
            var count = (int)Math.Round(length * SampleRate);
            var a = lowpassHz <= 0.0 ? 1.0 : 1.0 - Math.Exp(-2.0 * Math.PI * lowpassHz / SampleRate);
            double y = 0.0, hp = 0.0;
            for (var i = 0; i < count; i++)
            {
                var idx = i0 + i;
                if (idx < 0) continue;
                if (idx >= n) break;
                var t = i / (double)SampleRate;
                var x = NextNoise(ref rng);
                y += a * (x - y);
                var v = lowpassHz <= 0.0 ? x : y;
                if (lowpassHz > 0.0)
                {
                    // 轻微一点高通，避免噪声只占直流附近。
                    hp += 0.02 * (v - hp);
                    v = v - hp * 0.7;
                }
                var env = Math.Exp(-t / Math.Max(0.001, tau)) * Math.Min(1.0, t / 0.0015);
                buf[idx] += amp * env * v;
            }
        }

        private static uint NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        private static double NoiseSigned(ref uint state)
        {
            return (NextNoise(ref state) & 0xFFFFFF) / 8388608.0 - 1.0;
        }

        private static void Normalize(double[] buf, double targetPeak, double maxAbs = 0.0)
        {
            var peak = 0.0;
            for (var i = 0; i < buf.Length; i++)
            {
                var a = Math.Abs(buf[i]);
                if (a > peak) peak = a;
            }
            if (peak < 1e-12) return;
            var gain = targetPeak / peak;
            if (maxAbs > 0.0 && gain > maxAbs) gain = maxAbs;
            for (var i = 0; i < buf.Length; i++) buf[i] *= gain;
        }

        private static void FadeEdges(double[] buf, int channels, double fadeInSeconds, double fadeOutSeconds)
        {
            var frames = buf.Length / channels;
            var fi = Math.Min(frames / 2, (int)Math.Round(fadeInSeconds * SampleRate));
            var fo = Math.Min(frames / 2, (int)Math.Round(fadeOutSeconds * SampleRate));
            for (var f = 0; f < fi; f++)
            {
                var g = SmoothStep(f / (double)fi);
                for (var c = 0; c < channels; c++) buf[f * channels + c] *= g;
            }
            for (var f = 0; f < fo; f++)
            {
                var g = SmoothStep(f / (double)fo);
                var idx = (frames - 1 - f) * channels;
                for (var c = 0; c < channels; c++) buf[idx + c] *= g;
            }
        }

        private static void AddEcho(double[] dry, int channels, double delaySeconds, double gain, int repeat = 1, double decay = 0.6)
        {
            var frames = dry.Length / channels;
            var d = (int)Math.Round(delaySeconds * SampleRate);
            for (var r = 1; r <= repeat; r++)
            {
                var shift = d * r;
                if (shift <= 0 || shift >= frames) break;
                var g = gain * Math.Pow(decay, r - 1);
                for (var f = frames - 1; f >= shift; f--)
                {
                    for (var c = 0; c < channels; c++)
                    {
                        var idx = f * channels + c;
                        var src = (f - shift) * channels + c;
                        dry[idx] += dry[src] * g;
                    }
                }
            }
        }

        /* ---------------------------------- 环境声与悬空层 ---------------------------------- */

        // 12s 无缝循环：所有正弦频率都是 1/12 Hz 的整数倍，LFO 为整数周期，噪声做循环稳态滤波。
        private static double[] BuildAmbient()
        {
            var n = N(AmbientLoopSeconds);
            var L = new double[n];
            var R = new double[n];
            var tones = new[]
            {
                // 频率(Hz, 对齐 1/12Hz), 幅度, 每循环 LFO 周期数, LFO 深度, 相位
                // 低音保留暗黑底色，但把主要能量放在 140–600Hz，让笔记本内置扬声器也能清楚听到。
                new[] { 36.75, 0.17, 1.0, 0.06, 0.0 },
                new[] { 55.0, 0.14, 2.0, 0.07, 0.7 },
                new[] { 73.4166667, 0.16, 1.0, 0.06, 1.3 },
                new[] { 110.0833333, 0.15, 3.0, 0.08, 2.1 },
                new[] { 146.75, 0.21, 2.0, 0.08, 0.4 },
                new[] { 174.3333333, 0.17, 3.0, 0.09, 1.8 }, // 小三度 F3：暗而不悲
                new[] { 220.0833333, 0.145, 1.0, 0.08, 2.6 },
                new[] { 293.6666667, 0.10, 2.0, 0.10, 0.2 },
                new[] { 311.1666667, 0.036, 2.0, 0.12, 0.9 }, // 极轻的增四度 Eb4 阴影
                new[] { 349.25, 0.050, 3.0, 0.12, 2.2 },      // F4：给小三度一点可听的暖色
                new[] { 587.3333333, 0.032, 2.0, 0.20, 1.2 },
                new[] { 880.0833333, 0.016, 3.0, 0.24, 2.8 },
            };
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)SampleRate;
                double l = 0.0, r = 0.0;
                for (var k = 0; k < tones.Length; k++)
                {
                    var f = tones[k][0];
                    var amp = tones[k][1];
                    var lfoCycles = tones[k][2];
                    var lfoDepth = tones[k][3];
                    var phase = tones[k][4];
                    var lfoL = 1.0 + lfoDepth * Math.Sin(2.0 * Math.PI * lfoCycles * t / AmbientLoopSeconds + phase);
                    var lfoR = 1.0 + lfoDepth * Math.Sin(2.0 * Math.PI * lfoCycles * t / AmbientLoopSeconds + phase + 0.35);
                    // 极慢的相位摆动（每循环 1 周）让长音不呆板，同时保持严格周期。
                    var drift = 0.22 * Math.Sin(2.0 * Math.PI * t / AmbientLoopSeconds + phase * 0.5);
                    var p = 2.0 * Math.PI * f * t + drift;
                    l += amp * lfoL * Math.Sin(p + phase * 0.12);
                    r += amp * lfoR * Math.Sin(p + phase * 0.12 + 0.18 + 0.05 * k);
                }
                L[i] = l;
                R[i] = r;
            }

            // 循环稳态的冷雾噪声：先跑两遍一阶滤波，取第二遍（避免首尾接缝）。
            var aLow = 1.0 - Math.Exp(-2.0 * Math.PI * 280.0 / SampleRate);
            var aBand1 = 1.0 - Math.Exp(-2.0 * Math.PI * 1500.0 / SampleRate);
            var aBand2 = 1.0 - Math.Exp(-2.0 * Math.PI * 320.0 / SampleRate);
            double lowL = 0.0, lowR = 0.0, bl1 = 0.0, bl2 = 0.0, br1 = 0.0, br2 = 0.0;
            for (var pass = 0; pass < 2; pass++)
            {
                var rl = 0xC0FFEE11u;
                var rr = 0x5EA51DE7u;
                for (var i = 0; i < n; i++)
                {
                    var t = i / (double)SampleRate;
                    var nL = NoiseSigned(ref rl);
                    var nR = NoiseSigned(ref rr);
                    lowL += aLow * (nL - lowL);
                    lowR += aLow * (nR - lowR);
                    bl1 += aBand1 * (nL - bl1);
                    bl2 += aBand2 * (nL - bl2);
                    br1 += aBand1 * (nR - br1);
                    br2 += aBand2 * (nR - br2);
                    if (pass == 1)
                    {
                        var mistL = 1.0 + 0.10 * Math.Sin(2.0 * Math.PI * 1.0 * t / AmbientLoopSeconds + 0.2);
                        var mistR = 1.0 + 0.10 * Math.Sin(2.0 * Math.PI * 1.0 * t / AmbientLoopSeconds + 1.1);
                        L[i] += 0.13 * lowL * mistL + 0.028 * (bl1 - bl2) * (1.25 + 0.10 * Math.Sin(2.0 * Math.PI * 2.0 * t / AmbientLoopSeconds));
                        R[i] += 0.13 * lowR * mistR + 0.028 * (br1 - br2) * (1.25 + 0.10 * Math.Sin(2.0 * Math.PI * 2.0 * t / AmbientLoopSeconds + 0.8));
                    }
                }
            }
            var buf = new double[n * 2];
            for (var i = 0; i < n; i++)
            {
                buf[i * 2] = L[i];
                buf[i * 2 + 1] = R[i];
            }
            Normalize(buf, 0.22);
            return buf;
        }

        // 6s 无缝循环：第六杯无主悬空时的克制不安层（小二度微颤 + 低鸣，不刺耳）。
        private static double[] BuildAnomaly()
        {
            var n = N(AnomalyLoopSeconds);
            var L = new double[n];
            var R = new double[n];
            var tones = new[]
            {
                new[] { 110.0, 0.17, 1.0, 0.30, 0.0 },
                new[] { 116.0, 0.11, 2.0, 0.40, 1.0 },
                new[] { 466.0, 0.11, 1.0, 0.35, 0.4 },
                new[] { 622.3333333, 0.17, 2.0, 0.45, 1.7 },
                new[] { 659.3333333, 0.11, 3.0, 0.50, 2.4 },
                new[] { 1244.6666667, 0.040, 3.0, 0.70, 0.9 },
                new[] { 1318.6666667, 0.022, 4.0, 0.75, 2.0 },
            };
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)SampleRate;
                double l = 0.0, r = 0.0;
                for (var k = 0; k < tones.Length; k++)
                {
                    var f = tones[k][0];
                    var amp = tones[k][1];
                    var lfoC = tones[k][2];
                    var lfoD = tones[k][3];
                    var ph = tones[k][4];
                    var lfoL = 1.0 + lfoD * Math.Sin(2.0 * Math.PI * lfoC * t / AnomalyLoopSeconds + ph);
                    var lfoR = 1.0 + lfoD * Math.Sin(2.0 * Math.PI * lfoC * t / AnomalyLoopSeconds + ph + 0.6);
                    // 轻微频率游移（每循环 1 周）制造“悬着、落不下去”的听感。
                    var bend = 0.0009 * Math.Sin(2.0 * Math.PI * t / AnomalyLoopSeconds + ph);
                    var pL = 2.0 * Math.PI * f * (t + bend * AnomalyLoopSeconds / (2.0 * Math.PI));
                    l += amp * lfoL * Math.Sin(pL + ph * 0.2);
                    r += amp * lfoR * Math.Sin(pL + ph * 0.2 + 0.55);
                }
                L[i] = l;
                R[i] = r;
            }
            // 气声带通噪声（同样是循环稳态）。
            var a1 = 1.0 - Math.Exp(-2.0 * Math.PI * 2200.0 / SampleRate);
            var a2 = 1.0 - Math.Exp(-2.0 * Math.PI * 520.0 / SampleRate);
            double bl1 = 0.0, bl2 = 0.0, br1 = 0.0, br2 = 0.0;
            for (var pass = 0; pass < 2; pass++)
            {
                var rl2 = 0x13579BDFu;
                var rr2 = 0x2468ACE1u;
                for (var i = 0; i < n; i++)
                {
                    var nL = NoiseSigned(ref rl2);
                    var nR = NoiseSigned(ref rr2);
                    bl1 += a1 * (nL - bl1);
                    bl2 += a2 * (nL - bl2);
                    br1 += a1 * (nR - br1);
                    br2 += a2 * (nR - br2);
                    if (pass == 1)
                    {
                        var t = i / (double)SampleRate;
                        var envL = 0.55 + 0.45 * Math.Sin(2.0 * Math.PI * 2.0 * t / AnomalyLoopSeconds + 0.3);
                        var envR = 0.55 + 0.45 * Math.Sin(2.0 * Math.PI * 2.0 * t / AnomalyLoopSeconds + 2.0);
                        L[i] += 0.012 * (bl1 - bl2) * envL;
                        R[i] += 0.012 * (br1 - br2) * envR;
                    }
                }
            }
            var buf = new double[n * 2];
            for (var i = 0; i < n; i++)
            {
                buf[i * 2] = L[i];
                buf[i * 2 + 1] = R[i];
            }
            Normalize(buf, 0.32);
            return buf;
        }

        private static double[] BuildAnomalyEnter()
        {
            var buf = new double[N(1.15)];
            var rng = 0x1A2B3C4Du;
            for (var k = 0; k < 3; k++)
            {
                var startF = 233.0 + k * 116.0;
                var endF = startF * 2.0;
                var seg = new double[N(1.05)];
                for (var i = 0; i < seg.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    var f = startF + (endF - startF) * SmoothStep(t / 0.85);
                    var env = SmoothStep(t / 0.18) * Math.Exp(-t / 0.42);
                    seg[i] = env * Math.Sin(2.0 * Math.PI * f * t + k * 0.7);
                }
                for (var i = 0; i < seg.Length && i < buf.Length; i++) buf[i] += seg[i] * (0.18 - k * 0.04);
            }
            AddNoiseBurst(buf, ref rng, 0.045, 0.0, 0.32, 0.9, 2600.0);
            FadeEdges(buf, 1, 0.01, 0.25);
            Normalize(buf, 0.34);
            return buf;
        }

        /* ---------------------------------- 玻璃钟 / 举杯 / 碰杯 ---------------------------------- */

        private static double[] BuildBell()
        {
            var buf = new double[N(3.3)];
            var rng = 0x0B3110FFu;
            // 玻璃钟：非谐泛音列 + 轻微拍频 + 早反射，明亮但不炸耳；基频 A5=880Hz。
            var f0 = 880.0;
            var partials = new[]
            {
                // ratio, amp, decayTau
                new[] { 1.000, 0.34, 1.20 },
                new[] { 1.004, 0.10, 1.05 },
                new[] { 2.010, 0.23, 0.86 },
                new[] { 2.740, 0.16, 0.62 },
                new[] { 3.760, 0.10, 0.42 },
                new[] { 5.410, 0.060, 0.27 },
                new[] { 6.930, 0.034, 0.17 },
                new[] { 9.200, 0.016, 0.09 },
            };
            for (var k = 0; k < partials.Length; k++)
            {
                var ratio = partials[k][0];
                var amp = partials[k][1];
                var tau = partials[k][2];
                AddTone(buf, f0 * ratio, amp * 0.68, 0.0, 3.15, 0.0025, tau, 0.55, 0.15 * k, 0, 0);
                AddTone(buf, f0 * ratio * 1.0055, amp * 0.32, 0.0, 3.15, 0.0025, tau * 0.86, 0.55, 0.9 + 0.2 * k, 0, 0);
            }
            AddTone(buf, 220.0, 0.055, 0.0, 1.6, 0.004, 0.55, 0.4, 0.3, 0, 0);
            AddNoiseBurst(buf, ref rng, 0.12, 0.0, 0.012, 0.06, 3500.0);
            AddNoiseBurst(buf, ref rng, 0.045, 0.0, 0.04, 0.12, 5200.0);
            // 简单的多抽头早反射（仍全部是程序合成，不用卷积资源）。
            AddEcho(buf, 1, 0.083, 0.16, 2, 0.55);
            AddEcho(buf, 1, 0.191, 0.08, 1, 1.0);
            AddEcho(buf, 1, 0.317, 0.035, 1, 1.0);
            FadeEdges(buf, 1, 0.0015, 0.55);
            Normalize(buf, 0.72);
            return buf;
        }

        private static double[] BuildCupRaise()
        {
            var buf = new double[N(0.72)];
            var rng = 0x0C090001u;
            AddGlassPing(buf, 1480.0, 0.86, 0.0, 0.17, 0.68);
            AddTone(buf, 620.0, 0.10, 0.0, 0.25, 0.003, 0.08, 0.12, 0.4, 0, 0);
            AddTone(buf, 2960.0, 0.06, 0.0, 0.2, 0.002, 0.055, 0.08, 1.3, 0, 0);
            AddNoiseBurst(buf, ref rng, 0.05, 0.0, 0.004, 0.03, 5000.0);
            FadeEdges(buf, 1, 0.001, 0.12);
            Normalize(buf, 0.46);
            return buf;
        }

        private static double[] BuildToast()
        {
            var buf = new double[N(2.1)];
            var rng = 0x70A57EEDu;
            AddGlassPing(buf, 1174.66, 0.50, 0.0, 0.38, 1.5);
            AddGlassPing(buf, 1479.98, 0.42, 0.042, 0.34, 1.4);
            AddGlassPing(buf, 1760.0, 0.34, 0.086, 0.30, 1.3);
            AddGlassPing(buf, 2349.32, 0.20, 0.128, 0.24, 1.0);
            // 温暖但克制的 D 大三和弦垫底，表示“六席同举”，不喧宾夺主。
            AddSwell(buf, 146.83, 0.075, 0.0, 1.95, 0.05, 0.35, 0.80, 0.65, 0.0, 0, 0);
            AddSwell(buf, 220.0, 0.060, 0.0, 1.95, 0.06, 0.35, 0.80, 0.65, 0.6, 0, 0);
            AddSwell(buf, 293.66, 0.055, 0.0, 1.95, 0.07, 0.35, 0.80, 0.65, 1.2, 0, 0);
            AddSwell(buf, 369.99, 0.045, 0.0, 1.95, 0.08, 0.35, 0.80, 0.65, 1.8, 0, 0);
            AddSwell(buf, 440.0, 0.035, 0.0, 1.95, 0.09, 0.35, 0.80, 0.65, 2.4, 0, 0);
            AddSwell(buf, 739.99, 0.022, 0.0, 1.9, 0.12, 0.4, 0.75, 0.65, 0.3, 0, 0);
            AddNoiseBurst(buf, ref rng, 0.018, 0.0, 0.18, 0.7, 4200.0);
            FadeEdges(buf, 1, 0.0015, 0.45);
            Normalize(buf, 0.56);
            return buf;
        }

        /* ---------------------------------- 结局 ---------------------------------- */

        private static double[] BuildSafeEnding()
        {
            var dur = 5.8;
            var n = N(dur);
            var buf = new double[n * 2];
            // 温暖的 D 大三和弦长音：与危险结局的挤迫小二度/三全音形成明确对照。
            var pad = new[]
            {
                new[] { 73.4167, 0.055, 0.0 },  // D2（只作很轻的底托，避免像危险结局一样被低频淹没）
                new[] { 110.0, 0.065, 0.4 },    // A2
                new[] { 146.8333, 0.11, 0.9 },  // D3
                new[] { 184.9972, 0.16, 1.4 },  // F#3（大三度，安全结局的暖色核心）
                new[] { 220.0, 0.17, 2.0 },     // A3
                new[] { 293.6648, 0.16, 2.6 },  // D4
                new[] { 369.9944, 0.15, 3.2 },  // F#4
                new[] { 440.0, 0.13, 3.8 },     // A4
                new[] { 587.3295, 0.095, 4.3 }, // D5
                new[] { 739.9888, 0.070, 4.8 }, // F#5
                new[] { 880.0, 0.045, 5.1 },    // A5
            };
            for (var c = 0; c < 2; c++)
            {
                var detune = c == 0 ? 0.9988 : 1.0012;
                for (var k = 0; k < pad.Length; k++)
                {
                    var f = pad[k][0] * detune;
                    var amp = pad[k][1];
                    var ph = pad[k][2] + c * 0.35;
                    for (var i = 0; i < n; i++)
                    {
                        var t = i / (double)SampleRate;
                        var env = SmoothStep(t / (0.85 + 0.05 * k));
                        if (t > 2.9) env *= Math.Exp(-(t - 2.9) / 2.4);
                        var rem = dur - t;
                        if (rem < 1.5) env *= SmoothStep(rem / 1.5);
                        var p = 2.0 * Math.PI * f * t + 0.10 * Math.Sin(2.0 * Math.PI * 0.17 * t + ph);
                        var v = Math.Sin(p + ph) + 0.12 * Math.Sin(2.0 * p + ph * 0.5);
                        buf[i * 2 + c] += amp * env * v;
                    }
                }
            }
            // 上行、克制的玻璃风铃（D5 → F#5 → A5 → D6），不是凯旋式号角。
            var chimes = new[]
            {
                new[] { 587.3295, 0.23, 0.10, 1.10 },
                new[] { 739.9888, 0.21, 0.44, 1.15 },
                new[] { 880.0, 0.19, 0.78, 1.20 },
                new[] { 1174.6591, 0.15, 1.12, 1.25 },
                new[] { 1479.9777, 0.085, 1.48, 1.05 },
                new[] { 1760.0, 0.050, 1.82, 0.85 },
            };
            for (var c = 0; c < 2; c++)
            {
                var mono = new double[n];
                for (var k = 0; k < chimes.Length; k++)
                {
                    AddGlassPing(mono, chimes[k][0] * (c == 0 ? 0.999 : 1.001), chimes[k][1], chimes[k][2], chimes[k][3], 3.4, 0.2 * k + c * 0.4);
                }
                for (var i = 0; i < n; i++) buf[i * 2 + c] += mono[i] * 0.62;
            }
            AddEcho(buf, 2, 0.14, 0.10, 2, 0.55);
            FadeEdges(buf, 2, 0.01, 1.2);
            Normalize(buf, 0.56);
            return buf;
        }

        private static double[] BuildDangerEnding()
        {
            var dur = 5.2;
            var n = N(dur);
            var buf = new double[n * 2];
            // 低沉、挤迫的 D–Eb–Ab 音簇：保留可被笔记本扬声器听到的 140–320Hz 泛音/簇音。
            var cluster = new[]
            {
                // freq, amp, attack, hold, decayTau, phase, tremoloHz
                new[] { 36.7083, 0.26, 0.28, 2.4, 1.5, 0.0, 0.0 },
                new[] { 38.8908, 0.22, 0.34, 2.2, 1.4, 0.7, 0.0 },
                new[] { 51.9131, 0.18, 0.30, 2.3, 1.4, 1.3, 0.0 },
                new[] { 73.4167, 0.17, 0.20, 2.6, 1.5, 0.4, 4.0 },
                new[] { 77.7817, 0.15, 0.24, 2.4, 1.4, 1.1, 4.0 },
                new[] { 103.8262, 0.12, 0.26, 2.4, 1.4, 1.9, 0.0 },
                new[] { 146.8333, 0.110, 0.16, 2.7, 1.5, 0.2, 4.5 },
                new[] { 155.5635, 0.105, 0.20, 2.5, 1.4, 0.9, 4.5 },
                new[] { 207.6523, 0.075, 0.22, 2.4, 1.4, 1.5, 0.0 },
                new[] { 293.6648, 0.040, 0.18, 2.5, 1.4, 2.1, 4.0 },
                new[] { 311.1270, 0.035, 0.22, 2.3, 1.3, 0.5, 4.0 },
            };
            for (var c = 0; c < 2; c++)
            {
                for (var k = 0; k < cluster.Length; k++)
                {
                    var f = cluster[k][0] * (c == 0 ? 0.999 : 1.001);
                    var amp = cluster[k][1];
                    var atk = cluster[k][2];
                    var hold = cluster[k][3];
                    var tau = cluster[k][4];
                    var ph = cluster[k][5] + c * 0.45;
                    var trem = cluster[k][6];
                    // 基频 + 少量低次谐波，让低频在小扬声器上也有可听的存在感。
                    AddSwell(buf, f, amp * 0.62, 0.0, dur - 0.3, atk, hold, tau, 1.0, ph, trem, 0.12);
                    AddSwell(buf, f * 2.0, amp * 0.22, 0.0, dur - 0.3, atk, hold, tau, 1.0, ph + 0.5, trem, 0.12);
                    AddSwell(buf, f * 3.0, amp * 0.10, 0.0, dur - 0.3, atk * 1.1, hold, tau * 0.8, 1.0, ph + 1.0, trem, 0.10);
                }
            }
            // 一记压在低处的、带小二度摩擦的“玻璃裂响”，给危险一个清晰起点。
            var crackL = new double[n];
            AddGlassPing(crackL, 466.1638, 0.055, 0.12, 0.60, 2.4, 0.2);
            AddGlassPing(crackL, 493.8833, 0.048, 0.14, 0.52, 2.3, 1.0);
            AddGlassPing(crackL, 622.2540, 0.022, 0.17, 0.42, 1.9, 1.8);
            for (var i = 0; i < n; i++)
            {
                buf[i * 2] += crackL[i] * 0.72;
                buf[i * 2 + 1] += crackL[i] * 0.64;
            }
            // 低频隆隆气声。
            var rng = 0xDAE6E501u;
            var noise = new double[n];
            var a = 1.0 - Math.Exp(-2.0 * Math.PI * 180.0 / SampleRate);
            double y = 0.0;
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)SampleRate;
                var x = NoiseSigned(ref rng);
                y += a * (x - y);
                var env = SmoothStep(t / 0.5);
                if (t > holdNoise) env *= Math.Exp(-(t - holdNoise) / 1.8);
                var rem = dur - 0.3 - t;
                if (rem < 1.0) env *= SmoothStep(rem / 1.0);
                noise[i] = y * env * (0.20 + 0.03 * Math.Sin(2.0 * Math.PI * 3.2 * t));
            }
            for (var i = 0; i < n; i++)
            {
                buf[i * 2] += noise[i];
                buf[i * 2 + 1] -= noise[i] * 0.9;
            }
            FadeEdges(buf, 2, 0.02, 1.0);
            Normalize(buf, 0.64);
            return buf;
        }

        private const double holdNoise = 2.5;

        private static double[] BuildSandboxEnding()
        {
            var buf = new double[N(3.5)];
            AddGlassPing(buf, 293.6648, 0.22, 0.0, 0.9, 3.2);
            AddGlassPing(buf, 440.0, 0.16, 0.16, 0.8, 3.0);
            AddGlassPing(buf, 622.2540, 0.075, 0.32, 0.6, 2.4);
            AddSwell(buf, 146.83, 0.12, 0.0, 3.3, 0.15, 0.9, 1.2, 1.0, 0.0, 0, 0);
            AddSwell(buf, 220.0, 0.09, 0.0, 3.3, 0.18, 0.9, 1.2, 1.0, 0.7, 0, 0);
            AddSwell(buf, 311.13, 0.045, 0.0, 3.2, 0.25, 0.9, 1.1, 1.0, 1.4, 0, 0);
            FadeEdges(buf, 1, 0.004, 0.9);
            Normalize(buf, 0.44);
            return buf;
        }

        /* ---------------------------------- 回溯 / 重开 / 界面提示 ---------------------------------- */

        private static double[] BuildUndo()
        {
            var buf = new double[N(1.0)];
            var rng = 0x0DD0A001u;
            var notes = new[] { 880.0, 783.9909, 698.4565, 587.3295 };
            for (var k = 0; k < notes.Length; k++) AddGlassPing(buf, notes[k], 0.14 - k * 0.018, k * 0.062, 0.11, 0.55, 0.3 + k * 0.4);
            // 倒吸一口气的带通噪声：像时间线被卷回去。
            AddNoiseBurst(buf, ref rng, 0.065, 0.0, 0.22, 0.8, 1400.0);
            AddNoiseBurst(buf, ref rng, 0.025, 0.08, 0.30, 0.8, 3600.0);
            FadeEdges(buf, 1, 0.004, 0.25);
            Normalize(buf, 0.38);
            return buf;
        }

        private static double[] BuildJump()
        {
            var buf = new double[N(0.95)];
            var rng = 0x0004A1B2u;
            AddGlassPing(buf, 739.9888, 0.16, 0.0, 0.13, 0.65, 0.1);
            AddGlassPing(buf, 554.3653, 0.15, 0.09, 0.16, 0.7, 0.8);
            AddGlassPing(buf, 369.9944, 0.08, 0.19, 0.22, 0.7, 1.5);
            AddNoiseBurst(buf, ref rng, 0.050, 0.0, 0.20, 0.8, 1200.0);
            FadeEdges(buf, 1, 0.004, 0.25);
            Normalize(buf, 0.36);
            return buf;
        }

        private static double[] BuildRestart()
        {
            var buf = new double[N(1.5)];
            var rng = 0x5EA5A001u;
            AddTone(buf, 68.0, 0.32, 0.0, 0.6, 0.008, 0.16, 0.25, 0.0, 0, 0);
            AddTone(buf, 136.0, 0.10, 0.0, 0.4, 0.006, 0.07, 0.18, 0.5, 0, 0);
            AddNoiseBurst(buf, ref rng, 0.075, 0.0, 0.035, 0.25, 900.0);
            AddGlassPing(buf, 587.3295, 0.13, 0.05, 0.32, 1.1, 0.2);
            AddGlassPing(buf, 293.6648, 0.16, 0.24, 0.46, 1.2, 0.9);
            AddNoiseBurst(buf, ref rng, 0.030, 0.08, 0.28, 0.9, 2200.0);
            FadeEdges(buf, 1, 0.003, 0.4);
            Normalize(buf, 0.42);
            return buf;
        }

        private static double[] BuildObserve()
        {
            var buf = new double[N(0.45)];
            var rng = 0x0B5E4F01u;
            AddGlassPing(buf, 1760.0, 0.16, 0.0, 0.065, 0.4);
            AddGlassPing(buf, 2637.02, 0.055, 0.0, 0.045, 0.3);
            AddNoiseBurst(buf, ref rng, 0.022, 0.0, 0.02, 0.1, 4500.0);
            FadeEdges(buf, 1, 0.002, 0.15);
            Normalize(buf, 0.22);
            return buf;
        }

        private static double[] BuildEvidenceRetain()
        {
            var buf = new double[N(1.2)];
            var rng = 0xE71DE001u;
            AddGlassPing(buf, 329.6276, 0.20, 0.0, 0.34, 1.05);
            AddGlassPing(buf, 493.8833, 0.12, 0.025, 0.28, 0.95);
            AddTone(buf, 82.4069, 0.15, 0.0, 0.55, 0.012, 0.2, 0.25, 0.4, 0, 0);
            AddNoiseBurst(buf, ref rng, 0.035, 0.0, 0.02, 0.12, 1600.0);
            FadeEdges(buf, 1, 0.003, 0.35);
            Normalize(buf, 0.36);
            return buf;
        }

        private static double[] BuildEvidenceClear()
        {
            var buf = new double[N(0.6)];
            var rng = 0xE71DE002u;
            AddGlassPing(buf, 659.2551, 0.11, 0.0, 0.09, 0.5);
            AddGlassPing(buf, 493.8833, 0.08, 0.07, 0.10, 0.45);
            AddNoiseBurst(buf, ref rng, 0.03, 0.0, 0.08, 0.4, 2400.0);
            FadeEdges(buf, 1, 0.003, 0.18);
            Normalize(buf, 0.26);
            return buf;
        }

        private static double[] BuildDiscovery()
        {
            var buf = new double[N(1.7)];
            AddGlassPing(buf, 587.3295, 0.15, 0.0, 0.46, 1.55, 0.2);
            AddGlassPing(buf, 698.4565, 0.14, 0.16, 0.55, 1.5, 0.9);
            AddGlassPing(buf, 880.0, 0.085, 0.32, 0.52, 1.3, 1.5);
            FadeEdges(buf, 1, 0.003, 0.5);
            Normalize(buf, 0.36);
            return buf;
        }

        private static double[] BuildHint()
        {
            var buf = new double[N(0.65)];
            AddGlassPing(buf, 880.0, 0.14, 0.0, 0.10, 0.6);
            AddGlassPing(buf, 1318.5102, 0.06, 0.02, 0.07, 0.45);
            FadeEdges(buf, 1, 0.003, 0.2);
            Normalize(buf, 0.24);
            return buf;
        }

        private static double[] BuildStageSwell()
        {
            var buf = new double[N(2.1)];
            var rng = 0x57A6E001u;
            AddSwell(buf, 146.8333, 0.11, 0.0, 2.0, 0.55, 0.75, 0.55, 0.85, 0.0, 0.6, 0.08);
            AddSwell(buf, 220.0, 0.085, 0.0, 2.0, 0.60, 0.75, 0.55, 0.85, 0.8, 0.55, 0.08);
            AddSwell(buf, 293.6648, 0.040, 0.0, 1.9, 0.70, 0.7, 0.5, 0.85, 1.5, 0.5, 0.06);
            AddNoiseBurst(buf, ref rng, 0.02, 0.0, 0.7, 1.8, 1800.0);
            FadeEdges(buf, 1, 0.02, 0.6);
            Normalize(buf, 0.27);
            return buf;
        }

        private static double[] BuildContinueBreath()
        {
            var buf = new double[N(1.5)];
            var rng = 0x0C016001u;
            for (var i = 0; i < buf.Length; i++)
            {
                var t = i / (double)SampleRate;
                var f = 293.6648 + (440.0 - 293.6648) * SmoothStep(t / 1.1);
                var env = SmoothStep(t / 0.30) * Math.Exp(-t / 0.55);
                var rem = 1.5 - t;
                if (rem < 0.45) env *= SmoothStep(rem / 0.45);
                buf[i] = env * (Math.Sin(2.0 * Math.PI * f * t) + 0.25 * Math.Sin(2.0 * Math.PI * f * 2.0 * t + 0.4));
            }
            AddNoiseBurst(buf, ref rng, 0.035, 0.0, 0.3, 1.2, 2400.0);
            FadeEdges(buf, 1, 0.01, 0.35);
            Normalize(buf, 0.27);
            return buf;
        }

        private static double[] BuildDeny()
        {
            var buf = new double[N(0.45)];
            var rng = 0xDEF1ED01u;
            AddTone(buf, 130.8128, 0.24, 0.0, 0.35, 0.006, 0.065, 0.15, 0.0, 0, 0);
            AddTone(buf, 110.0, 0.16, 0.0, 0.35, 0.006, 0.055, 0.15, 0.7, 0, 0);
            AddNoiseBurst(buf, ref rng, 0.035, 0.0, 0.012, 0.08, 900.0);
            FadeEdges(buf, 1, 0.002, 0.15);
            Normalize(buf, 0.32);
            return buf;
        }

        private static double[] BuildWarn()
        {
            var buf = new double[N(1.05)];
            AddTone(buf, 196.0, 0.17, 0.0, 0.4, 0.006, 0.14, 0.2, 0.0, 0, 0);
            AddTone(buf, 392.0, 0.05, 0.0, 0.35, 0.006, 0.09, 0.15, 0.5, 0, 0);
            AddTone(buf, 185.0, 0.17, 0.22, 0.45, 0.006, 0.16, 0.25, 0.0, 0, 0);
            AddTone(buf, 370.0, 0.05, 0.22, 0.4, 0.006, 0.10, 0.2, 0.5, 0, 0);
            FadeEdges(buf, 1, 0.003, 0.25);
            Normalize(buf, 0.32);
            return buf;
        }

        private static double[] BuildRuleChime()
        {
            var buf = new double[N(1.3)];
            AddGlassPing(buf, 440.0, 0.14, 0.0, 0.30, 1.2, 0.2);
            AddGlassPing(buf, 659.2551, 0.12, 0.14, 0.36, 1.2, 0.9);
            FadeEdges(buf, 1, 0.003, 0.4);
            Normalize(buf, 0.32);
            return buf;
        }

        private static double[] BuildLeaveAir()
        {
            var buf = new double[N(1.25)];
            var rng = 0x1EAA0011u;
            for (var i = 0; i < buf.Length; i++)
            {
                var t = i / (double)SampleRate;
                var f = 440.0 - 110.0 * SmoothStep(t / 1.0);
                var env = SmoothStep(t / 0.12) * Math.Exp(-t / 0.45);
                var rem = 1.25 - t;
                if (rem < 0.35) env *= SmoothStep(rem / 0.35);
                buf[i] = env * 0.7 * Math.Sin(2.0 * Math.PI * f * t + 0.2);
            }
            AddNoiseBurst(buf, ref rng, 0.045, 0.0, 0.28, 1.0, 1800.0);
            FadeEdges(buf, 1, 0.01, 0.3);
            Normalize(buf, 0.26);
            return buf;
        }
    }
}
