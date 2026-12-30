#!/usr/bin/env bash
# Runs the Unity 6 editor in batch mode against this project.
#   Tools/unity.sh setup     # player settings, default assets, Bootstrap scene
#   Tools/unity.sh test      # compile + edit-mode tests   -> Logs/tests.xml
#   Tools/unity.sh playtest  # play-mode tests             -> Logs/playtests.xml
#   Tools/unity.sh apk       # Builds/Android/SHIFT-<ver>-dev.apk
#   Tools/unity.sh apkrel    # Builds/Android/SHIFT-<ver>.apk (non-development, for download)
#   Tools/unity.sh shots     # render map review images -> Logs/shots/*.png
#   Tools/unity.sh maps      # build the extra maps (scenes, NavMesh, lighting, menu thumbnails); `maps TempleCourtyard` for one
#   Tools/unity.sh storeart  # app icon + feature graphic -> Docs/store, sets the player icon
#   Tools/unity.sh aab       # release AAB (SHIFT_KEYSTORE_* env vars for the upload key) -> Builds/Android
#   Tools/unity.sh mac       # Builds/Mac/SHIFT.app (second player for multiplayer tests)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")"
EDITOR_DIR="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION}"
UNITY="$EDITOR_DIR/Unity.app/Contents/MacOS/Unity"
[ -x "$UNITY" ] || { echo "Unity $VERSION not found. Install it with Unity Hub (with Android Build Support)."; exit 2; }
mkdir -p "$ROOT/Logs"
case "${1:-test}" in
  setup)    "$UNITY" -batchmode -quit -projectPath "$ROOT" -executeMethod Shift.Editor.ShiftProjectSetup.SetupAll -logFile "$ROOT/Logs/setup.log" ;;
  test)     "$UNITY" -batchmode -nographics -projectPath "$ROOT" -runTests -testPlatform EditMode -testResults "$ROOT/Logs/tests.xml" -logFile "$ROOT/Logs/tests.log" ;;
  playtest) "$UNITY" -batchmode -projectPath "$ROOT" -runTests -testPlatform PlayMode -testResults "$ROOT/Logs/playtests.xml" -logFile "$ROOT/Logs/playtests.log" ;;
  apk)      "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget Android -executeMethod Shift.Editor.BuildScript.BuildAndroidDevApk -logFile "$ROOT/Logs/build-android.log" ;;
  apkrel)   "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget Android -executeMethod Shift.Editor.BuildScript.BuildAndroidReleaseApk -logFile "$ROOT/Logs/build-android-release.log" ;;
  mac)      "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget OSXUniversal -executeMethod Shift.Editor.BuildScript.BuildMac -logFile "$ROOT/Logs/build-mac.log" ;;
  maps)     "$UNITY" -batchmode -quit -projectPath "$ROOT" -executeMethod Shift.Editor.ContentBuilder.BuildMapFromCommandLine -shiftMap "${2:-all}" -logFile "$ROOT/Logs/maps.log" ;;
  shots)    "$UNITY" -batchmode -quit -projectPath "$ROOT" -executeMethod Shift.Editor.Screenshots.CaptureMap -logFile "$ROOT/Logs/shots.log" ;;
  storeart) "$UNITY" -batchmode -quit -projectPath "$ROOT" -executeMethod Shift.Editor.StoreArt.RenderAll -logFile "$ROOT/Logs/storeart.log" ;;
  aab)      "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget Android -executeMethod Shift.Editor.BuildScript.BuildAndroidReleaseAab -logFile "$ROOT/Logs/build-aab.log" ;;
  *) echo "unknown command: $1"; exit 1 ;;
esac
