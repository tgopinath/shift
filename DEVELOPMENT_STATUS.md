# Development status

Last updated: 2026-12-14

| Phase | State |
|---|---|
| 1 — Foundation | **In progress**: 1.1 and 1.3 done; 1.2 (Photon) blocked on SDK + App ID |
| 2 — Single-player prototype | Not started |
| 3 — Multiplayer foundation | Not started |
| 4 — Complete gameplay | Not started |
| 5 — Content | Not started |
| 6 — UI and progression | Not started |
| 7 — Optimisation and release | Not started |

## Phase 1

### 1.1 Project ✅
- Unity 6000.6.12f1 project from the URP Blank template at `~/Documents/shift`.
- Packages added: Test Framework 1.8.0, AI Navigation 2.0.17, ProBuilder 6.1.4, Android Logcat 1.5.0 (template already has URP 17.6.0, Input System 1.20.1, uGUI 2.6.0).
- Player settings: SHIFT / BANIANTREEE, `com.baniantreee.shift`, v0.1.0 (code 1), Android API 26+, IL2CPP, ARM64, Vulkan + GLES3, landscape only, linear colour.
- Folder tree and assembly definitions (Core, Match, Networking, UI, Editor, Tests).
- Code: `DeterministicRandom`, `TickCooldown`/`Ticks`, `Services`, `MatchRules`, `MatchSettings` asset, `TeamAllocator`, `MatchPhaseMachine`, `WinEvaluator`, `MapEventSchedule`, `RoomCode`, `INetworkService`, `OfflineNetworkService`, `BootstrapStatus`.
- Bootstrap test scene (night-market greybox, status overlay with fps).
- `Tools/unity.sh` (setup / test / playtest / apk / mac).
- Git repo on GitHub: private `tgopinath/shift`, branch `main`. `.gitignore` excludes secrets; `.gitattributes` has LFS patterns (no LFS files committed yet).

### 1.2 Photon Fusion 2.1 ⛔ blocked
Needs: the Fusion 2.1 SDK `.unitypackage` (Photon login) and a Fusion 2 App ID. Then: import, compile on 6000.6, two-instance connection test. Fallback if it fails on 6.6: Unity 6000.3 LTS.

### 1.3 Docs ✅
README, ARCHITECTURE, DEVELOPMENT_STATUS, TESTING, PLAN.

## Open decisions
- **D2 match length**: default kept at 45 + 240 + 45 = 5 min 30 s (one field in `DefaultMatchSettings`).
- **D3 hider objectives**: lantern-shrine proposal awaiting your answer.

## Known gaps / environment
- **Git LFS not installed** (no Homebrew on this Mac). Needed before any art or audio is committed.
- No Android device connected yet; the APK is built but hasn't been run on a phone.
- Mac standalone build (`Tools/unity.sh mac`) is written but hasn't been run.
