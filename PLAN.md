# SHIFT — Environment Report, Architecture and Implementation Plan

Status: **Approved 2026-12-14 with Host Mode (D1). D2 and D3 still open. Phase 1 in progress; see DEVELOPMENT_STATUS.md.**
Date: 2026-12-14

---

## 1. Environment report (what this Mac has)

| Item | Found | Verdict |
|---|---|---|
| Machine | Apple M1 Pro, 16 GB RAM, macOS 26.7, 68 GB free disk | OK. Disk is 85% full, and a Unity project with Library/ plus Android builds needs about 15–25 GB |
| Unity Hub | Installed | OK |
| Unity Editor | **6000.6.12f1** (Unity 6.6) | OK. Licence/entitlement present; batch mode already works (siege-lines builds an APK) |
| Android Build Support | Installed in the editor: OpenJDK 17.0.21, NDK r27c, SDK build-tools 36, platforms 34/36/37, cmdline-tools 21 | OK |
| Standalone Android SDK | `~/Library/Android/sdk` (platforms 36/37, NDK 27.1). `adb` is not on PATH | OK. Unity uses its own bundled copy |
| Android device | **None connected** (`adb devices` is empty) | Needed from Phase 2 for real-device testing |
| Git | 2.50.1; GitHub CLI signed in as `tgopinath` | OK |
| **Git LFS** | **Not installed** | **Missing.** Needed for .fbx/.png/.wav/.blend assets |
| Blender | 5.3.0 (+ Blender MCP add-on available) | OK for props and low-poly assets |
| IDE | No Rider / VS / VS Code detected | Optional. I write and compile through batch mode |
| Photon Fusion 2 | **Not installed anywhere** | Missing. Has to be imported into the new project |
| PlayFab / Firebase SDKs | Not installed | Not needed until Phase 6/7 |
| Existing SHIFT project | **None.** The only Unity project is `~/Documents/siege-lines` (an unrelated strategy game) | Fresh project at `~/Documents/shift`. siege-lines stays untouched |

### Dependency notes found while checking docs
- **Fusion 2.1 is the current stable line** (2.1.x, stable since July 2026), and Photon recommends it for new projects. Photon officially lists Unity **6.0.x and 6.3.x**. Your editor is **6.6**, which is newer than anything listed. **Risk:** Phase 1 starts with a compile-and-connect smoke test of Fusion 2.1 on 6000.6.12f1. If it fails, the fallback is installing Unity 6000.3 LTS through the Hub.
- Fusion tick and send rates are capped at **32 Hz**. That is fine for a hide-and-seek game.
- Photon's own docs warn that **moving from Shared Mode to Server/Host mode is a heavy rewrite**, because replication and RPC patterns are fundamentally different. See Decision D1 below.

---

## 2. Decisions I need from you

### D1 — Network topology (most important)
The brief asks for Shared Mode first, then a migration path to Dedicated Server. Photon documents that this path means reworking most of the networking code. Prop hunt also has a specific problem in Shared Mode: every client simulates its own player and holds the state of every other player. So a modded client can see which barrel is a person, award itself captures, or fake an escape. That is exactly what the brief says to avoid.

**Recommendation: build on Fusion *Host Mode* (Client-Host) from day one.**
- One phone hosts and is the authority, so no servers to pay for during development.
- Host Mode and Dedicated Server use the **same code** (`GameMode.Host` versus `GameMode.Server`). Moving to dedicated servers later is a deployment change, not a rewrite.
- Captures, escapes, match outcomes and ability validation are host-authoritative from the start.
- Trade-off: host migration is not automatic in Host Mode. For the MVP, if the host leaves, the match ends cleanly and everyone returns to the lobby. Real host migration or dedicated servers come in Phase 7.

Alternative: Shared Mode as the brief states. It is quicker to prototype, but the plan would then include a networking rewrite before any public release.

### D2 — Match length
The phases add up to 45 s + 240 s + 45 s = **5 min 30 s**, not 6 minutes. Options: lengthen hunting to 4 min 30 s, or call the match 5.5 minutes. Either way the values live in a ScriptableObject.

### D3 — Hider "secret objectives"
The brief mentions objectives but doesn't define them. My proposal: 3 of 5 "lantern shrines" must be lit by hiders, each taking 4 s of standing still while visible. Lighting them opens the escape gate for the final phase. This gives hiders a reason to move, which gives seekers something to detect.

---

## 3. What you must provide (accounts, IDs, assets)

