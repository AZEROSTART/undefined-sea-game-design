#!/bin/sh
# 《谜向》第六席 · 真实系统级输入主线试玩（Swift CGEvent .cghidEventTap + 系统截屏 + 只读状态探针）
# 用法：sh unity/SixthSeat/tools/real_input_story.sh
# 可选环境变量：MIXIANG_BUILD_PATH（默认 <工程>/Builds/SixthSeat.app）、MIXIANG_REAL_SHOTS（默认 docs/screenshots）、
#   MIXIANG_REAL_EVIDENCE（默认 docs/reports/real-input-story-evidence.json）、MIXIANG_REAL_LOG（默认 docs/reports/real-input-story.log）
# 说明：需要 macOS 图形会话与辅助功能权限（CGEvent 注入 + 前台窗口）；会启动并结束自己启动的播放器进程。
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
SHOTS=${MIXIANG_REAL_SHOTS:-$PROJECT_DIR/docs/screenshots}
EVIDENCE=${MIXIANG_REAL_EVIDENCE:-$PROJECT_DIR/docs/reports/real-input-story-evidence.json}
LOG=${MIXIANG_REAL_LOG:-$PROJECT_DIR/docs/reports/real-input-story.log}
TMP_DIR=${TMPDIR:-/tmp}/mixiang-real-input
mkdir -p "$TMP_DIR" "$SHOTS" "$(dirname -- "$EVIDENCE")"

if [ ! -x "$BUILD_APP/Contents/MacOS/Mixiang Sixth Seat" ]; then
  echo "未找到播放器，先重建：${BUILD_APP}"
  MIXIANG_BUILD_PATH="$BUILD_APP" sh "$SCRIPT_DIR/build_player.sh"
fi

swiftc -O -o "$TMP_DIR/mixiang-real-input" "$SCRIPT_DIR/real_input_story.swift" \
  -framework AppKit -framework CoreGraphics -framework ApplicationServices

set +e
"$TMP_DIR/mixiang-real-input" "$BUILD_APP" "$TMP_DIR/probe.json" "$SHOTS" "$EVIDENCE" > "$LOG" 2>&1
CODE=$?
set -e
grep -E "^(PASS|FAIL|REAL_INPUT_STORY_RESULT|window )" "$LOG" || true
if [ "$CODE" -ne 0 ]; then
  echo "真实系统级输入验收未通过，详见 ${LOG}" >&2
  exit "$CODE"
fi
echo "真实系统级输入主线验收通过；证据：${EVIDENCE}，截图：${SHOTS}/real-story-*.png"
