#!/bin/sh
# 《谜向》第六席 · 独立程序合成音频模块一键验收（feat/story-audio）
#   1) 编辑器进程内自检（既有 62 项，确认加入音频模块后规则/剧情/表现回归不变）
#   2) 重建本机 macOS Player（默认本工作树 Builds/SixthSeat.app，可用 MIXIANG_BUILD_PATH 指定）
#   3) 在真实 Player 中运行 -mixiang-audio-acceptance：用 AudioListener 上的只观察抽头采集播放器最终混合输出波形，
#      逐段写 WAV 并断言环境声/静音/音量/防重复叠音/预演无污染/玻璃钟/举杯/碰杯/悬空/回溯/重开/危险与安全结局
#   4) 用 ffmpeg 独立复测真实输出 WAV 的响度/真峰值/时长，并生成可试听的短试听（docs/audio/）
# 所有进程、日志与中间输出都在本工作树内按路径隔离（Logs/audio-verify/），不共享 /tmp 默认日志，只结束自己启动的 Player PID。
# 可用环境变量：UNITY、MIXIANG_BUILD_PATH、MIXIANG_SKIP_BUILD=1、MIXIANG_AUDIO_TIMEOUT（默认 240 秒）
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
UNITY_BIN=${UNITY:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity}
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
EXE="$BUILD_APP/Contents/MacOS/Mixiang Sixth Seat"
TMP_DIR="$PROJECT_DIR/Logs/audio-verify"
AUDIO_OUT="$TMP_DIR/out"
REPORTS="$PROJECT_DIR/docs/reports"
AUDIO_DOCS="$PROJECT_DIR/docs/audio"
PLAYER_REPORT="$REPORTS/player-audio-acceptance.txt"
FFMPEG_REPORT="$REPORTS/audio-ffmpeg-analysis.txt"
TIMEOUT_SECONDS=${MIXIANG_AUDIO_TIMEOUT:-240}
mkdir -p "$TMP_DIR" "$REPORTS" "$AUDIO_DOCS" "$(dirname -- "$BUILD_APP")"
rm -rf "$AUDIO_OUT"
mkdir -p "$AUDIO_OUT"

cd "$PROJECT_DIR"

echo "== 1/4 编辑器进程内自检（既有 62 项，音频模块不改变规则/剧情/表现） =="
SELFTEST_REPORT="$TMP_DIR/audio-editor-selftest.txt"
if [ "${MIXIANG_SKIP_SELFTEST:-0}" = "1" ]; then
  echo "跳过编辑器自检（MIXIANG_SKIP_SELFTEST=1）"
else
  MIXIANG_REPORT="$SELFTEST_REPORT" "$UNITY_BIN" -batchmode -projectPath "$PROJECT_DIR" \
    -executeMethod MixiangUnity.EditorTools.MixiangEditors.RunSelfTest -logFile "$TMP_DIR/selftest.log"
  grep "MIXIANG_UNITY_EDITOR_SELFTEST_RESULT" "$SELFTEST_REPORT"
  grep -q "MIXIANG_UNITY_EDITOR_SELFTEST_RESULT PASS" "$SELFTEST_REPORT"
fi

echo "== 2/4 重建本机 Player（本工作树隔离路径） =="
if [ "${MIXIANG_SKIP_BUILD:-0}" = "1" ] && [ -x "$EXE" ]; then
  echo "复用已构建 Player：<worktree>/unity/SixthSeat/Builds/SixthSeat.app"
else
  UNITY="$UNITY_BIN" MIXIANG_BUILD_PATH="$BUILD_APP" MIXIANG_LOG="$TMP_DIR/build.log" "$SCRIPT_DIR/build_player.sh" > "$TMP_DIR/build.stdout"
  grep -E "MIXIANG_BUILD_RESULT" "$TMP_DIR/build.log" | tail -1
  grep -q "result=Succeeded" "$TMP_DIR/build.log"
  grep -q "totalErrors=0" "$TMP_DIR/build.log"
fi
[ -x "$EXE" ] || { echo "未找到播放器：$EXE" >&2; exit 2; }

