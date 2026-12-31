# Development status

Last updated: 2026-12-31 (v0.10.0 cloud cosmetics, shelters and shoves; branch `cloud-cosmetics-shelters`, not released)

| Phase | State |
|---|---|
| 1 — Foundation | **Done**: Fusion 2.1.4 imported, compiles on Unity 6.6, live host session verified |
| 2 — Single-player prototype | **Done (v0.2.0)**: verified by automated tests and rendered screenshots; not yet run on a phone |
| 3 — Multiplayer foundation | **Done (v0.3.0)**: two-instance test passes against Photon Cloud; not yet tried on phones |
| 4 — Complete gameplay | **Done (v0.4.0)**: full match verified by the two-instance test; not yet tried on phones |
| 5 — Content | **Done (v0.5.0)**: map events, networked doors/shrines, 6 abilities, audio, animated character; verified by tests; Blender art and baked lighting added later (v0.7.x) |
| 6 — UI and progression | **Done (v0.6.0)**: all screens, settings, layout editor, rewards/levels/cosmetics; **local profile until PlayFab is connected** |
| 7 — Optimisation and release | **Done as far as possible without devices or keys (v0.7.0)**: performance, diagnostics, 12-player scale test, store assets, release AAB pipeline; **needs phones, an upload key and Play Console** |

## v0.10.0 — cloud cosmetics, shelters and shoves (not released)

### Skins and cosmetics in the cloud
- **Account**: the shared Baniantree account the games site uses (Firebase project gopinath-apps, Firestore `bt_players/{uid}`). Every install signs in silently as a **guest** (anonymous auth) on first launch; **Link Google** (Character screen) upgrades the guest on Android through the shared Credential Manager component (`Assets/Plugins/Android/BaniantreeSignIn.androidlib`, master copy android-wrappers/shared/signin). If that Google account already has a profile (another phone, the website), the app signs into it and merges this device's progress in. Returning Google users are signed back in without a tap.
- **What syncs**: owned cosmetics, the equipped loadout (colour, hat, trail, emote), XP/level, coins and every match stat, as one JSON string in `games.shift.save` (the site's per-game save slot, ≤ 8 KB; ours is ~0.5 KB). SHIFT only ever writes `games.shift` and the `updatedAt` server time; the site's XP, coins, trophies and name are untouched.
- **Offline-first**: the profile on the phone is always the working copy. Any change marks the save pending and syncs 4 s later; offline, it retries with back-off (15 s → 5 min), on app focus and on the next launch.
- **Conflicts**: read → merge → write with the document's `updateTime` as a precondition. Merge: counters by **max** (XP, coins earned, matches, wins, catches, survivals, escapes, shrines, taunts, shelters, shoves), owned items by **union**, loadout and name by **newest choice** (ties settled by content, so devices converge). A write that lost a race re-reads and merges again (up to 5 tries). Coins are now *earned − price of owned shop items*, so two devices buying different items both keep them (spending the same coins twice offline is the player's gain; the balance never goes below zero). Max-merging means progress made offline on two devices at the same time keeps the larger side of each counter, not the sum.
- **REST, no SDK**: `Shift.Cloud` talks to Identity Toolkit and Firestore with UnityWebRequest (Editor, Android and WebGL alike). The gopinath-apps web API key and web client ID are embedded like the web games do (public values; the site serves them to every browser). The Editor never talks to the live project: cloud saves only run in player builds or when an emulator host is set (`SHIFT_FIREBASE_EMULATOR` or tests).
- **Rules: no change needed.** Writes satisfy the live BANIANTREE ACCOUNT block as is (owner-only, allowed keys, `games` map ≤ 100, `updatedAt == request.time`), verified against the emulators with the BANIANTREE ACCOUNT block from baniantree-games (`firebase/bt.rules`; the live copy was not read). Nothing to deploy to Firebase.
- **To make Google sign-in work in a release**: register the app's package (`com.baniantreee.shift`) and its signing SHA-1 in the gopinath-apps Firebase project (for Play installs, Play's app-signing key). Guest sync needs nothing.
- **17 new cosmetics earned by play** (never sold): hats Paper boat, Marigold ring, Station cap, Tiffin stack, Kite topper; trails Chalk dust, Marigold petals, Rangoli sparks, Steam puffs, Confetti; emotes Cycle bell, Train whistle, Cuckoo, Fort, Coming through; colours Indigo dye, Jade. Unlocks: matches, wins, catches, survivals, escapes, shrines, taunts, shelters built, shoves landed. All made from shapes (no images, no people). Trails only draw while you're a visible person (never as a prop); emotes replace the taunt line and show when you land a shove.
- Character and Inventory have Colour / Hat / Trail / Emote tabs, progress on locked items, and a cloud card (status, Sync now, Link Google / Sign out). Older profiles migrate on load; festival gifts are no longer handed out on load (a v0.6 bug).

