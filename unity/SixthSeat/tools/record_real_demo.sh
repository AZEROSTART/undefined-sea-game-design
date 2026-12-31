#!/bin/sh
# 《谜向》第六席 · 真实系统级输入实机试玩 + 带声音录屏（feat/sixth-seat-demo）
#   1) 复用/重建本工作树 Builds/SixthSeat.app
#   2) Swift CGEvent 真实鼠标/键盘走完整主线（含 M 静音、[ / ] 音量、预演静默、撤销、危险/安全结局）
#   3) 同时录窗口视频（screencapture -v -l windowId）与 Player 最终混合输出 WAV（MixiangAudioTap 流式抽头，-mixiang-audio-record）
#   4) 用 ffmpeg 把真实画面与同一局真实声音合成 docs/audio/mixiang-demo-real-input.mp4，并写脱敏 ffmpeg 分析
# 可用环境变量：UNITY、MIXIANG_BUILD_PATH、MIXIANG_SKIP_BUILD=1
# 所有中间视频/音频/日志隔离在本工作树 Logs/real-demo/，不共享 /tmp 默认路径。
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
EXE="$BUILD_APP/Contents/MacOS/Mixiang Sixth Seat"
WORK_DIR="$PROJECT_DIR/Logs/real-demo"
OUT_DIR="$PROJECT_DIR/docs/audio"
REPORTS="$PROJECT_DIR/docs/reports"
RAW_VIDEO="$WORK_DIR/real-input-raw.mov"
AUDIO_WAV="$WORK_DIR/real-input-audio.wav"
AUDIO_GO="$WORK_DIR/audio.go"
PROBE="$WORK_DIR/probe.json"
EVIDENCE="$REPORTS/real-input-story-evidence.json"
LOG="$REPORTS/real-input-story.log"
OUT_MP4="$OUT_DIR/mixiang-demo-real-input.mp4"
OUT_POSTER="$OUT_DIR/mixiang-demo-real-input-poster.png"
ANALYSIS="$REPORTS/demo-recording-ffmpeg-analysis.txt"
SUMMARY="$REPORTS/demo-recording-summary.txt"
mkdir -p "$WORK_DIR/tmp" "$OUT_DIR" "$REPORTS" "$(dirname -- "$BUILD_APP")"
rm -f "$RAW_VIDEO" "$AUDIO_WAV" "$AUDIO_GO" "$PROBE" "$OUT_MP4" "$OUT_POSTER"

if [ "${MIXIANG_SKIP_BUILD:-0}" = "1" ] && [ -x "$EXE" ]; then
  echo "复用已构建 Player：<worktree>/unity/SixthSeat/Builds/SixthSeat.app"
else
  echo "== 1/4 重建本机 Player =="
  UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity} \
    MIXIANG_BUILD_PATH="$BUILD_APP" MIXIANG_LOG="$WORK_DIR/build.log" sh "$SCRIPT_DIR/build_player.sh" > "$WORK_DIR/build.stdout"
  grep -E "MIXIANG_BUILD_RESULT" "$WORK_DIR/build.log" | tail -1
  grep -q "result=Succeeded" "$WORK_DIR/build.log"
  grep -q "totalErrors=0" "$WORK_DIR/build.log"
fi
[ -x "$EXE" ] || { echo "未找到播放器：$EXE" >&2; exit 2; }

echo "== 2/4 真实系统级输入主线 + 窗口录屏 + 最终混合输出 WAV 采集 =="
TMPDIR="$WORK_DIR/tmp" \
MIXIANG_BUILD_PATH="$BUILD_APP" \
MIXIANG_REAL_SHOTS="$PROJECT_DIR/docs/screenshots" \
MIXIANG_REAL_EVIDENCE="$EVIDENCE" \
MIXIANG_REAL_LOG="$LOG" \
MIXIANG_REAL_VIDEO="$RAW_VIDEO" \
MIXIANG_REAL_AUDIO_WAV="$AUDIO_WAV" \
MIXIANG_REAL_AUDIO_GO="$AUDIO_GO" \
  sh "$SCRIPT_DIR/real_input_story.sh" > "$WORK_DIR/real-input-wrapper.out" 2>&1 || {
    cat "$WORK_DIR/real-input-wrapper.out" >&2
    echo "真实输入/录屏失败，详见 $LOG" >&2
    exit 3
  }
grep -E "^(PASS|FAIL|REAL_INPUT_STORY_RESULT|window |audio stream|video recorder|audio recording)" "$LOG" || true
grep -q '"failed" : 0' "$EVIDENCE"
[ -s "$RAW_VIDEO" ] || { echo "缺少窗口录屏：$RAW_VIDEO" >&2; exit 4; }
[ -s "$AUDIO_WAV" ] || { echo "缺少实机声音 WAV：$AUDIO_WAV" >&2; exit 5; }

