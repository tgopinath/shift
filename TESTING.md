# Testing

Last run: 2026-12-14, Unity 6000.6.12f1, batch mode on macOS (M1 Pro).

## Automated

| Suite | Result | Command |
|---|---|---|
| Edit mode | **46 / 46 passed** | `Tools/unity.sh test` |
| Play mode | **1 / 1 passed** | `Tools/unity.sh playtest` |

Edit-mode coverage:
- **Team allocation**: seeker counts for 0–30 players incl. the brief's 10/16/20/30 examples; always one hider; least-recent seekers picked first; deterministic per seed; rotates across seeds.
- **Match timer / phases**: Hiding → Hunting → Escape → Results on schedule; late ticks don't drift the clock; early end on all-captured; hider escape; results duration; double start rejected; client `Restore` matches host; invalid config rejected.
- **Escape / capture conditions** (`WinEvaluator`): escape wins over all; all captured; all hiders left; all seekers left; hunting expiry isn't an outcome; escape expiry → seekers.
- **Dynamic map events** (schedule): 3 events in a 4-min hunt (4 in 4.5 min); each fires exactly once; catch-up after a stall is in order; 5 s warning countdown; deterministic order with no back-to-back repeats.
- **Cooldowns**: `TickCooldown` blocks until ready, progress for UI; seconds → ticks rounds up.
- **Infrastructure**: seeded random reproducible (seed 0 safe); room codes generate/normalise/validate; service registry; offline network service.

Play mode: Bootstrap scene loads, has a main camera and status overlay, renders frames, target 60 fps applied.

## Builds

| Build | Result |
|---|---|
| Android dev APK | ✅ Built, `Builds/Android/SHIFT-0.1.0-dev.apk`, 40 MB. Checked with `aapt`: `com.baniantreee.shift`, minSdk 26, target/compile 36, `arm64-v8a` only |
| macOS standalone | ⬜ Not run |

## Verified vs unverified

| Feature | Status |
|---|---|
| Project compiles with 0 errors, 0 warnings | ✅ Verified |
| Match rules (above) | ✅ Verified by unit tests (not yet wired to networking) |
| APK installs and runs on a phone | ⬜ **Unverified**: no device connected |
| Photon connection | ⬜ Not implemented (blocked) |
| Everything in Phases 2–7 | ⬜ Not implemented |

## Manual multiplayer checklist (from Phase 3)
- [ ] Host private room on Mac build, join by code from phone
- [ ] 4 instances in one lobby, ready states sync
- [ ] Host starts → all reach Hiding at the same tick
- [ ] Hider leaves mid-match → counts update, match continues
- [ ] All seekers leave → hiders win
- [ ] Host leaves → everyone returns to menu with a message
- [ ] Phone backgrounded 10 s and resumed → still in match
- [ ] Phone on mobile data at 200 ms latency → movement smooth
