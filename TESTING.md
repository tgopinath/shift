# Testing

Last run: 2026-12-31 (v0.10.0, see below); before that 2026-12-30 (v0.9.0); before that 2026-12-14 (Phase 7), Unity 6000.6.12f1, Fusion 2.1.4, batch mode on macOS (M1 Pro).

## v0.10.0 — cloud cosmetics, shelters and shoves (2026-12-31)

Batch mode on Unity 6000.6.12f1, again **without the Photon Fusion SDK** (compile-only API stub in the git-ignored `Assets/Photon/`). Cloud tests ran against the Firebase Auth + Firestore **emulators** (`Tools/cloud/emulators.sh`: demo project, bt_players rules from baniantree-games); the live gopinath-apps project was never contacted.

| Suite | Result |
|---|---|
| Compile (all assemblies, incl. `Shift.Cloud`, `Shift.Networking.Fusion` and `Shift.Editor` against the stub) | **0 errors** |
| Edit mode (`Tools/unity.sh test`, emulators running) | **124 / 124 passed** (104 old + 20 new: 10 `CloudSaveTests`, 4 `CloudEmulatorTests`, 6 `ShelterShoveRulesTests`) |
| Play mode (`-testCategory "!Network"`, emulators running) | **82 / 82 passed** (77 old + 5 new: 4 `ShelterShoveTests`, 1 `CloudScreenshotTests`) |
| Two-instance and scale tests | **Not run** (need the real Fusion SDK) |
| `Tools/unity.sh apk` (Android, IL2CPP ARM64) | **Build succeeded**, 0 errors. The sign-in component and its dependencies (`com.baniantree.signin.*`, `androidx.credentials`, `googleid`) are in the dex. Linked against the Fusion stub, so a build check only: deleted, not installed |

New edit-mode tests:
- **Merge** (`CloudSaveTests`): counters by max, owned by union (sorted), newest loadout and name, ties settled the same on both sides, idempotent / commutative / associative, null sides; coins = earned − spent so purchases on two devices both survive (never below zero); applying a save rebuilds level from total XP, grants play unlocks from merged stats, refuses unowned/unknown items; JSON round trip and size (< 2 KB with everything owned); v0.9 profiles migrate (CoinsEarned, starter trail/emote) and no longer get festival gifts or play unlocks on load; ≥ 12 play-unlocked cosmetics in every slot, not buyable, unlock at their targets (Fort at 10 shelters, Coming through at 10 shoves); MiniJson on Firestore-shaped documents.
- **REST against the emulators** (`CloudEmulatorTests`, category `Emulator`, skipped when the emulators are down): a guest creates, reads and updates only its own `bt_players` document under the real rules; a second create is refused; a write based on a stale read fails its precondition; another account gets 403 for read and write; tokens refresh; linking Google keeps the guest's uid, and the same Google account from a second guest switches to the first account; **two devices** with different offline progress converge to the same merged profile and the third sync writes nothing; **three devices syncing at once** all succeed (at least one retries) and every purchase survives.
- **Rules** (`ShelterShoveRulesTests`): who/when/charges, nearest-free prop picking (2–4, radius, taken props skipped), slot layout and 4-index packing, shove cone/reach/knock-back/decay (~1.75 m in ~0.5 s), fairness bounds, and the bots' learner.

New play-mode tests (Night Bazaar, real solo match):
- **Shelter**: built at a found spot with a seeker 2.6 m away in plain sight → the borrowed props vanish from their places, the seeker's line of sight and the online catch sphere-cast both hit the wall, a grab within reach fails; one shelter at a time; it falls after 8 s and the props are back; second charge works, a third is refused.
- **Shove**: knocks a hider in front 0.8–2.3 m away from the seeker, marks it suspicious, can't be repeated during the cooldown, and knocks a hider's shelter down at once (props restored).
- **Bots**: in a 6-player round, a hider bot under pressure builds a shelter and a seeker bot shoves on its own; the learner records outcomes; the round finishes. Typical log: `2–4 shelters, 2–4/2–4 shoves landed; shelter success 0.16–0.40, shove 0.72–0.84` (walls usually get knocked down by the second seeker: they buy seconds, not safety).
- **HUD**: BUILD shows for a hider in the hunt, SHOVE doesn't.
- **Cloud screenshots** (`Emulator`): the game signs in as a guest against the emulators, syncs, and the Character/Inventory screens show "Saved to cloud · guest · just now".

