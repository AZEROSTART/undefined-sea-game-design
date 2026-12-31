using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 挂在 AudioListener 同一物体上的“只观察”输出抽头：OnAudioFilterRead 收到的是本播放器
    /// 经过全部 AudioSource 混合后、送往音频设备的最终 PCM（立体声交织 float）。它不修改 data，
    /// 正常游玩时 Capturing=false，回调里只有一次布尔判断；只有验收/试听采集时才开启拷贝。
    /// </summary>
    public sealed class MixiangAudioTap : MonoBehaviour
    {
        private const int MaxCaptureSeconds = 24;
        private readonly object _sync = new object();
        private float[] _buffer;
        private int _writePos;
        private int _channels = 2;
        private int _sampleRate = 48000;
        private bool _capturing;
        private bool _truncated;
        private int _callbackCount;
        private long _totalFramesSeen;

        public int SampleRate => _sampleRate;
        public int Channels => _channels;
        public bool IsCapturing { get { lock (_sync) return _capturing; } }
        public bool LastCaptureTruncated { get { lock (_sync) return _truncated; } }
        public int CallbackCount { get { lock (_sync) return _callbackCount; } }
        public long TotalFramesSeen { get { lock (_sync) return _totalFramesSeen; } }
        public int CapturedFrames { get { lock (_sync) return _writePos / Math.Max(1, _channels); } }

        private void Awake()
        {
            _sampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : MixiangAudioSynth.SampleRate;
            _channels = 2;
            _buffer = new float[MaxCaptureSeconds * _sampleRate * _channels];
        }

        private void EnsureBuffer(int channels)
        {
            if (_buffer != null && _channels == channels) return;
            _channels = Math.Max(1, channels);
            _buffer = new float[MaxCaptureSeconds * _sampleRate * _channels];
        }

        public void StartCapture()
        {
            lock (_sync)
            {
                _sampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : _sampleRate;
                var needed = MaxCaptureSeconds * _sampleRate * Math.Max(1, _channels);
                if (_buffer == null || _buffer.Length < needed) _buffer = new float[needed];
                _writePos = 0;
                _truncated = false;
                _capturing = true;
            }
        }

        /// <summary>返回自 StartCapture 以来的交织 float 采样副本（主线程调用）。</summary>
        public float[] StopCapture(out int channels, out int sampleRate, out bool truncated)
        {
            lock (_sync)
            {
                _capturing = false;
                channels = _channels;
                sampleRate = _sampleRate;
                truncated = _truncated;
                var copy = new float[_writePos];
                if (_writePos > 0) Array.Copy(_buffer, 0, copy, 0, _writePos);
                return copy;
            }
        }

        public int MarkFrames()
        {
            lock (_sync) return _writePos / Math.Max(1, _channels);
        }

        public void ResetCounters()
        {
            lock (_sync)
            {
                _callbackCount = 0;
                _totalFramesSeen = 0;
            }
        }

        // Unity 音频线程回调：只读拷贝，不改 data。
        private void OnAudioFilterRead(float[] data, int channels)
        {
            lock (_sync)
            {
                _callbackCount += 1;
                _totalFramesSeen += channels > 0 ? data.Length / channels : 0;
                if (!_capturing) return;
                if (_buffer == null || _channels != channels)
                {
                    if (_writePos == 0)
                    {
                        _channels = Math.Max(1, channels);
                        _buffer = new float[MaxCaptureSeconds * _sampleRate * Math.Max(1, _channels)];
                    }
                    else
                    {
                        _truncated = true;
                        return;
                    }
                }
                var remaining = _buffer.Length - _writePos;
                if (data.Length > remaining)
                {
                    _truncated = true;
                    if (remaining > 0)
                    {
                        Array.Copy(data, 0, _buffer, _writePos, remaining);
                        _writePos += remaining;
                    }
                    return;
                }
                Array.Copy(data, 0, _buffer, _writePos, data.Length);
                _writePos += data.Length;
            }
        }

        /// <summary>标准 16-bit PCM WAV 写出（试听/分析用）。输入为交织 float，范围 [-1,1]。</summary>
        public static void WriteWav16(string path, float[] interleaved, int channels, int sampleRate)
        {
            channels = Math.Max(1, channels);
            var frames = interleaved.Length / channels;
            var dataBytes = frames * channels * 2;
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var bw = new BinaryWriter(fs, Encoding.ASCII))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)channels);
                bw.Write(sampleRate);
                bw.Write(sampleRate * channels * 2);
                bw.Write((short)(channels * 2));
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                for (var i = 0; i < frames * channels; i++)
                {
                    var v = interleaved[i];
                    if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
                    if (v > 1f) v = 1f;
                    if (v < -1f) v = -1f;
                    var s = (short)Math.Round(v * 32767.0);
                    bw.Write(s);
                }
            }
        }
    }
}
