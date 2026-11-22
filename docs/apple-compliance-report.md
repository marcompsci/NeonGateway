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

## 4b. Round 3 additions (20 Nov 2026, cloud pass)

New since the 12 Nov audit: weather, car damage, tyre effects, night lights, city dressing, Street Challenge ghosts, the Swift save import gaps, trophies and records, the dealership, homes, upgrades and the mechanic, photo mode, job cameras, accessibility options, game controllers, adaptive quality. Checked against the same guidelines:

| # | Guideline / requirement | Where | Sev. | Finding | Handling | Done? | Verified by |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 16 | 5.1.1 / permission strings; 5.1.2 data use | `Meta/PhotoGallery.cs`, Info.plist | HIGH if wrong | Photo mode could have needed the Photos library | Photos are PNGs in `Application.persistentDataPath/Photos` (the app's Documents folder), listed and deleted in the phone's Gallery app, capped at 60. No Photos-library, share-sheet, camera or microphone API; no `NS*UsageDescription` keys | Yes | Gate: FAIL if a Photos/camera/mic key appears in the plist or media/sharing APIs in the source; PASS if the gallery path is the app data folder. Smoke: capture, list, delete |
| 17 | 3.1.1 in-app purchase | Dealer, Homes, Mechanic, Trophies | HIGH if wrong | New shops | Everything costs in-game credits earned by playing; no StoreKit, no prices in real money, no "buy credits" | Yes | Source scan (no StoreKit/IAP); code review |
| 18 | 2.1 completeness | new phone apps, photo mode, job cameras | MEDIUM | New screens could dead-end | Every screen closes (X / DONE / tap to skip / B on a controller); job cameras are skippable and end on their own; test drives end on a timer or when you get out; photo mode returns to the pause menu | Yes (cloud) | Smoke test steps (not yet run on the Mac) |
| 19 | 4.0 design / safe areas | UI | MEDIUM | New layouts at 2556×1179, 2796×1290, 1334×750 | Canvas is 1600×740 matched on height (1316–1604 units wide); the phone grid (4×3), photo panel (680 tall), pause menu (660) and settings fit the safe area of each; symbol glyphs the font may lack (♪ ▲ ≡ ★ ☆ ♦ ● ‹ ›) are now drawn icons or ASCII | Yes (by layout maths) | Manual look on the three screen sizes still to do |
| 20 | Accessibility (not a guideline gate, but expected) | Settings › Accessibility | LOW | — | Text size 0.85–1.4×, colour-blind-safe marker palette, reduced motion (no shake or speed zoom, fades, cut job cameras; also carried over from the Swift setting when it was explicitly on), high-contrast HUD, captions for important sounds and radio track names | Yes | Smoke toggles each and checks it's applied and saved |
| 21 | Game controllers | `UI/GamepadInput.cs` | LOW | — | Input System generic Gamepad (MFi, Xbox, PlayStation pads); no permission; touch stays the default and comes back on the next touch | Yes | Smoke checks the touch path with no pad; a real controller needs a device test |
| 22 | 2.4.x performance / heat | `Render/AdaptiveQuality.cs` | MEDIUM | More effects at night and in rain | Effects are single pooled meshes (one draw call each) and allocation-free per frame; adaptive quality steps render scale, shadow distance and crowd distance down when frames run long; optional performance overlay | Yes (cloud) | Smoke drives adaptive quality both ways with synthetic frame times; device profiling still manual |
| 23 | 1.1 content / age rating | damage | LOW | Cars now dent, smoke and spark | No fire, no injury detail; age answers unchanged | Docs | Manual in App Store Connect |
| 24 | 5.2 IP | signs, dealer, shops | LOW | New text: 24 shop/neon sign names, a dealership, homes, mechanic tips | All invented (e.g. Noodle Nova, Tidewater Motor Gallery, Ridgeview Loft); gate brand scan covers game text | Yes | Gate scan; manual look at renders |

