# SHIFT — Release guide

## Build

```bash
Tools/unity.sh setup     # regenerate content (deterministic)
Tools/unity.sh test      # edit-mode tests
Tools/unity.sh playtest  # play-mode tests (needs internet for the Photon check)
Tools/net-test.sh        # two-instance match test
Tools/scale-test.sh 12   # host + 11 bots
Tools/unity.sh storeart  # icon + feature graphic
Tools/unity.sh aab       # release Android App Bundle
```

### Signing (upload key)
The release AAB reads the upload key from environment variables. **Never commit the keystore or passwords** (they belong in the private keys repo, like the other apps):

```bash
export SHIFT_KEYSTORE_PATH=/path/to/shift.keystore
export SHIFT_KEYSTORE_PASS=…
export SHIFT_KEY_ALIAS=shift
export SHIFT_KEY_PASS=…
Tools/unity.sh aab
```

Without these, the build is signed with Unity's **debug** key and is marked `-unsigned-debugkey` in its name. That's fine to check the pipeline, but Google Play will reject it.

Version: `ShiftProjectSetup.Version` / `VersionCode` (increase the code for every upload).

## Pre-launch checklist
- [ ] Upload keystore created and stored in the private keys repo (Play App Signing enabled)
- [ ] Release AAB built with the upload key
- [ ] Manual device tests in TESTING.md passed on at least one low-end (≤3 GB RAM) and one mid-range phone
- [ ] 4-phone match on mobile data and on Wi-Fi; background/foreground mid-match; airplane-mode drop and rejoin
- [ ] Frame rate: Low tier holds 30 fps on the low-end phone; High holds 60 on mid-range
- [ ] Privacy policy hosted at a public URL (`Docs/PRIVACY_POLICY.md`)
- [ ] Data Safety form (below)
- [ ] Store listing (`Docs/STORE_LISTING.md`), real-device screenshots, feature graphic, icon
- [ ] Content rating questionnaire
- [ ] Internal testing track first, then closed testing

## Data Safety form (current build)
| Question | Answer |
|---|---|
| Collects or shares data? | **Yes**: display name and in-game activity are shared with other players through Photon to provide multiplayer. |
| Data types | App activity (in-game actions); "Other user-generated content": display name |
| Shared with third parties? | Photon (service provider for multiplayer): processing on our behalf, not "sharing" in Play's definition |
| Encrypted in transit? | Yes (Photon uses encrypted WebSocket/UDP transport) |
| Can users request deletion? | Data is not stored server-side; local data is deleted by uninstalling |
| Location, contacts, financial, health, messages, photos, audio, device IDs collected? | No |

## Before a public competitive release (from the brief)
- **Dedicated servers**: the game runs in Fusion Host Mode. The same code runs as `GameMode.Server`; Photon doesn't host servers, so pick a provider (e.g. Edgegap, Hathora, Unity Multiplay), add a headless Linux build target (Linux Build Support module) and route quick match to server sessions.
- **Interest management**: enable Fusion Area of Interest so far-away hiders aren't replicated to seekers' devices.
- **Trusted progression**: connect PlayFab. The host reports results to CloudScript, which validates and grants XP and coins, replacing the local profile store.
- **Crash reporting/analytics**: add Firebase Crashlytics/Analytics (`google-services.json`) and forward `Diagnostics.ExceptionCaptured`.
