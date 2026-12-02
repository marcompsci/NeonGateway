# Neon Getaway: in-app purchase setup (round 10, version 0.23.0)

**Status: nothing exists in App Store Connect yet.** None of the products below has been created, and purchases are
**off** in every build until Omari creates them and switches them on with the flag file (section 3). Without the flag
the app contains no purchase code at all and the game plays exactly the same.

What it is: **optional consumable cash top-ups**. When the player is short of in-game cash (¢) for a repair, a tune
or a paint job, the garage offers a sheet with the shortfall, up to three cash packs with Apple's own localized prices,
and free ways to earn the cash (a side job or a race nearby, with GPS). Buying adds a fixed amount of ¢ to the save.

Rules (Omari, round 10) and how the code keeps them:

| Rule | How |
|---|---|
| No loot boxes, no random rewards for money | Each product is a fixed amount of ¢ (`Assets/NeonCore/Store/CashStore.cs`). The gate fails on any randomness in the store code. |
| No energy, no timers, no pay walls | Nothing in the game waits or is locked behind money; every part, paint job and race is bought with earned ¢. Purchases only shorten the grind for a job the player already chose. |
| Clear prices from the App Store | The sheet shows `SKProduct` prices formatted with the product's own `priceLocale`, never a price of ours. |
| Never during driving or a race | `StoreService.IsBlocked`: no sheet unless the player is on foot or parked in a garage bay with the garage sheet open, not on a job, not in league finals or a race (`StoreService.RaceRunning`). |
| Parental-friendly confirm | Apple's own payment sheet confirms every purchase (Face ID / password, Ask to Buy, Screen Time). The game never confirms on its own. |
| Off unless the flag exists | `Logs/enable_iap` on the Mac (section 3). |

Code: `Assets/Plugins/iOS/NGStore.mm` (StoreKit 1, Objective-C: `SKProductsRequest` + `SKPaymentQueue`),
`Assets/Game/Store/` (C#: `IStore`, `MockStore`, `NativeStore` + `StoreRunner`, `StoreService`, `CashTopUp`,
`CashTopUpSheet`), `Assets/NeonCore/Store/CashStore.cs` (packs and the purchase ledger, unit-tested),
`Assets/Editor/NGPostBuild.cs` (flag → define, framework, Info.plist). `Tools/release_gate.sh` fails if a product id in
the code is missing here.

## 1. Products to create (App Store Connect › the app › Monetization › In-App Purchases › (+))

Type: **Consumable** for all four. Product IDs can never be reused once created, even after deletion.

| # | Product ID | Type | Reference name | Display name (en-US) | Description (en-US, ≤ 55 chars) | Credits | Suggested price (USD tier) |
|---|---|---|---|---|---|---|---|
| 1 | `com.phoronomicstudios.neongetaway.cash.pocket` | Consumable | Cash Top-Up Pocket 5000 | Pocket Cash | ¢5,000 of in-game cash for your garage jobs. | 5,000 | $0.99 |
| 2 | `com.phoronomicstudios.neongetaway.cash.roll` | Consumable | Cash Top-Up Roll 15000 | Cash Roll | ¢15,000 of in-game cash for your garage jobs. | 15,000 | $2.99 |
| 3 | `com.phoronomicstudios.neongetaway.cash.stack` | Consumable | Cash Top-Up Stack 40000 | Cash Stack | ¢40,000 of in-game cash for your garage jobs. | 40,000 | $6.99 |
| 4 | `com.phoronomicstudios.neongetaway.cash.vault` | Consumable | Cash Top-Up Vault 100000 | Cash Vault | ¢100,000 of in-game cash for your garage jobs. | 100,000 | $14.99 |

Spanish (Mexico) localization: Efectivo de bolsillo · Rollo de efectivo · Fajo de efectivo · Bóveda de efectivo;
description "¢N de efectivo del juego para tus trabajos de taller."

**Prices are Omari's decision.** The suggestions keep packs small next to normal earnings (a repair is a few hundred
to a couple of thousand ¢; a good job pays a few thousand) so buying is a shortcut, not the way to play. The sheet
always offers the smallest pack that covers the shortfall and the next ones up (at most three).

Each product also needs (App Store Connect will not submit it without):
- **Availability:** all countries where the app is sold (default).
- **Review screenshot:** one iPhone screenshot of the purchase sheet (CashTopUpSheet showing the packs and prices;
  sandbox prices are fine). Take it on a purchases build: short of cash in the bay at Kettle Street Auto Repair, tap GET CASH.
- **Review notes** (per product): "Fixed amount of in-game currency (¢N). Offered only when the player is short for a
  garage job; can also be earned by playing. Consumable: no restore."
- Promotional image: not needed (no App Store promotion).