| When | Item | Notes |
|---|---|---|
| Phase 1 | **Photon account + Fusion App ID** | dashboard.photonengine.com → Create App → type "Fusion" → version "Fusion 2". I'll read it from a git-ignored config asset, never committed |
| Phase 1 | **Install Git LFS** | `brew install git-lfs && git lfs install` |
| Phase 1 | Fusion 2.1 SDK download | From Photon's SDK page (needs your login). I can't sign in for you; you download the .unitypackage and I import it |
| Phase 1 | GitHub repo name and visibility | Proposed: private `tgopinath/shift` |
| Phase 2 | **One Android phone with USB debugging**, ideally one mid-range and one low-end | Real-device testing. I won't use an emulator |
| Phase 3 | A second device or second Mac instance for multiplayer tests | ParrelSync-style clone or a Mac standalone build covers the second player |
| Phase 6 | PlayFab title ID + secret key (secret goes into PlayFab CloudScript only, never the client) | Progression, coins, leaderboards |
| Phase 7 | Firebase project + `google-services.json` | Analytics and Crashlytics |
| Phase 7 | Play Console account, package name (e.g. `com.baniantreee.shift`), signing keystore | Your existing private keystore repo can hold it |
| Optional | Character art, music, logo | Otherwise I build low-poly placeholders in Blender plus synthesised SFX, and say so |

---

## 4. Folder structure

```
~/Documents/shift/
├── README.md  ARCHITECTURE.md  DEVELOPMENT_STATUS.md  TESTING.md  PLAN.md
├── .gitignore  .gitattributes (LFS)
├── Tools/unity.sh                     # batch: setup | test | playtest | apk | mac
├── Blender/                           # .blend sources (LFS)
└── Assets/_Shift/                     # prefix keeps third-party SDKs (Photon) separate
    ├── Art/{Characters,Environment,Objects,Materials,Textures,Animations}
    ├── Audio/{Music,Ambience,SFX}
    ├── VFX/
    ├── Prefabs/{Players,Disguises,Environment,UI,Effects}
    ├── Scenes/{Bootstrap,MainMenu,Lobby,NightBazaar,Results}
    ├── Settings/{Input,Rendering}     # URP assets: Low/Medium/High
    ├── ScriptableObjects/{Characters,Disguises,Abilities,Maps,MatchSettings}
    ├── Scripts/                       # one asmdef per folder
    │   ├── Core/          Shift.Core          services, events, config, clock abstraction
    │   ├── Match/         Shift.Match         pure-C# rules: phases, teams, win conditions
    │   ├── Networking/    Shift.Networking    INetworkService, Fusion adapter, NetworkRunner glue
    │   ├── Players/       Shift.Players       player root, identity, capture state
    │   ├── Movement/      Shift.Movement      KCC-style controller, camera rig
    │   ├── Disguise/      Shift.Disguise      registry, placement validation, transform
    │   ├── Detection/     Shift.Detection     suspicion model, Echo Scanner
    │   ├── Abilities/     Shift.Abilities     ability base + Smoke Bomb, Decoy, ...
    │   ├── Maps/          Shift.Maps          map events, escape gate, objectives
    │   ├── UI/            Shift.UI            screens, HUD, touch controls
    │   ├── Economy/       Shift.Economy       progression client (reads only)
    │   ├── Audio/         Shift.Audio
    │   └── SaveSystem/    Shift.Save          settings, control layout
    └── Tests/{EditMode,PlayMode}
```

Assembly definitions enforce the layering: `Match` and `Core` don't reference Photon or UnityEngine UI, so the rules can be unit-tested without a network.

---

## 5. Technical architecture

### 5.1 Layers
```mermaid
flowchart TB
  UI[UI layer<br/>screens, HUD, touch controls] --> APP[Application services<br/>MatchFlow, Matchmaking, Settings]
  APP --> NETI[INetworkService / ISessionService<br/>interfaces only]
  NETI --> FUS[Fusion adapter<br/>NetworkRunner, callbacks, scene manager]
  APP --> RULES[Match rules - pure C#<br/>TeamAllocator, PhaseMachine, WinEvaluator]
  FUS --> NB[Networked behaviours<br/>MatchState, PlayerState, DisguiseState,<br/>AbilityState, MapEventState]
  NB --> RULES
  NB --> CFG[ScriptableObject config<br/>MatchSettings, DisguiseDefs, AbilityDefs, MapDefs]
  RULES --> CFG
  APP --> BACK[IBackendService<br/>PlayFab adapter - Phase 6]
```

