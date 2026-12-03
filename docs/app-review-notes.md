# Neon Getaway: App Review notes and TestFlight text

These fields go into App Store Connect.

## Beta App Description

Neon Getaway is an original third-person open-world crime game for adults, set in Port Aurora, a fictional harbour city, and the invented Solara State around it.
- Drive sports cars, vans and motorbikes through the docks, by day, by night and in the rain.
- Get out and walk among the city's people.
- Take jobs, run businesses, buy cars and homes, tune and repair your rides.
- Stay ahead of the patrols when your heat rises.
- From 0.22.0 (18+): free roam across all of Solara State, guns and rival crews, break-ins, safes and rare watches,
  flying, climbing, and Game Center leaderboards and achievements (optional).
- From 0.23.0: garages (repair, tuning, body and paint), street racing across the state, and optional cash top-ups
  (in-app purchases, only in builds that have them switched on).
- From 0.24.0: livelier state towns (traffic and parked cars that fit the region, climbable houses), smoother fast
  travel, people who talk less through walls, and fairer racing AI.

## What to Test (0.24.0)

DRAFT by the release agent (round 11), written from the round-11 code and smoke tests in the cloud tree: the
coordinator checks items 2-5 against the other round-11 agents' final reports before upload.

This build is polish across the whole state: towns that feel lived in, smoother travel, better street life and fairer
races. Your saves come across.

Please try:
1. **State towns:** drive into a valley farm town, the mountain villages and the rich hills. The traffic should fit
   the place (work vans and trucks in the valley, off-roaders and dirt bikes in the mountains, exotics in the hills)
   and cars should be parked along the town streets. On foot, run at a house from its yard, jump and climb onto the
   roof. Tell us any house you can't climb or any car parked somewhere odd.
2. **Fast travel:** going a long way across the state should fade to "Arriving in …" for a moment instead of the
   game freezing. Tell us if any trip still stutters, and how long the card stays up on your phone.
3. **Street life:** Settings › People (chatter On / Fewer / Off, outfit comments, speech bubble size). People should no
   longer react to stares through walls or talk over rooftops. Held-up crew members raise their hands; a smashed car
   window leaves glass on the road.
4. **Driving and racing:** Settings › Driving now has tilt steering (tap RECENTRE on the dash to set straight ahead)
   and a counter-steer aid for touch. Slides leave tyre marks and smoke; brake discs glow at night. Street challenges
   start rolling, with a countdown beside the dash. The AI racers should launch and finish cleanly (no stalling in the
   kerb or reversing at the start).
5. **Night and flying:** state garages lit at night in their shop's colour, gun flashes lighting the street, and the
   view from a plane high over the state (hazy toward the horizon, never an edge of the world).
6. **Spanish:** loot screens (break-ins, safes, the fence, junkyard rebuilds) and garage price lines are now fully in
   Spanish; tell us anything still in English or cut off.

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## What to Test (0.23.0)

DRAFT by the release agent: the coordinator checks items 1-5 against the round-10 agents' reports before upload.

This build is about cars: new handling, garages, street racing and racing leaderboards. Your saves come across.

Please try:
1. **Driving:** brake while turning to step the rear out, the handbrake for hairpins, a stab of throttle to start a
   drift, then feather the throttle to hold the angle (flooring it spins you). Try the assists and the throttle aid on
   touch, and a controller's analog triggers. Tell us which cars feel right and which don't.
2. **Garages:** repair at Kettle Street Auto Repair, tune at Signal Tune Works (engine, gearbox, suspension, tyres,
   grip vs drift setup), paint and parts at Ember Hill Body & Paint. Check that every change is visible on the car and
   in how it drives.
3. **Racing:** the night meet at Pier 9, sprints and circuits around the state, drift runs, coast runs, rivals and the
   driver-points ladder, a State Race invitation. Do the police show up, and are the AI cars fair after a crash?
4. **People and streets:** the new pedestrian and robbery behaviour (tell us anything that looks odd).
5. **Short on cash:** at a garage without enough cash for a job, a sheet shows how much you're short and how to earn
   it (a side job or a race nearby, with GPS). In builds with purchases switched on it also shows optional cash
   top-ups with App Store prices. TestFlight purchases use Apple's sandbox and are **free**: buy one, check the cash
   arrives once, try cancelling, and (if you can) kill the app right after confirming: the cash must arrive once on the
   next launch. Settings › Purchases explains them. No purchase sheet should ever appear while driving or racing.
