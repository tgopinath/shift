# SHIFT — Architecture

## Principles
1. **Rules are plain C#.** Match flow, team picks, win conditions, cooldowns and map-event timing live in `Shift.Match` / `Shift.Core` with no Photon and no scene dependencies, so they're unit-tested in milliseconds.
2. **One authority.** In Host Mode the host (later a dedicated server) runs the rules and writes results to networked state. Clients send input and requests, never outcomes.
3. **Everything ticks.** Timers are in simulation ticks (`TickCooldown`, `MatchPhaseMachine`), not wall-clock time, so every peer agrees on the state.
4. **Interfaces at the seams.** UI talks to `INetworkService`, not Photon. Backends (PlayFab) sit behind `IBackendService`. `Services` is the registry.
5. **Config in ScriptableObjects.** `MatchSettings` today; disguises, abilities and maps follow.

## Assemblies and dependencies

```mermaid
flowchart LR
  Core[Shift.Core]
  Match[Shift.Match] --> Core
  Net[Shift.Networking] --> Core
  Net --> Match
  UI[Shift.UI] --> Core
  UI --> Match
  UI --> Net
  Editor[Shift.Editor] --> UI
  Editor --> Match
  TestsE[Tests.EditMode] --> Core & Match & Net
  TestsP[Tests.PlayMode] --> UI
  Fusion[(Photon Fusion 2.1<br/>milestone 1.2)] -.-> Net
```

Later assemblies (Players, Movement, Disguise, Detection, Abilities, Maps, Economy, Audio, SaveSystem) depend on Core and Match. Only `Shift.Networking` and the networked behaviours will reference Fusion.

## Layers

```mermaid
flowchart TB
  UI[UI: screens, HUD, touch controls] --> APP[Application: match flow, matchmaking, settings]
  APP --> NETI[INetworkService]
  NETI --> FUS[Fusion adapter: NetworkRunner, callbacks]
  NETI --> OFF[OfflineNetworkService]
  APP --> RULES[Rules: TeamAllocator, MatchPhaseMachine, WinEvaluator, MapEventSchedule]
  FUS --> NB[Networked behaviours: MatchState, PlayerState, DisguiseState, AbilityState]
  NB --> RULES
  RULES --> CFG[ScriptableObjects: MatchSettings, …]
```

## Authority model (Host Mode)

| State | Written by | Clients |
|---|---|---|
| Match phase, phase start/end tick, outcome | Host (`MatchPhaseMachine` → `MatchState`) | Read; rebuild with `Restore()` |
| Team per player | Host (`TeamAllocator`, seeded) | Read |
| Movement | Host simulates client input; client predicts its own player | Send input |
| Disguise ID / rotation | Host, after placement validation | Request |
| Ability cooldowns | Host (`TickCooldown` / Fusion `TickTimer`) | Request activation |
| Capture | Host only, one-shot per target | Request |
| Escape, victory | Host only (`WinEvaluator`) | Never submit |
| Rewards (XP/coins) | Backend (PlayFab CloudScript) from host-reported results | Read |

### Hidden information
A disguised hider is replicated to seekers as a prop (disguise ID + transform), with no player flag or name. Fusion Area of Interest limits what far-away clients receive. The Echo Scanner runs on the host and returns only fuzzed suspicion pulses. Debug overlays are behind `SHIFT_DEBUG` and stripped from release builds.

## Match flow

```mermaid
stateDiagram-v2
  [*] --> Lobby
  Lobby --> Loading: host starts, all ready
  Loading --> Hiding: all loaded (or timeout)
  Hiding --> Hunting: 45 s
  Hunting --> Escape: 240 s
  Hiding --> Results: all seekers left
  Hunting --> Results: all hiders captured or left / all seekers left
  Escape --> Results: hider escaped / all captured / 45 s expired
  Results --> Lobby: 10 s
```

Lobby and loading belong to the session layer. `MatchPhaseMachine` covers Hiding → Results. Phase changes are anchored to the planned end tick, so a late tick never stretches the clock.

**Outcome rules** (`WinEvaluator`, checked in this order):
1. Any hider escaped → **hiders win**.
2. No hiders left: if any were captured → **seekers win (all captured)**; otherwise **seekers win (hiders left)**.
3. No seekers connected → **hiders win (seekers left)**. *This rule isn't in the brief; added so a match can't hang.*
4. Escape phase timer ran out → **seekers win**.

## Teams
`MatchSettings.seekerBands`: from 2 players → 1 seeker, 5 → 2, 11 → 3, 21 → 4 (matches the brief: 10→2, 16→3, 20→3, 30→4). At least one hider is always left. Seekers are chosen from those who have been seekers least, with ties broken by a seeded `DeterministicRandom`.

## Map events
`MapEventSchedule`: event *i* fires at huntingStart + (i+1) × 60 s for every slot strictly before hunting ends, which gives 3 events in a 4-minute hunt. The host stores the last fired index in networked state, and `TryGetDue` only returns the next index, so an event can't run twice and a stalled host catches up in order. Event order comes from a seeded shuffle with no back-to-back repeats. Each event has a 5 s warning window (`IsWarning`).

## Session API
`INetworkService`: `HostPrivateAsync`, `HostPublicAsync`, `JoinByCodeAsync`, `QuickMatchAsync`, `LeaveAsync`, with `Status`, `Role` and `IsAuthority`. Private rooms use 6-character `RoomCode`s with no look-alike characters, mapped to Photon session names `shift-<CODE>`.

## Shared vs Host mode
Host Mode was chosen (2026-12-14) because Photon documents Shared → Server as a near-rewrite, and Shared Mode gives every client authority over its own player, which breaks hidden-identity and anti-cheat goals. Host Mode code runs unchanged as `GameMode.Server` on a dedicated server. In the MVP, if the host disconnects the match ends and players return to the menu.
