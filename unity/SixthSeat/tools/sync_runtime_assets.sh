#!/bin/sh
# 把仓库内暗黑未来版（nocturne）运行时资产同步到 Unity StreamingAssets，并校验 SHA-256。
# 只复制既有文件，不生成或修改任何美术/模型内容；不改浏览器默认资源或冻结规则夹具。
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

check_and_copy "$REPO_ROOT/art/first-level/nocturne/runtime/sixth.glb" "$DEST/sixth.glb" \
  2b1bc9b700e124c75a8c430515c67a4d9b098999e3f9dad9a2efdf8f8717857e
check_and_copy "$REPO_ROOT/art/first-level/nocturne/runtime/nodes.json" "$DEST/nodes.json" \
  a99e3f9fa9f201d4eaae8bd486e6892a2e344c3f78d506f00892447ce90db3af
check_and_copy "$REPO_ROOT/rule-engine/test/fixtures/cross-engine/v1/replay-suite.json" "$DEST/replay-suite.json" \
  63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844