6. **Game Center (builds with it switched on):** racing leaderboards (driver points, drift score, State Race wins,
   sprint and circuit times per region) and seven racing achievements.
7. **Spanish:** the new garage, racing and purchase screens; tell us anything cut off.

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## What to Test (0.22.0)

This build is a big one: the game is now **rated 18+** and plays as free roam across all of **Solara State**, with guns
and crews, break-ins and loot, flying, new cars and bikes, climbing and Game Center. There is no storyline any more:
side missions and activities replace it. Your saves come across (the save gains a "round 9" block; nothing you had is
taken away).

Please try:
1. **Solara State:** drive out of Port Aurora over the bridges and along the coast highway, into the valley, the desert
   and up into the Grizzly Mountains. The map (Phone › MAP) shows the whole state; set a GPS route to a far town. Tell
   us where it stutters while new land streams in, and anywhere you fall through the ground or hit invisible walls.
2. **Combat:** buy a carry permit and a weapon at the gun shop, aim (the camera goes over the shoulder), fire, reload,
   swap shoulders. Try aim assist, snap, gyro aiming and the crosshair settings (Settings and the combat controls
   screen). Try Heartline: time slows, tag targets, release to fire. Work a job for a crew, or raid a rival crew's
   stash house or stash car and see them come for you. Violence in a hood brings the police in two or three minutes;
   at high stars officers are armed and the helicopter comes up.
3. **Penalties:** get killed (you wake at the hospital and pay ¢1,000, everything you own is kept) and get busted
   (¢1,000 plus ¢2,500 bail, never below zero). Loot you're carrying is lost either way: it is only yours once stored
   at one of your homes.
4. **Loot:** break into a mansion, house, warehouse, stash house or mountain cabin. Read the clue in the room, crack the
   safe (a wrong guess trips the alarm), search the glowing stash spots, then carry it home and store it (Phone ›
   LOOT). Follow a rare-watch rumour or riddle to its vault. Steal a supercar from a mansion drive and deliver it home
   to keep it (papers and plates) or chop it; get a car back from the police impound (pay, or cut the fence and run).
   Tow a junkyard wreck home and rebuild it stage by stage. Side jobs arrive by text.
5. **Flying:** at an airfield or a helipad, walk up to an aircraft and press ENTER. Throttle, pitch and roll with the
   stick, yaw buttons, gear, the overlook camera. Take off, land on a runway or a pad, and tell us how stalls and
   crashes feel.