### 5.2 Authority model (Host Mode, per D1)
| State | Owner | Clients may |
|---|---|---|
| Match phase, timer (tick-based), map event index | Host (`MatchState` NetworkObject) | Read |
| Team, capture state, score | Host (`PlayerState`) | Read |
| Movement | Client input → host simulates (client prediction for own player) | Send input |
| Disguise ID + rotation | Host, after placement validation | Request through input/RPC |
| Ability cooldowns | Host (`[Networked] TickTimer`) | Request activation |
| Capture | **Host only**: raycast plus distance check plus one-shot guard per target | Request |
| Escape / victory | **Host only**, computed by `WinEvaluator` | Never submit |

### 5.3 Hidden-information rule
- A disguised hider is replicated as **"a prop with disguise ID X at position P"**. Seekers' clients get no "is player" flag, name tag or team field for that object.
- Fusion **Area of Interest** (Host/Server only) stops far-away hiders being sent to seekers at all.
- The Echo Scanner runs **on the host**. The host sends back only "suspicion pulses" at fuzzed positions, never player IDs.
- Spectators get the same filtered view as seekers.
- Debug overlays are compiled out of release builds (`#if SHIFT_DEBUG`).

### 5.4 Match state machine
```mermaid
stateDiagram-v2
  [*] --> Lobby
  Lobby --> Loading: host starts, all ready, min players met
  Loading --> Hiding: all clients loaded or 15 s timeout
  Hiding --> Hunting: 45 s (seekers blinded and frozen)
  Hunting --> Escape: 240 s (map event every 60 s)
  Hunting --> Results: all hiders captured
  Escape --> Results: a hider escapes, all captured, or 45 s
  Results --> Lobby: 10 s or host returns
```

### 5.5 Team allocation
Configured in `MatchSettings` as player-count bands: 2–4 players → 1 seeker; 5–10 → 2; 11–20 → 3; 21–30 → 4. This reproduces all four examples in the brief (10→2, 16→3, 20→3, 30→4). Seekers are picked by fair rotation (whoever has been a seeker least), then at random.

### 5.6 Dynamic map events
`MapEventDirector` (host) holds a seeded, shuffled queue from `MapDefinition`. The index plus start tick are networked, so late joiners and reconnects replay to the same state. Each event runs: 5 s warning (sound + HUD countdown + lights flicker), a 2 s tween, then a host overlap check. Any player inside the moved geometry is pushed to the nearest valid NavMesh point. An event cannot run twice because the director only advances when `tick >= nextEventTick`, and the index is monotonic.

### 5.7 Disguise placement validation
`DisguiseDefinition` holds the ID, prefab, collider bounds, mass feel, move speed multiplier, and sound. Before transforming, the host runs `Physics.CheckBox` with the target bounds at the player's position, then a ground raycast, then a NavMesh sample. On failure, the client shows "No room here". While disguised, movement uses the box collider through the same controller, so geometry clipping is handled by one code path.

### 5.8 Android performance budget
- URP Mobile renderer, 3 quality tiers.
- Baked lighting for static geometry. Lanterns use emissive materials plus light probes; at most 1 realtime shadow-casting light.
- Target ≤ 150 k triangles on screen, ≤ 120 draw calls (SRP Batcher + GPU instancing for props), textures as ASTC 1k atlases.
- Object pooling for VFX, pulses and decoys. Zero per-frame allocations in movement and HUD code.
- Adaptive Performance module: falls back to 30 fps under thermal pressure.

---

## 6. Milestone plan

Every milestone ends with: it compiles in batch mode, the automated tests pass, it is playable, and the docs are updated (DEVELOPMENT_STATUS.md, TESTING.md). I mark a feature "verified" only after running it.