echo "== 3/4 真实 Player 输出波形验收（独立进程/日志；超时 ${TIMEOUT_SECONDS}s 只结束本脚本启动的 PID） =="
rm -f "$TMP_DIR/player-audio.txt" "$TMP_DIR/player.log" "$TMP_DIR/player.stdout"
"$EXE" -mixiang-audio-acceptance -mixiang-report "$TMP_DIR/player-audio.txt" -mixiang-audio-out "$AUDIO_OUT" \
  -screen-fullscreen 0 -screen-width 1280 -screen-height 800 -logFile "$TMP_DIR/player.log" \
  > "$TMP_DIR/player.stdout" 2>&1 &
PLAYER_PID=$!
elapsed=0
while kill -0 "$PLAYER_PID" 2>/dev/null; do
  if [ "$elapsed" -ge "$TIMEOUT_SECONDS" ]; then
    echo "音频验收超时，仅结束本脚本启动的 Player PID=$PLAYER_PID" >&2
    kill "$PLAYER_PID" 2>/dev/null || true
    sleep 1
    kill -9 "$PLAYER_PID" 2>/dev/null || true
    break
  fi
  sleep 1
  elapsed=$((elapsed + 1))
done
set +e
wait "$PLAYER_PID"
PLAYER_EXIT=$?
set -e
echo "Player exit=${PLAYER_EXIT} elapsed~${elapsed}s"
if [ ! -f "$TMP_DIR/player-audio.txt" ]; then
  echo "未生成音频验收报告；查看 Logs/audio-verify/player.log" >&2
  exit 3
fi
cp "$TMP_DIR/player-audio.txt" "$PLAYER_REPORT"
grep "MIXIANG_UNITY_AUDIO_ACCEPTANCE_RESULT" "$PLAYER_REPORT"
grep -q "MIXIANG_UNITY_AUDIO_ACCEPTANCE_RESULT PASS" "$PLAYER_REPORT"
[ "$PLAYER_EXIT" -eq 0 ] || { echo "Player 异常退出：$PLAYER_EXIT" >&2; exit 4; }

echo "== 4/4 ffmpeg 独立复测 Player 输出 WAV + 生成短试听与波形图 =="
for f in 01-ambient.wav 02-muted.wav 10-bell-5of6.wav 11-anomaly-loop.wav 14-danger-ending.wav 18-safe-ending.wav mixiang-audio-preview.wav; do
  [ -s "$AUDIO_OUT/$f" ] || { echo "缺少验收输出：$f" >&2; exit 5; }
done

# 4a) 复测并写出脱敏分析（在输出目录内用相对文件名运行，报告不含任何本机路径）
{
  echo "=== MIXIANG_AUDIO_FFMPEG_ANALYSIS_BEGIN ==="
  echo "capture=Unity Player AudioListener.OnAudioFilterRead post-mix passthrough (48kHz stereo pcm_s16le)"
  echo "tool=ffmpeg/ffprobe (independent decoder/loudness check on Player-written WAV)"
  for f in mixiang-audio-preview.wav 01-ambient.wav 10-bell-5of6.wav 11-anomaly-loop.wav 14-danger-ending.wav 18-safe-ending.wav 18b-jump-to-registration.wav 12-undo-to-s0.wav 20-restart.wav; do
    echo "--- probe: $f"
    (cd "$AUDIO_OUT" && ffprobe -v error -show_entries stream=codec_name,sample_rate,channels,duration -of default=nw=1 "$f")
  done
  echo "--- ebur128 + true peak: mixiang-audio-preview.wav"
  (cd "$AUDIO_OUT" && ffmpeg -hide_banner -nostats -i mixiang-audio-preview.wav -filter_complex "ebur128=peak=true" -f null - 2>&1) | awk '/Integrated loudness/{flag=1} flag{print} /Loudness range/{if(flag) lra=1} /True peak/{tp=1} /Peak:/{if(tp){print; tp=0}}' | grep -E "Integrated loudness|I:|Loudness range|LRA:|True peak|Peak:|Threshold:" | head -20
  echo "--- astats: mixiang-audio-preview.wav"
  (cd "$AUDIO_OUT" && ffmpeg -hide_banner -nostats -i mixiang-audio-preview.wav -af "astats=metadata=1:reset=0" -f null - 2>&1) | grep -E "Peak level dB|RMS level dB|DC offset|Flat factor|Peak count" | head -16
  echo "--- silencedetect (noise/silence floor -60dB): mixiang-audio-preview.wav"
  (cd "$AUDIO_OUT" && ffmpeg -hide_banner -nostats -i mixiang-audio-preview.wav -af "silencedetect=noise=-60dB:d=0.05" -f null - 2>&1) | grep -E "silence_start|silence_end|silence_duration" | head -12 || true
  echo "=== MIXIANG_AUDIO_FFMPEG_ANALYSIS_END ==="
} > "$FFMPEG_REPORT"

