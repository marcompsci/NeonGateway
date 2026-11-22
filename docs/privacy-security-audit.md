# Neon Getaway (Unity): privacy and security audit

Date: 12 Nov 2026. Scope: the Unity project in `~/RetroGTC` and the Xcode project it exports.

## Data inventory

| Data | Where | Leaves the phone? | Purpose |
| --- | --- | --- | --- |
| Game settings and progress | App's own UserDefaults | No | The Unity build writes its own keys (`neon.unity.progress.v1`, `neon.unity.settings.v1`) and reads the Swift app's keys (`neon.progress.v1`, `neon.settings.v1`) once, read-only, to import an old player's progress. `SaveBridge.Write` refuses the Swift keys. |
| Photo mode pictures | `Documents/Photos` in the app's own container (`Application.persistentDataPath`), PNG plus a small thumbnail | No (they're included in the user's own device backup like any app document) | Shown, enlarged and deleted in the phone's Gallery app; capped at 60. Never written to the Photos library; no sharing. Deleting the app deletes them. |
| Save slots (round 6) | App's own UserDefaults (`neon.unity.slot1.v1` ... `slot3.v1`) | No | Three local games: each holds the same progress JSON as `neon.unity.progress.v1` plus a summary (player name, play time, cash, last neighbourhood, when saved) and which in-game texts arrived and were read. Round-6 preferences (difficulty, traffic/pedestrian density, map filters, the slot in use) sit inside `neon.unity.settings.v1`. Deleting a slot empties its key. |
| Round 7 progress (schema 5) | Inside the existing progress JSON (`neon.unity.progress.v1` and the slot keys), block "round7": "social" holds friendship points and hangout counts, the dog (the name the player typed, shape, coat, pats, rides, at home or not), the challenge board and streak, and a few counts (races won, stickers placed, decorated photos); "hustle" holds the side-hustle and business data | No | Game progress only. The dog's name is the only new text the player types (1-12 letters, kept in the save, never sent). No new keys, files or folders; decorated photos are the same gallery PNGs |
| Anything else | — | — | Nothing else is stored, collected or sent. In-game "texts" are written by the game and never leave it; there are no notifications. |

**App Privacy answer: Data Not Collected.** **Tracking: no.**

## Checks

| Item | Status | Evidence |
| --- | --- | --- |
| HTTPS/TLS | n/a: no network code | Gate scan: no UnityWebRequest, sockets, HttpClient, NSURLSession or OpenURL in game code |
| ATS | No exceptions, enforced | `NGPostBuild` removes any `NSAllowsArbitraryLoads*` key; gate fails if one appears |
| Secrets in the bundle | None | Gate scans for private keys, AWS/Stripe-style keys and `.p8`/`.p12`/`.mobileprovision` files in the project |
| Token storage / sessions / server auth / RLS / Firebase rules | n/a | No accounts, no backend |
| Input validation | Minimal | Two text fields: the Help search (40 characters, only filters the built-in topic list in memory; never stored or sent) and, round 7, the dog's name at the shelter (12 characters max, letters/digits/spaces/hyphens/apostrophes only, cleaned by `Pets.CleanName` before it is saved; never sent). Otherwise touch, game controllers and the Editor keyboard |
| Permission purpose strings | None needed | Info.plist declares no `NS*UsageDescription`; the gate flags any that appear, and FAILs on Photos, camera or microphone keys or on Photos-library / share-sheet / camera code |
| Game controllers | No permission | Input System's Gamepad support; nothing stored about the controller |
| Notifications, microphone, iCloud (round 6) | None | Gate FAILs on notification, microphone or speech code, `UIBackgroundModes` / tracking / iCloud plist keys, push or iCloud entitlements, permission strings written by the build scripts, and file writes outside `persistentDataPath` |
| Notification centre, languages, haptics, remapping (round 8) | On-device only | The notification centre is a list inside the game (no system notifications, no permission). Language, haptic, touch-layout and controller-map choices are in the settings key; unlocked apps and the last 40 notices are in the save slot. Gate FAILs on any UserNotifications/authorization/remote-registration code and checks the localization tables are plain data |
| Privacy policy | Needed in App Store Connect | URL must load; the policy should say the game collects no data (manual) |
| Account deletion | n/a | No accounts |
| Data deletion and retention | On-device only | Deleting the app removes it |
| Privacy manifests | App manifest added by `NGPostBuild` (no tracking, no collected data, UserDefaults CA92.1); Unity ships `UnityFramework/PrivacyInfo.xcprivacy` (file timestamps 0A2A.1, C617.1) and one for UnityRuntime | Gate checks they exist and lint |
| Required-reason APIs | UserDefaults (CA92.1) declared; file timestamps declared by Unity. The photo gallery lists, reads, writes and deletes files by name only (sorted by file name, not by timestamp) and doesn't query disk space | Unity-generated manifests plus ours; code review of `PhotoGallery.cs` |
| Third-party SDKs | None. Unity first-party packages only | `Packages/manifest.json` |
| Unity data services | Analytics, Ads, IAP, Performance Reporting and Cloud Diagnostics off. **Engine Diagnostics was ON**; `NGBuild.Setup` now turns it off | `ProjectSettings/UnityConnectSettings.asset`; gate check |
| Encryption export | `ITSAppUsesNonExemptEncryption = NO` (no networking, no custom crypto) | Set by `NGPostBuild`; gate check |
| Debug code in release | The editor smoke-test hooks (`ScriptStick`, `ScriptEnterExit`) are only driven by Editor scripts. Keyboard controls only do anything with a hardware keyboard. No cheat or debug menus | Code review |

## Not verifiable here

- Whether Unity sends anything when Engine Diagnostics is off. Unity documents the switch, but we haven't looked at the network traffic. Watch with a proxy, or with the iOS App Privacy Report on a device, once.
- What the privacy policy page says (it isn't in the repo).