| # | Milestone | Done when (verified by) |
|---|---|---|
| **Phase 1 — Foundation** |||
| 1.1 | Create URP project at `~/Documents/shift` with Unity 6000.6.12f1; Android target, IL2CPP, ARM64, min API 26; git + LFS + .gitignore; asmdefs; `Tools/unity.sh` | Batch compile clean; empty edit-mode test passes; debug APK builds |
| 1.2 | Import Fusion 2.1, App ID in git-ignored config; connection smoke scene | Two Mac instances join the same session on 6000.6; **if not, switch to 6000.3 LTS** |
| 1.3 | Docs skeleton: README, ARCHITECTURE, DEVELOPMENT_STATUS, TESTING | Files exist with real content |
| **Phase 2 — Single-player prototype** |||
| 2.1 | Character controller + third-person camera + New Input System; virtual joystick, look-drag, jump | Play-mode test: move/jump; APK runs on your phone at 60 fps on a greybox |
| 2.2 | Greybox Night Bazaar (ProBuilder blockout) with NavMesh | Walkable; no fall-through (play-mode test walks a path) |
| 2.3 | Disguise system: 10 `DisguiseDefinition`s (placeholder meshes), selector wheel, rotate, move while disguised, cooldown, validation | Edit-mode tests: validation rejects walls/overlaps; cooldown; play-mode transform |
| **Phase 3 — Multiplayer foundation** |||
| 3.1 | `INetworkService` + Fusion adapter; create/join by room code; quick match; lobby list + ready state | 2–4 Mac instances + 1 phone join by code |
| 3.2 | Network player spawn, predicted movement, interpolation; disguise sync | Disguise changes seen on all clients within 1 tick budget |
| 3.3 | Team allocation + role assignment | Edit-mode tests for bands 2–30 |
| **Phase 4 — Complete gameplay** |||
| 4.1 | `MatchState` phase machine, tick timer, seeker blindfold in Hiding | Edit-mode phase tests; network test: all clients agree on phase |
| 4.2 | Host capture (duplicate guard), spectator mode | Tests: double capture ignored, last capture ends the match |
| 4.3 | Objectives (D3) + escape gate + `WinEvaluator` | Tests for every win/lose path |
| 4.4 | Echo Scanner (host-side, suspicion-only) + Smoke Bomb | Cooldown tests; network check: no player IDs in the pulse payload |
| 4.5 | Results screen, return to lobby, disconnect handling (hider leaves / seeker leaves / host leaves) | Manual checklist, 4 instances |
| **Phase 5 — Content** |||
| 5.1 | Night Bazaar art pass: Blender low-poly stalls, props, lanterns, baked lighting, rooftops | 60 fps on the mid-range phone; triangle and draw-call budget met |
| 5.2 | Character (1 base, 4 colour variants) + animations (idle/walk/run/jump/fall/capture/victory/defeat/transform) with blend tree | Animations seen over the network |
| 5.3 | Map events: lighting shift, moving stalls, doors, restricted zone + anti-trap | Test: event fires once per slot; player inside moving stall is moved out |
| 5.4 | Audio: ambience, footsteps, transform, scan, capture, warning, win/lose | Audible on device; volume settings work |
| 5.5 | Decoy, Speed Boost, Freeze Trap, Motion Detector | Cooldown tests per ability |
| **Phase 6 — UI and progression** |||
| 6.1 | Design system (navy/purple + amber) and all 19 screens, safe-area aware | Every button does something; tested at 16:9, 20:9, tablet 4:3 |
| 6.2 | Settings: sensitivity, button layout editor, graphics tier, vibration | Saved and restored |
| 6.3 | PlayFab login (device ID, then optional account link); profile; **rewards granted by CloudScript from host-signed match results** | Client cannot award itself coins (tested by calling the API directly) |
| 6.4 | Leaderboard, inventory, cosmetics unlock | Shown from PlayFab data |
| **Phase 7 — Optimisation and release** |||
| 7.1 | Profiling on low and mid devices; quality tiers; thermal fallback | Profiler captures in TESTING.md |
| 7.2 | Network tests: mobile data, 200 ms latency, pause/resume, reconnect | Checklist results |
| 7.3 | Firebase Analytics + Crashlytics | Test crash shows in console |
| 7.4 | Scale test 16 players; decide on dedicated servers (same code, `GameMode.Server`) for 30 | 16-client soak test |
| 7.5 | Signed AAB, store listing assets, privacy policy, Data Safety form | Internal-testing track upload (only when you say so) |

Rough size: Phases 1–4 deliver a playable 2–8-player match with greybox art. That is the first real "game" checkpoint, and the right point to playtest before investing in art.

---

## 7. Testing approach
- **Edit-mode (pure C#):** TeamAllocator, PhaseMachine, WinEvaluator, cooldown timers, placement validation, map event scheduler, reward calculation.
- **Play-mode:** movement, transform, capture flow in a local Fusion "single-peer host" session, map event anti-trap.
- **Multi-instance:** Mac standalone builds (2–4) + Android phone, driven by a manual checklist in TESTING.md.
- **Device:** APK through `adb install`, logcat captured, frame timing via Unity Profiler over USB.

## 8. Main risks
| Risk | Mitigation |
|---|---|
| Fusion 2.1 not certified on Unity 6.6 | Smoke test in 1.2; fallback to 6000.3 LTS |
| Prop-hunt cheating | Host authority + AoI + no identity on props (D1) |
| Host phone leaves mid-match | MVP: clean end; later: dedicated servers |
| 30 players on one phone host | Host Mode for ≤16; dedicated server beyond (Photon doesn't host servers: needs a hosting provider, e.g. Edgegap/Hathora/Multiplay) |
| Disk space (68 GB free) | Keep one Library/; clean old Android builds |
| No device yet | Need a phone by Phase 2 |
