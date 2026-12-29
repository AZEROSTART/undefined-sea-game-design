#!/bin/sh
# 构建 macOS arm64 本机播放器（Mono2x，URP）。产物默认写到工程外或 Builds/（均不入库）。
# 可用环境变量：UNITY（Unity 可执行文件路径）、MIXIANG_BUILD_PATH（输出 .app 路径）、MIXIANG_LOG。
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
UNITY_BIN=${UNITY:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity}
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
LOG_FILE=${MIXIANG_LOG:-${TMPDIR:-/tmp}/mixiang-unity-build.log}

cd "$PROJECT_DIR"
mkdir -p "$(dirname "$BUILD_APP")"
MIXIANG_BUILD_PATH="$BUILD_APP" "$UNITY_BIN" -batchmode -projectPath "$PROJECT_DIR" \
  -executeMethod MixiangUnity.EditorTools.MixiangEditors.BuildPlayer -logFile "$LOG_FILE"
grep -E "MIXIANG_BUILD_RESULT" "$LOG_FILE" | tail -1
echo "播放器输出：$BUILD_APP"
