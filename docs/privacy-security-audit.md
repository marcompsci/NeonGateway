# Neon Getaway (Unity): privacy and security audit

Date: 12 Nov 2026, updated 1 Dec 2026 for round 9 (0.22.0, Game Center) and 2 Dec 2026 for round 10 (0.23.0, in-app purchases, own Game Center rank). Scope: the Unity project in `~/RetroGTC` and the Xcode project it exports.

## Data inventory

| Data | Where | Leaves the phone? | Purpose |
| --- | --- | --- | --- |
| Game settings and progress | App's own UserDefaults | No | The Unity build writes its own keys (`neon.unity.progress.v1`, `neon.unity.settings.v1`) and reads the Swift app's keys (`neon.progress.v1`, `neon.settings.v1`) once, read-only, to import an old player's progress. `SaveBridge.Write` refuses the Swift keys. |
| Photo mode pictures | `Documents/Photos` in the app's own container (`Application.persistentDataPath`), PNG plus a small thumbnail | No (they're included in the user's own device backup like any app document) | Shown, enlarged and deleted in the phone's Gallery app; capped at 60. Never written to the Photos library; no sharing. Deleting the app deletes them. |
| Save slots (round 6) | App's own UserDefaults (`neon.unity.slot1.v1` ... `slot3.v1`) | No | Three local games: each holds the same progress JSON as `neon.unity.progress.v1` plus a summary (player name, play time, cash, last neighbourhood, when saved) and which in-game texts arrived and were read. Round-6 preferences (difficulty, traffic/pedestrian density, map filters, the slot in use) sit inside `neon.unity.settings.v1`. Deleting a slot empties its key. |
| Round 7 progress (schema 5) | Inside the existing progress JSON (`neon.unity.progress.v1` and the slot keys), block "round7": "social" holds friendship points and hangout counts, the dog (the name the player typed, shape, coat, pats, rides, at home or not), the challenge board and streak, and a few counts (races won, stickers placed, decorated photos); "hustle" holds the side-hustle and business data | No | Game progress only. The dog's name is the only new text the player types (1-12 letters, kept in the save, never sent). No new keys, files or folders; decorated photos are the same gallery PNGs |
| Round 9 progress | Inside the same progress JSON, block "round9" (one keyed block per system; "gamecenter" holds stash/safe/watch/cabin/flight counts and bests, and the last value Game Center accepted per ID) | No (the block itself stays on the device) | Game progress only |
| Game Center (round 9, optional, only in builds made with `Logs/enable_game_center`) | Apple's Game Center service, through GameKit (`Plugins/iOS/NGGameCenter.mm`) | **To Apple only**, and only when the player is signed in to Game Center: the player's Game Center identity (handled by iOS), leaderboard scores and achievement progress | Apple's leaderboards and achievements. We run no server and never receive it; the game does not download other players' scores, friends lists or anything else. Signed out or offline, nothing is sent |
| Cash top-ups (round 10, optional, only in builds made with `Logs/enable_iap`) | Apple's App Store, through StoreKit (`Plugins/iOS/NGStore.mm`); in the save: block "round9.store" (transaction ids already granted, credits bought, number of top-ups) | **To Apple only**: the purchase itself, handled entirely by Apple (Apple account, payment, Ask to Buy). We receive nothing: no receipts are read or sent, no server | Optional consumable cash. The ledger keeps a purchase from being granted twice; it stays on the device |
| Game Center rank (round 10) | GameKit, read-only | Asks Apple for the signed-in player's own rank on one leaderboard; nothing new leaves the phone | Wording of a race invitation. Only the local player's entry is requested; other players' entries are never downloaded |
| Anything else | — | — | Nothing else is stored, collected or sent. In-game "texts" are written by the game and never leave it; there are no notifications. |

**App Privacy answer: Data Not Collected.** **Tracking: no.** Round 10: purchases are processed by Apple and we collect
nothing about them (no receipts, no purchase analytics), so the answer still holds; the App Store page shows Apple's own
"In-App Purchases" label once products are attached. The privacy policy should add: "Optional in-app purchases are
processed by Apple; we receive no payment or personal information." (manual)

Round 9 check of that answer with Game Center in: Apple defines "collect" as "transmitting data off the device in a way
that allows you and/or your third-party partners to access it", and its App Privacy guidance for Apple frameworks says
"You are not responsible for disclosing data collected by Apple." Game Center scores and achievements go to Apple under
Apple's own Game Center privacy terms; Phoronomic Studios has no server, no analytics and no access to the data beyond
what Apple shows any player on a public leaderboard. So **Data Not Collected still holds**. Things that would change it:
our own backend, analytics, reading Game Center data and sending it anywhere, or a third-party SDK. The privacy policy
should add one line: "If you sign in to Apple's Game Center, your scores and achievements are sent to Apple and handled
under Apple's privacy policy." (manual: the policy page isn't in the repo)

## Checks

