# Neon Getaway: TestFlight release checklist

Run this before every TestFlight upload. A failing or skipped step never counts as done.

## A. Automated (on the Mac)

1. Close the project in the Unity Editor. Make sure `Tools/unity_check_watch.command` is running in Terminal.
2. Full check: `touch Logs/check_request`, then wait for `DONE.` in `Logs/check/SUMMARY.txt`:
   - 0 compile errors
   - EditMode tests: `failed="0"` (the NeonCore tests: 330 in the cloud run of 21 Nov)
   - renders OK
   - smoke test `OK`, including `knockout ... recovered=True` and the nine round-6 lines (`messages`, `map filters`, `retry`, `difficulty`, `spatial audio`, `stations`, `replay`, `save slots`, `help` ... `ok`)
   - from 0.23.0 also the eight round-10 store + racing lines (`store off`, `store blocked`, `store purchase`, `store cancel`, `store replay`, `store waits for save`, `store settings`, `game center racing` ... `ok`, on mocks)
   - from 0.22.0 also the seven round-9 Game Center lines (`game center catalog`, `signed out`, `sign-in`, `score submit`, `achievement report`, `dashboard`, `offline` ... `ok`, on the mock)
   - from 0.21.0 also the five round-8 UX lines (`app unlocks`, `notification centre`, `controller remap`, `haptics`, `spanish` ... `ok`) and the round-8 performance lines (`prewarm`, `hitch journal`, `crash guard`, `atomic save`, `battery saver` ... `ok`)
3. Build, archive and gate without installing:
   `touch Logs/ios_noinstall Logs/ios_archive Logs/ios_request Logs/check_request`
   and wait for `DONE.` in `Logs/ios/SUMMARY.txt`.
4. Read `Logs/ios/gate.txt` (or run `bash Tools/release_gate.sh`). It must end with `GATE: CONDITIONAL`.
   - Any `FAIL` or `NOT RUN` line means stop and fix it.
   - Each `MANUAL` line goes to section B.

What the gate checks:
- test results and that the check is newer than the source
- export compliance key and no ATS exceptions
- permission strings
- version and build number (higher than `Tools/last_uploaded_build.txt`)
- orientations
- app and Unity privacy manifests, including the UserDefaults reason
- iPhone-only device family
- 1024 px icon with no alpha
- signing type and a Release archive
- scans: secrets, key or profile files in the project, networking code, brand names, Unity data services switched off
- round 9: network code other than GameKit fails; GameKit only in the Game Center bridge and limited to sign-in, scores, achievements and Apple's screens; every Game Center ID is in `GAME_CENTER_SETUP.md`; the exported Game Center entitlement matches `Logs/enable_game_center`; a wider list of real brand, studio, watch/gun maker, gang and drug names
- round 8: no system-notification code anywhere (the notification centre is in-game), the localization tables are plain data with matching placeholders, Spanish declared in Info.plist (MANUAL until it is)

## B. Manual (Omari)

- [ ] Fresh install on an iPhone (delete the app first):
  - cold start
  - drive, brake, drift
  - get out, walk, run, punch
  - get busted (pick up stars, stop next to a patrol)
  - get knocked out
  - switch to another app and back
  - lock and unlock the phone
- [ ] From 0.21.0, Settings › Language › Español on an iPhone with a 1334x750 screen (SE / 8) and on a notch iPhone: title, pause, every settings row, the phone's tiles, bell and notification centre, the remap screen, help chips, results and toasts fit (no text spilling out or cut off). Then back to English.
- [ ] From 0.21.0, App Store Connect → the Spanish (Mexico) listing (see `app-review-notes.md`), once the binary declares Spanish.
- [ ] No Unity logo anywhere: the home-screen icon is the Neon Getaway sunset.
- [ ] Signing for upload: App Store distribution (needs your OK before the project's signing changes).
- [ ] App Store Connect → Agreements: the Free/Paid apps agreement is active (external testing needs it).
- [ ] App Store Connect → App Privacy: "Data Not Collected" (still true with Game Center: see `GAME_CENTER_SETUP.md` section 7); privacy policy URL loads and mentions Game Center.
- [ ] Age rating questionnaire answered as in `app-review-notes.md` (**18+ from 0.22.0**); listing text and screenshots match a mature crime game.
- [ ] Game Center (only for a build with `Logs/enable_game_center`): profiles include the Game Center entitlement; every leaderboard and achievement in `GAME_CENTER_SETUP.md` is created in App Store Connect and added to the version; on an iPhone with a sandbox account: sign-in sheet at most once per launch, Settings › Game Center shows the name, a score and an achievement banner arrive, airplane mode doesn't stop play.
- [ ] In-app purchases (only for a build with `Logs/enable_iap`, from 0.23.0): the four products in `IAP_SETUP.md` are created (Consumable, Ready to Submit, review screenshot), attached to the version; Paid Applications agreement, tax and banking active; age rating "In-App Purchases: Yes"; on an iPhone with a sandbox account: buy, cancel, kill-and-relaunch (cash arrives once), Screen Time "Don't Allow" shows the earn-only sheet.
- [ ] TestFlight → Test Information: Beta App Description, feedback email, What to Test updated for this build.
- [ ] After upload: write the build number into `Tools/last_uploaded_build.txt` and commit.

## C. Upload (only with Omari's explicit OK each time)

1. Archive: `Builds/NeonGetaway.xcarchive` (step A3).
2. Distribute with Xcode Organizer → App Store Connect → Upload. Or use `xcodebuild -exportArchive` with an App Store export options plist and the App Store Connect API key kept outside the project.
3. Wait for processing (5–30 min). Answer export compliance only if asked (it shouldn't be: the key is in the build).
4. Internal group gets it automatically. For external, follow `external-tester-guide.md`.
