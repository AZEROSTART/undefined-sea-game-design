using System;
using System.Globalization;

namespace MixiangUnity
{
    public sealed class MixiangAudioStats
    {
        public int Frames;
        public int Channels;
        public int SampleRate;
        public double Seconds;
        public float Peak;
        public float Rms;
        public float Dc;
        public int Clipped;
        public int NonZeroFrames;
        public double RmsDb;
        public double PeakDb;
        public double CrestDb;
        public double CentroidHz;
        public double DominantHz;
        // 0: 20–80Hz, 1: 80–250Hz, 2: 250–1000Hz, 3: 1000–4000Hz, 4: 4000–12000Hz, 5: 12000–20000Hz
        public readonly double[] BandFraction = new double[6];
        public readonly double[] BandRms = new double[6];

        public static double Db(double linear) => 20.0 * Math.Log10(Math.Max(1e-9, linear));

        public string Summary()
        {
            var inv = CultureInfo.InvariantCulture;
            return string.Format(inv,
                "frames={0} sec={1:F3} peak={2:F5}({3:F2}dBFS) rms={4:F5}({5:F2}dBFS) crest={6:F2}dB dc={7:F5} clipped={8} centroid={9:F1}Hz dominant={10:F1}Hz bands=[{11:F3},{12:F3},{13:F3},{14:F3},{15:F3},{16:F3}]",
                Frames, Seconds, Peak, PeakDb, Rms, RmsDb, CrestDb, Dc, Clipped, CentroidHz, DominantHz,
                BandFraction[0], BandFraction[1], BandFraction[2], BandFraction[3], BandFraction[4], BandFraction[5]);
        }
    }

    /// <summary>只用于验收/报告的波形与频谱分析：不参与发声，也不依赖 numpy 等外部库。</summary>
    public static class MixiangAudioAnalysis
    {
        public static MixiangAudioStats Analyze(float[] interleaved, int channels, int sampleRate)
        {
            var stats = new MixiangAudioStats { Channels = Math.Max(1, channels), SampleRate = sampleRate };
            if (interleaved == null || interleaved.Length == 0) return stats;
            channels = stats.Channels;
            var frames = interleaved.Length / channels;
            stats.Frames = frames;
            stats.Seconds = frames / (double)Math.Max(1, sampleRate);
            double sumSq = 0.0, sum = 0.0, peak = 0.0;
            var clipped = 0;
            var nonZero = 0;
            var mono = new double[frames];
            for (var f = 0; f < frames; f++)
            {
                double acc = 0.0;
                var frameNonZero = false;
                for (var c = 0; c < channels; c++)
                {
                    var v = (double)interleaved[f * channels + c];
                    if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
                    var a = Math.Abs(v);
                    if (a > peak) peak = a;
                    if (a >= 0.999) clipped += 1;
                    if (a > 1e-7) frameNonZero = true;
                    sumSq += v * v;
                    sum += v;
                    acc += v;
                }
                mono[f] = acc / channels;
                if (frameNonZero) nonZero += 1;
            }
            var total = frames * channels;
            stats.Peak = (float)peak;
            stats.Rms = (float)Math.Sqrt(sumSq / Math.Max(1, total));
            stats.Dc = (float)(sum / Math.Max(1, total));
            stats.Clipped = clipped;
            stats.NonZeroFrames = nonZero;
            stats.PeakDb = MixiangAudioStats.Db(stats.Peak);
            stats.RmsDb = MixiangAudioStats.Db(stats.Rms);
            stats.CrestDb = stats.PeakDb - stats.RmsDb;

            // 平均功率谱（Hann 窗，8192 点，50% 重叠）。
            var winSize = 8192;
            if (frames < winSize)
            {
                winSize = 1;
                while (winSize * 2 <= frames && winSize < 8192) winSize *= 2;
                if (winSize < 256) return stats;
            }
            var hop = winSize / 2;
            var re = new double[winSize];
            var im = new double[winSize];
            var power = new double[winSize / 2 + 1];
            var window = new double[winSize];
            for (var i = 0; i < winSize; i++) window[i] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (winSize - 1));
            var frameCount = Math.Max(1, 1 + (frames - winSize) / hop);
            for (var fi = 0; fi < frameCount; fi++)
            {
                var start = fi * hop;
                for (var i = 0; i < winSize; i++)
                {
                    var idx = start + i;
                    re[i] = idx < frames ? mono[idx] * window[i] : 0.0;
                    im[i] = 0.0;
                }
                Fft(re, im);
                for (var k = 0; k <= winSize / 2; k++) power[k] += re[k] * re[k] + im[k] * im[k];
            }
            double totalPower = 0.0, weighted = 0.0, maxPower = 0.0, dominant = 0.0;
            var binHz = sampleRate / (double)winSize;
            for (var k = 1; k <= winSize / 2; k++)
            {
                var hz = k * binHz;
                var p = power[k];
                if (hz < 20.0 || hz > 20000.0) continue;
                totalPower += p;
                weighted += p * hz;
                var band = BandOf(hz);
                stats.BandFraction[band] += p;
                if (p > maxPower)
                {
                    maxPower = p;
                    dominant = hz;
                }
            }
            stats.DominantHz = dominant;
            if (totalPower > 1e-18)
            {
                stats.CentroidHz = weighted / totalPower;
                for (var b = 0; b < 6; b++)
                {
                    stats.BandFraction[b] /= totalPower;
                    stats.BandRms[b] = stats.Rms * Math.Sqrt(Math.Max(0.0, stats.BandFraction[b]));
                }
            }
            return stats;
        }

