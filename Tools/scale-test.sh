#!/usr/bin/env bash
# Scale test: one host + (N-1) bot clients, all headless Mac builds, through Photon Cloud.
#   Tools/scale-test.sh [players=6] [--no-build]
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP="$ROOT/Builds/Mac/SHIFT.app/Contents/MacOS/SHIFT"
N="${1:-6}"
OUT="$ROOT/Logs/scaletest"
mkdir -p "${OUT:?}"
rm -f "${OUT:?}"/*.json
if [ "${2:-}" != "--no-build" ]; then "$ROOT/Tools/unity.sh" mac || { echo "mac build failed"; exit 2; }; fi
CODE="S$(LC_ALL=C tr -dc 'ABCDEFGHJKMNPQRSTUVWXYZ23456789' </dev/urandom | head -c 5)"
echo "Room $CODE, $N players"
"$APP" -batchmode -nographics -shiftScaleHost "$CODE" -shiftPlayers "$N" -shiftFastMatch -shiftResult "$OUT/host.json" -logFile "$OUT/host.log" &
PIDS=($!)
sleep 4
for i in $(seq 2 "$N"); do
  "$APP" -batchmode -nographics -shiftBot "$CODE" -shiftPlayers "$N" -shiftResult "$OUT/bot$i.json" -logFile "$OUT/bot$i.log" &
  PIDS+=($!)
  sleep 1
done
for t in $(seq 1 420); do
  alive=0; for p in "${PIDS[@]}"; do kill -0 "$p" 2>/dev/null && alive=1; done
  [ $alive -eq 0 ] && break
  sleep 1
done
for p in "${PIDS[@]}"; do kill "$p" 2>/dev/null; done
python3 - "$OUT" "$N" <<'PY'
import json, sys, os
out, n = sys.argv[1], int(sys.argv[2])
ok = True
for name in ["host"] + [f"bot{i}" for i in range(2, n + 1)]:
    f = os.path.join(out, name + ".json")
    if not os.path.exists(f):
        print(f"== {name}: no result"); ok = False; continue
    d = json.load(open(f))
    fails = [k for k, v in d["detail"].items() if not v]
    print(f"== {name}: {'PASS' if d['ok'] else 'FAIL'} {len(d['detail'])} checks" + (f", failed: {fails}" if fails else ""))
    if name == "host": print(d["log"])
    ok = ok and d["ok"]
print("SCALE TEST:", "PASS" if ok else "FAIL")
sys.exit(0 if ok else 1)
PY