### Shelters and shoves
- **Shelter (hiders)**: BUILD (key B) stacks 2–4 copyable props within 5 m into a 2.2 × 1.95 m wall 1.15 m in front, with a sacking sheet; it blocks sight, the catch and the scanner's line like any wall for **8 s**, then the props go back. **2 charges per match**, 15 s apart, Hunt/Escape only, needs room on level ground (never on another player). Building is loud: scanners pick it up and seeker bots hear it.
- **Shove (seekers)**: SHOVE (key V) pushes active hiders in a 2.6 m, ±50° cone the seeker can see: 7 m/s knock-back that dies away in 0.5 s (~1.75 m), 2 s immunity, **8 s cooldown**. A shelter in the cone falls at once; a decoy pops. A shoved disguise slides, so it gives itself away.
- **Fairness bounds** (edit-mode test): shelters cover ≤ 10 % of a 4-minute hunt per hider, no back-to-back walls, a wall not a room; a shove is slower than a missed catch, shorter than the catch reach, and can't fling anyone.
- **Network**: same pattern as taunt/paint. `RPC_RequestShelter` / `RPC_RequestShove` go to the host, which checks the shared `ShelterRules`/`ShoveRules`, uses its own simulated aim (`LastInputYaw`) and writes networked state: the shelter (serial, props packed as indices into `PropRegistry`, centre, yaw, expiry tick, knocked flag) on the builder's `NetworkPlayer`, and the knock-back as a networked, rolled-back `PushVelocity` fed into `PlayerMotor`. Every peer builds the wall from the same props in `Render` (`SyncShelter`); the host builds its copy immediately so its capture check sees it that tick. Protocol bumped to **`shelter1`** (also carries trail and emote IDs).
- **Bots**: hider bots build a wall towards a seeker who can see them and is 1.6–8 m away (often when exposed, rarely when disguised and unnoticed), then slip away behind it; seeker bots knock down shelters in reach, follow the noise of one going up, and shove still props that acted suspiciously. A shared `UsageLearner` (moving success rate) scales how keen they are on each move across rounds.

### Not verified
- Nothing ran on a phone, and Photon Fusion still isn't on this machine: the networked shelter/shove/cosmetics code compiled against the API stub only. Run `Tools/net-test.sh` and `Tools/scale-test.sh` with the real SDK before release.
- Google sign-in (Credential Manager) built into the APK but was never run; it needs the package/SHA registration above. The live Firebase project was never contacted (all cloud tests use the emulators).

## v0.9.0 — more maps

The Play Store comparison row "Many maps" (Hide Online, Chameleon) is now **Y**.

| Map | Theme | Layout highlights | Props | Lights (point) |
|---|---|---|---|---|
| Night Bazaar (unchanged) | Night market | Stall street, shops, storage room, rooftop terrace | 44 | 4 + shrines |
| Temple Courtyard | Dusk, sandstone | Pillared hall on the gate path, east/west cloisters, stepped tank, lamp store (door), gopuram terrace | 44 | 6 + shrines + room |
| Railway Station | Night, platforms | Parked two-carriage train with a 3 m gap, ticket office (door), 3.2 m footbridge over the line, waiting shelter, station shops | 39 | 6 + shrines + room |
| Beach Boardwalk | Sunset | Six beach huts with lanes behind, upturned boats, umbrellas, snack carts on the boardwalk, changing rooms (door), 3 m lifeguard tower | 39 | 5 + shrines + room |
| School Yard | Evening | Two classroom blocks, a library and canteen mid-yard (added after the sight-line test found the yard too open), staff room (door), stage, climbing frame with slide, bike shed, court, tree planters | 42 | 5 + shrines + room |