        private static int BandOf(double hz)
        {
            if (hz < 80.0) return 0;
            if (hz < 250.0) return 1;
            if (hz < 1000.0) return 2;
            if (hz < 4000.0) return 3;
            if (hz < 12000.0) return 4;
            return 5;
        }

        public static double BandRmsRange(MixiangAudioStats s, int fromBand, int toBand)
        {
            double sum = 0.0;
            for (var b = fromBand; b <= toBand; b++)
            {
                var v = s.BandRms[b];
                sum += v * v;
            }
            return Math.Sqrt(sum);
        }

        /// <summary>从采样起点开始，首次超过阈值的时间（秒）；用于估计触发到实际出声的延迟。</summary>
        public static double FirstAboveSeconds(float[] interleaved, int channels, int sampleRate, double threshold)
        {
            if (interleaved == null) return -1.0;
            channels = Math.Max(1, channels);
            var frames = interleaved.Length / channels;
            for (var f = 0; f < frames; f++)
            {
                for (var c = 0; c < channels; c++)
                {
                    if (Math.Abs(interleaved[f * channels + c]) >= threshold) return f / (double)Math.Max(1, sampleRate);
                }
            }
            return -1.0;
        }

        private static void Fft(double[] re, double[] im)
        {
            var n = re.Length;
            var j = 0;
            for (var i = 1; i < n; i++)
            {
                var bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    var tr = re[i]; re[i] = re[j]; re[j] = tr;
                    var ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (var len = 2; len <= n; len <<= 1)
            {
                var ang = -2.0 * Math.PI / len;
                var wRe = Math.Cos(ang);
                var wIm = Math.Sin(ang);
                for (var i = 0; i < n; i += len)
                {
                    double curRe = 1.0, curIm = 0.0;
                    var half = len >> 1;
                    for (var k = 0; k < half; k++)
                    {
                        var uRe = re[i + k];
                        var uIm = im[i + k];
                        var vRe = re[i + k + half] * curRe - im[i + k + half] * curIm;
                        var vIm = re[i + k + half] * curIm + im[i + k + half] * curRe;
                        re[i + k] = uRe + vRe;
                        im[i + k] = uIm + vIm;
                        re[i + k + half] = uRe - vRe;
                        im[i + k + half] = uIm - vIm;
                        var nextRe = curRe * wRe - curIm * wIm;
                        curIm = curRe * wIm + curIm * wRe;
                        curRe = nextRe;
                    }
                }
            }
        }
    }
}
