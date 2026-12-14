# Testing

Last run: 2026-12-14 (Phase 2), Unity 6000.6.12f1, batch mode on macOS (M1 Pro).

## Automated

| Suite | Result | Command |
|---|---|---|
| Edit mode | **56 / 56 passed** | `Tools/unity.sh test` |
| Play mode | **16 / 16 passed** | `Tools/unity.sh playtest` |

Edit-mode coverage:
- **Team allocation**: seeker counts for 0–30 players incl. the brief's 10/16/20/30 examples; always one hider; least-recent seekers picked first; deterministic per seed; rotates across seeds.
- **Match timer / phases**: Hiding → Hunting → Escape → Results on schedule; late ticks don't drift the clock; early end on all-captured; hider escape; results duration; double start rejected; client `Restore` matches host; invalid config rejected.
- **Escape / capture conditions** (`WinEvaluator`): escape wins over all; all captured; all hiders left; all seekers left; hunting expiry isn't an outcome; escape expiry → seekers.
- **Dynamic map events** (schedule): 3 events in a 4-min hunt (4 in 4.5 min); each fires exactly once; catch-up after a stall is in order; 5 s warning countdown; deterministic order with no back-to-back repeats.
- **Cooldowns**: `TickCooldown` blocks until ready, progress for UI; seconds → ticks rounds up.
- **Infrastructure**: seeded random reproducible (seed 0 safe); room codes generate/normalise/validate; service registry; offline network service.

Phase 2 edit-mode: joystick dead zone/rescale, resolution-independent look, camera-relative direction, walk/run speeds and multiplier, jump height, capsule-for-box fit, button press edges, sensitivity clamping, disguise catalog content (10 entries, IDs 1–10, collider = size, prop ID matches), duplicate-ID detection.

Play mode (real scenes, scripted input):
- Bootstrap loads and renders; **Play** button loads the Night Bazaar.
- **Movement**: walks along the street and stays grounded; full stick runs and is >2× walking speed; jump rises > 0.9 m and lands; turning the camera 90° turns the movement direction.
- **Disguise**: becoming a barrel in the open changes body height and hides the human; cooldown blocks an immediate change and allows it after 3 s; a large box against a wall is refused (*Blocked*) while a small box fits; standing on top of a wall is refused (*OffNavMesh*: inaccessible); large box moves slower and can't jump; changing back restores the human body; rotate buttons turn in 45° steps and moving keeps the chosen facing.
- **Interaction**: storage door opens and closes with a tap and refuses to close on a player in the doorway; holding USE for 3 s lights a shrine (not before).
- **HUD**: jump/disguise buttons and a 10-button selector exist; the menu pauses and resumes; a selector request reaches the disguise system through the real input path.
- Screenshot capture (`HudScreenshotTests`) renders the HUD at 16:9 and 20:9 into `Logs/shots/`.

## Builds

| Build | Result |
|---|---|
| Android dev APK | ✅ Built, `Builds/Android/SHIFT-0.2.0-dev.apk`, 42 MB, versionCode 2. Checked with `aapt`: `com.baniantreee.shift`, minSdk 26, target/compile 36, `arm64-v8a` only |
| macOS standalone | ⬜ Not run |

## Verified vs unverified

| Feature | Status |
|---|---|
| Project compiles with 0 errors, 0 warnings | ✅ Verified |
| Match rules (above) | ✅ Verified by unit tests (not yet wired to networking) |
| Phase 2 movement, camera, disguise, door, shrine, HUD | ✅ Verified in the Editor by play-mode tests |
| Touch input on a real screen (multi-touch joystick + look) | ⬜ **Unverified**: needs a phone |
| Frame rate on Android | ⬜ **Unverified**: needs a phone (the Editor-test fps numbers are not representative) |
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

## Manual phone checklist (Phase 2)
- [ ] Title screen shows; **Play prototype** opens the Night Bazaar
- [ ] Left thumb anywhere in the lower-left moves; pushing to the edge runs
- [ ] Right thumb drag turns the camera while moving (two fingers at once)
- [ ] JUMP works; SHIFT opens the selector; choosing an object transforms with a puff, sound and buzz
- [ ] SHIFT shows a cooldown ring; BACK changes back; < > rotate while disguised
- [ ] Near the storage door / a shrine, USE appears; door toggles; holding lights the shrine
- [ ] Pause: sensitivity slider changes look speed; invert and vibration toggles stick after restart
- [ ] Notched/tall phone: no control under the notch or rounded corners
- [ ] FPS counter (dev build) holds near 60 on a mid-range phone