Then: **Agreements, Tax, and Banking** › the Paid Applications agreement must be active (with bank and tax forms),
or products stay "Missing Metadata"/not purchasable. On the **app version** page, section *In-App Purchases and
Subscriptions*, add all four products **to the same version you submit** (first products must be reviewed with a
binary).

## 2. How the game behaves

- About a second after the game reaches play, `StoreService.Start()` adds the payment-queue observer (StoreKit hands
  over any purchase left unfinished by a crash or a kill) and loads the four products with their prices. Offline: no
  packs are shown and the sheet offers only the earn-it options; it retries each time the sheet opens.
- Buy → Apple's sheet → **purchased**: the pack's ¢ are added once per App Store transaction id (the ledger in the save,
  `round9.store`), the save is written and flushed to disk, and **only then** is the transaction finished. A crash
  before the save: StoreKit replays it at the next launch and it is granted then. A crash after the save: the replay
  finds the id in the ledger and is only finished. Never a double grant, never a lost purchase.
- Purchases arriving on the title screen wait until a save is loaded.
- **Cancelled / failed:** nothing added; StoreKit's failed transaction is finished at once (nothing to deliver).
- **Ask to Buy (deferred):** the sheet says it's waiting for approval; when a parent approves, the ¢ arrive on their
  own with a toast ("Cash top-up arrived").
- **Restore:** consumables can't be restored (Apple's rule), so there is no Restore button. Settings › Purchases says so:
  bought cash lives in the save on this iPhone; a new game or deleting the app removes it with the rest of the save.
- Screen Time "In-app Purchases: Don't Allow" (`canMakePayments` = NO): no packs; Settings says purchases are off on
  this iPhone.
- Net-worth leaderboard: cash bought with real money is subtracted (`StoreLedger.CreditsBought`), so Game Center's
  "Net Worth" can't be bought. (In-game trophies that read net worth still count it: see the decision in section 5.)

## 3. Switching purchases on for a build

1. **No entitlement needed.** In-App Purchase is enabled for every explicit App ID and needs no entitlement key in the
   app. Checked read-only on 2 Dec 2026: the "Neon Getaway Dev" profile embedded in `Builds/NeonGetaway.xcarchive`
   (UUID `76558bca-...`, App ID `X6LZQ3FS36.com.phoronomicstudios.neongetaway`, expires 12 Oct 2027) is for an explicit
   App ID and has no IAP key (none exists; `com.apple.developer.in-app-payments` is Apple Pay, not IAP, and is not
   wanted). Signing and provisioning stay as they are. (That profile also carries iCloud keys and Game Center; the app
   requests neither iCloud nor, without its own flag, Game Center.)
2. Create the products (section 1) and wait until they are "Ready to Submit".
3. On the Mac, in the project folder: `touch Logs/enable_iap`, then build as usual. `NGPostBuild` then defines
   `NG_STOREKIT=1` for UnityFramework (NGStore.mm compiles its store code), links `StoreKit.framework` and writes
   `NGStore = YES` into Info.plist. Remove the file to switch purchases off again.
4. `Tools/release_gate.sh` checks the three agree with the flag (and that the archived binary links StoreKit only with
   it).
5. Test with a **Sandbox Apple Account** (Settings › Developer › Sandbox Account on the iPhone, or the purchase sheet's
   own sign-in on TestFlight). TestFlight purchases are free.

## 4. App Review notes (paste into the version's review notes)

> Neon Getaway offers optional consumable in-app purchases ("cash top-ups": fixed amounts of in-game currency). They are
> only offered when the player is short of in-game cash for a car repair, tune or paint job at a garage, never while
> driving or racing. Every item and activity can be paid for with cash earned by playing (jobs, side jobs, races); the
> sheet always lists those free options too. No random rewards, no timers, no subscriptions. Consumables are not
> restorable, which Settings › Purchases explains. To see the sheet: start a game, drive into something to damage the
> car, spend your cash, then drive into the bay at Kettle Street Auto Repair (marked on the map), stop, pick a repair you can't afford and tap GET CASH on the "Short of cash" card.

## 5. Decisions for Omari

1. **Prices** (section 1 suggestions) and whether to ship all four packs (three is enough: the code skips a product
   Apple doesn't return).
2. **Trophies vs bought cash:** in-game trophies "Net Worth 50K/250K" (and their Game Center achievements) read net
   worth, which bought cash raises. Options: accept it (it's a single-player game), or ask the next round to subtract
   `StoreLedger.CreditsBought` in those two trophies too (the Game Center leaderboard already does).
3. **Age rating questionnaire:** add "In-App Purchases: Yes" (the rating stays 18+).

## 6. Privacy

Payments are handled entirely by Apple. The game sends nothing to us: no receipts, no servers, no analytics, no
accounts. App Privacy stays **Data Not Collected**; the App Store page will show Apple's "In-App Purchases" label
automatically once products are attached. No new permission prompts.
