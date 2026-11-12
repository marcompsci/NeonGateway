# Neon Getaway (Unity): Apple compliance report

Date: 12 Nov 2026 · App: Neon Getaway 0.18.0 · Bundle ID `com.phoronomicstudios.neongetaway` · Team X6LZQ3FS36
Source audited: the Unity project in `~/RetroGTC` (cloud working copy restored from it).
Nothing here guarantees Apple approval. Apple's App Review makes that decision.

## 1. What the app actually is (Phase 1)

| Area | Finding |
| --- | --- |
| Engine | Unity 6000.6.3f1, URP 17.6, Input System, IL2CPP, iOS 17+, landscape only |
| Code | C# game (`Assets/Game`), shared street rules (`Assets/NeonCore`, 129 tests), one Objective-C++ file (`Assets/Plugins/iOS/NGDefaults.mm`: reads/writes the app's own UserDefaults) |
| Packages | Unity first-party only (URP, Input System, uGUI, Test Framework, Timeline, AI Navigation, Visual Scripting, collab-proxy, IDE helpers). No third-party SDKs. |
| Network | None. No `UnityWebRequest`, sockets, URL opening or web views in game code. ATS has no exceptions. |
| Accounts / login | None. No sign-in, no account creation, no backend, no database. |
| Payments | None. No StoreKit, no Unity IAP, no real-money anything (spec rule). |
| User-generated content / chat / multiplayer | None in the Unity build. |
| Ads / analytics / tracking | None. Unity Ads, Analytics, Purchasing, Performance Reporting, Cloud Diagnostics are off; Engine Diagnostics switched off by `NGBuild.Setup` (this audit). |
| Permissions | None requested (no camera, mic, photos, location, music). |
| Data on device | Settings/progress keys in UserDefaults (`neon.progress.v1`, `neon.settings.v1` from the Swift app, read-only so far; PlayerPrefs). Nothing leaves the phone. |
| Build / signing | Manual signing, development profile "Neon Getaway Dev". Builds are made by `Tools/ios_build.command` on the Mac. |
| CI | No hosted CI (the project has no Git remote, by Omari's rule). The Mac watcher runs `Tools/unity_check.command` (compile, tests, renders, smoke test) and `Tools/ios_build.command`, which now ends with `Tools/release_gate.sh`. |
| App Store Connect | Existing record (Apple ID 6821629274). Swift builds 2 and 3 uploaded (0.6.0, 0.11.0); external group "Public testers" exists. |

Main risk going in: the Unity build replaced a fuller Swift app. It has no menus, saves, missions or sound yet, and had several store-blocking setup gaps (Unity default icon, no export-compliance key, no app privacy manifest, iPad enabled).

## 2. Findings (Phases 2–7)

Severity: BLOCKER stops TestFlight/App Store use · HIGH likely rejection or broken experience · MEDIUM should fix · LOW note.

| # | Guideline / requirement | Where | Sev. | Problem | Fix | Done? | Verified by |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | 2.3.x accurate metadata / app icon; App Store Connect requires a 1024 px icon | `ProjectSettings` (icons empty), exported `AppIcon.appiconset` had no 1024 px icon | BLOCKER | Unity's stock icon, and no App Store icon, so upload validation fails | `NGBuild.SetIcon()` puts the original Neon Getaway icon (`Assets/Art/AppIcon.png`, 1024 px, no alpha) in every iOS slot | Yes | Gate: 1024 icon present, no alpha (verified 12 Nov) |
| 2 | Export compliance (App Store Connect) | exported `Info.plist` | HIGH | No `ITSAppUsesNonExemptEncryption`: every build would stop at the encryption question | `NGPostBuild` sets it to NO (no networking, no custom crypto) | Yes | Gate reads the plist (verified 12 Nov) |
| 3 | 5.1.1 / privacy manifests and required-reason APIs | exported Xcode project | HIGH | No app-level `PrivacyInfo.xcprivacy`; UserDefaults (PlayerPrefs, `NGDefaults.mm`) not declared. Unity's own manifest covers only file timestamps | `NGPostBuild` adds an app manifest: no tracking, no data collected, UserDefaults reason CA92.1, in Copy Bundle Resources | Yes | Gate: manifest present, lints, in Resources (verified 12 Nov) |
| 4 | 5.1.2 data use / App Privacy accuracy | `UnityConnectSettings.asset` | HIGH | Unity Engine Diagnostics was on: crash/engine data could go to Unity, which would need disclosing | Switched off in `NGBuild.Setup` with the other Unity services | Yes | Gate checks the settings file (verified 12 Nov) |
| 5 | 2.1 completeness / crash and dead ends | `Bootstrap.cs` | HIGH | Getting busted or knocked out was never handled: the street sim stops when busted, so the game froze with no way out | Toast "BUSTED"/"KNOCKED OUT", 2.5 s pause, respawn at the safehouse with full health and no heat | Yes | Smoke test now forces a knockout and fails unless the player recovers (verified 12 Nov) |
| 6 | 2.3 / screenshots; App Store Connect record is iPhone-only | `NGBuild.Setup` | MEDIUM | Unity export targeted iPhone + iPad; the Swift record is iPhone-only and iPad would need iPad screenshots and testing | Set to iPhone only | Yes | Gate: `TARGETED_DEVICE_FAMILY = 1` (verified 12 Nov) |
| 7 | 2.1 / 2.2 beta must be functional and representative | whole game | HIGH | Compared with Swift 0.16 the Unity build has no title/pause menu, save loading, missions/jobs, businesses, phone, game modes, sound. Testers updating from 0.11 lose those (their saved data stays on the phone, untouched) | Not fixed in this pass (feature work, already the next task). What to Test must say clearly it is an early 3D rebuild | No | — |
| 8 | 2.2 / TestFlight distribution signing | `NGBuild.Setup`, `ios_build.command` | BLOCKER for upload | Development profile only; uploading needs App Store distribution signing (the Swift app used an API key + automatic signing) | Needs Omari's approval: signing changes are his call | No | Gate reports MANUAL |
| 9 | 1.1 objectionable content / age rating | gameplay | MEDIUM | Car theft, punching people, police pursuit with realistic-looking people. No blood, no weapons in this build, no gore | Answer the age questionnaire honestly (see `app-review-notes.md`); keep violence non-graphic | Docs | Manual in App Store Connect |
| 10 | 5.2 intellectual property | vehicles, people, text | LOW | Checked: original names (Port Aurora, Kestrel, Razor, Meridian…), no real car logos, no franchise names | Gate scans for brand/franchise names on every run | Yes | Gate scan (verified 12 Nov), manual look at renders |
| 11 | 2.5.x software requirements | build | LOW | Public APIs only; IL2CPP; no private frameworks; no downloaded code | — | n/a | Xcode build succeeded on 1 Nov (Release config) |
| 12 | 5.1.1(v) account deletion, 4.8 login services | — | n/a | No accounts or sign-in | — | n/a | Source scan |
| 13 | 1.2 UGC, 3.1 payments, 4.7, 5.4 | — | n/a | None in this build | — | n/a | Source scan |
| 14 | App Privacy answers in App Store Connect | App Store Connect | MEDIUM | The record's answers were written for the Swift app's online play (Game Center ID, iCloud designs). The Unity build collects nothing | Update to "Data Not Collected" for the Unity build | No | Manual |
| 15 | Build number | Info.plist | LOW | Unity uses `yyMMddHH` (e.g. 26111214); last upload was 3, so it is higher. Once uploaded, the Swift tool's `build_number.txt` scheme can't go back | Gate compares with `Tools/last_uploaded_build.txt` | Yes | Gate |

## 3. Functional checks (Phase 3)

- Cold start, drive, exit, walk: automated smoke test passes (1 Nov run: drove 133.5 m, on foot, 28 people, 28 vehicles, no exceptions).
- Knockout/bust recovery: new smoke step (this audit).
- Background/foreground: Unity pauses `Update` when backgrounded; no network or timers to fail. Needs a manual check on the phone.
- Orientation: landscape left/right only; status bar hidden; safe area respected by the touch layer.
- Offline: always offline. No error states needed.
- Memory: people meshes are cached per build/style; ~8 MB of character data. No profiling on device yet (manual).
- Deep links / universal links: none.
- Required capabilities: arm64, Metal.

## 4. Verification run (Mac, 12 Nov 2026, 15:24–15:36 PST)

- Unity check: 0 compile errors · Setup OK (icon set in 19 iOS slots) · EditMode 129/129 · renders OK · smoke test OK including `knockout paused=True recovered=True`.
- iOS: Unity export OK · `xcodebuild` Release BUILD SUCCEEDED · Release archive `Builds/NeonGetaway.xcarchive` ARCHIVE SUCCEEDED (development signing, nothing uploaded) · version 0.18.0 build 26111223 · iOS 26.5 SDK, Xcode 26.6.
- Archived app: UIDeviceFamily [1], ITSAppUsesNonExemptEncryption false, CFBundleIconName AppIcon, PrivacyInfo.xcprivacy inside the app, category racing games. Icon checked by eye: the Neon Getaway sunset.
- Release gate: **PASS 24 · FAIL 0 · NOT RUN 0 · MANUAL 8 → CONDITIONAL**.
- The first gate run had 2 FAILs that were the gate's own mistakes (it read the UnityFramework target's device family, and flagged the profile Xcode embeds in built apps). The gate now reads the archived app itself and skips `Builds/`.

## 5. Result

**CONDITIONAL.** All automated gates pass and no code blockers remain. Still open before an external TestFlight build:

1. **Distribution signing (BLOCKER for upload):** needs Omari's approval to switch from the "Neon Getaway Dev" profile to App Store distribution.
2. **Missing features (#7):** the main Beta App Review risk. What to Test says so plainly.
3. **App Store Connect:** App Privacy → Data Not Collected; age rating answers; beta agreement; privacy policy URL; Test Information.
4. **Fresh-install test on an iPhone.**

Apple's review still decides; this report does not guarantee approval.

See `testflight-release-checklist.md` to re-run, plus `privacy-security-audit.md`, `app-review-notes.md` and `external-tester-guide.md`.