What was verified for round 3: the C# compiles against the real Unity 6000.6.3f1 assemblies (cloud) and the NeonCore tests pass (255/255, cloud). **Not yet run:** the Unity check on the Mac (EditMode tests in Unity, renders including the new `rain_night` and `damage` shots, the extended smoke test), the iOS export, the release gate and any device test.

## 4c. Round 6 additions (21 Nov 2026, cloud pass, version 0.19.0)

New since 4b: life in the city (walk-in homes, a clothing store and a barber, street food, the beach gym and four stats, a half-court shooting game, fishing off the pier, a night car meet, short street events, a weekly business decision and an in-game news feed; built in parallel, saved in the schema-4 "life" block), and the player-experience round: Messages (texts from five invented contacts with job links and unread badges), map place icons with a legend and filters, job retries from checkpoints, difficulty and traffic/pedestrian density, positional audio (other cars, sirens with doppler, people, other cars' radios, echo in tunnels/garages/under the bridge, muffling behind buildings), two more original radio stations, an instant replay, three local save slots and a searchable Help hub. Checked against the same guidelines:

| # | Guideline / requirement | Where | Sev. | Finding | Handling | Done? | Verified by |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 25 | 5.1.1 permissions; 4.5.4 notifications | Messages app, Help search | HIGH if wrong | "Texts" could have been read as push or local notifications, and a search box as needing speech/dictation | Texts are in-game only: they appear in the phone app and as a HUD toast while playing. No UserNotifications, no push entitlement, no background modes, no speech. The Help search is a plain text field (the system keyboard; dictation is the user's own iOS feature) | Yes | Gate: FAIL on notification/microphone/speech code, on `UIBackgroundModes`/tracking/iCloud keys in the plist, push/iCloud entitlements, or permission strings written by the build scripts |
| 26 | 5.1.1 / 5.1.2 data, 2.5.x storage | `Meta/GameSession.cs`, `UI/UxCore.cs` (`SaveSlots`) | MEDIUM | Save slots add stored data | Three slots in the app's own UserDefaults (`neon.unity.slot1-3.v1`, through `SaveBridge`); round-6 prefs (difficulty, densities, map filters, active slot) inside the existing settings key. The old Swift keys are read once for the import and never written (`SaveBridge` refuses them). No iCloud, no files outside `persistentDataPath` | Yes | Gate: Swift keys refused, slot keys are the app's own, no iCloud code, every file write is under `persistentDataPath` or Editor-only. Smoke: save/copy/load/delete round trip and "no Swift key written" |
| 27 | 2.1 completeness / dead ends | replay, slot picker, retries, Help | MEDIUM | New screens and flows | Replay: DONE (or B on a controller) returns to the pause menu; photo mode from the replay returns there too. Slot picker: BACK; copy-over and delete ask first. A failed job's results screen offers RETRY FROM CHECKPOINT / RETRY FROM START (free) or CONTINUE. Help is a phone app and a pause-menu button | Yes (cloud) | Smoke test steps (not yet run on the Mac) |
| 28 | 3.1.1 in-app purchase | retries, slots | LOW | — | Retries cost nothing; no real-money anything; the life-sim shops take in-game credits | Yes | Source scan (no StoreKit) |
| 29 | 5.2 IP / original content | contacts, stations, tracks, hosts, places | LOW | New names and music | All invented: contacts (Juno Calder, Tavi Brandt, Marisol Achebe, Rook Ashby, Benny Quan), stations Velvet Hour 94.7 (soul / R&B) and Driftwood Lo-Fi, six tracks and artists, hosts Sable Monroe and Pip Arlo; music synthesized on the device from original patterns (no samples, no streaming) | Yes | Gate brand scan; NeonCore tests check the hosts' lines for real place/brand names |
| 30 | 2.4.x performance, battery | `Audio/SpatialAudio.cs`, `UI/ReplayView.cs` | MEDIUM | More audio work and a replay buffer | 7 pooled 3D voices (a dozen multiply-adds and at most two sines per sample each), one echo delay line, one line-cast per frame for occlusion; the replay is a preallocated 12 s ring buffer at 30 Hz. Per-frame code allocates nothing | Yes (cloud) | Code review; device profiling (CPU of the audio thread, frame time) still manual |
| 31 | 1.1 content / age rating | street events, car meet | LOW | New activities | Nothing violent added; age answers unchanged | Docs | Manual in App Store Connect |
| 32 | Accessibility | Settings, Help | LOW | — | Difficulty (Easy/Normal/Hard) and density sliders; new texts go through the existing subtitles ("[Text message chime]"); Help explains touch and controller controls | Yes | Smoke |

What was verified for round 6 in the cloud: the C# compiles against the real Unity 6000.6.3f1 assemblies, the NeonCore tests pass (including `Round6AudioTests`: stations, hosts, voices, doppler, echo), and a scratch harness checked the round-6 rules in `UI/UxCore.cs` (difficulty, checkpoints, prefs in the settings key, slot envelopes, texts, map places, Help search). **Not yet run:** the Unity check on the Mac (EditMode tests in Unity, the extended smoke test with the nine round-6 lines), the iOS export, the release gate and any device test (positional audio and the four stations by ear, replay, slots after a relaunch).

## 4d. Round 7 additions (21 Nov 2026, cloud pass, version 0.20.0)

New since 4c. Friends and pets (phases 25-30, this section's author): the five Messages contacts become friends with a friendship level; you invite one from their Messages thread to shoot hoops, train at the beach gym, fish, eat at the Satellite Diner or go to the night car meet, they walk over (as a 3D person), ride along and join in, and levels unlock perks (Tavi: repair discount; Marisol: a business tip and a once-a-day boost; Rook: race intel and a prize bonus; Benny: a free meal a day; Juno: a tip on job pay). A dog adopted at the invented Tidewag Rescue House (fee in in-game credits) follows on foot, sits, sniffs, rides in the car (front or back seat) and waits at home; its body, rig and gait are generated in code. Photo mode gains original stickers, text labels, frames and filters, placed by drag and captured into the in-app gallery. Three daily challenges and a weekly one, with a gentle streak, on a CHALLENGES phone app and HUD toasts. 24 new trophies (seven for the side hustles); daily challenges and contact texts also cover the hustles. Built in parallel by other passes (described from their code): side hustles (the invented Gullway rideshare app, street soccer and a pickup clinic at the Sundial Beach pitch, the weekly Sundial Sessions skate comp, house flips, staff, the taco truck at events, fuel with stations and a tow, a business dashboard), world additions (the Ember Hill tunnel, Paloma Canyon Road and the Gull Point overlook, the Satellite Diner and Pixel Pier Arcade interiors with an original cabinet game, "Neon Lane Dash", the open bay), a loading screen and a UI layout audit. Everything is saved in the schema-5 "round7" block.

| # | Guideline / requirement | Where | Sev. | Finding | Handling | Done? | Verified by |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 33 | 1.1 content / age rating | friends, hangouts, texts | MEDIUM | Friendships with adult characters could be read as dating/romance, which changes the age questions | Friendships are platonic by design: mates, a mentor, crew. Hangouts are sport, fishing, a meal and a car meet; the texts are about work, tips and plans; no dating, flirting or relationship mechanics | Yes | Gate: FAIL on dating/romance words in the social code, the dog code and the texts (`UI/UxCore.cs`) |
| 34 | 1.1 / age rating | the dog | LOW | A pet | Only positive interactions (follow, sit, sniff, pat, ride, wait at home). The dog can't be hurt, lost or neglected; there's no hunger or punishment | Yes | Code review (`NeonCore/Social/Pets.cs`) |
| 35 | 5.1.1 permissions; 5.1.2 data | photo stickers | HIGH if wrong | Decorated photos could have needed new storage or sharing | Stickers, labels, frames and filters are drawn on a canvas in the photo camera's own space, so the existing capture renders them into the same PNG in `persistentDataPath/Photos`. No new files, no Photos library, no share sheet | Yes | Gate: no file/share/Photos code in `UI/SocialPhoto.cs`; existing media-permission checks. Smoke: compares the saved picture with and without the sticker |
| 36 | 4.5.4 notifications; 3.1.1 IAP | daily challenges and streaks | HIGH if wrong | Daily goals and streaks are often paired with push reminders or paid streak repairs | No reminders of any kind (in-game toasts only while playing). Rewards are in-game credits; missing a day never takes anything away (rest days cover gaps, then a fresh start keeps the best streak); nothing is sold | Yes | Gate: no notification or StoreKit code; FAIL if the challenge code takes credits. NeonCore tests: `TestStreakIsGentle` |
| 37 | 3.1.1 IAP | shelter, diner, perks | LOW | New things to pay for | Adoption fee and diner bill in in-game credits; perks are earned by playing | Yes | Source scan (no StoreKit) |
| 38 | 5.2 IP / original content | dog, stickers, shelter, hustle apps, arcade game | LOW | New art and names | The dog is generated from ellipsoid pieces in code (no imported model to license; gate checks `Assets/Game/Pets` has no model/texture/sound files); stickers are drawn from simple shapes in code; names are invented (Tidewag Rescue House, Gullway, Sundial Sessions, Pixel Pier Arcade, Neon Lane Dash) | Yes | Gate brand scan; pets folder check |
| 39 | 2.4.x performance | the dog, the friend, challenges | MEDIUM | Two more animated characters | The dog is one skinned mesh, one material (one draw call), about 1,500 vertices, 1-bone skinning; the friend is one pooled person. The follow brains are structs; the challenge check runs once a second and allocates nothing (NeonCore test) | Yes (cloud) | `TestChallengeCheckDoesNotAllocate` (also covers the dog brain); device profiling still manual |
| 40 | 2.1 completeness | new sheets and apps | MEDIUM | Shelter, diner, decorate panel, FRIENDS / CHALLENGES / DOG apps | Every sheet has DONE; the decorate panel closes with CLOSE or photo mode's DONE; a hangout can be ended from FRIENDS or Messages, and ends itself when a job starts or after a while | Yes (cloud) | Smoke test steps (not yet run on the Mac) |

What was verified for round 7 social in the cloud: the C# compiles against the real Unity 6000.6.3f1 assemblies (apart from errors in other passes' files while they were mid-edit, reported separately), the NeonCore tests pass (`Round7SocialTests`, 24 tests, within the full run), and the release gate's new source checks pass. **Not yet run:** the Unity check on the Mac (the extended smoke test with the six round-7 social lines and its screenshots `Logs/shots/social_*.png`), the iOS export, the full release gate and any device test (the dog's look and gait especially).

## 5. Result

**CONDITIONAL** (as of the 12 Nov verification run; rounds 3-7 still need the Mac run in 4b, 4c and 4d). Still open before an external TestFlight build:

1. **Distribution signing (BLOCKER for upload):** needs Omari's approval to switch from the "Neon Getaway Dev" profile to App Store distribution.
2. **Missing features (#7):** menus, saves, jobs, the phone and sound came back in round 2, and round 3 adds more; What to Test now lists what to try. Re-check against the Swift 0.16 feature list once the Mac run passes.
3. **App Store Connect:** App Privacy → Data Not Collected; age rating answers; beta agreement; privacy policy URL; Test Information.
4. **Fresh-install test on an iPhone.**

Apple's review still decides; this report does not guarantee approval.

See `testflight-release-checklist.md` to re-run, plus `privacy-security-audit.md`, `app-review-notes.md` and `external-tester-guide.md`.
