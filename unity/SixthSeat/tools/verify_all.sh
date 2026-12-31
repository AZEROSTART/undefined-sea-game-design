#!/bin/sh
# 一键复现验证并更新 docs/reports 与 docs/screenshots：
#   1) 编辑器进程内自检（规则核心 24774 项回放 + GLB/手性/词表/控制器/动画/拾取）
#   2) 编辑器 URP 离屏出图验证（无窗口环境可用；5 张 1500x900 编辑器渲染图）
#   3) 构建本机播放器
#   4) 本机播放器自动巡检（1500x900 主尺寸，走 HudUI.ProcessCanvasPointer 可见面板命中区 + 射线拾取；
#      双机位六杯+钟、组合 A 两响 5/6→6/6、撤销/重开、保留异常、双击节流，11 张截图）
#   5) 更多窗口尺寸巡检（1280x800、1024x768，无截图，写独立报告）
#   6) 人物动作规则接入独立验收（真实选杯/注视/移开/空席/换机位/单人拒绝/连响/撤销/重开/第六杯隔离，45 项）
# 需要 Unity 6000.7.1f1 已安装并激活。可用 UNITY、MIXIANG_BUILD_PATH、DOTNET 覆盖默认路径。
# 图形 Editor Play 验证需有图形会话且已同意对应 Unity 编辑器条款，单独运行：
#   UNITY -projectPath "$PWD" -executeMethod MixiangUnity.EditorTools.MixiangEditors.RunEditorPlaythrough \
#     -mixiang-autoplay -mixiang-report "$PWD/docs/reports/editor-play-report.txt" \
#     -mixiang-shots "$PWD/docs/screenshots" -mixiang-shot-prefix editor-play- -logFile "${TMPDIR:-/tmp}/mixiang-editor-play.log"
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
UNITY_BIN=${UNITY:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity}
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
REPORTS="$PROJECT_DIR/docs/reports"
SHOTS="$PROJECT_DIR/docs/screenshots"
TMP_DIR=${TMPDIR:-/tmp}/mixiang-unity-verify
mkdir -p "$REPORTS" "$SHOTS" "$TMP_DIR"

cd "$PROJECT_DIR"

echo "== 1/6 编辑器进程内自检 =="
MIXIANG_REPORT="$REPORTS/editor-selftest-report.txt" "$UNITY_BIN" -batchmode -projectPath "$PROJECT_DIR" \
  -executeMethod MixiangUnity.EditorTools.MixiangEditors.RunSelfTest -logFile "$TMP_DIR/selftest.log"
grep "MIXIANG_UNITY_EDITOR_SELFTEST_RESULT" "$REPORTS/editor-selftest-report.txt"

echo "== 2/6 编辑器 URP 离屏出图验证 =="
MIXIANG_REPORT="$REPORTS/editor-render-report.txt" MIXIANG_SHOTS="$SHOTS" "$UNITY_BIN" -batchmode -projectPath "$PROJECT_DIR" \
  -executeMethod MixiangUnity.EditorTools.MixiangEditors.RunEditorRenderVerify -logFile "$TMP_DIR/editor-render.log"
grep "MIXIANG_UNITY_EDITOR_RENDER_RESULT" "$REPORTS/editor-render-report.txt"

echo "== 3/6 构建本机播放器 =="
UNITY="$UNITY_BIN" MIXIANG_BUILD_PATH="$BUILD_APP" MIXIANG_LOG="$TMP_DIR/build.log" "$SCRIPT_DIR/build_player.sh"

echo "== 4/6 本机播放器自动巡检（1500x900 主尺寸 + 截图） =="
EXE="$BUILD_APP/Contents/MacOS/Mixiang Sixth Seat"
rm -f "$SHOTS"/player-*.png
"$EXE" -mixiang-autoplay -mixiang-report "$REPORTS/player-autoplay-report.txt" -mixiang-shots "$SHOTS" \
  -mixiang-shot-prefix player- -screen-fullscreen 0 -screen-width 1500 -screen-height 900 -logFile "$TMP_DIR/player-1500x900.log"
grep "MIXIANG_UNITY_AUTOPLAY_RESULT" "$REPORTS/player-autoplay-report.txt"

echo "== 5/6 更多尺寸巡检（1280x800、1024x768） =="
for size in 1280x800 1024x768; do
  w=${size%x*}; h=${size#*x}
  "$EXE" -mixiang-autoplay -mixiang-report "$REPORTS/player-autoplay-$size.txt" \
    -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" -logFile "$TMP_DIR/player-$size.log"
  grep "MIXIANG_UNITY_AUTOPLAY_RESULT" "$REPORTS/player-autoplay-$size.txt"
done

echo "== 6/6 人物动作规则接入独立验收（1500x900 + 双轨对照帧） =="
rm -rf "$TMP_DIR/keeper-frames"
"$EXE" -mixiang-keeper-acceptance -mixiang-report "$REPORTS/keeper-acceptance-report.txt" -mixiang-shots "$SHOTS" \
  -mixiang-frames "$TMP_DIR/keeper-frames" -screen-fullscreen 0 -screen-width 1500 -screen-height 900 -logFile "$TMP_DIR/keeper-acceptance.log"
grep "MIXIANG_UNITY_KEEPER_ACCEPTANCE_RESULT" "$REPORTS/keeper-acceptance-report.txt"

grep -q "RESULT PASS" "$REPORTS/editor-selftest-report.txt"
grep -q "RESULT PASS" "$REPORTS/editor-render-report.txt"
grep -q "RESULT PASS" "$REPORTS/player-autoplay-report.txt"
grep -q "RESULT PASS" "$REPORTS/player-autoplay-1280x800.txt"
grep -q "RESULT PASS" "$REPORTS/player-autoplay-1024x768.txt"
grep -q "RESULT PASS" "$REPORTS/keeper-acceptance-report.txt"
echo "ALL VERIFICATIONS PASSED"
