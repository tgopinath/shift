# Development status

Last updated: 2026-12-14 (Phase 3)

| Phase | State |
|---|---|
| 1 — Foundation | **Done**: Fusion 2.1.4 imported, compiles on Unity 6.6, live host session verified |
| 2 — Single-player prototype | **Done (v0.2.0)**: verified by automated tests and rendered screenshots; not yet run on a phone |
| 3 — Multiplayer foundation | **Done (v0.3.0)**: two-instance test passes against Photon Cloud; not yet tried on phones |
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
- Git repo on GitHub: public `tgopinath/shift`, branch `main`. `.gitignore` excludes secrets; `.gitattributes` has LFS patterns (no LFS files committed yet). Git LFS 3.8.1 installed in ~/.local/bin. Commits use the GitHub no-reply email.

### 1.2 Photon Fusion 2.1 ✅
- Fusion SDK **2.1.4 Stable (build 2500)** imported into `Assets/Photon` (git-ignored: Photon's SDK isn't redistributed in this public repo, and the folder holds the App ID). Fusion installed `com.unity.nuget.mono-cecil` 1.10.2 and its scripting defines.
- Compiles and weaves on **Unity 6000.6.12f1** although Photon lists only 6.0/6.3. No fallback needed so far.
- Live check (`FusionConnectionTests`): a Host-mode session is created on Photon Cloud.
- **Region fixed to `in` (India)**. With automatic region selection, the region pings never finished on this office network (UDP looks blocked), and StartGame timed out after 30 s. With a fixed region, Fusion falls back to **WebSocketSecure** and connects in about 18 s. On phones with normal Wi-Fi or mobile data, UDP should work and connect faster.

### 1.3 Docs ✅
README, ARCHITECTURE, DEVELOPMENT_STATUS, TESTING, PLAN.

## Phase 2 — Single-player prototype ✅ (v0.2.0)

Generated content (re-run with `Tools/unity.sh setup`, or **SHIFT ▸ Setup Project**):
- **Layers**: Player (6), Environment (7), Prop (8).
- **10 disguises** (`ScriptableObjects/Disguises`): barrel, small box, large box, chair, small table, plant pot, fruit basket, lantern, crate, vase. Each has a unique ID, a placeholder prefab built from primitives, a bounding box, a speed multiplier and a can-jump flag. Catalog: 3 s transform cooldown, 45° rotate step.
- **Player prefab**: CharacterController + `PlayerRoot`, `PlayerMotor`, `DisguiseController`, `Interactor`; capsule placeholder body with a visor showing facing.
- **Night Bazaar greybox** (`Scenes/NightBazaar`): 44 × 44 m walled market; central street with 12 stalls; 4 shops; storage room with a working door; rooftop platform with ramp; cross alley; escape gate (closed); lantern poles + 4 street lights; 3 lantern shrines; 44 copyable props; baked NavMesh.
- **Bootstrap** now has a working "Play prototype" button.

Code:
- `Shift.Players`: `PlayerInputData` (network-ready: absolute yaw/pitch, held buttons, requested disguise), `ButtonEdges`, `IPlayerInputSource`, `PlayerRoot` (runs systems in order; can be stepped by Fusion later), `Interactor` (tap and hold interactions).
- `Shift.Movement`: `PlayerMotor` (walk/run by stick depth or Run, jump with coyote time, gravity, body-shape changes), `ThirdPersonCamera` (orbit, wall avoidance, sensitivity/invert), `MovementMath`, `MovementSettings` asset.
- `Shift.Disguise`: `DisguiseDefinition`, `DisguiseCatalog`, `DisguiseProp`, `DisguisePlacement` (box/capsule overlap, ground, NavMesh reachability), `DisguiseController` (cooldown, validation, body resize, slower movement, rotate, copy aimed prop, pop animation, puff particles, sound, vibration).
- `Shift.Maps`: `Door` (won't close on a player), `HoldStation` (hold 3 s; lantern shrine prototype for D3).
- `Shift.UI`: floating joystick, drag-to-look area (multi-touch), action buttons (jump, SHIFT/BACK with cooldown ring, USE with hold progress, rotate), disguise selector (10 + copy aimed prop), pause menu (sensitivity slider, invert look, vibration, leave), toasts, safe-area fitting, keyboard/mouse fallback.
- `Shift.Audio`: synthesised placeholder SFX (transform, door, click, chime, error).
- `Shift.SaveSystem`: `ControlSettings` (PlayerPrefs).

Not in Phase 2 (planned later): configurable button positions (Phase 6 layout editor), animations (Phase 5), real art and audio (Phase 5), ability button (Phase 4).

## Phase 3 — Multiplayer foundation ✅ (v0.3.0)

- **Topology: Host Mode** (decision D1). The host's device is the state authority; the same code can run as `GameMode.Server` on a dedicated server later.
- `Shift.Networking.Fusion` (the only assembly that references Photon, woven by Fusion):
  - `FusionNetworkService`: implements `INetworkService` and `ILobbyService`. Supports **create private room** (6-character code → session `shift-<CODE>`), **join by code**, **quick match** (`AutoHostOrClient` into visible rooms), host public room, and leave. Spawns a player per joining player and despawns players who leave. The host loads the Night Bazaar for everyone. Unplanned shutdowns return to the title screen with a message ("The host left the room", "Room not found", and so on).
  - `NetworkPlayer`: the host runs the **same `PlayerRoot` systems as offline** from each client's input; the owner predicts its own player. Motor velocity, grounded timer, previous buttons, disguise ID and cooldown tick are `[Networked]`, so prediction rolls back correctly. Disguise visuals and effects play from rendered state, so resimulation doesn't replay them. Name and ready state are set by RPC (sanitised on the host).
  - `SessionState`: room phase (Lobby / TeamsAssigned), team seed and room code. The host assigns teams with the shared `TeamAllocator`.
  - `LocalInputCollector`: per-frame touch and camera input → one `NetInput` per tick, without losing or doubling taps.
  - `AutoTestDriver` + `Tools/net-test.sh`: the automated two-instance test.
- UI: the title screen has **Create private room / Quick match / Join (code field) / Play offline**. In-match **lobby panel** shows the room code, player list (ready, host ★, teams), a Ready toggle, a host Start button (enabled when ≥ 2 players and everyone is ready) and Back to lobby. The menu's "Leave room" leaves the session; online, the menu doesn't pause.
- `SessionMode` + `OfflineOnly`: the offline prototype player is removed when the scene loads online.
- Fusion settings applied by setup: `Shift.Networking.Fusion` added to *AssembliesToWeave*, default player count 16.

Known limits (by design for this phase):
- **Doors and shrines are offline-only**; USE is hidden online until they're networked (Phase 4/5).
- **Host leaving ends the room** for everyone (no host migration; see ARCHITECTURE.md).
- **Reconnection is not implemented**: a dropped client returns to the title screen and can rejoin with the code.
- Starting a match only assigns teams; the match state machine (timer, capture, escape) is Phase 4.
- Hidden-information protection (Area of Interest, no identity on disguised props) is Phase 4.

## Open decisions
- **D2 match length**: default kept at 45 + 240 + 45 = 5 min 30 s (one field in `DefaultMatchSettings`).
- **D3 hider objectives**: lantern-shrine proposal awaiting your answer.

## Known gaps / environment
- No Android device connected yet; v0.1.0 and v0.2.0 APKs built but not run on a phone.
- Mac standalone build (`Tools/unity.sh mac`) is written but hasn't been run.
