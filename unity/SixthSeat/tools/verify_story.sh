#!/bin/sh
# 《谜向》第六席 · 完整剧情/十条路线/三尺寸/真实系统输入 一键复现并更新 docs 证据
#   1) 编辑器进程内自检（62 项：核心 24774 项回放字段比对 + 加载/目录/控制器/动画/拾取）
#   2) 重建本机 macOS Player（Builds/SixthSeat.app，可用 MIXIANG_BUILD_PATH 指定）
#   3) 播放器剧情与十条路线验收（1500x900，scope=all：主线安全结局/危险 6/6/沙盒 6/6 区分、A–D·H1–H3·X1–X2·W 全部可达、
#      反例不误记、预演无副作用、撤销/回溯/分叉/重开/继续探索、确定性回放、音效事件接口；截图 story-*.png）
#   4) 三尺寸主线验收（1280x800、1024x768，scope=mainline；截图 story-1280x800-*.png / story-1024x768-*.png）
#   5) 真实系统级 CGEvent 输入主线试玩（Swift 驱动真实鼠标/键盘点击 + 系统截屏，1500x900；截图 real-story-*.png）
# 可用环境变量：UNITY、MIXIANG_BUILD_PATH、MIXIANG_SKIP_REAL_INPUT=1（跳过第 5 步，例如无辅助功能权限的环境）
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
UNITY_BIN=${UNITY:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity}
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
REPORTS="$PROJECT_DIR/docs/reports"
SHOTS="$PROJECT_DIR/docs/screenshots"
TMP_DIR=${TMPDIR:-/tmp}/mixiang-story-verify
EXE="$BUILD_APP/Contents/MacOS/Mixiang Sixth Seat"
mkdir -p "$REPORTS" "$SHOTS" "$TMP_DIR"

cd "$PROJECT_DIR"

echo "== 1/5 编辑器进程内自检 =="
MIXIANG_REPORT="$REPORTS/editor-selftest-report.txt" "$UNITY_BIN" -batchmode -projectPath "$PROJECT_DIR" \
  -executeMethod MixiangUnity.EditorTools.MixiangEditors.RunSelfTest -logFile "$TMP_DIR/selftest.log"
grep "MIXIANG_UNITY_EDITOR_SELFTEST_RESULT" "$REPORTS/editor-selftest-report.txt"

echo "== 2/5 重建本机播放器 =="
UNITY="$UNITY_BIN" MIXIANG_BUILD_PATH="$BUILD_APP" MIXIANG_LOG="$TMP_DIR/build.log" "$SCRIPT_DIR/build_player.sh"

echo "== 3/5 播放器完整剧情与十条路线验收（1500x900，scope=all） =="
rm -f "$SHOTS"/story-*.png
"$EXE" -mixiang-story-acceptance -mixiang-story-scope all \
  -mixiang-report "$REPORTS/player-story-acceptance-1500x900.txt" -mixiang-shots "$SHOTS" -mixiang-shot-prefix "story-" \
  -screen-fullscreen 0 -screen-width 1500 -screen-height 900 -logFile "$TMP_DIR/story-1500x900.log" >/dev/null
grep "MIXIANG_UNITY_STORY_ACCEPTANCE_RESULT" "$REPORTS/player-story-acceptance-1500x900.txt"

echo "== 4/5 三尺寸主线验收（1280x800、1024x768，scope=mainline） =="
for size in 1280x800 1024x768; do
  w=${size%x*}; h=${size#*x}
  rm -f "$SHOTS"/story-"$size"-*.png
  "$EXE" -mixiang-story-acceptance -mixiang-story-scope mainline \
    -mixiang-report "$REPORTS/player-story-acceptance-$size.txt" -mixiang-shots "$SHOTS" -mixiang-shot-prefix "story-$size-" \
    -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" -logFile "$TMP_DIR/story-$size.log" >/dev/null
  grep "MIXIANG_UNITY_STORY_ACCEPTANCE_RESULT" "$REPORTS/player-story-acceptance-$size.txt"
done

if [ "${MIXIANG_SKIP_REAL_INPUT:-0}" != "1" ] && command -v swiftc >/dev/null 2>&1; then
  echo "== 5/5 真实系统级 CGEvent 输入主线（1500x900） =="
  MIXIANG_BUILD_PATH="$BUILD_APP" MIXIANG_REAL_SHOTS="$SHOTS" \
    MIXIANG_REAL_EVIDENCE="$REPORTS/real-input-story-evidence.json" MIXIANG_REAL_LOG="$REPORTS/real-input-story.log" \
    sh "$SCRIPT_DIR/real_input_story.sh"
else
  echo "== 5/5 跳过真实系统级输入（MIXIANG_SKIP_REAL_INPUT=1 或无 swiftc）=="
fi

grep -q "RESULT PASS" "$REPORTS/editor-selftest-report.txt"
grep -q "RESULT PASS" "$REPORTS/player-story-acceptance-1500x900.txt"
grep -q "RESULT PASS" "$REPORTS/player-story-acceptance-1280x800.txt"
grep -q "RESULT PASS" "$REPORTS/player-story-acceptance-1024x768.txt"
if [ "${MIXIANG_SKIP_REAL_INPUT:-0}" != "1" ] && [ -f "$REPORTS/real-input-story-evidence.json" ]; then
  grep -q '"failed" : 0' "$REPORTS/real-input-story-evidence.json"
fi
echo "ALL STORY VERIFICATIONS PASSED"
