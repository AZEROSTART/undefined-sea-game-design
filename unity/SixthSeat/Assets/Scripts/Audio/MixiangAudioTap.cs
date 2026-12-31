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

        // 试玩录屏/连续试听用可选流式写出（-mixiang-audio-record）：与验收的 24s 环形拷贝互不影响，
        // 正常游玩不传该参数时 _stream 为 null，回调里只多一次 null 判断。
        private FileStream _stream;
        private string _streamPath;
        private long _streamDataBytes;
        private byte[] _streamBytes;
        private int _streamChannels = 2;
        private int _streamSampleRate = 48000;
        private float _streamLastHeaderWrite = -10f;
        private string _pendingStreamPath;
        private string _pendingStreamGoPath;
        private int _streamErrorCount;

        public int SampleRate => _sampleRate;
        public int Channels => _channels;
        public bool IsCapturing { get { lock (_sync) return _capturing; } }
        public bool LastCaptureTruncated { get { lock (_sync) return _truncated; } }
        public int CallbackCount { get { lock (_sync) return _callbackCount; } }
        public long TotalFramesSeen { get { lock (_sync) return _totalFramesSeen; } }
        public int CapturedFrames { get { lock (_sync) return _writePos / Math.Max(1, _channels); } }
        public bool StreamActive { get { lock (_sync) return _stream != null; } }
        public long StreamFrames { get { lock (_sync) return _streamDataBytes / (2L * Math.Max(1, _streamChannels)); } }
        public int StreamErrorCount { get { lock (_sync) return _streamErrorCount; } }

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

        private static byte[] BuildWavHeader(int channels, int sampleRate, long dataBytes)
        {
            var header = new byte[44];
            var safeData = Math.Max(0L, Math.Min(dataBytes, uint.MaxValue - 36L));
            var safeChannels = Math.Max(1, channels);
            var byteRate = sampleRate * safeChannels * 2;
            Buffer.BlockCopy(Encoding.ASCII.GetBytes("RIFF"), 0, header, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((uint)(36 + safeData)), 0, header, 4, 4);
            Buffer.BlockCopy(Encoding.ASCII.GetBytes("WAVE"), 0, header, 8, 4);
            Buffer.BlockCopy(Encoding.ASCII.GetBytes("fmt "), 0, header, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(16), 0, header, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((short)1), 0, header, 20, 2);
            Buffer.BlockCopy(BitConverter.GetBytes((short)safeChannels), 0, header, 22, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(sampleRate), 0, header, 24, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(byteRate), 0, header, 28, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((short)(safeChannels * 2)), 0, header, 32, 2);
            Buffer.BlockCopy(BitConverter.GetBytes((short)16), 0, header, 34, 2);
            Buffer.BlockCopy(Encoding.ASCII.GetBytes("data"), 0, header, 36, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((uint)safeData), 0, header, 40, 4);
            return header;
        }

        private void PatchStreamHeaderUnderLock()
        {
            if (_stream == null) return;
            try
            {
                _stream.Seek(0, SeekOrigin.Begin);
                var header = BuildWavHeader(_streamChannels, _streamSampleRate, _streamDataBytes);
                _stream.Write(header, 0, header.Length);
                _stream.Seek(0, SeekOrigin.End);
                _stream.Flush();
                _streamLastHeaderWrite = Time.realtimeSinceStartup;
            }
            catch (Exception)
            {
                _streamErrorCount += 1;
            }
        }

        /// <summary>开始把最终混合输出连续写成 16-bit WAV（主线程调用）。写出期间每 0.25s 在 Update 里回填一次头部，进程被结束时文件仍可播放。</summary>
        public void StartStream(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (_sync)
            {
                if (_stream != null) return;
                try
                {
                    var full = Path.GetFullPath(path);
                    var dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    _sampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : MixiangAudioSynth.SampleRate;
                    _streamChannels = Math.Max(1, _channels);
                    _streamSampleRate = _sampleRate;
                    _streamDataBytes = 0;
                    _streamPath = full;
                    _stream = new FileStream(full, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 65536);
                    var header = BuildWavHeader(_streamChannels, _streamSampleRate, 0);
                    _stream.Write(header, 0, header.Length);
                    _stream.Flush();
                    _streamLastHeaderWrite = Time.realtimeSinceStartup;
                }
                catch (Exception)
                {
                    _streamErrorCount += 1;
                    _stream = null;
                }
            }
        }

        /// <summary>可选：等外部录屏脚本写下开始信号文件后再启动流式写出，让视频与音频在同一起点对齐。</summary>
        public void RequestStreamOnSignal(string path, string signalPath)
        {
            lock (_sync)
            {
                _pendingStreamPath = path;
                _pendingStreamGoPath = signalPath;
            }
        }

        public void StopStream()
        {
            lock (_sync)
            {
                if (_stream == null) return;
                PatchStreamHeaderUnderLock();
                try { _stream.Dispose(); }
                catch (Exception) { _streamErrorCount += 1; }
                _stream = null;
            }
        }

        private void Update()
        {
            string path = null;
            lock (_sync)
            {
                if (!string.IsNullOrEmpty(_pendingStreamPath) && !string.IsNullOrEmpty(_pendingStreamGoPath) && File.Exists(_pendingStreamGoPath))
                {
                    path = _pendingStreamPath;
                    _pendingStreamPath = null;
                    _pendingStreamGoPath = null;
                }
            }
            if (path != null) StartStream(path);
            if (_stream != null && Time.realtimeSinceStartup - _streamLastHeaderWrite >= 0.25f)
            {
                lock (_sync) { PatchStreamHeaderUnderLock(); }
            }
        }

        private void OnApplicationQuit()
        {
            StopStream();
        }

        private void OnDestroy()
        {
            StopStream();
        }

        // Unity 音频线程回调：只读拷贝，不改 data。
        private void OnAudioFilterRead(float[] data, int channels)
        {
            lock (_sync)
            {
                _callbackCount += 1;
                _totalFramesSeen += channels > 0 ? data.Length / channels : 0;
                if (_stream != null && channels == _streamChannels)
                {
                    try
                    {
                        var samples = data.Length;
                        if (_streamBytes == null || _streamBytes.Length < samples * 2) _streamBytes = new byte[samples * 2];
                        for (var i = 0; i < samples; i++)
                        {
                            var v = data[i];
                            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
                            if (v > 1f) v = 1f;
                            if (v < -1f) v = -1f;
                            var s = (short)Math.Round(v * 32767.0);
                            _streamBytes[i * 2] = (byte)(s & 0xFF);
                            _streamBytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
                        }
                        _stream.Write(_streamBytes, 0, samples * 2);
                        _streamDataBytes += samples * 2;
                    }
                    catch (Exception)
                    {
                        _streamErrorCount += 1;
                        try { _stream.Dispose(); } catch (Exception) { }
                        _stream = null;
                    }
                }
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
