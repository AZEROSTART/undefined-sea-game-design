#!/bin/sh
# 把仓库内既有首关运行时资产同步到 Unity StreamingAssets，并校验 SHA-256。
# 只复制既有文件，不生成或修改任何美术/模型内容。
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
REPO_ROOT=$(CDPATH= cd -- "$PROJECT_DIR/../.." && pwd)
DEST="$PROJECT_DIR/Assets/StreamingAssets/Mixiang"
mkdir -p "$DEST"

check_and_copy() {
  src="$1"
  dst="$2"
  expected="$3"
  actual=$(shasum -a 256 "$src" | awk '{print $1}')
  if [ "$actual" != "$expected" ]; then
    echo "SHA-256 不匹配：$src expected=$expected actual=$actual" >&2
    exit 1
  fi
  cp "$src" "$dst"
  echo "synced $(basename "$dst") sha256=$actual"
}

check_and_copy "$REPO_ROOT/art/first-level/runtime/sixth.glb" "$DEST/sixth.glb" \
  01010c07a1bbc8200e985759011b78ecf5729b6c7c5d7f9f0042c1632cc693a8
check_and_copy "$REPO_ROOT/art/first-level/runtime/nodes.json" "$DEST/nodes.json" \
  93b4fb1a3a11927b75728036de3913586028b0b169e023cd140b09c81a76e26a
check_and_copy "$REPO_ROOT/rule-engine/test/fixtures/cross-engine/v1/replay-suite.json" "$DEST/replay-suite.json" \
  63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844
