# Neon Getaway: Game Center setup (rounds 9-10, version 0.23.0)

**Round 10 changes:** 15 racing leaderboards (driver points, drift score, State Race wins, a sprint and a circuit board
per racing region), 7 racing achievements, points rebalanced to stay within Apple's 1,000 (19 older achievements lost
5 or 10 points: change them in App Store Connect only if they were already created), "Net Worth" excludes cash bought
with real money, the coast run now exists (its hook is live for the race agent), and the game may read the **local
player's own rank** (section 8).

**Status: nothing exists in App Store Connect yet.** None of the leaderboards or achievements below have been created,
and Game Center is switched **off** in builds until Omari does the steps here. The game plays exactly the same without
it: Game Center is optional for the player and optional for the build.

What the game does with Game Center: signs the player in with Apple's own Game Center sign-in, sends leaderboard scores
and achievement progress, and opens Apple's Game Center screens. That is the game's only online feature: no other
network code, no accounts of our own, no analytics, no new permissions. Code: `Assets/Game/Online/` (C#),
`Assets/Plugins/iOS/NGGameCenter.mm` (GameKit), `Assets/Editor/NGPostBuild.cs` (entitlement). The lists below are
written from `Assets/Game/Online/GameCenterCatalog.cs`; `Tools/release_gate.sh` fails if an ID in the code is missing
here.

## 1. Decision for Omari: switching Game Center on for a build

1. **App ID capability.** developer.apple.com › Certificates, Identifiers & Profiles › Identifiers ›
   `com.phoronomicstudios.neongetaway`: check that **Game Center** is ticked.
2. **Provisioning profile.** Builds sign with the existing **"Neon Getaway Dev"** profile
   (UUID `76558bca-ef0f-41f4-a012-af491bf71026`). It must contain the entitlement `com.apple.developer.game-center`.
   Check on the Mac (read-only):
   ```
   security cms -D -i ~/Library/MobileDevice/Provisioning\ Profiles/76558bca-ef0f-41f4-a012-af491bf71026.mobileprovision \
     | plutil -extract Entitlements xml1 -o - - | grep -A1 game-center
   ```
   **Checked in round 9 (1 Dec 2026, read-only):** the copy of this profile embedded in the last build
   (`Builds/NeonGetaway.xcarchive/.../NeonGetaway.app/embedded.mobileprovision`, Name "Neon Getaway Dev",
   UUID `76558bca-ef0f-41f4-a012-af491bf71026`, team X6LZQ3FS36, expires 12 Oct 2027) **does include
   `com.apple.developer.game-center = true`**. So a development build with the flag file should sign as it is.
   Not checked: the App Store distribution profile (none exists in the project yet; make sure it has Game Center).
   If the key isn't there, the profile has to be regenerated after step 1. That changes signing/provisioning, so it is
   Omari's call; the agents don't do it. The App Store distribution profile used for uploads needs it too.
3. **Turn it on for a build:** on the Mac, in the project folder, `touch Logs/enable_game_center`, then build as usual.
   `NGPostBuild` then writes `com.apple.developer.game-center = true` into the target's entitlements file
   (`Unity-iPhone/NeonGetaway.entitlements`, and sets `CODE_SIGN_ENTITLEMENTS` if the project had none) and
   `NGGameCenter = YES` into Info.plist. Without the flag file (the default) the build has no Game Center entitlement,
   `NGGameCenter = NO`, and the game never calls GameKit (Settings › Game Center says it isn't switched on in this
   build). Remove the file to switch it off again. Team, profile and signing style are never changed by the scripts.
   If the profile lacks the entitlement, a build with the flag fails to sign: that is the signal to do step 2.
4. `Tools/release_gate.sh` checks the exported entitlement matches the flag file (FAIL if they disagree) and says
   which way the build is.
5. **App Store Connect › the app › Features › Game Center:** create the leaderboards and achievements below exactly as
   listed (IDs can't be changed or reused once created). Then on the **version** page, in the Game Center section, tick
   Game Center and add all of them, or they won't be live for review.
6. The Swift app's three leaderboards (`neon.weekly.earnings`, `neon.alltime.score`, `neon.networth`), if they exist in
   App Store Connect, are not used by the Unity build. Leave them (IDs can't be deleted once live) or remove them from
   the version; the new IDs below replace them.
7. Testing: development and TestFlight builds use the Game Center sandbox. Sign in on the iPhone under
   Settings › Game Center.

## 2. How the game behaves

- About 3 seconds after launch the game asks GameKit who the player is. If the player isn't signed in, Apple's sign-in
  screen appears **at most once per launch**; if they close it, the game doesn't ask again on its own that launch.
  **Settings › Game Center › OPEN GAME CENTER** (and the Trophies app's Game Center button) signs in on a tap, or opens
  Apple's Game Center screen when signed in.
- No floating Game Center button over the HUD (the access point is kept off).
- While signed in, every ~6 seconds the game sends any leaderboard score that beats the last one Game Center accepted,
  and any achievement progress that moved (Apple's banner shows when one reaches 100%). A send is only marked done when
  Game Center accepts it; a failed one (no connection) waits a minute and is tried again. Nothing waits on the network.
- Signed out, offline or switched off: nothing is sent, nothing is blocked, no error is shown. Progress still counts
  (the save's `round9.gamecenter` block) and is sent the next time the player is signed in.
- In-game trophies still pay their credits in the phone's Trophies app; Game Center achievements mirror 48 of them
  (40 older ones and 8 round-9 loot trophies) and add 17 of their own (10 in round 9, 7 racing ones in round 10).

## 3. Leaderboards (25, all "Classic", not recurring)

App Store Connect › Game Center › Leaderboards › (+) › **Classic Leaderboard**. Reference name and English (U.S.)
display name = the name below. Score Submission Type: **Best Score**. Score format, suffix, sort order and score range
as listed (the range rejects impossible scores). Image optional. Add Spanish (Mexico) names from section 5.

| # | Leaderboard ID | Reference name / display name | Score format | Suffix (English) | Sort | Score range | What it is |
|---|---|---|---|---|---|---|---|
| 1 | `com.phoronomicstudios.neongetaway.leaderboard.netWorth` | Net Worth | Integer | ` cr` | High to Low | 1 – 2,000,000,000 | Cash, bank, businesses, homes and cars (the Records app's net worth), minus cash bought with real money (round 10). |
| 2 | `com.phoronomicstudios.neongetaway.leaderboard.stashCash` | Stash Cash Found | Integer | ` cr` | High to Low | 1 – 2,000,000,000 | All the cash ever found in hidden stashes. |
| 3 | `com.phoronomicstudios.neongetaway.leaderboard.topSpeed` | Top Speed | Integer | ` km/h` | High to Low | 1 – 700 | Fastest the player has driven, km/h. |
| 4 | `com.phoronomicstudios.neongetaway.leaderboard.longestDrift` | Longest Drift | Elapsed Time – To the Hundredth of a Second | (none) | High to Low | 1 – 60,000 | Longest unbroken slide (sent in hundredths of a second). |
| 5 | `com.phoronomicstudios.neongetaway.leaderboard.longestJump` | Longest Jump | Fixed Point – To 1 Decimal | ` m` | High to Low | 1 – 10,000 | Longest landed jump in a vehicle (sent in tenths of a metre). |
| 6 | `com.phoronomicstudios.neongetaway.leaderboard.coastRun` | Fastest Coast Run | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 360,000,000 | Quickest time on the coast run (sent in hundredths of a second; lower is better). |
| 7 | `com.phoronomicstudios.neongetaway.leaderboard.leaguePoints` | Race League Points | Integer | ` pts` | High to Low | 1 – 10,000 | Harborline race league points in one season (Game Center keeps the best season). |
| 8 | `com.phoronomicstudios.neongetaway.leaderboard.watchValue` | Watch Collection Value | Integer | ` cr` | High to Low | 1 – 2,000,000,000 | Value of the watch collection stored at the player's homes (the loot block). |
| 9 | `com.phoronomicstudios.neongetaway.leaderboard.hoodRep` | Hood Rep | Integer | ` rep` | High to Low | 1 – 2,000,000,000 | Respect earned with the neighbourhood crews (the combat block: positive standing summed). |
| 10 | `com.phoronomicstudios.neongetaway.leaderboard.fiveStarSurvival` | Five-Star Survival | Elapsed Time – To the Second | (none) | High to Low | 1 – 86,400 | Longest time staying free at five wanted stars (seconds). |
| 11 | `com.phoronomicstudios.neongetaway.leaderboard.driverPoints` | Driver Points | Integer | ` pts` | High to Low | 1 – 100,000,000 | Best driver points reached on the racing ladder. |
| 12 | `com.phoronomicstudios.neongetaway.leaderboard.driftScore` | Drift Score | Integer | ` pts` | High to Low | 1 – 100,000,000 | Best drift score in one run. |
| 13 | `com.phoronomicstudios.neongetaway.leaderboard.stateRaceWins` | State Race Wins | Integer | ` wins` | High to Low | 1 – 1,000,000 | State Races won. |
| 14 | `com.phoronomicstudios.neongetaway.leaderboard.sprintPortAurora` | Sprint: Port Aurora | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 1,000 – 360,000 | Fastest sprint race in Port Aurora (hundredths of a second; lower is better). |
| 15 | `com.phoronomicstudios.neongetaway.leaderboard.circuitPortAurora` | Circuit: Port Aurora | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 720,000 | Fastest circuit race (total time) in Port Aurora (hundredths of a second; lower is better). |
| 16 | `com.phoronomicstudios.neongetaway.leaderboard.sprintBay` | Sprint: Aurora Bay | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 1,000 – 360,000 | Fastest sprint race in Aurora Bay (hundredths of a second; lower is better). |
| 17 | `com.phoronomicstudios.neongetaway.leaderboard.circuitBay` | Circuit: Aurora Bay | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 720,000 | Fastest circuit race (total time) in Aurora Bay (hundredths of a second; lower is better). |
| 18 | `com.phoronomicstudios.neongetaway.leaderboard.sprintCoast` | Sprint: Titan Coast | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 1,000 – 360,000 | Fastest sprint race in Titan Coast (hundredths of a second; lower is better). |
| 19 | `com.phoronomicstudios.neongetaway.leaderboard.circuitCoast` | Circuit: Titan Coast | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 720,000 | Fastest circuit race (total time) in Titan Coast (hundredths of a second; lower is better). |
| 20 | `com.phoronomicstudios.neongetaway.leaderboard.sprintValley` | Sprint: Harvest Valley | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 1,000 – 360,000 | Fastest sprint race in Harvest Valley (hundredths of a second; lower is better). |
| 21 | `com.phoronomicstudios.neongetaway.leaderboard.circuitValley` | Circuit: Harvest Valley | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 720,000 | Fastest circuit race (total time) in Harvest Valley (hundredths of a second; lower is better). |
| 22 | `com.phoronomicstudios.neongetaway.leaderboard.sprintMountains` | Sprint: Grizzly Mountains | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 1,000 – 360,000 | Fastest sprint race in Grizzly Mountains (hundredths of a second; lower is better). |
| 23 | `com.phoronomicstudios.neongetaway.leaderboard.circuitMountains` | Circuit: Grizzly Mountains | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 720,000 | Fastest circuit race (total time) in Grizzly Mountains (hundredths of a second; lower is better). |
| 24 | `com.phoronomicstudios.neongetaway.leaderboard.sprintDesert` | Sprint: Ember Desert | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 1,000 – 360,000 | Fastest sprint race in Ember Desert (hundredths of a second; lower is better). |
| 25 | `com.phoronomicstudios.neongetaway.leaderboard.circuitDesert` | Circuit: Ember Desert | Elapsed Time – To the Hundredth of a Second | (none) | Low to High | 3,000 – 720,000 | Fastest circuit race (total time) in Ember Desert (hundredths of a second; lower is better). |

## 4. Achievements (65; 990 points of Apple's 1,000 limit)

App Store Connect › Game Center › Achievements › (+). Reference name = the title. Achievable more than once: **No**.
Each needs an image (512×512 or 1024×1024 PNG; one shared neon trophy is fine to start). English (U.S.) localization
with the title and both descriptions; "Hidden: Yes" keeps it hidden until earned.

| # | Achievement ID | Title | Pre-earned description | Earned description | Points | Hidden | Source |
|---|---|---|---|---|---|---|---|
| 1 | `com.phoronomicstudios.neongetaway.achievement.firstJob` | Open for Business | Finish your first job. | You finished your first job. | 5 | No | trophy `firstJob` |
| 2 | `com.phoronomicstudios.neongetaway.achievement.jobs25` | Regular | Finish 25 jobs. | You finished 25 jobs. | 15 | No | trophy `jobs25` |
| 3 | `com.phoronomicstudios.neongetaway.achievement.jobs100` | Port Aurora's Finest | Finish 100 jobs. | You finished 100 jobs. | 25 | No | trophy `jobs100` |
| 4 | `com.phoronomicstudios.neongetaway.achievement.everyJob` | Seen It All | Finish every job on the map. | You finished every job on the map. | 25 | No | trophy `everyJob` |
| 5 | `com.phoronomicstudios.neongetaway.achievement.firstBusiness` | Owner | Buy your first business. | You bought your first business. | 10 | No | trophy `firstBusiness` |
| 6 | `com.phoronomicstudios.neongetaway.achievement.tycoon` | Tycoon | Own every business in Port Aurora. | You own every business in Port Aurora. | 25 | No | trophy `tycoon` |
| 7 | `com.phoronomicstudios.neongetaway.achievement.worth50k` | Net Worth 50K | Reach a net worth of 50,000. | You reached a net worth of 50,000. | 10 | No | trophy `worth50k` |
| 8 | `com.phoronomicstudios.neongetaway.achievement.worth250k` | Net Worth 250K | Reach a net worth of 250,000. | You reached a net worth of 250,000. | 20 | No | trophy `worth250k` |
| 9 | `com.phoronomicstudios.neongetaway.achievement.collector` | Collector | Keep four vehicles in your garage. | You keep four vehicles in your garage. | 10 | No | trophy `collector` |
| 10 | `com.phoronomicstudios.neongetaway.achievement.skilled` | Specialist | Take any skill to level 5. | You took a skill to level 5. | 15 | No | trophy `skilled` |
| 11 | `com.phoronomicstudios.neongetaway.achievement.marathon` | Marathon | Run 40,000 m on foot. | You ran 40,000 m on foot. | 10 | No | trophy `marathon` |
| 12 | `com.phoronomicstudios.neongetaway.achievement.photographer` | Say Cheese | Take a photo in photo mode. | You took a photo in photo mode. | 5 | No | trophy `photographer` |
| 13 | `com.phoronomicstudios.neongetaway.achievement.showroom` | New-Car Smell | Buy a car at the Tidewater Motor Gallery. | You bought a car at the Tidewater Motor Gallery. | 10 | No | trophy `showroom` |
| 14 | `com.phoronomicstudios.neongetaway.achievement.everyHome` | Keys to the City | Own a place in every neighbourhood. | You own a place in every neighbourhood. | 20 | No | trophy `everyHome` |
| 15 | `com.phoronomicstudios.neongetaway.achievement.fullyTuned` | Nothing Left to Tune | Max out every upgrade track. | You maxed out every upgrade track. | 15 | No | trophy `fullyTuned` |
| 16 | `com.phoronomicstudios.neongetaway.achievement.speedDemon` | Speed Demon | Hit 160 km/h. | You hit 160 km/h. | 10 | No | trophy `speedDemon` |
| 17 | `com.phoronomicstudios.neongetaway.achievement.drifter` | Sideways | Hold a drift for 3 seconds. | You held a drift for 3 seconds. | 10 | No | trophy `drifter` |
| 18 | `com.phoronomicstudios.neongetaway.achievement.ghostBuster` | Faster Than Nova | Beat Nova for a Street Challenge gold. | You beat Nova for a Street Challenge gold. | 15 | No | trophy `ghostBuster` |
| 19 | `com.phoronomicstudios.neongetaway.achievement.explorer` | Local | Find every neighbourhood in Port Aurora. | You found every neighbourhood in Port Aurora. | 15 | No | trophy `explorer` |
| 20 | `com.phoronomicstudios.neongetaway.achievement.sightseer` | Sightseer | See every landmark in Port Aurora. | You saw every landmark in Port Aurora. | 15 | No | trophy `sightseer` |
| 21 | `com.phoronomicstudios.neongetaway.achievement.raceChampion` | Street Royalty | Beat all three rivals in the street race series. | You beat all three street race rivals. | 20 | No | trophy `raceChampion` |
| 22 | `com.phoronomicstudios.neongetaway.achievement.plazaLegend` | Plaza Legend | Score 3,000 in one line at the Sundial skate plaza. | You scored 3,000 in one skate line. | 15 | No | trophy `plazaLegend` |
| 23 | `com.phoronomicstudios.neongetaway.achievement.vanished` | Now You See Me | Shake the heat with a respray or a quiet car swap. | You shook the heat with a respray or a car swap. | 10 | No | trophy `vanished` |
| 24 | `com.phoronomicstudios.neongetaway.achievement.angler` | Angler | Catch 10 fish off Sundial Pier. | You caught 10 fish off Sundial Pier. | 10 | No | trophy `angler` |
| 25 | `com.phoronomicstudios.neongetaway.achievement.tackleBox` | Full Tackle Box | Catch every kind of fish in the bay. | You caught every kind of fish in the bay. | 15 | No | trophy `tackleBox` |
| 26 | `com.phoronomicstudios.neongetaway.achievement.wholeCrew` | The Whole Crew | Hang out with all five friends. | You hung out with all five friends. | 15 | No | trophy `wholeCrew` |
| 27 | `com.phoronomicstudios.neongetaway.achievement.bestMates` | Best Mates | Reach the top friendship level with someone. | You reached the top friendship level. | 15 | No | trophy `bestMates` |
| 28 | `com.phoronomicstudios.neongetaway.achievement.newBestFriend` | New Best Friend | Adopt a dog from the Tidewag Rescue House. | You adopted a dog. | 5 | No | trophy `newBestFriend` |
| 29 | `com.phoronomicstudios.neongetaway.achievement.onARoll` | On a Roll | Reach a 7-day challenge streak. | You reached a 7-day challenge streak. | 15 | No | trophy `onARoll` |
| 30 | `com.phoronomicstudios.neongetaway.achievement.sideMoney` | Side Money | Earn 5,000 on the side. | You earned 5,000 on the side. | 10 | No | trophy `sideMoney` |
| 31 | `com.phoronomicstudios.neongetaway.achievement.rideRegular` | Five-Star Regular | Give 10 rides as a rideshare driver. | You gave 10 rideshare rides. | 10 | No | trophy `rideRegular` |
| 32 | `com.phoronomicstudios.neongetaway.achievement.compWinner` | Podium Top Step | Win a skate comp. | You won a skate comp. | 15 | No | trophy `compWinner` |
| 33 | `com.phoronomicstudios.neongetaway.achievement.houseFlipper` | Flipped It | Sell a renovated house for a profit. | You sold a renovated house for a profit. | 15 | No | trophy `houseFlipper` |
| 34 | `com.phoronomicstudios.neongetaway.achievement.stormChaser` | Storm Chaser | Be out in three thunderstorms. | You were out in three thunderstorms. | 10 | No | trophy `stormChaser` |
| 35 | `com.phoronomicstudios.neongetaway.achievement.leagueChampion` | League Champion | Win the Harborline League Finals. | You won the Harborline League Finals. | 25 | No | trophy `leagueChampion` |
| 36 | `com.phoronomicstudios.neongetaway.achievement.outOfTheLight` | Out of the Spotlight | Lose the police helicopter at five stars. | You lost the police helicopter at five stars. | 20 | No | trophy `outOfTheLight` |
| 37 | `com.phoronomicstudios.neongetaway.achievement.stuntCity` | Stunt City | Clear all ten stunt jumps. | You cleared all ten stunt jumps. | 20 | No | trophy `stuntCity` |
| 38 | `com.phoronomicstudios.neongetaway.achievement.neonComplete` | Every Last Glow | Find all 30 neon tags. | You found all 30 neon tags. | 25 | No | trophy `neonComplete` |
| 39 | `com.phoronomicstudios.neongetaway.achievement.postcards` | Postcards | Photograph all ten landmarks for the photo hunt. | You photographed all ten landmarks. | 15 | No | trophy `postcards` |
| 40 | `com.phoronomicstudios.neongetaway.achievement.souvenirShelf` | Souvenir Shelf | Collect every night market souvenir. | You collected every night market souvenir. | 10 | No | trophy `souvenirShelf` |
| 41 | `com.phoronomicstudios.neongetaway.achievement.stashHound` | Under the Mattress | Find 10 cash stashes. | You found 10 cash stashes. | 10 | No | trophy `stashHound` |
| 42 | `com.phoronomicstudios.neongetaway.achievement.stashHunter` | Stash Hunter | Find 10,000 in hidden stashes. | You found 10,000 in hidden stashes. | 15 | No | hook |
| 43 | `com.phoronomicstudios.neongetaway.achievement.safeCracker` | Paper Trail | Crack a safe with the code you found in the room. | You cracked a safe with the code you found. | 10 | No | trophy `safeCracker` |
| 44 | `com.phoronomicstudios.neongetaway.achievement.safeMaster` | Combination Artist | Crack 15 safes. | You cracked 15 safes. | 15 | No | trophy `safeMaster` |
| 45 | `com.phoronomicstudios.neongetaway.achievement.firstWatch` | Time on Your Side | Store a rare watch in your display case. | You stored a rare watch in your display case. | 5 | No | trophy `firstWatch` |
| 46 | `com.phoronomicstudios.neongetaway.achievement.watchCase` | The Full Case | Store 10 rare watches at home. | You stored 10 rare watches at home. | 15 | No | trophy `watchCase` |
| 47 | `com.phoronomicstudios.neongetaway.achievement.allWatches` | Every Tick | Store one of every rare watch at your homes. | You stored one of every rare watch. | 25 | No | loot block |
| 48 | `com.phoronomicstudios.neongetaway.achievement.papersPlates` | Papers and Plates | Keep a stolen supercar. | You kept a stolen supercar. | 15 | No | trophy `papersPlates` |
| 49 | `com.phoronomicstudios.neongetaway.achievement.fromTheScrap` | From the Scrap Heap | Rebuild a junkyard wreck. | You rebuilt a junkyard wreck. | 15 | No | trophy `fromTheScrap` |
| 50 | `com.phoronomicstudios.neongetaway.achievement.impoundRaid` | Lot Lizard | Drive a car out of the police impound lot. | You drove a car out of the police impound lot. | 20 | Yes | trophy `impoundRaid` |
| 51 | `com.phoronomicstudios.neongetaway.achievement.firstCabin` | Off the Grid | Find a hidden cabin. | You found a hidden cabin. | 5 | No | hook |
| 52 | `com.phoronomicstudios.neongetaway.achievement.allCabins` | Grizzly Country | Find every hidden cabin in Solara State. | You found every hidden cabin in Solara State. | 25 | No | hook |
| 53 | `com.phoronomicstudios.neongetaway.achievement.firstFlight` | Wheels Up | Take off in an aircraft. | You took off in an aircraft. | 15 | No | vehicles block |
| 54 | `com.phoronomicstudios.neongetaway.achievement.jetLanding` | Greased It | Land a jet on a runway. | You landed a jet on a runway. | 20 | Yes | hook |
| 55 | `com.phoronomicstudios.neongetaway.achievement.fiveStarMinute` | Still Standing | Stay free for a minute at five stars. | You stayed free for a minute at five stars. | 15 | No | hook |
| 56 | `com.phoronomicstudios.neongetaway.achievement.fiveStarFive` | Untouchable | Stay free for five minutes at five stars. | You stayed free for five minutes at five stars. | 25 | No | hook |
| 57 | `com.phoronomicstudios.neongetaway.achievement.coastRunner` | Coast to Coast | Finish the coast run. | You finished the coast run. | 15 | No | hook |
| 58 | `com.phoronomicstudios.neongetaway.achievement.bigAir` | Big Air | Land a 50 m jump in a vehicle. | You landed a 50 m jump. | 15 | No | hook |
| 59 | `com.phoronomicstudios.neongetaway.achievement.lightsOut` | Lights Out | Finish a sprint or circuit race. | You finished a sprint or circuit race. | 5 | No | hook (round 10 racing) |
| 60 | `com.phoronomicstudios.neongetaway.achievement.stateRaceWinner` | State Line Champion | Win a State Race. | You won a State Race. | 20 | No | hook (round 10 racing) |
| 61 | `com.phoronomicstudios.neongetaway.achievement.stateRaceTen` | Talk of the State | Win 10 State Races. | You won 10 State Races. | 30 | No | hook (round 10 racing) |
| 62 | `com.phoronomicstudios.neongetaway.achievement.smokeShow` | Smoke Show | Score 50,000 in one drift run. | You scored 50,000 in one drift run. | 15 | No | hook (round 10 racing) |
| 63 | `com.phoronomicstudios.neongetaway.achievement.rankedDriver` | Ranked Driver | Reach 1,000 driver points. | You reached 1,000 driver points. | 20 | No | hook (round 10 racing) |
| 64 | `com.phoronomicstudios.neongetaway.achievement.mapBurner` | Map Burner | Set a sprint time in every racing region. | You set a sprint time in every racing region. | 20 | No | hook (round 10 racing) |
| 65 | `com.phoronomicstudios.neongetaway.achievement.lapOfTheState` | Lap of the State | Set a circuit time in every racing region. | You set a circuit time in every racing region. | 20 | No | hook (round 10 racing) |

"Source: trophy" achievements report the in-game trophy's own progress (`Assets/NeonCore/Economy/Achievements.cs`,
same key; the loot ones read the round-9 loot block). "Every Tick" reads the loot block directly. "Source: hook"
achievements are fed by the round-9 systems through `GameCenterHooks` (section 6); until a
system makes its call, its achievements simply stay at 0%. The "Family" trophy (Juno Calder's chapter) has no Game
Center achievement: the game is free play from round 9.

## 5. Spanish (Mexico) names for App Store Connect

Leaderboards: Patrimonio neto · Efectivo de escondites · Velocidad máxima · Derrape más largo · Salto más largo ·
Ruta de la costa más rápida · Puntos de la liga · Valor de la colección de relojes · Respeto del barrio ·
Supervivencia a cinco estrellas · Puntos de piloto · Puntuación de derrape · Victorias en Carreras Estatales ·
Sprint: … / Circuito: … + the region name (Port Aurora, Bahía Aurora, Costa Titán, Valle Cosecha, Montañas Grizzly,
Desierto Ascua). Suffixes: " cr", " km/h", " m", " pts", " resp.", " victorias".
Achievement text can stay English at first; Spanish can be added later without a new build.

## 6. Hooks (one-line calls the round-9 systems make)

Each hook only raises a static event (`Assets/Game/Online/GameCenterHooks.cs`); it allocates nothing and is safe
signed out, in the Editor and in tests. Call it from the Unity-side code where the moment happens (NeonCore rules can't
see the Game assembly).

| Call | Where (exact spot found in the round-9 code) |
|---|---|
| `GameCenterHooks.StashFound(cash);` | `Assets/Game/Loot/LootFeatures.cs`, inside `if (cash > 0)` after `int cash = Stashes.Take(s, d, Session.Now);` |
| `GameCenterHooks.StashFound(haul.Cash);` | `Assets/Game/Combat/CombatFeatures.cs`, next to the `"STASH: +{0}, {1} packages"` toast (crew stash raid) |
| `GameCenterHooks.StashFound(cash);` | `Assets/Game/Combat/CombatFeatures.cs`, next to the `"STASH CAR: +{0}, 1 package"` toast |
| `GameCenterHooks.Cabins(cabinsVisited, StateAnchors.All(AnchorKind.MountainCabin).Count);` | `Assets/Game/Loot/LootFeatures.cs`, when the player enters a mountain cabin room for the first time (the loot pass keeps the visited count) |
| `GameCenterHooks.JetLanded();` | `Assets/Game/Aircraft/FlightFeatures.cs`, `case FlightEvent.Landed:` when the aircraft is a jet (the Altair or the Starling, `EngineVoice.Jet`) |
| `GameCenterHooks.JumpLanded(r.Distance);` | `Assets/Game/Meta/EventsFeatures.cs`, in `Landed(StuntResult r)` (metres; cleared jumps only: `if (r.Cleared)`) |
| `GameCenterHooks.WantedSurvival(stars, secondsSinceReachingThoseStars);` | wherever the chase is ticked (e.g. `EventsFeatures.HeliTick`, which reads `City.Pursuit.Heat.Stars` every frame): keep a timer that starts when stars reach 5 and resets below; calling it every frame is fine (no allocation) |
| `GameCenterHooks.CoastRun(seconds);` | Round 10: the race agent's coast run, when a run is **finished** (total seconds; lower is better). "Fastest Coast Run" and "Coast to Coast" are fed by it |
| `GameCenterHooks.DriverPoints(points);` | Round 10 race systems: whenever the player's driver points (the racing ladder) change; send the current total (the best is kept) |
| `GameCenterHooks.DriftScore(score);` | Round 10: when a drift run / drift zone ends, with its score |
| `GameCenterHooks.SprintFinished(region, seconds);` | Round 10: a sprint race finished (any place), total time; `region` = the race's `StateAnchor.Region` (e.g. the RaceMeet anchor's region) or a key below |
| `GameCenterHooks.CircuitFinished(region, seconds);` | Round 10: a circuit race finished, total time over all laps |
| `GameCenterHooks.StateRaceWon();` | Round 10: the player won a State Race |

Racing regions (`GameCenterCatalog.RaceRegions`; `RaceRegionKey` maps any map region name, unknown → Port Aurora):
`portAurora` (Port Aurora) · `bay` (Aurora Bay, Dawnline Strait, Pelican Reach, Reedwater Delta, Corvo Hills, The
Peninsula, East Bay, North Bay) · `coast` (Titan Coast, Grand Sur Coast, Sundown Ocean, Sentinel Isles, Isla Coral) ·
`valley` (Harvest Valley, Vinara Valley) · `mountains` (Grizzly Mountains, Hesper Highlands, Mirrormere Lake) ·
`desert` (Ember Desert, Furnace Basin, Calima Desert, Starline Basin, Saltmere).

Read straight from the save (no hook needed): net worth, top speed, longest drift, race league points, hood rep
(positive standing with every crew in the combat block), first flight (take-offs in the vehicles block), the watch
collection value and the rare-watch set (the loot block's stored watches: carried loot doesn't count until it is stored
at a home), and the 48 trophy-based achievements (safes, stashes found, watches, kept cars, rebuilds and the impound
come from the loot block through the trophies).

## 7. Privacy

Game Center data (the player's Game Center identity, scores and achievements) goes to **Apple**, under Apple's Game
Center privacy terms, and only when the player is signed in. Phoronomic Studios runs no server and receives none of it.
Apple's App Privacy guidance: "You are not responsible for disclosing data collected by Apple", and "collect" means
sending data off the device in a way that *you* or your partners can access. So the App Privacy answer stays **Data Not
Collected** (docs/privacy-security-audit.md). One known App Review risk: some games using only GameKit have been asked
to show that scores go to a global leaderboard; the game says so in Settings › Game Center and Settings › About, and
the sign-in is Apple's own screen. Encryption: only Apple's (GameKit/iOS), so `ITSAppUsesNonExemptEncryption = NO`
still holds.

## 8. The local player's own rank (round 10)

The State Race invitation may say where the player stands. `GameCenterService.LocalRank(key, done)` (C#) →
`IGameCenter.LoadLocalRank` → `NGGCLoadLocalRank` (NGGameCenter.mm): `GKLeaderboard loadLeaderboardsWithIDs`, then
`loadEntriesForPlayers:@[localPlayer] timeScope:AllTime` — the request names **only the local player**, so GameKit
returns only that player's entry (rank and score). Nobody else's name, score or rank is downloaded, shown or kept;
there is still no multiplayer, friends list or other players' data beyond Apple's own Game Center screens. (The brief
suggested `loadEntriesForPlayerScope`; that call also downloads the top entries of the board, so the narrower call
was used. Its one cost: the board's player count isn't known, `GcRank.Players` is 0.)

```csharp
GameCenterService.LocalRank("stateRaceWins", r => {
    if (r.Ranked) inviteLine = Loc.F("You're #{0} in the state.", r.Rank);   // r.Score = your score on that board
});
```

`done` is called exactly once: at once with `Rank 0` when signed out, Game Center is off or the key is unknown; later
with the answer otherwise (Rank 0 if the player has no score there yet or the request failed). One request per board
at a time; call it from a menu, not per frame. `Tools/release_gate.sh` fails if leaderboard entries are read any other
way.