6. **Vehicles:** the new handling (drift from DRIFT or a flick, counter-steer assist levels), NITRO from drifts, near
   misses, air and slipstreams; motorbike wheelies, stoppies and getting thrown off in a hard crash; HOOK / DROP with
   a tow truck or pickup; the new exotic cars and bikes (rare in rich areas' traffic).
7. **Movement:** JUMP, climb onto walls and roofs, run across roofs and drop off with a roll; a punch in the air is a
   flying knee.
8. **Game Center (only if this build has it switched on):** Apple's sign-in sheet appears at most once after launch;
   close it and keep playing. Settings › Game Center shows whether you're signed in and opens Game Center; Phone ›
   Trophies has the same button. Earn a trophy and check the achievement and its banner; set a top speed or a long
   drift and look at the leaderboards. Put the phone in airplane mode: nothing should change in play, and scores go up
   later. TestFlight uses Apple's Game Center sandbox.
9. **Spanish:** the new combat, loot, flying and vehicle screens and toasts are translated; tell us anything cut off.

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## What to Test (0.21.0)

This build adds Spanish, a notification centre, apps that arrive as you play, controller remapping, haptic settings, city events, smoother performance and more people details. Your saves come across: the apps you've already used stay on your phone, and the save gains a "round 8" block (nothing you had changes).

Please try:
1. **New player, new apps:** start a new game in an empty save slot. The phone starts with Map, Messages, Jobs, Garage, Radio, Help and Settings. Finish a job, earn some money, explore a couple of neighbourhoods: each new app arrives with a "NEW APP" toast, a badge, and a short intro card the first time you open it. Settings › Phone › Show all apps shows everything at once. If you load an older save, all the apps you used are still there.
2. **Notification centre:** texts, trophies, challenges, city events, new apps and full business tills are kept. Open the phone and tap the bell at the top, or swipe down on the phone's top bar. Tap a line to jump to its app; CLEAR ALL empties it. App tiles and the phone button show what's unread. Nothing ever appears outside the game.
3. **Spanish:** Settings › Language: System, English or Español. The HUD, menus, settings, pause, title, the phone's home screen and app names, help topic titles, results and the common toasts switch straight away. Job briefs, texts from contacts and help articles stay English for now. Tell us anything that's cut off, too long or sounds unnatural, and on which iPhone.
4. **Controller remapping:** with a controller connected, Settings › REMAP CONTROLLER BUTTONS. Tap an action and press the button you want. Putting two actions on one button swaps them; a clash that can't be swapped shows in red; RESET ALL puts everything back. The button hints at the bottom of the screen follow your map.
5. **Touch buttons:** Settings › Camera and controls › Touch button size and Touch button opacity (left-handed layout still works with both).
6. **Haptics:** Settings › Haptics: Off, Light or Full, and switches for crashes, punches, menu taps and events (jobs, rewards, getting busted). Menu taps are always a light tick. Tell us how Light and Full feel.
7. **City events:** weather events (marine fog over the bay, a heatwave, thunderstorms), the Tidelight Festival and the night market, the race league (score in the street races during the week, qualify for the Thursday finals), Harbor Patrol's helicopter at five stars (hide in the tunnel, a garage or under the park trees), ten stunt jumps, thirty neon tags to find, and the landmark photo hunt in photo mode.
8. **Performance:** the first sight of rain, neon, a room or a boat should no longer stutter. Settings › Graphics › Battery saver (30 fps, a softer picture, fewer people far away); the game also eases off by itself when the phone gets hot. Tell us about any hitch and where it happened.
9. **People:** friends and riders sit as passengers with their hands in their laps and use the side doors; the Gullway rider is a person you pick up; the jet ski has a rider; your van becomes the taco truck when you own it.

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## What to Test (0.20.0)

This build adds friends, a dog, photo stickers, daily challenges, side hustles and new places. Your saves come across (the save gains a new "round 7" block; nothing you had changes).

Please try:
1. **Friends and hangouts:** Phone › MESSAGES, open a contact's thread and pick a hangout under "Hang out with...": shoot hoops (Ember Hill half-court), a gym session (Sundial beach gym), fishing (Sundial Pier), the Satellite Diner or the night car meet (after 8 pm). Each friend has free hours; if they're busy they tell you when they're free. They walk over, come with you (they hop in when you drive), and join in when you use the place. Phone › FRIENDS shows friendship levels and the perks they unlock (Tavi's repair discount, Marisol's business tip and boost, Rook's race intel, Benny's free meal at his truck, Juno's job tips).
2. **Your dog:** walk to the Tidewag Rescue House on Harbor Avenue (Phone › DOG › SET GPS), meet the dogs, pick a shape and coat, name them and adopt (in-game credits). Walk around: they trot along, run when you run, sit when you stop and wander off to sniff now and then. Tap PET. Get in a car: they ride along (Phone › DOG switches front or back seat). LEAVE AT HOME and CALL OVER in the DOG app. Tell us how the dog looks and moves up close.
3. **Photo stickers:** Pause › PHOTO MODE › DECORATE. Add stickers and text labels, drag them into place, tap one to resize, turn or recolour it; try the frames and filters; CAPTURE. Check the photo in Phone › GALLERY has them.
4. **Daily challenges:** Phone › CHALLENGES lists three daily challenges and one for the week. Finish one and a toast pays you. Do one a day for a streak (bonuses at 3, 7, 14 and 30 days). Missing a day never costs you anything.
5. **Side hustles:** drive for Gullway (the in-game rideshare app) in your own car and watch your rating; street soccer and the pickup clinic at the Sundial Beach pitch; the weekly Sundial Sessions skate comp at the plaza; house flips (Phone › FLIPS); hire staff for your businesses; take the taco truck to events; keep an eye on fuel (stations, or a tow if you run dry); Phone › HUSTLE shows the week's dashboard.
6. **New places:** the Ember Hill tunnel, Paloma Canyon Road up to the Gull Point overlook, the Satellite Diner and Pixel Pier Arcade (try the "Neon Lane Dash" cabinet), and the open bay.
7. **Trophies:** new ones for the gym, the court, fishing, the car meet, friends, the dog, challenges, photos and the hustles (Gullway rides, soccer goals, clinics, a skate-comp win, a first hire, food-truck events, a house flip) in Phone › TROPHIES. Daily challenges also draw from the hustles (Gullway rides, goals, a clinic, a comp run, a truck event, filling up), and your contacts text tips about them (Marisol on flips and staff, Rook on the skate comp, Benny on truck events, Tavi on fuel and wear).

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## What to Test (0.19.0)