- **Built from one kit** (`Editor/MapBuilder.cs`, SHIFT ▸ Build Maps / `Tools/unity.sh maps`): same rules as the Night Bazaar, so match code, bots and festival decorations work unchanged: gate on the north wall, spawn in the south facing north, three shrines, a door, 8 movable cover units for the "moving stalls" event (they slide along the map's own axis), four restricted-zone centres, dimmable lights. Baked NavMesh, baked lighting (512 px lightmaps) and light probes, merged meshes (one per material per group). No people images anywhere: everything is geometry.
- **Map picker**: Play ▸ *Map: … >* opens a thumbnail grid (3 + 2, fits 4:3 tablets to 20:9 phones). The pick (saved on the phone) drives solo play, free roam and rooms you host; *Create room* shows it with *Change map*.
- **Online votes and rotation**: in the lobby a *Vote: next map* panel sits beside the player list. Each player taps a map (tap again to clear); counts update live. If the votes favour another map, the host's button reads **Go to map** and moves the room there (everyone reloads into that map's lobby; ready flags reset). When a match's results end, the votes, or in public quick-match rooms the rotation, pick the next map. Ties go to the tied map that comes next in rotation. Votes are host-validated and cleared after each match.
- **Protocol**: `NetworkPlayer.MapVote` (networked byte) and `RPC_VoteMap` are new, and rooms can now be on scenes older builds don't have. So the build appends **`-maps1`** to Photon's AppVersion: v0.9 players only ever meet v0.9 players (quick match and room codes alike); older builds keep working among themselves. **No server or rules deploy is needed**: Photon Cloud separates the pools by AppVersion on its own, and there is no backend yet. When the Fusion SDK is back on the build machine, run `Tools/net-test.sh` and `Tools/scale-test.sh` to exercise the vote/move flow over real Photon.
- **Bots on every map**: no map-specific code. The new play-mode tests run a full round with 7 bots on each map. Doorways got `NavMeshLink`s (a 1.2 m doorway is narrower than the agent clearance), which also fixes the Night Bazaar's storage room, unreachable for bots until now (scene change is one added object).
- **Fix**: scan rings / pings (`Fx`) no longer throw if the scene changes mid-effect (map change, leaving a match).
- **Performance**: every new map renders less than the Night Bazaar from its busiest views (≤ 68k triangles and ≤ 311 draw submissions before batching vs the bazaar's 136k / 383; budget 150k / 400). ≤ 16 point lights, none with shadows. On-device profiling is still needed.
- Version 0.9.0 (code 14).

### Not verified
- Nothing has run on a phone. Map votes and the host moving the room were compile-checked against the Fusion API stub only (the SDK still isn't on this machine): the two-instance and scale tests weren't run, and no APK was built from a real Fusion import.

## v0.8.0 — feature gaps

A Play Store comparison with Hide Online: Prop Hunt, Hide 'N Seek! and Chameleon listed features SHIFT lacked. Status after this version:

| Feature | Before | Now | Notes |
|---|---|---|---|
| Match with strangers | P | **P** | Quick match exists; still an early build, never tested between phones |
| Play solo offline | P | **Y** | Full offline match against AI hiders and seekers |
| Taunt the hunters | N | **Y** | Online (host-checked) and solo |
| Chat and stickers | N | **Y** | Quick chat: 10 preset phrases + 6 stickers, online and solo |
| Paint yourself to blend in | N | **Y** | Online (host-checked) and solo |
| Holiday events and gifts | N | **Y** | Pongal and Diwali decorations, theme and a free gift |
| Skins and cosmetics | P | **P** | 14 cosmetics now, still saved on the phone only: no backend exists yet (PlayFab not connected), so no cloud save |
| Many maps | N | **Y** (v0.9.0) | Five maps: Night Bazaar + Temple Courtyard, Railway Station, Beach Boardwalk, School Yard; map picker, lobby votes and rotation. See [v0.9.0](#v090--more-maps) |
| Build shelters and push others | N | **N** | Different genre, left out on purpose |

### Solo play against bots (`Shift.Bots`)
- **Play ▸ Play solo vs bots**, with 3/5/7/9 bots and a role choice (random / hider / seeker). *Free roam* keeps the old practice mode.
- `SoloMatch` stands in for the host on one device: it runs the shared `MatchPhaseMachine`, `WinEvaluator`, `TeamAllocator` (same seeker bands), `MapEventSchedule`, capture reach and line rules, suspicion cues, Echo Scan and `RewardRules`, and implements the HUD's `IMatchView` and `IMatchActions` and the map's `IMapAuthority` (doors, shrines with objective credit). Rounds repeat (results → next round), and the player is rewarded each round.
- Offline abilities: seekers have the **Echo Scanner**, hiders a **Speed Boost**.
- `RoleInputFilter` applies the online role rules to the player's input (seekers frozen while hiders hide, only hiders disguise, only seekers catch).
- **Bots** are clones of the scene's player driven by `BotBrain`, an `IPlayerInputSource`, so they use the same `PlayerMotor`/`DisguiseController` as people. They walk the baked NavMesh (`NavMesh.CalculatePath`, recomputed only on a new goal or when stuck; they press USE on doors when stuck).
  - Hiders run to a market prop, disguise as the same prop next to it (falling back to other disguises if there's no room), sometimes paint, sometimes taunt when seekers are far, slide away if a seeker gets very close, and most break for the gate when it opens.
  - Seekers patrol likely hiding spots, chase anyone they see moving or in human form, follow taunts and scan pings, grab at still props next to them (more likely if the hider was recently suspicious, less if painted), and sometimes grab a real prop by mistake. During the escape phase half of them guard the gate.
  - Thinking runs five times a second, staggered. Performance on phones isn't measured yet.
- The map scenes are unchanged: the solo match, bots and festival decorations are created at runtime.

### Taunts
- A **TAUNT** button for hiders during the hunt and escape (key T): a slide whistle heard up to 32 m, sparks and a bouncing emote ("Catch me!", "Over here!"…) above the hider for 2.5 s. 20 s cooldown.
- **+20 XP and +2 coins per taunt, for up to 5 taunts a match** (`RewardRules`, `TauntRules`). Online the host checks role, phase and cooldown, counts taunts (host-only, like objectives) and marks the hider suspicious for scanners. Solo, seeker bots hear it and investigate.

### Quick chat and stickers
- **CHAT** button (top-right) opens 10 preset phrases and 6 stickers (GG, LOL, WOW, ?!, <3, ZZZ). Messages show for 7 s in a feed on the left (last 4).
- Only a message **ID** is sent (`QuickChat`); there's no text field anywhere, so nothing needs moderating. The host checks the ID and rate-limits each player (one message per 1.5 s) before relaying it to everyone. Solo, bots sometimes answer ("Good luck!", "GG").

### Paint-to-blend
- A **PAINT** button for disguised hiders (key P): the prop takes the colour of the surface under it (80% blend), 12 s cooldown. Changing disguise or turning back washes it off.
- `DisguisePaint` reads the surface's material colour (its albedo, so the prop is lit like everything else): the smallest visual whose top is at the hit height, else the collider's own renderer. One raycast and a list scan per paint; no textures read, nothing rendered.
- Online the host samples and stores the colour in a networked int (`PaintRgb`); every peer tints the worn prop with a `MaterialPropertyBlock`. Like the disguise ID, the paint is visible to everyone.

### Festivals (Pongal, Diwali)
- `SeasonalCalendar`: Pongal 13–17 January; Diwali from a date table (2025–2032), three days before to two after the main day. `-shiftFestival=diwali|pongal` forces one.
- **Decorations** (`SeasonalDecor`), added at runtime on any map: Diwali has diyas round the shrines, at the spawn and along the gate approach, a rangoli and a marigold garland over the gate; Pongal has kolams, Pongal pots with turmeric leaves and sugarcane at the gate. Low-poly lathed meshes in the market's flat-colour style, merged to one mesh per colour (≤ 7 draws, < 6k triangles), no colliders, no shadows.
- **Theme**: a festival banner on the home screen and a warmer menu glow. Settings ▸ *Festival decorations* turns decorations and theme off.
- **Gift**: claim it free on the home screen while the festival is on: **Turmeric** body colour (Pongal) or **Diya halo** hat (Diwali). Gifts can't be bought; they show in the inventory as festival gifts. They sync to other players like any cosmetic.

### Other changes
- `Fx` moved from the Fusion assembly to `Shift.Disguise` so the solo match can use the same effects.
- `MapEventDirector.ExternallyDriven`: the solo match fires events on the match schedule instead of the free-roam demo timer.
- Version 0.8.0 (code 13).

### Not verified
- Nothing in v0.8.0 has run on a phone. Bot, taunt, chat and paint networking were compile-checked only (see TESTING.md): the Photon Fusion SDK isn't in this repo or on the machine that made this change, so the Fusion assembly was built against an API stub, and the two-instance and scale tests weren't run. No APK was built for the same reason.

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

## Phase 4 — Complete gameplay ✅ (v0.4.0)

Defaults used while D2/D3 are open: match **45 s hide + 4 min hunt + 45 s escape = 5 min 30 s**; the **gate opens at the escape phase**. Shrines stay an offline prototype (objectives aren't networked yet).

- **Match flow** (host, `SessionState`): Start → teams (`TeamAllocator`; fewest past seeker turns first) → every player reset and lined up → **Hiding → Hunting → Escape → Results → back to lobby** on the shared `MatchPhaseMachine`. Phase, phase ticks, outcome and reason are networked; clients only display them.
- **Roles** (`NetworkPlayer.ApplyRoleRules`, applied by the host and predicted by clients): seekers are **frozen and blindfolded** while hiders hide; only hiders disguise or rotate; only seekers catch; abilities only during the match.
- **Capture** (host only): the host rebuilds the seeker's crosshair ray from their yaw/pitch (`AimMath`), sphere-casts, and accepts the first player hit if it's an active hider within **3 m** of the seeker's body, not behind a wall and not through smoke. One-shot per target (captured players leave the field). A wrong guess locks out for 1.5 s. Clients never submit hits.
- **Escape** (host only): during the escape phase the gate bars drop and a hider entering the courtyard zone behind the gate escapes.
- **Win rules** (shared `WinEvaluator`): an escape → hiders win; everyone caught → seekers win; escape timer ends → seekers win; a team emptied by leaving → the other team wins.
- **Detection** (`Shift.Detection`): the host notes each hider's suspicious actions (running, jumping, moving while disguised, transforming) in a **host-only** `SuspicionTracker` that is never replicated. **Echo Scanner** (seeker, 15 s cooldown, 10 m radius): everyone sees and hears the pulse; only the scanning seeker gets pings, placed at a **random point within 1.5 m** of recently suspicious hiders. Still hiders aren't revealed. No player IDs are sent.
- **Smoke Bomb** (hider, 25 s cooldown, 6 s, 2.6 m): a networked smoke cloud everyone sees; the host refuses captures whose line passes through it.
- **Abilities** are data (`ScriptableObjects/Abilities`: EchoScanner, SmokeBomb, AbilitySet with capture/suspicion tuning). Decoy, Speed Boost, Freeze Trap and Motion Detector have enum slots for later.
- **Spectating**: caught and escaped players lose their body and collisions and watch **seekers only** (tap to switch), so spectating can't be used to find hidden players.
- **HUD**: phase + clock, role and "N of M hiders left", CATCH button + crosshair (seekers), ability button with cooldown ring, seeker blindfold with countdown, phase toasts and buzz, spectate bar, results panel (outcome, reason, every player's team and fate, countdown back to the lobby). The lobby panel hides during matches.
- **Map**: walled exit courtyard behind the gate with a glowing escape zone and a beacon that lights when the gate opens.
- **Tests**: fast-match mode (`-shiftFastMatch`: 4 s / 25 s / 12 s / 4 s) for the two-instance test.

Hidden-information limits in Host Mode (to fix before a public competitive release, Phase 7):
- Every client still receives every player's transform and team (Fusion replicates them); a modified client could locate disguised players. Area of Interest and dedicated servers are the planned mitigation.
- Disguise IDs are replicated (needed to draw the prop). They don't reveal which props are players by themselves, but combined with the above they do.

## Phase 5 — Content ✅ (v0.5.0)

- **Dynamic map events** (`MapEventDirector`, every 60 s of the hunt, 5 s warning with beeps and an on-screen countdown):
  - **Lighting shift**: street lights flicker and dim to 18% (moonlight too), or come back.
  - **Moving stalls**: the 12 stalls slide 1.2 m in alternate directions with the props beside them, opening some gaps and closing others (the cross alley narrows to 1.6 m). When they settle, the host moves anyone left inside geometry to the nearest walkable spot.
  - **Door shift**: doors flip, except a door with a player in its swing, which stays open.
  - **Restricted zone**: a red-lit area (storage room → café → rooftop → east alley). Hiders standing in it count as suspicious, so scanners find them.
  - Which event happens is a pure function of (index, match seed): the host networks only how many have fired, and every peer plays the same one. Late joiners catch up instantly. Offline, the director cycles events by itself.
- **Networked doors and shrines**: `DoorMask` / `ShrineMask` on `SessionState`. Interactions run in the simulation, but only the host's request changes the mask (`MapNet.Authority`), so prediction can't desync them. Shrines are counted in the HUD ("shrines 1/3"). D3 isn't decided yet, so they don't affect winning.
- **All six abilities** with a lobby **loadout picker** (one per team, chosen before the match):
  - Seeker: **Echo Scanner**, **Freeze Trap** (placed, arms after 1 s, freezes the first hider for 3 s, visible to seekers only), **Motion Detector** (placed, 5 m, tells its owner "motion near your sensor" without saying who or where exactly, seekers only).
  - Hider: **Smoke Bomb**, **Decoy** (a copy of your current disguise shuffles 4 m forward and sits for 15 s; grabbing it wastes the seeker's catch, and scanners see it while it moves), **Speed Boost** (×1.6 for 3 s, counts as running).
- **Audio** (all synthesised until real recordings): looping market ambience, footsteps (louder running), prop scrapes when moving disguised, jump and landing, map-warning beeps, phase horns, victory and defeat stingers, plus the existing transform, scan, capture and door sounds. Master volume slider in the menu.
- **Character**: a stylized market runner modelled in **Blender from a script** (`Blender/make_character.py`: bean body, round face with eyes, cap, vendor scarf, mitten hands, shoes; about 1,300 faces), imported as FBX. `CharacterBuilder` generates **9 animation clips** from the rest pose (idle, walk, run, jump, fall, capture lunge, victory hop, defeat slump, transform pop) and an **Animator Controller** with a speed blend tree and jump/fall/action/outcome states. `CharacterAnimator` drives it from actual motion, so it works for remote players too. Each player gets a body colour from an 8-colour palette.
- **Art pass**: festoon light strings with coloured bulbs across the street, warmer ambient light.

Every piece of map geometry is now a Blender model; the only primitive-built objects left are the shrines' plinths, the street paving strip and the ground.

### Baked lighting (v0.7.5)
- The map build now bakes lighting (`ContentBuilder.BakeLighting`, about 8 s on the GPU lightmapper, CPU fallback) into one 1024² lightmap plus 582 light probes. Settings live in `Scenes/NightBazaar/NightBazaarLighting.lighting`.
- **Baked:** bounce light, ambient occlusion (contact shadows at wall bases, under the terrace and stalls), and the glow of emissive surfaces: lantern bulbs, shop windows and the escape courtyard glow.
- **Still realtime:** every light a map event changes (street lights, shrine glows, the gate beacon, the restricted-zone light). The moon is **Mixed (Baked Indirect)**: its direct light and shadows stay realtime, so the lighting-shift event still dims it; only its bounce is baked and doesn't dim.
- **Lightmapped:** walls, shops, terrace, gate arch and courtyard, lantern strings, ground. **Light probes:** players, disguise props, stalls (they move) and doors. Props deliberately use probes, the same as a disguised player, so the lighting can't give a hider away (a test checks this).
- Indirect intensity is raised (×2, lighter AO) so the overall brightness matches the old realtime ambient.
- Draw count is unchanged (lightmaps add no draws). Render budget: 136k triangles, 383 submissions.
- `Tools/unity.sh setup` no longer passes `-nographics`, because the GPU lightmapper needs a graphics device.

### Art polish (v0.7.4): Blender rooftop terrace, ramp and storage roof
- `Blender/make_terrace.py` → `Art/Environment/ShiftTerrace.fbx`, modelled in map axes and placed with a 180° turn that cancels the FBX axis conversion:
  - **Terrace** (1,048 faces): stone retaining walls with course bands and buttress piers (only 6 cm proud, so no invisible clipping), coping, a plank deck, wooden railings on the east and north edges leaving the **gap exactly where the ramp lands**, and lanterns on the posts either side of it.
  - **Ramp** (250 faces): stringers, planks and grip cleats, placed with the collider's own tilt.
  - **Storage roof** (138 faces): tile ridges, fascia boards, a hatch and a vent pipe.
- Colliders are unchanged. A test checks the deck is still walkable at 2.4 m. Render budget: **136k triangles, 383 submissions** (budget 150k / 400).

### Art polish (v0.7.3): Blender shops, walls and escape gate
- `Blender/make_town.py` → `Art/Environment/ShiftTown.fbx`:
  - **Shop** (377 faces): stone plinth, plaster walls in a timber frame with braces, plank door with step, shuttered window, side windows, **gable tile roof** with ridge cap and chimney. Windows glow warm at night.
  - **Wall section** (4 m, decorated both sides): stone base course with blocks, plaster body, half pilasters (adjacent sections form full pilasters), timber band, coping. `SkinWall` tiles and scales it to every wall: perimeter, north wall halves, storage room and exit courtyard.
  - **Escape gate**: stone pillars with bases, capitals and finials; wall lanterns; a **voussoir arch with a keystone**.
  - **Gate bars**: 17 spear-tipped iron bars, rails and rings.
- Every collider is unchanged (box colliders kept, rendering removed). The bars' collider and model sit in one unscaled group that the gate toggles, so opening the gate removes both.
- Render budget after merging the four shops into one static group and dropping shadow passes for glowing windows and doors: **133k triangles, 379 submissions** (budget 150k / 400).

### Art polish (v0.7.2): Blender market stalls and lamp posts
- `Blender/make_market.py` → `Art/Environment/ShiftMarket.fbx`:
  - **Market stall** (1,370 faces): plank-fronted counter with an overhanging top, plinth and rail; sloped posts; a **striped, sagging awning with a scalloped valance**; produce crates and a sack on the counter.
  - **Street lamp post** (313 faces): base, tapered iron post, collar, **caged glass globe** and finial.
- All 12 stalls and 14 lamp posts use them. Each stall's awning keeps its own colour, and stalls alternate oranges and apples. **Collision is unchanged**: the counter, posts and awning keep their box colliders with the rendering removed, so movement, disguise checks and the moving-stall event behave exactly as before. Stalls face the street (west stalls look east, east stalls west).
- Render budget held: **105k triangles, 389 submissions** in the busiest view (budget 150k / 400), after turning off shadow passes for the small goods and white stripes and letting each stall's goods share one material.

### Art polish (v0.7.1): Blender props
- All **10 disguise props are modelled in Blender from a script** (`Blender/make_props.py` → `Art/Objects/ShiftProps.fbx`):
  - barrel: bulging staves, iron hoops, plank lid
  - small and large cardboard boxes: lids and tape
  - chair: tapered legs, slatted back, brace
  - small table: bevelled top, apron, tapered legs, brace
  - plant pot: rimmed clay pot, soil, low-poly foliage
  - fruit basket: woven rim and band, oranges, apples, limes
  - hexagonal lantern: frame, glowing glass, handle
  - slatted crate: corner posts, diagonal braces
  - lathe-turned vase: gold bands
- 50–735 faces each, one part per material, every prop **inside its gameplay box** (checked in Blender and by `PropArtTests`).
- `ContentBuilder` builds the disguise prefabs from these meshes (falling back to primitives if the model is missing), so the 44 market props and worn disguises all use them. Render budget after the change: 78k triangles, 369 submissions (budget 150k / 400).

## Phase 6 — UI and progression ✅ (v0.6.0)

**Screens (brief §12)**, all built in code on the shared design system (`UiTheme`, `UiSprites`, `UiFactory`):

| # | Screen | Where |
|---|---|---|
| 1 | Splash (once per launch) | `MenuApp` |
| 2 | Login: first-run name, play as guest | `MenuApp` |
| 3 | Home: name, level, XP bar, coins, turning 3D character preview, PLAY, shortcuts | `MenuApp` |
| 4 | Play: quick match, private room, join, practice offline | `MenuApp` |
| 5 | Public matchmaking: spinner, elapsed time, cancel | `MenuApp` |
| 6 | Create private room: player count | `MenuApp` |
| 7 | Join room: code entry | `MenuApp` |
| 8 | Waiting lobby: room code, players, ready, loadouts, start | `GameHud` lobby panel |
| 9 | Character selection: colours and hats with live preview | `MenuApp` |
| 10 | Map selection: Night Bazaar card (the only map) | inside Create room |
| 11 | Match loading | `MenuApp` |
| 12/13 | Hider / seeker HUD | `GameHud` (role-specific controls) |
| 14 | Pause / menu (+ edit button layout) | `GameHud` |
| 15 | Match results (+ XP/coins earned, level up) | `GameHud` |
| 16 | Player profile: stats | `MenuApp` |
| 17 | Inventory / shop: buy and equip cosmetics | `MenuApp` |
| 18 | Leaderboard: players met on this device, by wins | `MenuApp` |
| 19 | Settings: sensitivity, volume, invert, vibration, reset layout, graphics tier, name | `MenuApp` |

- The Android back button (Escape) goes back a screen.
- **Configurable button positions**: from the in-game menu choose *Edit button layout*, drag any action button, then *Done*. Positions are saved (`ControlLayout`), and *Reset* restores the defaults (also in Settings).
- **Graphics tiers** (`GraphicsPrefs`): Low (30 fps, 75% resolution, no shadows), Medium (60 fps, 90%, 20 m shadows), High (60 fps, 100%, 35 m shadows). The first launch picks a tier from device memory.
- **Progression** (`Shift.Economy`):
  - Rewards per brief §13: 50 XP for taking part, +100 for surviving, +150 for escaping, +60 per capture, +40 per objective, +75 for a win. Coins: 10 for finishing, +5 per capture, +10 for an escape, +15 for a win.
  - Level curve: 200 + 100·(level−1) XP.
  - Profile: ID, name, level, XP, coins, matches played and won, catches, survivals, escapes, objectives, owned and equipped cosmetics.
  - 12 cosmetics (8 colours, 4 hats; prices and level gates). Equipped looks sync to everyone (sanitised on the host) and show on the menu preview and the offline player.
- **Who awards rewards**: the **host** computes each player's performance and reward with the shared rules when results begin and sends it to that player. Clients never compute or submit their own rewards. Each match has an ID, so a repeated grant can't pay twice. Objectives credit the hider who lit the shrine.
- **Storage**: `ProfileStore` saves JSON with an HMAC keyed to the device, writes atomically and keeps a backup. Hand edits and profiles copied from another device are rejected. **This deters tampering but isn't a trusted backend**: a modified client could still change its own local profile. **PlayFab integration (server-side grants, accounts, global leaderboard) needs a PlayFab title ID**, and the code is shaped for it (`IProgressionService`, `IsTrustedBackend`).

## Phase 7 — Optimisation and release (v0.7.0)

Done:
- **Draw calls**: generated props, stalls, lanterns, festoons and the gate are merged into one mesh per material at content build time (`MeshMerge`). The busiest view went from 445 visible renderers and 890 submissions to **176 / 345**, at **79k triangles** (budget 150k). This is enforced by `PerformanceBudgetTests` (`Logs/render-budget.csv`).
- **Object pooling**: all 3D sounds (footsteps, effects) go through a 24-voice `AudioPool`, so nothing is allocated per sound. Physics queries were already non-allocating; the HUD timer only rebuilds its text when the second changes.
- **Thermal and battery**: `FrameRateGovernor` (players only) lowers the graphics tier for the session after 10 s below 80% of the frame-rate target. Low tier = 30 fps. The screen stays awake only during online sessions.
- **App lifecycle**: offline, backgrounding opens the pause menu. Online, Fusion keeps the session (`runInBackground`).
- **Diagnostics**: `Diagnostics` keeps recent log lines and writes an on-device report (device, OS, GPU, exception, breadcrumbs; last 5 kept; rate-limited) on any unhandled exception. `ExceptionCaptured` is the hook for Crashlytics.
- **Robustness found by testing**: a failed profile save threw and skipped the reward bookkeeping (seen when several game copies shared one profile file). Saves now use unique temp files, never throw, and rewards are recorded before storage.
- **Scale test** (`Tools/scale-test.sh N`): a host plus N−1 headless bot clients through Photon Cloud. **Passed with 6, 8 and 12 players**: all joined and readied; teams per band (2/4, 2/6, 3/9); a full fast match with map events; everyone rewarded; back to the lobby. The host ran at 58–60 fps with up to 12 game copies on one Mac.
- **Store assets**: app icon (set as the player icon) and feature graphic rendered from game assets (`Tools/unity.sh storeart`), plus screenshots. `Docs/STORE_LISTING.md`, `Docs/PRIVACY_POLICY.md`, `Docs/RELEASE.md` (build, signing, pre-launch checklist, Data Safety answers).
- **Release build**: `Tools/unity.sh aab` builds a release Android App Bundle (IL2CPP, ARM64, 37 MB) and signs it with the upload key from `SHIFT_KEYSTORE_*` environment variables. Passwords are cleared from ProjectSettings afterwards. The current AAB is **debug-signed** (no upload key yet) and named `-unsigned-debugkey`.

Not possible from here (needs you or hardware):
- Android device testing (screens, performance tiers, thermal, Wi-Fi vs mobile data, background/foreground, reconnection); the checklist is in TESTING.md and RELEASE.md.
- An upload keystore, Play Console listing, content rating and internal-testing upload.
- Firebase (`google-services.json`) for Crashlytics/Analytics, PlayFab title for trusted progression.
- Dedicated servers and Area of Interest before a public competitive release (see RELEASE.md).

## Open decisions
- **D2 match length**: default kept at 45 + 240 + 45 = 5 min 30 s (one field in `DefaultMatchSettings`).
- **D3 hider objectives**: lantern shrines are implemented and give XP (+40 each); whether they should also be required to open the gate is still your call.
- **PlayFab**: needs a title ID (and a secret key for CloudScript, which never goes in the client) to move progression to a trusted backend.

## Known gaps / environment
- No Android device connected yet; v0.1.0 and v0.2.0 APKs built but not run on a phone.
- Mac standalone build (`Tools/unity.sh mac`) is written but hasn't been run.
