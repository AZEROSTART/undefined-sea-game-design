#!/bin/sh
# 《谜向》第六席 · 完整剧情试玩入口（不改动任何状态，只启动本机播放器）
# 用法：sh unity/SixthSeat/tools/play_story.sh [额外播放器参数...]
# 可选环境变量：WIDTH（默认 1500）、HEIGHT（默认 900）、MIXIANG_BUILD_PATH（默认本工程 Builds/SixthSeat.app）
# 若默认路径尚无构建产物，会先调用 build_player.sh 重建（需要本机 Unity 6000.7.1f1）。
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
BUILD_APP=${MIXIANG_BUILD_PATH:-$PROJECT_DIR/Builds/SixthSeat.app}
WIDTH=${WIDTH:-1500}
HEIGHT=${HEIGHT:-900}

if [ ! -x "$BUILD_APP/Contents/MacOS/Mixiang Sixth Seat" ]; then
  echo "未找到播放器，先重建：${BUILD_APP}"
  MIXIANG_BUILD_PATH="$BUILD_APP" sh "$SCRIPT_DIR/build_player.sh"
fi

exec open -na "$BUILD_APP" --args -screen-fullscreen 0 -screen-width "$WIDTH" -screen-height "$HEIGHT" "$@"
