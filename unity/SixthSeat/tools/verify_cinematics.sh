#!/bin/sh
# Isolated, windowed macOS Player, not -batchmode. Read back the real framebuffer including the bars.
set -eu
project=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
cd "$project"
mkdir -p Logs
output=$(mktemp -d "$project/Logs/cinematics.XXXXXXXX")
echo "验收目录 $output"
command -v ffmpeg >/dev/null
app=${MIXIANG_BUILD_PATH:-"$project/Builds/StoryCinematics.app"}
if [ -z "${MIXIANG_BUILD_PATH:-}" ]; then
    MIXIANG_BUILD_PATH="$app" MIXIANG_LOG="$output/build.log" sh tools/build_player.sh
fi
"$app/Contents/MacOS/Mixiang Sixth Seat" -force-metal -screen-fullscreen 0 \
    -screen-width 1500 -screen-height 900 -mixiang-cinematic-check "$output" -logFile "$output/player.log"
grep 'CINEMATICS .* failed=0' "$output/checks.txt"
cd "$output"
for sequence in Opening Danger Escape; do
    ffmpeg -v error -framerate 30 -i "$sequence/%04d.jpg" -an -c:v libx264 -crf 16 \
        -pix_fmt yuv420p -movflags +faststart -map_metadata -1 "$sequence.mp4"
    printf "file '%s.mp4'\n" "$sequence" >> playlist.txt
done
ffmpeg -v error -f concat -safe 1 -i playlist.txt -c copy -map_metadata -1 -movflags +faststart SixthSeat.mp4
ffmpeg -v error -i SixthSeat.mp4 -filter_complex \
    'fps=10,scale=520:-2:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4' \
    -loop 0 SixthSeat.gif
echo "成片与验收报告 $output"