This build adds life in the city and a round of quality-of-life features. Your saves come across: the game you had is now save slot 1.

Please try:
1. **Messages:** after you make your player, texts arrive from people around Port Aurora (a red number on the phone button). Phone › MESSAGES: open a thread and tap the button in a text to start the job it offers or open the app it talks about.
2. **Map:** Phone › MAP shows icons for homes, shops, jobs, food, the gym, the court, fishing, the car meet, garages, the paint bay and taxi stands. Turn kinds on and off under "Show on the map", tap an icon for its name, then SET GPS.
3. **Retry:** fail a long job (let the clock run out, get busted or wreck the car). The results screen offers RETRY FROM CHECKPOINT and RETRY FROM START. Both are free and skip the intro camera.
4. **Difficulty:** Settings › Difficulty: Easy, Normal or Hard (job clocks, how fast heat builds and fades, damage, traffic), plus Traffic and Pedestrians sliders. Changes apply straight away.
5. **Sound:** listen for passing cars and sirens moving around you (sirens drop in pitch as they pass), people talking as you walk by, another car's radio at a red light, an echo in parking garages and tunnels, and sounds going muffled behind buildings. Headphones help.
6. **Radio:** two new stations, Velvet Hour 94.7 (soul and R&B) and Driftwood Lo-Fi, with their own hosts. Pick them in Phone › RADIO or with the FM button.
7. **Instant replay:** drive for a bit, then Pause › INSTANT REPLAY. Try CAM (chase, trackside, helicopter), SPEED (slow motion), SNAP (saves the frame to the Gallery) and PHOTO MODE.
8. **Save slots:** on the title screen, SAVE SLOTS: three games on this phone. Load, copy and delete (it asks first). Close the app and reopen it: the slot you used last continues.
9. **Help:** Phone › HELP or Pause › HELP: controls for touch and controllers, how jobs, heat, businesses, homes and stats work, and tips. Try the search box.
10. **Life in the city:** walk into homes you own (change clothes, sleep, save), buy clothes and a haircut, eat at the food stands (it heals), work out at the beach gym, shoot hoops at the half-court, fish off the pier, show your car at the night car meet, help with short street events, and read the city news. Tell us what feels slow, unclear or too easy.

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## What to Test (the build after 0.18.0, kept for reference)

This build brings back the menus, saves, jobs, the phone and sound, and adds weather, car damage, a car dealer, homes, upgrades, trophies, photo mode and game-controller support. If you played the old version, your cash, cars, bank savings, trophies and records come across the first time you open this one (the old save itself is never changed).

