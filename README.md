# SHIFT

*Hide. Disguise. Move. Survive.*

A 3D multiplayer prop-hunt game for Android: hiders disguise themselves as objects in a night market that rearranges itself every minute, and seekers hunt them down.

- Engine: Unity **6000.6.12f1**, URP, C#
- Multiplayer: Photon Fusion 2.1, **Host Mode**. One player's device is the authority; the same code runs on a dedicated server later.
- Target: Android 8.0+ (API 26), ARM64, IL2CPP

Current state: **Phase 2 (single-player prototype, v0.2.0)**. Walk the greybox Night Bazaar, disguise as 10 props, open doors and light shrines. No multiplayer yet. See [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md).

## Controls

| Action | Touch | Keyboard / mouse (Editor) |
|---|---|---|
| Move / run | Left thumb (push to the edge to run) | WASD, Shift to run |
| Look | Drag on the right side | Hold right mouse button and drag |
| Jump | JUMP | Space |
| Disguise | SHIFT → pick an object, or aim at a prop and **Copy** | F opens the menu; 1–0 pick directly |
| Change back | BACK (the SHIFT button while disguised) | X |
| Rotate disguise | < > | Q / R |
| Use (door, shrine) | USE (hold for shrines) | E |
| Menu | II (top-left) | Esc |

## Setup

1. Install **Unity Hub** and editor **6000.6.12f1** with the **Android Build Support** module (it includes OpenJDK, SDK and NDK).
2. Install **Git LFS**, then run `git lfs install` once.
3. Clone and open the folder in Unity Hub (Add ▸ Add project from disk).
4. Photon (from milestone 1.2): import the Fusion 2.1 SDK package and paste your **Fusion App ID** into `Assets/Photon/Fusion/Resources/PhotonAppSettings.asset`. That file is git-ignored; never commit it.
5. Menu **SHIFT ▸ Setup Project** re-applies player settings and regenerates layers, the 10 disguise props, the player prefab, the Bootstrap scene and the Night Bazaar greybox (with NavMesh). Generated assets are overwritten in place.

## Command line

```bash
Tools/unity.sh setup     # player settings, default assets, Bootstrap scene
Tools/unity.sh test      # edit-mode tests   -> Logs/tests.xml
Tools/unity.sh playtest  # play-mode tests   -> Logs/playtests.xml
Tools/unity.sh apk       # Builds/Android/SHIFT-<version>-dev.apk
Tools/unity.sh shots     # map review renders -> Logs/shots/*.png
Tools/unity.sh mac       # Builds/Mac/SHIFT.app, a second player for local multiplayer tests
```

Close the Unity Editor before running these; batch mode can't open a project the Editor already has open.

Install on a phone (USB debugging on):

```bash
~/Library/Android/sdk/platform-tools/adb install -r Builds/Android/SHIFT-0.2.0-dev.apk
```

## Project layout

```
Assets/_Shift/
  Scripts/Core         Shift.Core        seeded random, tick cooldowns, service registry
  Scripts/Match        Shift.Match       match rules (pure C#) + MatchSettings asset
  Scripts/Networking   Shift.Networking  INetworkService, room codes, offline service
  Scripts/Players      Shift.Players     input model, PlayerRoot, interactions
  Scripts/Movement     Shift.Movement    PlayerMotor, ThirdPersonCamera
  Scripts/Disguise     Shift.Disguise    disguise data, placement checks, DisguiseController
  Scripts/Maps         Shift.Maps        Door, HoldStation
  Scripts/UI           Shift.UI          HUD, touch controls, menus
  Scripts/Audio        Shift.Audio       synthesised placeholder SFX
  Scripts/SaveSystem   Shift.SaveSystem  control settings
  Scripts/…            Detection, Abilities, Economy (later phases)
  ScriptableObjects/   balance and content config (MatchSettings, disguises, abilities, maps)
  Scenes/              Bootstrap, MainMenu, Lobby, NightBazaar, Results
  Editor/              setup + build scripts
  Tests/               EditMode, PlayMode
Blender/               .blend sources (Git LFS)
Tools/unity.sh         batch-mode helper
```

Third-party SDKs (Photon) live outside `_Shift` so they can be upgraded cleanly.

## Docs

- [PLAN.md](PLAN.md): environment report, decisions, milestone plan
- [ARCHITECTURE.md](ARCHITECTURE.md): systems and diagrams
- [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md): what's done, in progress, blocked
- [TESTING.md](TESTING.md): verified and unverified features, manual checklists
