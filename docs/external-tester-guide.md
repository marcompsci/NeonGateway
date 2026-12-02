# Neon Getaway: external TestFlight guide

**External TestFlight approval is not App Store approval.** Beta App Review only lets a build go to outside testers for 90 days. A later App Store submission gets a full review against every guideline.

## Requirements

- **Testers:** an iPhone on iOS 17 or later, with Metal (any iPhone that runs iOS 17). The TestFlight app from the App Store. Their own Apple Account.
- **Your account:** App Store Connect → Business shows an active agreement (the free apps agreement is enough for a free game).
- **Test Information** (TestFlight → Test Information):
  - Beta App Description
  - feedback email: hello@phoronomicstudios.com
  - marketing URL (optional)
  - privacy policy URL
  - Beta App Review contact: name, phone, email
  - sign-in: none needed. Leave "Sign-in required" unchecked (Game Center is optional and uses the tester's own Apple Account).

## Groups

- **Internal:** "Neon Getaway team" (up to 100 App Store Connect users). New builds arrive automatically and need no review.
- **External:** "Public testers" (up to 10,000). Each new version's first build goes through Beta App Review.

## Steps

1. Upload a build (only after Omari OKs it; see the checklist, section C). Wait until it shows **Ready to Submit** or **Ready to Test**.
2. If App Store Connect asks about export compliance, answer "None of the algorithms mentioned". The build already declares this, so the question shouldn't appear.
3. TestFlight → Public testers → Builds → **+** → pick the build → add What to Test (from `app-review-notes.md`) → **Submit for Review**.
4. Wait for the email, or for the build status to change to **Approved / Testing**. Usually within a day, sometimes longer.
5. If it's rejected, read the message in App Store Connect, fix, upload a new build and resubmit.
6. Public link: Public testers → **Enable Public Link**. Set a tester limit, and optional criteria such as device or iOS version. The existing link is https://testflight.apple.com/join/D5zuDQmg. It only offers builds that are approved for that group.
7. Check from outside:
   1. On an iPhone signed in to an Apple Account that is *not* on the developer team, open the link.
   2. Install TestFlight if asked, accept, then install the game.
   3. Launch it and send one piece of feedback to confirm feedback arrives.
8. Later builds of the same version usually go to external testers without another full review. A new version number goes through review again.

## What testers should know

- This is the new 3D Neon Getaway. Menus, saves, jobs, the phone and sound are back, plus rain, car damage, a car dealer, homes, upgrades, trophies, photo mode and game-controller support.
- Their old progress comes across the first time they open it (the old save itself isn't changed).
- From 0.22.0 the game is rated **18+** (guns, crime, police shootouts). Only invite adults.
- Game Center (when the build has it): leaderboards and achievements. It's optional: sign in under the iPhone's Settings › Game Center, or from the game's Settings › Game Center. TestFlight builds use Apple's Game Center sandbox, so scores there aren't the App Store's.
- From 0.23.0, builds with purchases switched on offer optional cash top-ups when you're short at a garage. In TestFlight they go through Apple's sandbox and **cost nothing**; the cash is real only inside that test save.
- Photo mode pictures stay inside the game (Phone › Gallery); to share one, take an iOS screenshot of it.
- To send feedback, take a screenshot in the game and use TestFlight's share sheet. Or email hello@phoronomicstudios.com.
