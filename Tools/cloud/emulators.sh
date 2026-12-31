#!/usr/bin/env bash
# Starts the Firebase Auth + Firestore emulators (demo project, nothing touches the live gopinath-apps
# project) with the Baniantree account rules, for the cloud-save tests:
#   Tools/cloud/emulators.sh            # then: Tools/unity.sh test   (category "Emulator" runs)
# The bt_players rules are not kept in this public repo: they are copied from the private
# baniantree-games repo (needs `gh` access), or from $BT_RULES if set.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
WORK="$ROOT/Logs/cloud-emulator"
mkdir -p "$WORK"
if [ -n "${BT_RULES:-}" ]; then cp "$BT_RULES" "$WORK/bt.rules"
else gh api repos/tgopinath/baniantree-games/contents/firebase/bt.rules --jq .content | base64 -d > "$WORK/bt.rules"; fi
grep -q "match /bt_players/{uid}" "$WORK/bt.rules" || { echo "bt.rules has no bt_players block"; exit 1; }
{
  echo "rules_version = '2';"
  echo "service cloud.firestore {"
  echo "  match /databases/{database}/documents {"
  cat "$WORK/bt.rules"
  echo "  }"
  echo "}"
} > "$WORK/firestore.rules"
cat > "$WORK/firebase.json" <<JSON
{ "firestore": { "rules": "firestore.rules" },
  "emulators": { "auth": { "port": 9099 }, "firestore": { "port": 8181 }, "ui": { "enabled": false }, "singleProjectMode": true } }
JSON
cd "$WORK"
export JAVA_HOME="${JAVA_HOME:-$HOME/.local/jdk-21/Contents/Home}"
export PATH="$JAVA_HOME/bin:$PATH"
exec npx -y firebase-tools@${FIREBASE_TOOLS_VERSION:-15.40.0} emulators:start --only auth,firestore --project demo-shift
