# Neon Getaway (Unity): privacy and security audit

Date: 12 Nov 2026. Scope: the Unity project in `~/RetroGTC` and the Xcode project it exports.

## Data inventory

| Data | Where | Leaves the phone? | Purpose |
| --- | --- | --- | --- |
| Game settings and progress | App's own UserDefaults | No | The Unity build writes its own keys (`neon.unity.progress.v1`, `neon.unity.settings.v1`) and reads the Swift app's keys (`neon.progress.v1`, `neon.settings.v1`) once, read-only, to import an old player's progress. `SaveBridge.Write` refuses the Swift keys. |
| Photo mode pictures | `Documents/Photos` in the app's own container (`Application.persistentDataPath`), PNG plus a small thumbnail | No (they're included in the user's own device backup like any app document) | Shown, enlarged and deleted in the phone's Gallery app; capped at 60. Never written to the Photos library; no sharing. Deleting the app deletes them. |
| Anything else | — | — | Nothing else is stored, collected or sent. |

**App Privacy answer: Data Not Collected.** **Tracking: no.**

## Checks

| Item | Status | Evidence |
| --- | --- | --- |
| HTTPS/TLS | n/a: no network code | Gate scan: no UnityWebRequest, sockets, HttpClient, NSURLSession or OpenURL in game code |
| ATS | No exceptions, enforced | `NGPostBuild` removes any `NSAllowsArbitraryLoads*` key; gate fails if one appears |
| Secrets in the bundle | None | Gate scans for private keys, AWS/Stripe-style keys and `.p8`/`.p12`/`.mobileprovision` files in the project |
| Token storage / sessions / server auth / RLS / Firebase rules | n/a | No accounts, no backend |
| Input validation | n/a | No text input, no network input; the only input is touch and the keyboard in the Editor |
| Permission purpose strings | None needed | Info.plist declares no `NS*UsageDescription`; the gate flags any that appear, and FAILs on Photos, camera or microphone keys or on Photos-library / share-sheet / camera code |
| Game controllers | No permission | Input System's Gamepad support; nothing stored about the controller |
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