Please try:
1. **Weather and night:** play for a while. Now and then it rains: the roads go dark and shiny, puddles appear, and cars slide more. At night, look at the headlights, tail lights and the neon signs. (Settings › Weather turns rain off.)
2. **Crashes:** hit a wall hard. Your car should dent where it hit, lamps can crack, and a badly damaged car smokes and sparks underneath (never fire). Phone › MECHANIC repairs it.
3. **Skids:** drift (DRIFT) or spin the wheels from a stop: skid marks and tyre smoke.
4. **Dealer:** Phone › DEALER. Test-drive a car for 45 seconds, then buy one with in-game credits. It waits outside your nearest home.
5. **Homes:** Phone › HOMES. Buy a place in another neighbourhood. After a bust or a knockout, or Pause › RESTART AT NEAREST HOME, you wake up at the closest one. Homes show on the map.
6. **Mechanic:** Phone › MECHANIC. Buy engine, tyre and armour upgrades (the car should feel faster and grippier), fix worn parts, change rim colour and finish, and ask Dex a question.
7. **Street Challenge:** Phone › JOBS › Street Challenge. Race Nova's see-through magenta ghost; your own best run comes back as a teal ghost.
8. **Trophies:** a toast appears when you earn one. Claim the credits in Phone › TROPHIES, which also shows your records (top speed, longest drift and more).
9. **Photo mode:** Pause › PHOTO MODE. Drag to swing the camera, try the sliders and filters, HIDE UI, then CAPTURE. Photos are only in Phone › GALLERY (they don't go to your photo library), and you can delete them there.
10. **Job cameras:** taking and finishing a job plays a short camera move. Tap to skip it.
11. **Accessibility:** Settings › Accessibility: text size, colour-blind-safe markers, reduced motion, high-contrast HUD, subtitles for sounds and radio tracks.
12. **Game controller:** connect a controller (Xbox, PlayStation or MFi). Drive, walk and use every menu with it; the on-screen buttons hide and button hints show. Touch the screen to go back to touch controls.
13. **Performance:** Settings › Graphics › Performance overlay shows the frame rate. Tell us if it ever stutters or gets hot, and on which iPhone. Adaptive quality (on by default) lowers resolution and draw distance by itself to keep it smooth.

Send feedback from TestFlight (take a screenshot in the game) or email hello@phoronomicstudios.com.

## Review notes (for Apple)

- No account, sign-in or demo account is needed. The game starts straight into play.
- **Game Center (from 0.22.0, optional):** leaderboards and achievements through Apple's Game Center only. If the device isn't signed in, Apple's own sign-in sheet may appear once after launch; closing it changes nothing in the game. Settings › Game Center shows the status and opens Apple's Game Center screen; the phone's Trophies app has the same button. Everything plays the same signed out or offline. There is no multiplayer, chat, friends list or score download, and no other network code.
- **In-app purchases (from 0.23.0, only in builds made with them switched on):** optional **consumable** cash top-ups (fixed amounts of in-game currency, four products in `IAP_SETUP.md`). They are offered only when the player is short of in-game cash for a garage job (repair, tune, paint), never while driving or racing, and the same sheet lists free ways to earn the cash. Apple's own payment sheet shows the price and confirms; Ask to Buy and Screen Time apply. No random rewards, no timers, no subscriptions, nothing that can only be bought. Consumables are not restorable (Settings › Purchases explains this). To reach the sheet: damage the car, spend down your cash, drive into the bay at Kettle Street Auto Repair, stop, pick a repair you can't afford and tap GET CASH. In builds without the flag there is nothing to buy.
- Apart from Game Center and the App Store purchases the game is offline. It has no ads, chat or user-generated content, and we (the developer) collect no data: Game Center scores and achievements and all payments go to Apple. All in-game prices are in-game credits; everything can be earned by playing.
- **Game Center rank (from 0.23.0):** the game may read the signed-in player's **own** rank on one of its leaderboards (to word a race invitation). It never downloads other players' entries.
- **Photo mode** saves pictures inside the app only (its own data folder, shown in the phone's Gallery app). It never writes to the Photos library, so the app asks for no photo, camera or microphone permission.
- **Game controllers** work through the standard iOS game controller support; no permission is needed.
- **Messages** are in-game texts from invented characters, shown only inside the game. The app sends no notifications and asks for no notification, microphone or other permission. The Help search box uses the normal keyboard.
- **Save slots** are kept on the device only (the app's own storage). Nothing is uploaded; there is no iCloud sync.
- **Friends** (round 7) are the game's own invented characters. Friendships are platonic (mates, a mentor, crew): hanging out means sport, fishing, a meal or a car meet. There is no dating or romance.
- **The dog** is adopted for in-game credits, follows the player, rides in the car and waits at home. It can only be petted; it can't be hurt, and nothing bad happens if you ignore it.
- **Photo stickers** are drawn into the same in-app gallery photo; still no Photos-library access, no sharing.
- **Daily challenges** pay in-game credits; there are no reminders or notifications and nothing is ever taken away for missing a day.
- **The notification centre** (round 8) is a list inside the game's phone (the bell in its top bar): it keeps the game's own toasts while you play. The app sends no system notifications, asks for no notification permission and has no push entitlement or background mode.
- **Apps arrive as you play** (round 8): a new player starts with the everyday phone apps and the rest appear within the first minutes of play. To see every app at once: **Settings › Phone › Show all apps**.
- **Languages** (round 8): English and Spanish (Settings › Language: System, English, Español). Job briefs, contact texts and help articles are English in both.
- **Haptics** use the standard UIKit feedback generators; no permission is needed. **Controller remapping** is stored with the settings on the device.
- **Controls:**
  - left half of the screen: steer or walk
  - right half: drag to look
  - BRAKE and DRIFT while driving
  - ENTER to get in or out
  - PUNCH and RUN on foot
- **Content (from 0.22.0, rated 18+):** an open-world crime game for adults, free play with side missions (no storyline).
  - car theft, robberies, safe-cracking and stolen goods (invented watch and jewellery brands)
  - guns: the player and invented street crews can shoot, and police respond with armed officers at high wanted levels; people can be killed. Not gratuitous: no dismemberment, no torture, no gore close-ups
  - fist fights, police pursuits, crashes
  - "product"/"packages" are delivered and sold as crime jobs; no drug is named, shown being made or taken
  - if the player is killed they wake up at a hospital and pay ¢1,000; if busted they pay ¢1,000 plus ¢2,500 bail (never into debt)
  - no sexual content or nudity, no romance; everyone in the game is an adult; no real gangs, brands, guns or places
- Port Aurora, every vehicle and every character are original designs. No real brands or logos.
- Encryption: none beyond what iOS itself provides (`ITSAppUsesNonExemptEncryption = NO`).

## Age rating questionnaire (from 0.22.0: 18+)

Omari's decision for round 9: **18+**. Suggested answers to App Store Connect's questionnaire (App Information › Age
Rating). If the result comes out lower, use the questionnaire's option to choose a higher rating and pick 18+.

| Question | Answer | Why |
| --- | --- | --- |
| Cartoon or fantasy violence | None | The violence is realistic in style (see next row) |
| Realistic violence | **Frequent/Intense** | Shooting crews and police, fist fights, people can be killed |
| Prolonged graphic or sadistic realistic violence | None | No torture, dismemberment or gore close-ups |
| Guns or other weapons | **Yes** | Invented handguns, long guns and melee weapons are used throughout |
| Mature or suggestive themes | **Frequent/Intense** | Crime as the core: theft, robbery, gang fights, the police |
| Alcohol, tobacco or drug use or references | **Infrequent/Mild** | Crime jobs move unnamed "product"/"packages"; nothing is shown being used |
| Horror/fear themes | None | |
| Profanity or crude humor | None | Check again if any new dialogue adds swearing |
| Sexual content or nudity / graphic sexual content | None | |
| Medical or treatment information | None | The hospital is only where the player wakes up |
| Gambling (real money) | No | |
| Simulated gambling | None | No casino, betting or chance-based payouts |
| Contests | None | Game Center leaderboards have no prizes |
| Loot boxes | No | Rewards are fixed; nothing random is bought |
| Unrestricted web access | No | |
| User-generated content | No | The player's typed name and the dog's name stay on the device |
| Messaging or chat | No | In-game texts are written by the game; Game Center has no chat here |
| Advertising | No | |
| Parental controls / age assurance | No | |

The App Store listing, screenshots and description must match: show and say it is a mature crime game. Keep the
marketing text free of real brands and other games' names.

Rounds 7 and 8 changed nothing in the earlier answers; round 9 replaces them (guns, killing and crime themes are now in).

## App Store Connect: Spanish (from 0.21.0)

The game itself is in English and Spanish (Latin America). To show Spanish on the App Store:
1. **The binary** has to declare it: `CFBundleLocalizations` = en, es in the exported Info.plist (the iOS post-process in `Assets/Editor/NGBuild.cs` adds it; `Tools/release_gate.sh` reports MANUAL until it does). The App Store's "Languages" line comes from the binary, not from the listing.
2. **The listing:** App Store Connect › App Information › Localizable Information › add **Spanish (Mexico)**, the Latin American Spanish locale. Fill in the name (keep "Neon Getaway"), subtitle, description, keywords, What's New and promotional text in Spanish, and add screenshots taken with the game set to Español (the same sizes as the English set).
3. **TestFlight:** What to Test can stay English; mention that Settings › Language switches to Español.
4. The privacy policy, App Privacy answers (Data Not Collected) and the age rating (18+ from 0.22.0) don't change with the language.

Suggested Spanish subtitle: "Maneja, trabaja y vive Port Aurora". Keep descriptions as accurate as the English: in-game credits only, offline, no ads.

## Reviewer navigation

1. Open the app and tap the screen. On a first launch you make your character; then you start outside the Safehouse.
2. Drive or walk with the left half of the screen; drag the right half to look. ENTER gets in and out of cars.
3. The phone button (top right) opens the apps: Map, Messages, Jobs, Garage, Business, Dealer, Homes, Mechanic, Trophies, Radio, Gallery, Taxi, Aurora, Help and Settings (and the life-in-the-city apps; round 7 adds Friends, Challenges, Dog, Gullway, Hustle and Flips). From 0.21.0 a new game shows the everyday apps first and the rest arrive with play; Settings › Phone › Show all apps shows them all. The bell at the top of the phone opens the notification centre.
4. The pause button (top right) has Instant replay, Photo mode, Settings, Help, Restart at nearest home and Quit to title.
5. The title screen's SAVE SLOTS keeps three separate games.
6. Game Center (when the build has it switched on): Settings › Game Center › OPEN GAME CENTER, or Phone › Trophies › GAME CENTER. Use a sandbox Game Center account.