# 4b) 解析 Preview 的 LUFS 与真峰值并断言“可听但克制、无削波风险”
LUFS=$( (cd "$AUDIO_OUT" && ffmpeg -hide_banner -nostats -i mixiang-audio-preview.wav -filter_complex "ebur128=peak=true" -f null - 2>&1) | awk '/Integrated loudness/{flag=1} flag && /I:/{print $2; exit}' )
TPEAK=$( (cd "$AUDIO_OUT" && ffmpeg -hide_banner -nostats -i mixiang-audio-preview.wav -filter_complex "ebur128=peak=true" -f null - 2>&1) | awk '/True peak/{flag=1} flag && /Peak:/{print $2; exit}' )
echo "ffmpeg preview: integrated=${LUFS} LUFS truePeak=${TPEAK} dBFS"
awk -v l="$LUFS" -v p="$TPEAK" 'BEGIN{ if (l+0 <= -40 || l+0 >= -14) { print "FAIL preview LUFS out of audible-but-restrained range (-40..-14): " l; exit 1 } if (p+0 > -1.0) { print "FAIL preview true peak too hot: " p; exit 1 } print "PASS preview loudness/true-peak range" }'

# 4c) 生成短试听（AAC m4a，来自 Player 真实输出拼接）与波形图
cp "$AUDIO_OUT/mixiang-audio-preview.wav" "$AUDIO_DOCS/mixiang-audio-preview.wav.tmp"
ffmpeg -y -hide_banner -loglevel error -i "$AUDIO_DOCS/mixiang-audio-preview.wav.tmp" -c:a aac -b:a 160k -movflags +faststart "$AUDIO_DOCS/mixiang-audio-preview.m4a"
rm -f "$AUDIO_DOCS/mixiang-audio-preview.wav.tmp"
ffmpeg -y -hide_banner -loglevel error -i "$AUDIO_OUT/mixiang-audio-preview.wav" -filter_complex "showwavespic=s=1400x360:colors=0x8fd8d0|0xf2c879:split_channels=1" -frames:v 1 "$AUDIO_DOCS/mixiang-audio-preview-waveform.png"
cp "$AUDIO_OUT/mixiang-audio-preview.wav" "$AUDIO_DOCS/mixiang-audio-preview.wav"
ffprobe -v error -show_entries format=duration,size:stream=codec_name,sample_rate,channels -of default=nw=1 "$AUDIO_DOCS/mixiang-audio-preview.m4a" | sed 's/^/preview.m4a: /'
ls -l "$AUDIO_DOCS/mixiang-audio-preview.m4a" "$AUDIO_DOCS/mixiang-audio-preview.wav" "$AUDIO_DOCS/mixiang-audio-preview-waveform.png" | awk '{print $5, $9}'

# 4d) 追加脱敏结论到报告末尾（不含本机路径）
{
  echo ""
  echo "--- packaging: docs/audio"
  echo "preview.m4a=docs/audio/mixiang-audio-preview.m4a (AAC 160k, from mixiang-audio-preview.wav)"
  echo "preview.wav=docs/audio/mixiang-audio-preview.wav (Player post-mix capture concatenation, PCM s16le 48kHz stereo)"
  echo "waveform=docs/audio/mixiang-audio-preview-waveform.png (ffmpeg showwavespic 1400x360 split channels)"
  echo "preview.integratedLufs=${LUFS}"
  echo "preview.truePeakDbfs=${TPEAK}"
  echo "--- report-relative-paths: docs/reports/player-audio-acceptance.txt docs/reports/audio-ffmpeg-analysis.txt docs/audio/*"
} >> "$FFMPEG_REPORT"

echo "ALL AUDIO VERIFICATIONS PASSED"
echo "报告：docs/reports/player-audio-acceptance.txt ；docs/reports/audio-ffmpeg-analysis.txt"
echo "短试听：docs/audio/mixiang-audio-preview.m4a （同目录附 WAV 与波形图）"
