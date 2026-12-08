#!/usr/bin/env bash
#
# 构建 Denia-md（macOS / Linux）
#
#   ./build.sh                  # 按当前系统构建
#   ./build.sh macos            # 指定目标
#   ./build.sh linux --tests    # 只跑 EditMode 测试
#   ./build.sh --bcl            # 重新生成 docs/bcl-matrix.md
#
set -euo pipefail

PROJECT_PATH="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
UNITY_VERSION="6000.3.28f1"
TARGET=""
MODE="build"

for arg in "$@"; do
  case "$arg" in
    macos|MacOS)  TARGET="MacOS" ;;
    linux|Linux)  TARGET="Linux" ;;
    windows|Windows) TARGET="Windows" ;;
    --tests)      MODE="tests" ;;
    --bcl)        MODE="bcl" ;;
    --lint)       MODE="lint" ;;
    --fonts)      MODE="fonts" ;;
    *) echo "未知参数: $arg"; exit 2 ;;
  esac
done

find_unity() {
  if [[ -n "${UNITY_PATH:-}" && -x "$UNITY_PATH" ]]; then echo "$UNITY_PATH"; return; fi

  local candidates=(
    "/Applications/Unity/Hub/Editor/${UNITY_VERSION}/Unity.app/Contents/MacOS/Unity"
    "$HOME/Unity/Hub/Editor/${UNITY_VERSION}/Editor/Unity"
    "/opt/unity/Editor/Unity"
    "/opt/Unity/Editor/Unity"
  )
  for c in "${candidates[@]}"; do
    if [[ -x "$c" ]]; then echo "$c"; return; fi
  done

  echo "找不到 Unity ${UNITY_VERSION}。请设置 UNITY_PATH 环境变量。" >&2
  exit 1
}

UNITY="$(find_unity)"
mkdir -p "$PROJECT_PATH/Logs"

run_unity() {
  local log_name="$1"; shift
  local log="$PROJECT_PATH/Logs/$log_name"
  echo "→ $UNITY -batchmode -quit -projectPath $PROJECT_PATH -logFile $log $*"
  "$UNITY" -batchmode -quit -projectPath "$PROJECT_PATH" -logFile "$log" "$@"
  echo "✓ 完成，日志: $log"
}

case "$MODE" in
  tests)
    run_unity "test-editmode.log" -runTests -testPlatform EditMode \
      -testResults "$PROJECT_PATH/Logs/test-results.xml"
    ;;
  bcl)
    run_unity "bcl-probe.log" -executeMethod DeniaMd.EditorTools.BclProbe.Run
    ;;
  lint)
    run_unity "color-lint.log" -executeMethod DeniaMd.EditorTools.ColorLint.Run
    ;;
  fonts)
    run_unity "fonts.log" -executeMethod DeniaMd.EditorTools.FontPipeline.Verify
    ;;
  build)
    if [[ -z "$TARGET" ]]; then
      case "$(uname -s)" in
        Darwin) TARGET="MacOS" ;;
        Linux)  TARGET="Linux" ;;
        *) echo "无法自动判断目标平台，请显式指定 macos|linux"; exit 2 ;;
      esac
    fi
    run_unity "build-$(echo "$TARGET" | tr '[:upper:]' '[:lower:]').log" \
      -executeMethod "DeniaMd.EditorTools.BuildScript.Build${TARGET}"
    du -sh "$PROJECT_PATH/Build/$TARGET" 2>/dev/null || true
    ;;
esac
