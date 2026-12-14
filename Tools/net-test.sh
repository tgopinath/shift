#!/usr/bin/env bash
# Two-instance multiplayer test: builds (unless --no-build) a macOS player, runs one copy as
# host and one as client against Photon Cloud, and checks both result files.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP="$ROOT/Builds/Mac/SHIFT.app/Contents/MacOS/SHIFT"
OUT="$ROOT/Logs/nettest"
mkdir -p "${OUT:?}"
rm -f "${OUT:?}"/host.json "${OUT:?}"/client.json
if [ "${1:-}" != "--no-build" ]; then "$ROOT/Tools/unity.sh" mac || { echo "mac build failed"; exit 2; }; fi
[ -x "$APP" ] || { echo "No Mac build at $APP"; exit 2; }
CODE="T$(LC_ALL=C tr -dc 'ABCDEFGHJKMNPQRSTUVWXYZ23456789' </dev/urandom | head -c 5)"
echo "Room code: $CODE"
"$APP" -batchmode -nographics -shiftAutoHost "$CODE" -shiftFastMatch -shiftResult "$OUT/host.json" -logFile "$OUT/host.log" &
HOST=$!
sleep 4
"$APP" -batchmode -nographics -shiftAutoJoin "$CODE" -shiftResult "$OUT/client.json" -logFile "$OUT/client.log" &
CLIENT=$!
for i in $(seq 1 360); do
  if ! kill -0 $HOST 2>/dev/null && ! kill -0 $CLIENT 2>/dev/null; then break; fi
  sleep 1
done
kill $HOST $CLIENT 2>/dev/null
for r in host client; do
  if [ -f "$OUT/$r.json" ]; then
    echo "== $r"
    python3 -c "import json; d=json.load(open('$OUT/$r.json')); print('ok:', d['ok']); print('detail:', json.dumps(d['detail'])); print(d['log'])"
  else
    echo "== $r: no result (see $OUT/$r.log)"
  fi
done
python3 -c "import json; h=json.load(open('$OUT/host.json')); c=json.load(open('$OUT/client.json')); exit(0 if h['ok'] and c['ok'] else 1)" 2>/dev/null && echo "NET TEST: PASS" || { echo "NET TEST: FAIL"; exit 1; }