Screenshots (`Logs/shots`, checked by eye): `cosmetics_character_cloud.png`, `cosmetics_trails_cloud.png`, `cosmetics_inventory_emotes.png`, `shelter_seeker_view.png`, `shelter_side_view.png`, `shove.png`, `hud_hider_build.png`.

Found and fixed on the way: a long frame (a hitch) let a shove carry a hider further than intended (the push is now integrated exactly: always ≤ v²/2a ≈ 1.75 m); name/loadout ties made two devices rewrite each other forever (now settled by content); a teleport drew a trail across the map; R8 keep rules added for the JNI-only sign-in classes (minify is off today).

Not verified: anything on a phone; Google sign-in end to end (needs the package + signing SHA-1 registered in gopinath-apps); shelters, shoves and trail/emote replication over a real Photon session; the live Firebase project (rules there assumed equal to baniantree-games' copy).

## v0.9.0 — more maps (2026-12-30)

Batch mode on Unity 6000.6.12f1, again **without the Photon Fusion SDK**: a compile-only stub of the Fusion API sat in the git-ignored `Assets/Photon/` folder (not committed, not shipped).

| Suite | Result |
|---|---|
| Compile (all assemblies, incl. `Shift.Networking.Fusion` and `Shift.Editor` against the stub) | **0 errors** |
| Edit mode (`Tools/unity.sh test`) | **104 / 104 passed** (96 old + 8 new `MapCatalogTests`) |
| Play mode (`-testCategory "!Network"`) | **77 / 77 passed** (30 old + 47 new `MapTests`) |
| Two-instance and scale tests | **Not run** (need the real Fusion SDK) |
| `Tools/unity.sh apk` (Android, IL2CPP ARM64, all five maps) | **Build succeeded**, 0 errors, 52 MB APK. Build check only: it was linked against the Fusion stub, so online play can't work in it; the APK was deleted, not installed or shipped |

New edit-mode tests (`MapCatalogTests`): five maps with unique, stable, non-zero IDs (ID 1 stays the Night Bazaar); every map's scene exists, is in build settings and has a thumbnail; build order (Bootstrap 0, Night Bazaar 1, then catalog order); rotation visits every map and wraps; votes: most votes win, a single vote beats rotation, no votes → rotate (public) or stay (private), ties go to the next map in rotation, junk IDs ignored; the picked map persists and falls back.

New play-mode tests (`MapTests`), each run on **all five maps** (Night Bazaar included):
- **Structure**: spawn, gate, map events, 3 shrines, ≥ 1 door, ≥ 6 movable units, ≥ 30 props, one offline player, camera, HUD, baked NavMesh.
- **Spawns**: all 16 spawn slots in bounds, on the NavMesh at ground height, clear of walls/props, connected to the map; online and solo spawn grids agree.
- **Reachability**: spawn → escape zone, → each shrine (standing spot within 2.2 m), → **every hiding spot** (all 208 props across the maps) by NavMesh path.
- **Out of bounds**: every prop inside the walls and resting on a surface; shrines and movable units in bounds; no NavMesh vertex outside the walls; 31 rays from the middle all stop at the boundary.
- **Sight lines**: the spawn sees 21–45 % of hiding spots (limit 60 %); the best reachable vantage point sees 55–64 % (limit 75 %); every spot is visible from somewhere within 8 m (no unfindable spots). This test caught an over-open School Yard (62 % from the spawn) — a library and canteen were added mid-yard.
- **Map events**: all four events at once leave the spawn clear, the gate reachable, moved cover in bounds and off the shrines; reset restores the layout.
- **Bots**: a full solo round with 7 bots on every map — hider bots leave the spawn and ≥ 60 % disguise before the hunt, seeker bots patrol (> 4 m in 10 s), nobody leaves the bounds, the round reaches results.
- **Render budget** (worst view, before batching; budget 150k tris / 400 submissions): Night Bazaar 135.7k / 383, Temple Courtyard 68.0k / 311, Railway Station 51.5k / 272, Beach Boardwalk 67.6k / 310, School Yard 57.2k / 305. ≤ 16 point lights per map, none with shadows.
- **Screenshots** (`Logs/shots`, checked by eye): every map with the HUD at 640 × 360 (phone) and 1024 × 768 (4:3 tablet), landscape (the game is landscape-only); the map picker, Play and Create-room screens at 640 × 360, 1024 × 768 and 2400 × 1080 (20:9); the lobby's map-vote panel (stand-in services) at the same three sizes.

Found and fixed on the way: the Night Bazaar's storage room was unreachable for bots (doorway narrower than the agent clearance; now a NavMesh link, also used on every new map); scan-ring and ping effects threw if the scene changed mid-effect.

Not verified: anything on a phone (frame rate on low-end devices, touch on the vote panel), and votes / moving the room over a real Photon session.

## v0.8.0 (2026-12-16)

Run in batch mode on Unity 6000.6.12f1 **without the Photon Fusion SDK** (it isn't in this public repo or on the machine that made the change). To compile, a throwaway copy of the project got a stub of the Fusion API surface SHIFT uses (`Fusion.Unity`, not shipped, not committed). So:

| Suite | Result |
|---|---|
| Compile (all assemblies, incl. `Shift.Networking.Fusion` and `Shift.Editor` against the stub) | **0 errors** |
| Edit mode | **96 / 96 passed** (85 old + 11 new) |
| Play mode (`-testCategory "!Network"`) | **30 / 30 passed** (live Photon check excluded) |
| Two-instance and scale tests | **Not run** (need the real Fusion SDK) |
| `Tools/unity.sh apkrel` | **Not run**: the build needs the Photon SDK, so no v0.8.0 APK or release |

New edit-mode tests (`V08EditModeTests`): Pongal and Diwali windows (edges, unknown years), festival override and the decorations toggle, festival gifts (free, once, never sold, synced IDs), taunt rules and capped taunt rewards, paint rules and colour packing, tint applied and washed off, quick-chat list (unique IDs, short, no ID 0), solo role rules match the online ones, spawn spacing, decoration meshes low-poly and facing out.

New play-mode tests (`SoloMatchTests`):
- **Solo match with 5 bots** in the real Night Bazaar: 6 players → 2 seekers; role preference honoured; seeker bots stay frozen while hiders hide, then go hunting; bot hiders find a prop and disguise; taunt is refused during hiding, works in the hunt, scores and cools down; paint samples the ground and has a cooldown; quick chat delivers preset IDs and ignores unknown ones; the round reaches results with an outcome and a reward, and the next round starts with everyone back.
- **Free roam** still has no match and no bots.
- **Festival decorations** (Diwali and Pongal): built, ≤ 8 draws, < 6k triangles, no colliders or shadows; screenshots in `Logs/shots/festival_*.png`.
- The render-budget test is unchanged (136k triangles, 383 submissions; decorations are off on test dates).

Not verified: anything on a phone (touch layout of the new TAUNT / PAINT / CHAT buttons, bot performance on low-end devices, frame rate with festival decorations), and taunt / paint / chat over a real Photon session.

## Automated

| Suite | Result | Command |
|---|---|---|
| Edit mode | **85 / 85 passed** | `Tools/unity.sh test` |
| Play mode | **26 / 26 passed** (live Photon check, menu/HUD screenshots, render budget) | `Tools/unity.sh playtest` |
| Two-instance network test (lobby + 2 full matches) | **PASS, 39/39 checks** | `Tools/net-test.sh` (builds a Mac player, runs host + client) |
| Scale test | **PASS with 6, 8 and 12 players** | `Tools/scale-test.sh 12` (host + bots) |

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

Phase 3 edit-mode: lobby start rule (minimum players, everyone ready), name sanitising, deterministic button edges from networked state, room-code session names.

Live Photon (`FusionConnectionTests`, category `Network`): Host mode creates a Photon Cloud session (region `in`, WebSocketSecure fallback on this network).

Phase 4 edit-mode: suspicion memory and cues, Echo Scan selection (only suspicious, active, in-range hiders; fuzz within radius; deterministic), smoke line-of-sight and capture reach, camera-ray reconstruction, clock and outcome text.

Phase 5 edit-mode: ability set defaults and cycling, generated loadouts (3 per team, all with cooldowns), synthesised audio clips, master volume clamp, character model, controller states and 9 clips present.
Phase 5 play-mode (`MapEventTests`): event kinds deterministic and all four appear in the first four; lighting dims and restores; stalls slide 1.2 m with their props and fire "settled"; door shift toggles the door offline; the restricted zone moves and is detected; `ApplyUpTo` catches up once and resets.

Phase 5 additions to the two-instance test: **hostDoorOpen / sawHostOpenDoor** (door state replicated), **loadoutDecoy / loadoutBackToSmoke** (lobby picker through RPC), **hiderDecoySpawned**, **mapEventsFired** (2 in a 25 s hunt) and **mapEventsAppliedOnClient** (2 applied / 2 fired).

Phase 6 edit-mode: reward rules (every term, no negative counts), level carry-over and cap, profile applies each match ID once, shop rules (owned, coins, level gate, equip), cosmetic ID sanitising and uniqueness, **profile store round trip and tamper and other-device rejection**, leaderboard ranking, graphics tier table and recommendation, control layout save and reset.
Phase 6 play-mode: every menu screen opens and Back returns to the previous one; Practice loads the Night Bazaar; screenshots of all 13 menu screens (`Logs/shots/menu_*.png`).
Phase 6 additions to the two-instance test: **hostRewardGranted** (seeker +185 XP / +30 coins), **clientRewardMatch1** (caught hider +50 / +10), **clientRewardMatch2** (escaped winner +375 / +35).

v0.7.5: the scene loads with its lightmap and light probes; static walls read the lightmap; every disguise prop uses probes, not lightmaps (so hiders aren't given away); the moon is Mixed and every other light is realtime. 85 edit-mode + 27 play-mode tests pass; render budget unchanged.

v0.7.4: terrace model parts present; rooftop, ramp, east rail and storage roof keep their colliders and draw via the Blender models; a ray onto the deck still hits the platform at 2.4 m; render budget 136k triangles / 383 submissions.

v0.7.3: town model parts present; `Buildings_UseBlenderModels_AndGateBarsToggle` (walls and shops keep colliders and draw via Blender meshes; the bars group is unscaled, blocks when closed, and opening the gate removes the model and collider); render budget 133k triangles / 379 submissions. Network tests weren't re-run: visual-only change, same colliders, and the gate toggle is covered by this test.

v0.7.2: `MarketArtTests` (stall and lamp model parts present); `Stalls_UseBlenderModel_WithCollidersKept` (counter keeps its collider, draws via merged Blender meshes); render budget 105k triangles / 389 submissions. Network tests weren't re-run: visual-only change, same colliders.

v0.7.1: `PropArtTests`: every disguise prefab is built from the Blender model, sits on the ground, fills ≥ 80% of its height and fits its gameplay box (±2 cm). Lineup render: `Logs/shots/props_lineup.png`. The network tests weren't re-run: the change is visual only, with the same IDs, sizes and colliders.

Phase 7: diagnostics report written, pruned to 5 and rate-limited; frame-rate governor only lowers after two consecutive bad windows; **render budget** from four worst-case views (`Logs/render-budget.csv`: max 79k triangles, 345 submissions before batching).

### Scale test (Phase 7)
| Players | Teams | Result |
|---|---|---|
| 6 | 2 seekers / 4 hiders | all 6 joined, match finished, 2 map events, all rewarded, back to lobby, host 60 fps |
| 8 | 2 / 6 | same, host 58 fps |
| 12 | 3 / 9 | same, host 60 fps |

The first 6-player run found a real bug: concurrent profile saves threw and skipped reward bookkeeping. Fixed and re-run.

### Two-instance match test (Phase 4)
Host = forced seeker, fast-match rules. All checks passed on 2026-12-14:

| Host checks | Client checks |
|---|---|
| hosted, clientArrived, lobbySync (5.08 m, barrel) | joined, spawned, lobbyMoveAndDisguise |
| canStart, match1Hiding (seeker/hider roles) | match1HiderRole, hiderDisguisedInMatch |
| **seekerFrozenWhileHiding**, huntingStarted, **seekerCannotDisguise** | |
| **echoScanRevealsMovingHider** (1 ping) | (hider shuffled in disguise) |
| **caughtHider**, **match1SeekersWin** (AllHidersCaptured), seekerCaptureCount = 1 | sawSelfCaught, sawSeekersWin |
| backToLobby1 (revived, teams cleared) | revivedInLobby |
| **hiderSmokeBombSpawned** | (smoke at match 2 start) |
| **escapePhase** (gate open), **hiderEscaped**, **match2HidersWin** (HiderEscaped) | escaped (z 24.0), sawHidersWin |
| backToLobby2, leaveHandled | |

An earlier run found a real bug: `AbilitySet` sat in a file named for another class, so Unity couldn't load it in builds and the scanner did nothing. Fixed by moving it into `AbilitySet.cs`.

### Two-instance network test (Phase 3, `Tools/net-test.sh`)
Two copies of the macOS build, run headless on one Mac, both connected through Photon Cloud (region `in`):

| Step | Host saw | Client saw |
|---|---|---|
| Host creates private room `T8THDD`; client joins by code | 2 players in the room | joined, own player + host visible |
| Client walks forward 2 s | client moved **5.08 m** | moved 5.08 m (predicted) |
| Client becomes a barrel | client disguise **1** | disguise 1 |
| Both ready; host starts | can start: true; teams host=Seeker, client=Hider | teams me=Hider, host=Seeker (**both agree**) |
| Client quits | its player removed (2 → 1) | n/a |

Run on 2026-12-14. Teams differ between runs because the seed comes from the tick.

## Builds

| Build | Result |
|---|---|
| Android dev APK | ✅ Built, `Builds/Android/SHIFT-0.7.5-dev.apk`, versionCode 12. `aapt`: `com.baniantreee.shift`, minSdk 26, `arm64-v8a`; permissions INTERNET, ACCESS_NETWORK_STATE, VIBRATE |
| Android release AAB | ✅ Built, `Builds/Android/SHIFT-0.7.0-unsigned-debugkey.aab`, 37 MB (IL2CPP arm64 libs + manifest checked). **Debug-signed**: needs the upload key for Play |
| macOS standalone | ✅ Built and used by the two-instance and scale tests |

## Verified vs unverified

| Feature | Status |
|---|---|
| Project compiles with 0 errors, 0 warnings | ✅ Verified |
| Match rules (above) | ✅ Verified by unit tests (not yet wired to networking) |
| Phase 2 movement, camera, disguise, door, shrine, HUD | ✅ Verified in the Editor by play-mode tests |
| Touch input on a real screen (multi-touch joystick + look) | ⬜ **Unverified**: needs a phone |
| Frame rate on Android | ⬜ **Unverified**: needs a phone (the Editor-test fps numbers are not representative) |
| APK installs and runs on a phone | ⬜ **Unverified**: no device connected |
| Photon connection, private room by code, spawn, movement + disguise sync, ready, team assignment, leave handling | ✅ Verified by the two-instance test (Mac ↔ Mac) |
| Quick match (`AutoHostOrClient`) and host public room | ⬜ **Unverified**: code path exists, not exercised by a test yet |
| Online lobby panel and title screen online buttons | ⬜ **Unverified visually**: logic covered by the net test's service calls, UI not screenshotted online |
| Phone ↔ phone / phone ↔ Mac play | ⬜ **Unverified**: needs devices |
| Host leaving mid-session (clients return to title) | ⬜ **Unverified**: code path exists, not exercised |
| Match flow, roles, capture, escape, Echo Scanner, Smoke Bomb, results, lobby reset | ✅ Verified by the two-instance match test |
| Smoke blocking a capture in a live match | ⬜ Unit-tested geometry only |
| Match HUD visuals (timer, blindfold, results panel, spectate bar) | ⬜ **Unverified visually**: driven by the same state the test checks, not screenshotted |
| Spectator camera switching | ⬜ **Unverified**: headless test has no camera to look through |
| Map events, door/shrine sync, Decoy, loadouts | ✅ Verified (play-mode + two-instance test) |
| Freeze Trap, Motion Detector, Speed Boost in a live match | ⬜ **Unverified**: code paths exist; not exercised by the automated match |
| Anti-trap after stalls move (host frees a stuck player) | ⬜ **Unverified live**: the "settled" event is tested; the teleport isn't |
| Character animations look right in motion | ⬜ **Unverified visually**: static renders only; clips and states are tested |
| Audio mix on a device | ⬜ **Unverified**: clips are generated and tested; no listening test |
| Menus, shop, profile, settings, rewards, cosmetics | ✅ Verified (unit + play-mode + screenshots + net test) |
| Layout editor drag on a touch screen | ⬜ **Unverified**: persistence tested, dragging needs a device |
| Graphics tiers changing the image on Android | ⬜ **Unverified**: the pipeline change only applies in players, not in the Editor |
| Cosmetics seen on other players | ⬜ **Unverified visually**: networked IDs are set; not screenshotted online |
| Everything in Phases 2–7 | ⬜ Not implemented |

## Manual multiplayer checklist (from Phase 3)
- [x] Host private room on one instance, join by code from another (automated, Mac ↔ Mac)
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