| Item | Status | Evidence |
| --- | --- | --- |
| HTTPS/TLS | Only Apple's: GameKit talks to Game Center itself (iOS handles TLS); the game has no other network code | Gate scan (round 9, wider): no UnityWebRequest, WebClient, sockets, HttpClient, NSURLSession/NSURLConnection, Network.framework, Bonjour, Multipeer, web views, Safari views, URL opening, Unity Services or analytics; GameKit only in `Plugins/iOS/NGGameCenter.mm` and `Assets/Game/Online`; no Game Center multiplayer, voice chat, friends list, cloud saves or score downloads |
| Game Center entitlement (round 9) | Off by default | `NGPostBuild` adds `com.apple.developer.game-center` and Info.plist `NGGameCenter = YES` only with `Logs/enable_game_center`; the gate FAILs if the export disagrees with the flag and flags any other entitlement. Signing and provisioning are not changed |
| In-app purchases (round 10) | Off by default; Apple only | StoreKit only in `Plugins/iOS/NGStore.mm`, compiled only with `NG_STOREKIT=1` (flag `Logs/enable_iap`); no Unity IAP or services package; no receipt reading or upload; fixed amounts (no randomness in the store code). Gate checks all of these plus flag ↔ Info.plist `NGStore` ↔ StoreKit link ↔ define, and the archived binary's links. No entitlement needed (explicit App ID); signing untouched |
| ATS | No exceptions, enforced | `NGPostBuild` removes any `NSAllowsArbitraryLoads*` key; gate fails if one appears |
| Secrets in the bundle | None | Gate scans for private keys, AWS/Stripe-style keys and `.p8`/`.p12`/`.mobileprovision` files in the project |
| Token storage / sessions / server auth / RLS / Firebase rules | n/a | No accounts, no backend |
| Input validation | Minimal | Two text fields: the Help search (40 characters, only filters the built-in topic list in memory; never stored or sent) and, round 7, the dog's name at the shelter (12 characters max, letters/digits/spaces/hyphens/apostrophes only, cleaned by `Pets.CleanName` before it is saved; never sent). Otherwise touch, game controllers and the Editor keyboard |
| Permission purpose strings | None needed | Info.plist declares no `NS*UsageDescription`; the gate flags any that appear, and FAILs on Photos, camera or microphone keys or on Photos-library / share-sheet / camera code |
| Game controllers | No permission | Input System's Gamepad support; nothing stored about the controller |
| Notifications, microphone, iCloud (round 6) | None | Gate FAILs on notification, microphone or speech code, `UIBackgroundModes` / tracking / iCloud plist keys, push or iCloud entitlements, permission strings written by the build scripts, and file writes outside `persistentDataPath` |
| Notification centre, languages, haptics, remapping (round 8) | On-device only | The notification centre is a list inside the game (no system notifications, no permission). Language, haptic, touch-layout and controller-map choices are in the settings key; unlocked apps and the last 40 notices are in the save slot. Gate FAILs on any UserNotifications/authorization/remote-registration code and checks the localization tables are plain data |
| Privacy policy | Needed in App Store Connect | URL must load; the policy should say the game collects no data (manual) |
| Account deletion | n/a | No accounts of ours. Game Center is the player's Apple account, managed in iOS Settings |
| Data deletion and retention | On-device only | Deleting the app removes it |
| Privacy manifests | App manifest added by `NGPostBuild` (no tracking, no collected data, UserDefaults CA92.1); Unity ships `UnityFramework/PrivacyInfo.xcprivacy` (file timestamps 0A2A.1, C617.1) and one for UnityRuntime | Gate checks they exist and lint |
| Required-reason APIs | UserDefaults (CA92.1) declared; file timestamps declared by Unity. The photo gallery lists, reads, writes and deletes files by name only (sorted by file name, not by timestamp) and doesn't query disk space | Unity-generated manifests plus ours; code review of `PhotoGallery.cs` |
| Third-party SDKs | None. Unity first-party packages only | `Packages/manifest.json` |
| Unity data services | Analytics, Ads, Unity IAP (our purchases use Apple's StoreKit directly), Performance Reporting and Cloud Diagnostics off. **Engine Diagnostics was ON**; `NGBuild.Setup` now turns it off | `ProjectSettings/UnityConnectSettings.asset`; gate check |
| Encryption export | `ITSAppUsesNonExemptEncryption = NO` (no networking, no custom crypto) | Set by `NGPostBuild`; gate check |
| Debug code in release | The editor smoke-test hooks (`ScriptStick`, `ScriptEnterExit`) are only driven by Editor scripts. Keyboard controls only do anything with a hardware keyboard. No cheat or debug menus | Code review |

## Not verifiable here

- Whether Unity sends anything when Engine Diagnostics is off. Unity documents the switch, but we haven't looked at the network traffic. Watch with a proxy, or with the iOS App Privacy Report on a device, once.
- What the privacy policy page says (it isn't in the repo).