echo "== 3/4 ffmpeg 合成带声音实机录屏 =="
ffmpeg -y -hide_banner -loglevel error -i "$RAW_VIDEO" -i "$AUDIO_WAV" \
  -filter_complex "[0:v]scale=trunc(iw/2)*2:trunc(ih/2)*2,format=yuv420p[v];[1:a]aresample=async=1,apad[a]" \
  -map "[v]" -map "[a]" -c:v libx264 -preset medium -crf 24 -c:a aac -b:a 160k -shortest -movflags +faststart "$OUT_MP4"
ffmpeg -y -hide_banner -loglevel error -ss 5 -i "$OUT_MP4" -frames:v 1 -vf "scale=750:-2" "$OUT_POSTER"

echo "== 4/4 ffmpeg 复测录屏/声音并写出脱敏分析 =="
{
  echo "=== MIXIANG_DEMO_RECORDING_ANALYSIS_BEGIN ==="
  echo "source.video=window capture (screencapture -v -l windowId) of the rebuilt macOS Player, 1500x900 logical"
  echo "source.audio=Player post-mix output tap (AudioListener.OnAudioFilterRead passthrough, 48kHz stereo, default volume 0.8)"
  echo "mux=ffmpeg libx264 yuv420p CRF24 + AAC 160k, audio stream started by marker file when window recording began"
  echo "--- probe: docs/audio/mixiang-demo-real-input.mp4"
  ffprobe -v error -show_entries format=duration,size,bit_rate:stream=index,codec_type,codec_name,width,height,r_frame_rate,sample_rate,channels -of default=nw=1 "$OUT_MP4"
  echo "--- audio ebur128 + true peak (mp4 AAC track)"
  ffmpeg -hide_banner -nostats -i "$OUT_MP4" -map 0:a:0 -af "ebur128=peak=true" -f null - 2>&1 | awk '/Integrated loudness/{flag=1} flag{print} /Loudness range/{if(flag) lra=1} /True peak/{tp=1} /Peak:/{if(tp){print; tp=0}}' | grep -E "Integrated loudness|I:|Loudness range|LRA:|True peak|Peak:|Threshold:" | head -20
  echo "--- audio astats (mp4 AAC track)"
  ffmpeg -hide_banner -nostats -i "$OUT_MP4" -map 0:a:0 -af "astats=metadata=1:reset=0" -f null - 2>&1 | grep -E "Peak level dB|RMS level dB|DC offset|Flat factor|Peak count" | head -16
  echo "--- audio silencedetect -55dB (mp4 AAC track; mute test yields short near-silent gap)"
  ffmpeg -hide_banner -nostats -i "$OUT_MP4" -map 0:a:0 -af "silencedetect=noise=-55dB:d=0.15" -f null - 2>&1 | grep -E "silence_start|silence_end|silence_duration" | head -20 || true
  echo "--- real-input evidence summary (docs/reports/real-input-story-evidence.json)"
  echo "recording.video=true recording.audioWav=true"
  echo "=== MIXIANG_DEMO_RECORDING_ANALYSIS_END ==="
} > "$ANALYSIS"

DURATION=$(ffprobe -v error -show_entries format=duration -of default=nw=1:nk=1 "$OUT_MP4" | head -1)
SIZE=$(wc -c < "$OUT_MP4" | tr -d ' ')
PASSED=$(grep -c '^PASS  ' "$LOG" || true)
FAILED=$(grep -c '^FAIL  ' "$LOG" || true)
{
  echo "=== MIXIANG_DEMO_RECORDING_SUMMARY_BEGIN ==="
  echo "recording=docs/audio/mixiang-demo-real-input.mp4"
  echo "poster=docs/audio/mixiang-demo-real-input-poster.png"
  echo "screens=docs/screenshots/real-story-*.png (13 screenshots incl. opening/danger/escape cinematic frames)"
  echo "evidence=docs/reports/real-input-story-evidence.json"
  echo "log=docs/reports/real-input-story.log"
  echo "analysis=docs/reports/demo-recording-ffmpeg-analysis.txt"
  echo "video.durationSeconds=$DURATION"
  echo "video.bytes=$SIZE"
  echo "realInput.passed=$PASSED"
  echo "realInput.failed=$FAILED"
  echo "raw.video=Logs/real-demo/real-input-raw.mov (not committed)"
  echo "raw.audio=Logs/real-demo/real-input-audio.wav (not committed)"
  echo "=== MIXIANG_DEMO_RECORDING_SUMMARY_END ==="
} > "$SUMMARY"

echo "带声音实机录屏：docs/audio/mixiang-demo-real-input.mp4（${DURATION}s，${SIZE} bytes）"
echo "真实输入结果：passed=${PASSED} failed=${FAILED}"
echo "分析：docs/reports/demo-recording-ffmpeg-analysis.txt；摘要：docs/reports/demo-recording-summary.txt"
