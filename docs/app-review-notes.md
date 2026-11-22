# Neon Getaway: App Review notes and TestFlight text

These fields go into App Store Connect.

## Beta App Description

Neon Getaway is an original third-person driving and street game set in Port Aurora, a fictional harbour city.
- Drive sports cars, vans and motorbikes through the docks, by day, by night and in the rain.
- Get out and walk among the city's people.
- Take jobs, run businesses, buy cars and homes, tune and repair your rides.
- Stay ahead of the patrols when your heat rises.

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
- The game is fully offline. It sends no data and has no ads, purchases, chat or user-generated content. All prices are in-game credits earned by playing; nothing can be bought with real money.
- **Photo mode** saves pictures inside the app only (its own data folder, shown in the phone's Gallery app). It never writes to the Photos library, so the app asks for no photo, camera or microphone permission.
- **Game controllers** work through the standard iOS game controller support; no permission is needed.
- **Messages** are in-game texts from invented characters, shown only inside the game. The app sends no notifications and asks for no notification, microphone or other permission. The Help search box uses the normal keyboard.
- **Save slots** are kept on the device only (the app's own storage). Nothing is uploaded; there is no iCloud sync.
- **Controls:**
  - left half of the screen: steer or walk
  - right half: drag to look
  - BRAKE and DRIFT while driving
  - ENTER to get in or out
  - PUNCH and RUN on foot
- **Content:**
  - cartoon-style car theft
  - punches that knock people down (no blood, no weapons in this build)
  - police pursuit
  - cars dent and smoke when crashed (no fire, no injury shown)
  - the player is "busted" or "knocked out", never killed
- Port Aurora, every vehicle and every character are original designs. No real brands or logos.
- Encryption: none beyond what iOS itself provides (`ITSAppUsesNonExemptEncryption = NO`).

## Age rating questionnaire (suggested answers; App Store Connect works out the rating)

| Question | Suggested answer |
| --- | --- |
| Cartoon or fantasy violence | Infrequent/Mild |
| Realistic violence | Infrequent/Mild. People look realistic and can be punched and knocked down; no blood or injury detail. |
| Prolonged graphic or sadistic violence; guns or other weapons | None |
| Profanity, sexual content, nudity, horror | None |
| Alcohol, tobacco or drug use | None |
| Medical/treatment information | None |
| Gambling, simulated gambling, contests, loot boxes | None |
| Unrestricted web access, messaging or chat, user-generated content | No |
| Parental controls, age assurance, advertising | No / none |

Apple's tiers are 4+, 9+, 13+, 16+ and 18+. Answering "realistic violence" usually gives a higher rating than cartoon violence alone. Pick what the build really shows and update the answers when weapons or missions come back.

## Reviewer navigation

1. Open the app and tap the screen. On a first launch you make your character; then you start outside the Safehouse.
2. Drive or walk with the left half of the screen; drag the right half to look. ENTER gets in and out of cars.
3. The phone button (top right) opens the apps: Map, Messages, Jobs, Garage, Business, Dealer, Homes, Mechanic, Trophies, Radio, Gallery, Taxi, Aurora, Help and Settings (and the life-in-the-city apps).
4. The pause button (top right) has Instant replay, Photo mode, Settings, Help, Restart at nearest home and Quit to title.
5. The title screen's SAVE SLOTS keeps three separate games.
