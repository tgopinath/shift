# SHIFT

*Hide. Disguise. Move. Survive.*

A 3D multiplayer prop-hunt game for Android: hiders disguise themselves as objects in a night market that rearranges itself every minute, and seekers hunt them down.

- Engine: Unity **6000.6.12f1**, URP, C#
- Multiplayer: Photon Fusion 2.1, **Host Mode**. One player's device is the authority; the same code runs on a dedicated server later.
- Target: Android 8.0+ (API 26), ARM64, IL2CPP

Current state: **v0.8.0** (feature gaps: solo play against bots, taunts, quick chat, paint-to-blend, Pongal/Diwali festivals; see [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md#v080--feature-gaps)). Before that, **Phase 7 (v0.7.0)**. All seven phases are implemented and tested in the Editor and with up to 12 headless clients over Photon Cloud. What's left needs hardware or accounts: phone testing, an upload key for a signed Play build, and PlayFab/Firebase. See [Docs/RELEASE.md](Docs/RELEASE.md). See [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md).

## Controls

| Action | Touch | Keyboard / mouse (Editor) |
|---|---|---|
| Move / run | Left thumb (push to the edge to run) | WASD, Shift to run |
| Look | Drag on the right side | Hold right mouse button and drag |
| Jump | JUMP | Space |
| Disguise | SHIFT → pick an object, or aim at a prop and **Copy** | F opens the menu; 1–0 pick directly |
| Change back | BACK (the SHIFT button while disguised) | X |
| Rotate disguise | < > | Q / R |
| Use (door, shrine; offline only for now) | USE (hold for shrines) | E |
| Catch (seeker) | CATCH, aim with the crosshair | C or middle mouse |
| Ability (Echo Scanner / Smoke Bomb) | ability button | G |
| Taunt (hider, during the hunt: reveals you for 2.5 s, +20 XP) | TAUNT | T |
| Paint disguise to match the ground (hider, disguised) | PAINT | P |
| Quick chat (preset phrases and stickers, no typing) | CHAT (top-right) | — |
| Menu | II (top-left) | Esc |

## Ways to play

- **Quick match / private room / join**: online through Photon Fusion (Host Mode), 2–16 players.
- **Play solo vs bots** (Play ▸ *Play solo vs bots*): an offline match with 3, 5, 7 or 9 AI players and your choice of role. Same rules, timers, map events and rewards as online; rounds repeat until you leave.
- **Free roam (practice)**: the map with no match, to try moving and disguising.
- **Festivals**: from 13–17 January (Pongal) and around Diwali the market is decorated and a free festival gift (Turmeric colour, Diya halo hat) can be claimed on the home screen. Settings ▸ *Festival decorations* turns the decorations off.

## Setup

1. Install **Unity Hub** and editor **6000.6.12f1** with the **Android Build Support** module (it includes OpenJDK, SDK and NDK).
2. Install **Git LFS**, then run `git lfs install` once.
3. Clone and open the folder in Unity Hub (Add ▸ Add project from disk).
4. **Photon Fusion (required)**: the SDK isn't in this repo (Photon licence, and the folder holds the App ID).
   - Download **Fusion SDK 2.1.4 Stable** from Photon's SDK download page and import it (Assets ▸ Import Package ▸ Custom Package, or `Unity -batchmode -quit -projectPath . -importPackage <file>`).
   - Create a Fusion 2 app at dashboard.photonengine.com and paste its App ID into **AppIdFusion** in `Assets/Photon/Fusion/Resources/PhotonAppSettings.asset`.
   - Set **FixedRegion** to `in` (or your nearest region) to skip region pinging on networks that block UDP.
   - `Assets/Photon/` is git-ignored; never commit it.
5. Menu **SHIFT ▸ Setup Project** re-applies player settings and regenerates layers, the 10 disguise props, the player prefab, the Bootstrap scene and the Night Bazaar greybox (with NavMesh). Generated assets are overwritten in place.

## Command line

```bash
Tools/unity.sh setup     # player settings, default assets, Bootstrap scene
Tools/unity.sh test      # edit-mode tests   -> Logs/tests.xml
Tools/unity.sh playtest  # play-mode tests   -> Logs/playtests.xml
Tools/unity.sh apk       # Builds/Android/SHIFT-<version>-dev.apk
Tools/unity.sh shots     # map review renders -> Logs/shots/*.png
Tools/net-test.sh        # build a Mac player, run host + client through Photon, check both (≈10 min with build; add --no-build to reuse)
Tools/scale-test.sh 12   # host + 11 bot clients play a full match
Tools/unity.sh storeart  # app icon + feature graphic
Tools/unity.sh aab       # release App Bundle (set SHIFT_KEYSTORE_* for the upload key)
Tools/unity.sh mac       # Builds/Mac/SHIFT.app, a second player for local multiplayer tests
```

Close the Unity Editor before running these; batch mode can't open a project the Editor already has open.

Install on a phone (USB debugging on):

```bash
~/Library/Android/sdk/platform-tools/adb install -r Builds/Android/SHIFT-0.8.0-dev.apk
```

## Project layout

```
Assets/_Shift/
  Scripts/Core         Shift.Core        seeded random, tick cooldowns, service registry
  Scripts/Match        Shift.Match       match rules (pure C#) + MatchSettings asset
  Scripts/Networking   Shift.Networking  INetworkService, ILobbyService, room codes, offline service
  Scripts/Networking/Fusion  Shift.Networking.Fusion  Photon Fusion: service, NetworkPlayer, SessionState (woven)
  Scripts/Players      Shift.Players     input model, PlayerRoot, interactions
  Scripts/Movement     Shift.Movement    PlayerMotor, ThirdPersonCamera
  Scripts/Disguise     Shift.Disguise    disguise data, placement checks, DisguiseController
  Scripts/Maps         Shift.Maps        Door, HoldStation, EscapeGate, MapEventDirector
  Scripts/Detection    Shift.Detection   suspicion tracker, Echo Scan selection, capture geometry
  Scripts/Abilities    Shift.Abilities   ability definitions and set
  Scripts/UI           Shift.UI          HUD, touch controls, menus
  Scripts/Audio        Shift.Audio       synthesised placeholder SFX
  Scripts/SaveSystem   Shift.SaveSystem  control settings
  Scripts/Economy      Shift.Economy     rewards, levels, cosmetics, profile store, progression service
  Scripts/Bots         Shift.Bots        solo match (offline host stand-in) and bot AI
  ScriptableObjects/   balance and content config (MatchSettings, disguises, abilities, maps)
  Scenes/              Bootstrap, MainMenu, Lobby, NightBazaar, Results
  Editor/              setup + build scripts
  Tests/               EditMode, PlayMode
Blender/               .blend sources (Git LFS) + make_character.py, make_props.py, make_market.py, make_town.py and make_terrace.py, which rebuild the FBX models:
                       Blender -b --factory-startup -P Blender/make_props.py -- Assets/_Shift/Art/Objects/ShiftProps.fbx Blender/ShiftProps.blend
Tools/unity.sh         batch-mode helper
```

Third-party SDKs (Photon) live outside `_Shift` so they can be upgraded cleanly.

## Docs

- [PLAN.md](PLAN.md): environment report, decisions, milestone plan
- [ARCHITECTURE.md](ARCHITECTURE.md): systems and diagrams
- [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md): what's done, in progress, blocked
- [TESTING.md](TESTING.md): verified and unverified features, manual checklists
- [Docs/RELEASE.md](Docs/RELEASE.md), [Docs/STORE_LISTING.md](Docs/STORE_LISTING.md), [Docs/PRIVACY_POLICY.md](Docs/PRIVACY_POLICY.md)
