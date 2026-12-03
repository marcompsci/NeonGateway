# NeonCore: porting notes (Swift GameCore → C#)

Source: `NeonGetaway/Packages/GameCore/Sources/GameCore` (Swift). Target: `Assets/NeonCore` (C# 9, namespace
`NeonCore`, asmdef with `noEngineReferences`). Tests: `Assets/NeonCore/Tests`, run in the cloud with
`cd CoreTests && dotnet run -c Release` (optional first argument filters tests by name) and in Unity by
`Assets/Editor/Tests/NeonCoreSuite.cs`.

## What's ported (street simulation)

| Swift | C# |
|---|---|
| Models/Vec2, Random, District, Vehicle, Heat, Weapons | `Models/*.cs` |
| Systems/VehicleDynamics, Collision, OnFoot, StickControl, Autopilot, Patrol, Pursuit, Officers, Crowd, Traffic, Fists, City, DayClock | `Systems/*.cs` (`City` is a `partial` class across City.cs, Officers.cs, Traffic.cs, Fists.cs; its value types are in CityTypes.cs) |
| Content/PortAuroraDocks, CityContent, CarLineup (catalogue + rims data) | `Content/*.cs` |
| Models/TestLot | in `Systems/Collision.cs` (collision tests use it) |
| Models/Mission (MissionID, MissionKind, Objective, MissionDef, MissionOutcome, MissionRunState) | `Models/Mission.cs` |
| Systems/MissionRunner | `Systems/MissionRunner.cs` (`Step` is pure like Swift; `Advance` is the in-place, allocation-free form the game loop uses) |
| Content/Missions (the eight story jobs) | `Content/Missions.cs` (`Missions.All`, `Missions.With`); start rows are Swift row + 16 (Hillside was added north) |
| Content/StreetChallenge (ghosts, medals, weekly route, Nova) | `Content/StreetChallenge.cs` (the week's best ghost is saved: `ChallengeState.Ghost`, `KeepGhost`) |
| Economy/RewardCalculator, ProgressionRules | `Economy/Rewards.cs` (+ `StreetFees`: ticket = `Pursuit.TicketFine`, impound and clinic fees) |
| Economy/Business ledger (LedgerCategory, Books), GarageRules | `Economy/Books.cs`, `Economy/PaintShop.cs` |
| Economy/Properties (businesses), SkillBook | `Economy/Properties.cs` (tills fill on play time: 1 business hour = 60 s of play) |
| Models/Progress (PlayerProgress, MissionBest, GameSettings), Models/PlayerProfile | `Models/PlayerProgress.cs` (Unity shape; profile fields are indices into NeonCore palettes) |
| Persistence/SaveCodec | `Persistence/SaveCodec.cs` + `Persistence/Json.cs` (own reader/writer; Swift import is read-only) |
| Content/Radio (RadioQueue) | `Content/Radio.cs` (Aurora FM tracks are original patterns, not Apple Music) |
| — (Unity) | `Content/StreetWork.cs` (taxi fares, courier runs), `Systems/Tutorial.cs`, `Audio/BeatMachine.cs`, `Audio/StreetSynth.cs` |
| Economy/Achievements | `Economy/Achievements.cs` (Swift ids kept; offline-impossible trophies left out, Unity trophies added; `TakeUnlocked` for the toasts) |
| Economy/UpgradeShop (`nextTier`, `check`, `buy`) | `Support/Progress.cs` (`UpgradeShop.NextTier/Check/Buy`, `Tier`, `Refusal`; `OwnedSpec` = stock → upgrades → wear) |
| Content/Mechanic (report, greeting, recommendations, fix, offline answers) | `Economy/Mechanic.cs` (`CarPartInfo` holds the part texts; the on-device-model prompt isn't ported) |
| Content/CarLineup (`check`, `acquire`, `unclaimedLegends`), `RimShop` | `Economy/Dealership.cs` (`CarLineup` is now `partial`; `CarRefusal`) |
| Economy/League `BankAccount`, `Bank`; Properties `CareerStats` | `Economy/Career.cs` (days passed in: `Bank.Day` = Swift `GameClock.day`) |
| — (Unity) | `Economy/Homes.cs` (homes in other neighbourhoods, modelled on the Properties buying rules), `Economy/Damage.cs` (dents, lamps, hull; collision repair), `Records` in `Economy/Career.cs` |

Determinism was checked against Swift 6.0.3: three seeded city runs (on foot with traffic; driving hot,
wrecking, getting out and shooting; an officer standoff with punches) produce identical traces (positions,
heat, patrols, crowd, traffic, officers, events) to 6 decimal places.

## Conventions used (keep following these)

- Value-only Swift structs → C# structs (`Vec2`, `Rect`, `TileCoord`, `VehicleState`, `VehicleInput`,
  `VehicleSpec`, `HeatState`, `Pedestrian`, `Officer`, `WeaponPickup`, `SpawnPoint`, `SkateSession`, ...).
  Swift structs holding collections → `sealed class` with a deep `Clone()` (`City`, `Crowd`, `Pursuit`,
  `Patrol`, `Autopilot`, `TrafficCar`, `Inventory`, `GunBuild`, `CarWear`, `PaintDesign`). `CityVehicle` is a
  class because it can hold a `PaintDesign`. `District` is an immutable class and is shared, never cloned.
- Swift enums with payloads → `readonly struct` with a `Kind` enum, static factories and value equality:
  `CityEvent`, `PursuitEvent`, `HeatEvent`, `PlayerMode`, `Standoff`.
- Plain Swift enums → C# enums; their computed properties and static members live in a
  `<Enum>Extensions` static class: `tile.IsSolid()`, `id.Spec()`, `w.RawValue()`,
  `VehicleIDExtensions.Drivable`, `TimeOfDayExtensions.At(hour)`, `WeatherExtensions.Roll(seed)`,
  `AimAssist.Standard.ConeMultiplier()`, `XExtensions.AllCases`.
- `inout` → `ref` (`SplitMix64` is a struct passed by `ref`; `Pursuit.Step(ref player, ...)`,
  `Collision.Separate(ref a, ref b, r)`, `FootDynamics.Step(..., ref stamina, speedScale)`).
  C# needs optional parameters last, so `PatrolBrain.Step(patrol, player, heatStars, district, ref rng, dt,
  playerOnFoot = false)` and `Pursuit.Step(ref player, dt, onFoot = false)`.
- Mutable struct fields that get mutated in place (`Patrol.Car`, `City.Foot`, `Pursuit.Heat`,
  `CityVehicle.State`, `Patrol.Driver`, `TrafficCar.Driver`, `Autopilot.Driver`, `City.Skate`) are
  **fields, not properties**, so `city.Foot.Heading = x` and `patrol.Driver.Steer(...)` work.
- Structs in a `List<T>` (crowd people, officers, pickups, reports) are changed copy-modify-write:
  `var p = crowd.People[i]; p.Mode = ...; crowd.People[i] = p;`.
- Swift `remainder` = `Math.IEEERemainder`; `truncatingRemainder` = `%`; `.rounded()` =
  `Math.Round(x, MidpointRounding.AwayFromZero)`; `.rounded(.down/.up)` = `Math.Floor/Ceiling`;
  `Int(x)` = `(int)x`. SplitMix64 uses `unchecked` ulong maths. Swift `min(by:)` picks the first minimum;
  the ports keep strict `<` so ties resolve the same way.
- Where Swift iterated a snapshot while mutating (e.g. `for (k, person) in crowd.people.enumerated()` in
  `City.drive`, `for patrol in pursuit.patrols` in the officer code), the C# iterates a `ToList()` copy.

## Renamed or reshaped API (C# can't express the Swift shape)

- `District`: `roadTiles(near:radius:)` → `RoadTilesNear`; `tile(at:)` → `Tile(Vec2)`; `coord(at:)` →
  `Coord(Vec2)`; `rect(of:)` → `RectOf(TileCoord)`; `rect(cols:_:rows:_:)` → `RectOf(c0, c1, r0, r1)`;
  `center(of:)` → `Center(TileCoord)`; `neighborhood(at:)` → `NeighborhoodName(Vec2)` (a member can't share
  the `Neighborhood` type name). `TileKind` raw characters: `TileKindExtensions.Char()` / `FromChar()`.
- `VehicleState()`: C#'s parameterless struct constructor gives heading 0, not π/2. Use
  `VehicleState.Default` or `new VehicleState(position, ...)` (heading defaults to π/2 there).
- `Autopilot(...)` (failable init) → `Autopilot.Create(...)`, which returns null when there's no route.
- `Pedestrian.Mode` (nested enum) → `PedestrianMode`; `Crowd.Door.door` → `Crowd.Door.DoorPoint`;
  `Crowd.insideSeconds` (8...20) → `InsideSecondsMin/Max`.
- `GunPart.Slot` → `GunSlot`. `Inventory.ammo(for:)`/`spec(for:)`/`build(for:)`/`ammoCap(for:)` →
  `AmmoFor`/`SpecFor`/`BuildFor`/`AmmoCap` (the `Ammo` dictionary keeps the name). Keys stay the Swift raw
  strings (`"pistol"`), via `WeaponID.RawValue()`, so saves can match later.
- `City(...)`: `parked`/`pickups` default to the docks lists when null; `dealer` null = docks dealer, pass
  `City.NoDealer` for Swift's explicit `nil`. The passed `Inventory` is cloned (Swift copied the value).
  `strike(_:)` → `StrikeWith(...)`; `zone(ofKind:)` → `ZoneOfKind(...)`; `walk` for officers → `WalkOfficer`.
- `DayClock(light:)` → `DayClock.ForLight(light)`. `SkateSession.air` tuple → `AirTrick` + `AirLeft`.
- `CityEvent` payloads: `Amount` (impact), `Id` (vehicle index / pedestrian, patrol or officer id), `Flag`
  (stolen / hit), `Weapon`, `Count` (ammo / damage / points), `Trace` (shot tracers), `Text` (player or drop
  id), `Trick`, `Strike`; plus named views `Vehicle`, `Stolen`, `Hit`, `Ammo`, `Damage`, `Points`, `PlayerId`.
- `CarEntry` is a struct, so `CarLineup.Entry(id)` returns `CarEntry?`.

## Deliberately stubbed or left out (minimal pieces only, same names and maths)

- **Buildings** (`Support/Buildings.cs`): only the street side of the 11 Port Aurora Docks buildings
  (doorstep, footprint, exit point, `DoorSide`, `DoorPoint`) so the crowd walks in and out of the same
  doors as Swift. Not ported: `InteriorID`, rooms, services, owned businesses (`PropertyID`), and the five
  Solara State shops (they need the Solara map). `Buildings.AllIn(district)` is therefore empty for any
  district other than the docks.
- **Progress / economy** (`Support/Progress.cs`): `UpgradeLevels`, `UpgradeTrack`, `UpgradeShop.Spec` /
  `Level` / costs; `SkillLevels`, `Skills` thresholds and multipliers, `RunStats`; `AimAssist`;
  `Armor.Full/Price`. `PlayerProgress`, `GameSettings`, books, businesses and paint are now ported (above).
  Not ported: `Armor.buy`, the gun store, `Skills.award`, the league, daily streaks, the design market and
  studio (imported designs are kept on the save but not drawn on cars).
- **Garage** (`Support/Garage.cs`): `PaintDesign` (grid, `Cell`, `Sample`, `IsValid`; no templates,
  boldness, market), `CarPart` (raw values), `CarWear` (`Add`, `Dirt`, `Fix`, `Apply`). The mechanic is now
  ported (above). `OwnedVehicle` carries the Swift `design`, `rims` and `wear` plus the Unity paint and damage.
- **Live play** (`Support/LivePlay.cs`): `NetDrop`, `PvP` constants, `Health`, `Plausible`. Not ported:
  `NetMessage`, codecs, `RemoteTrack`, `PvP.isOnStreet`, `DropArbiter`.
- **Missions**: ported (see the table). Not ported: Solara State jobs (`StateJobs`), the job ladder's daily
  "Job of the day" and league tallies (no league offline).
- **CarLineup**: everything, including buying and `RimShop` (Economy/Dealership.cs).
- **Skateboarding**: `SkateSession` fully, except `record(_:progress:)`.
- **Inventory** save decoding (Swift `init(from:)`) is not ported: the Swift import skips weapons. The import
  now also brings the bank, career totals, claimed trophies, paint designs, per-car design/rims/wear, ledger
  dates and the challenge ghost (`SwiftImportGapTests`); league, daily streak, listings, market day and online
  state are still skipped.
- **SolaraState** (the big state map) is not ported; the large-map code paths (`District.IsLarge`,
  bucketed lookups, stray traffic/walkers) are ported but only exercised by the docks' small-map path.

## Tests

Ported (as `NeonCore.Tests.*`): VehicleDynamicsTests, CollisionTests, ControlFeelTests, HeatSystemTests,
PursuitTests, CityTests, OfficersTests, TrafficTests, FistsTests, the district/map parts of
ContentValidationTests, DayClockTests (clock part), CarLineupTests (catalogue part), plus port-only checks
(`PortingTests`, `CityTests.TestCloneIsADeepCopy`, two autopilot/route checks in ContentValidationTests).

Also ported now: MissionRunnerTests, RewardCalculatorTests, ProgressionRulesTests, the mission tests of
ContentValidationTests (`MissionContentTests`), StreetChallengeTests (`ChallengeTests`; Nova checked for 12 weeks),
the business/garage parts of BusinessTests and HustleTests (`BusinessTests`), SaveCodecTests (Unity round trips
plus the Swift import from schema-1 and schema-4 fixtures), the queue parts of RadioTests; new: `PaintShopTests`,
`JsonTests`, `SynthTests`, `TutorialTests`, `MissionContentTests.TestStreetWorkIsReachableAndBeatable`.

Round 3 (new): `UpgradeShopTests` (Swift UpgradeShopTests), `DealershipTests` (the buying parts of
CarLineupTests), `MechanicTests`, `AchievementTests` (HustleTests' trophy test + toasts), `BankTests`, `HomesTests`,
`DamageTests`, `GhostSaveTests`, `SwiftImportGapTests`, `Round3SettingsTests`.

Still skipped:
- CityTests `testStreetFlyersStartsOnFootAndIsRunnable` — skipped.
- `testNeighborhoodNames` inlines the mission start tiles.
- PursuitTests `testAHotEscapeCantBeWonQuickly` inlines `tideLineRun.startingHeat = 35`.
- DayClockTests' `GraphicsQualityTests` (settings/JSON) — skipped.

## Known differences from Swift

- None in behaviour found. Iteration over Swift `Dictionary`/`Set` (random order in Swift) is in insertion
  order in C#; every such place is order-independent (`City.ZoneOfKind` returns the first match, which in
  Swift was arbitrary but zones of one kind don't overlap on the docks).
- Floating-point results match Swift on the same machine (same libm). Across devices (IL2CPP on iOS vs
  Swift on iOS) the last bits of `sin`/`cos`/`atan2`/`pow` could differ, so don't rely on cross-platform
  lockstep.

## Deliberate changes from the Swift original
- `City.Weather` is settable (Swift fixed it per trip): the Unity weather view turns wet-road grip on and off as
  the street soaks and dries.
- `CarLineup.Acquire`, `UpgradeShop.Buy` and `Mechanic.Fix` also bump the Unity career counters (cars bought,
  upgrades bought, repairs) that the new trophies read.
- Human speeds are real-world for the 3D game (12.8 points = 1 m): player jog 92 (7.2 m/s), sprint
  128 (10 m/s), crowd stroll 18 (1.4 m/s), flee 60, officers on foot 84, cruiser cap behind a
  runner 112. The top-down original used 235 / 340 / 48 / 130 / 150 / 300, which looks like
  gliding in third person. Tests that walked for a fixed time were rescaled to match.

## Round 5 (Unity-only additions; the Swift-era city is unchanged unless `City.EnableStreetLife()` is called)

| Area | NeonCore | Unity |
|---|---|---|
| Traffic signals | `Systems/Signals.cs` (`TrafficSignals`: junctions of the main streets — same rule as CityStreets.Major — one 40 s phase clock, crosswalks, `MustStop`) | `CityBuilder.ShowSignals` (World/CityStreets.cs) lights the lamps from the sim every frame |
| Street life | `Systems/StreetLife.cs` (`StreetLanes` street-centred lanes, `Kerbside` parking slots and the cars kept around the player, `BusLines.HarborLoop`, `BusRun`, `City.EnableStreetLife`, red-light detection); `Traffic.cs` `StepStreetTraffic` (holds at red/yellow, queues, lane look-ahead, buses dwell at stops; no LINQ) | `Meta/StreetLifeFeatures.cs`, `Meta/StreetLifeViews.cs` (stop signs) |
| Crowd | `Crowd.cs`: `Pedestrian.Pace` (strollers 1.2–1.55 m/s, ~18% jog at ~3 m/s), `PedestrianErrand` (to kerb, waiting for walk, crossing, boarding, riding), `Board`/`Alight`, `StartCrossing` | People agent poses them (speed is measured from movement) |
| Police tactics | `Pursuit.Tactics`: roadblocks at 3★ (`SetRoadblock`, `RoadblockIds`), flanking (`Patrol.FlankSide`), PIT-lite (`PursuitEventKind.Pit`), sweeping searches (`Patrol.Sweep`, `TacticalSearchTime`), hiding (alleys, `ZoneKind.Hideout` garages) and long-unseen cooling, `SwitchRide`, `ClearHeat` | minimap search cones, heat status line, barriers |
| Escapes | `Models/CityLog.cs` `Getaway` (respray at `ZoneID.PaintBay` through PaintShop) | auto-respray in the bay |
| Jobs | `Content/CityJobs.cs`: `ChapterTwo` (7 jobs, Juno Calder, unlock chain and rewards), `CityWork.Delivery` (scooter) / `.Tow` (tow truck), `RaceSeries` (3 races, rivals, ghosts, results); `MissionDef.Vehicle` | `MissionDirector.WhyNot/CityBoard`, phone Jobs app, results lines, tow hook view |
| Skate plaza | `Support/SkatePlaza.cs` (timed line: rolling, ramp air, ledge grinds, tricks, combo) | ramps, board, HUD line; `Bootstrap.SkateAirHeight` for the rider's hop |
| GPS | `Systems/Gps.cs` (`GpsRoute`: `DrivingRoute`, progress, off-route recompute, arrival) | phone map tap, minimap dots, ground arrow, job auto-route |
| Taxi, discovery | `Support/Discovery.cs` (`Discovery` areas + 10 landmarks + completion bonus, `TaxiService` ranks/fares/refusals) | Taxi and Aurora phone apps, fade |
| Radio host | `Content/RadioHost.cs` (original lines, IDs between tracks, event lines with a 30 s gap) | `Hud.HostLine` captions |
| Save | schema 3: `PlayerProgress.Log` (`CityLog`), `SaveCodec.EncodeLog/DecodeLog`, `MigrateLog` (schema 2 and the Swift import are seeded with the docks, owned homes and finished jobs) | — |

New vehicle ids `Bus`, `TowTruck`, `Scooter` (`IsService`, not for sale, not keepable); new events `RanRedLight`,
`BusStopped`, `PitManeuver`, `Roadblock`, `SwitchedRide`; ledger category `Travel` (cab fares). Tests:
`Round5StreetTests`, `Round5LiveCityTests`, `Round5JobTests`, `Round5SystemTests`.

## Round 6 life sim (phases 9-20; Unity-only, in `LifeSim/`)

| Area | NeonCore | Unity |
|---|---|---|
| Clothes, barber | `Style.cs`: `Wardrobe` (Loom & Lantern catalogue, own "itemId/colour", `Buy`, `Wear`, `Seed`, `Clean`), `Barber` (pay per change) | interiors from `World/Interiors.cs`; `Meta/LifeSimFeatures.cs` rooms, `LifeLooks.Dress`, `Bootstrap.PlayerLook()` |
| Food, stats, gym | `Body.cs`: `Food` (3 vendors, heal + sprint boost, no hunger), `LifeStats` (Stamina/Strength/Driving/Riding, levels 0-5, capped bonuses; `RefundStamina`, `Tune`, `PunchPower` → `City.PunchPower`), `Workout` (16-beat tap rhythm) | `UI/LifeSimPanels.cs` |
| Court, pier | `Pastimes.cs`: `Court` / `ShootAround` (timing meter, daily best, capped prizes), `Fishing` / `FishingSession` (5 species, cast-bite-reel, bag, catch log, bait shop) | `Meta/LifeSimViews.cs` props, ball, line |
| Car meet | `CarMeet.cs` (score = build + paint + clean + rarity; rep once a night; unlocks the meet paints `PaintShop.Colours[12..14]` and the Flicker at the dealer, `CarRefusalKind.NeedsMeetRep`) | bays, crowd |
| Street events | `StreetEvents.cs` (stalled car, bag snatcher, lost tourist, vendor delivery; cooldowns, time limits, `Step` on plain inputs) | placement, beacon, minimap ping |
| Business weeks | `BusinessWeek.cs` (market calendar, price elasticity, helper wages, marketing; `Properties.Collect`/`Waiting`/`TillFor` apply it, identical in a neutral week) | Business app card |
| News | `News.cs` (The Tidewire) | NEWS app, home TV |
| Save | schema 4: `PlayerProgress.Life` (`LifeState`), `LifeCodec` (`Migrate` for schema ≤ 3 and the Swift import) | — |

New ledger categories `Lifestyle` and `SideHustle` (income). Tests: `Round6LifeTests`.

## Round 7 side hustles (phases 17-24; Unity-only, in `Hustle/` and `Economy/`)

| Area | NeonCore | Unity |
|---|---|---|
| Rideshare | `Hustle/Rideshare.cs`: Gullway (an invented app). `Rideshare` (fare = base + per km + per expected minute × surge; 25% app fee; tips by stars; `Surge` evenings/weekends/rain capped ×2; `Stars` from crashes, bumps, harsh changes, speed, lateness, dirt; `Request`), `RideShift` (online → offered → to pickup → boarding → riding → rated; `Step` on plain `RideInput`, allocation-free between events; files `ShiftTotals` after every ride) | `Meta/HustleFeatures.cs` (input from the street, GPS to pickup/drop-off), `UI/HustlePanels.cs` banner with ACCEPT/PASS, `UI/HustlePhone.cs` GULLWAY page (shift breakdown) |
| Street soccer | `Hustle/StreetSoccer.cs`: `Kick` (aim, power, keeper dive), `Shootout`, `Juggle`, `Clinic` (adult pickup clinic: fees − permit + tips, word of mouth); pitch points from `Round7Places.PitchPoints` with fallbacks | pitch sheet (swipe, or target + timing meter), prompt at "penalty_spot" |
| Skate comp | `Hustle/SkateComp.cs`: Sundial Sessions, weekly; 3 judges from the plaza line's score and variety; best of 3 runs; 5 invented rivals fixed per week; pool split 50/30/20; season points | a filed plaza line (`Log.SkateSessions` going up) is a judged run while entered |
| House flips | `Hustle/Flips.cs`: 8 houses at the residential door zones, 3 listings a week, renovations (cost, hours, value; one kitchen), neighbourhood ceiling (over-improving), market cycle (~10 weeks, ±8%), holding and 5% selling costs, `Quote` (profit, ROI) | FLIPS app |
| Staff | `Economy/Staffing.cs`: wages per business hour, diminishing extra customers, +4 till hours each (owner time), morale toward pay. `Properties.TillFor/Collect` go through `Staffing.TillOf` (identical to round 6 with nobody hired); selling a business lets its staff go | Business app staff cards (before/after profit per hour) |
| Food truck | `Economy/FoodTruck.cs`: the business's van (`IssueTruck`), stock bought up front, three event spots with hours, the market week and rain; `TruckEvent` (sales while parked and open) | prompt OPEN THE TRUCK, HUSTLE app |
| Fuel | `Economy/Fuel.cs`: `OwnedVehicle.Fuel` 0...1, per-body ranges (scaled to the game's distances), three stations on the road with different prices, limp mode at 35% speed on empty, tow to the nearest station (free when broke), `WearCostPerKm` at the mechanic's prices | HUD gauge, FILL UP / CALL A TOW prompts |
| Dashboard | `Economy/Dashboard.cs`: 7-day ring buffer of business revenue/costs and hustle take-home per kind (plain int arrays) | `UI/HustleCharts.cs` (bars, no per-frame allocation) |
| Save | schema 5: `PlayerProgress.Round7` (`Hustle/Round7State.cs`, a partial class other round-7 systems extend with their own blocks), `HustleCodec`, `fuel` on each garage car (omitted when full); `Round7Codec.Migrate` for schema ≤ 4 and the Swift import | — |

Tests: `Round7HustleTests` (economics, refusals, save round trip, migration, damaged blocks, deep clone, steady-state allocation).

## Round 7 friends, dog, photo stickers, challenges (phases 25-29; Unity-only, in `Social/`)

| Area | NeonCore | Unity |
|---|---|---|
| Friends | `Social/Friends.cs`: `FriendID` (same order as the game's `ContactID`), `HangoutKind`, free hours, `Invite`/`Finish` (levels 0-5, favourite bonus, same-day repeats count 35%), perks (`RepairRebate`, `JobTip`, `RaceIntel`/`RaceBonus`, `FreeMealReady`, `BusinessBoost`), `SocialSpots` (shelter door, diner front) | `Meta/SocialFeatures.cs` (friend as a pooled HumanView that walks over, rides along, joins in; diner interior booth), invite card in Messages (`UI/SocialPhone.cs`) |
| Dog | `Social/Pets.cs`: shapes and coats, `Adopt`, `Pat`/`Ride`, `Trail` (footstep ring), `DogBrain` (follow, run, sit, sniff, pat, car, home), `Walker` | `Pets/DogView.cs` (procedural mesh + 15-bone rig + gait, one draw call), shelter sheet (`UI/SocialPanels.cs`) |
| Photo decor | `Social/PhotoDecor.cs`: `PhotoLayout` (12 items, clamp, hit test), stickers/labels/frames/overlays | `UI/SocialPhoto.cs` (camera-space canvas captured with the photo; overlay drag handles) |
| Challenges | `Social/Challenges.cs`: metrics read from the save, 3 dailies + 1 weekly drawn per calendar day/week, gentle streak (rest days, milestones), `Check` allocation-free | CHALLENGES app, HUD toasts |
| Save | `Social/SocialState.cs`: "social" inside the schema-5 "round7" block via the `Round7State`/`Round7Codec` partial hooks | — |

Trophies: 24 more in `Economy/Achievements.cs`. Tests: `Round7SocialTests`.

## Round 7 world (phases 9-16; Unity-only)

| Area | NeonCore | Unity |
|---|---|---|
| Watercraft | `VehicleID.JetSki/Speedboat` (+ specs, `IsWatercraft`), `Systems/VehicleWater.cs`: `BayWater` (water inside and beyond the map, hulls, sailboats, headland; `Shore` for collision), `Boat` (VehicleDynamics + water drag + shore collision; `Swell`) | `Vehicles/BoatView.cs` (shapes, bob, wake), `Meta/WaterFeatures.cs` |
| Marina, courses, records | `Marina` (docks, rules, per-minute bill → ledger `Travel`), `TimedCourse`, `WaterCourses` (bay loop, canyon descent), `WorldRecords` (own JSON key) | rental panel, toasts, `World/CityRound7Coast.cs` |
| Places | `Content/PortAuroraRound7.cs`: `Round7Places` (Ember Hill tunnel + `EchoTunnels`, diner/arcade doors, beach pitch points), `Canyon` (Paloma Canyon Road tiles, centre line, `HeightAt`, trial gates, street names) | `World/CityRound7.cs`, SpatialAudio's tunnel lookup |
| Arcade game | `Content/PierArcade.cs`: `LaneDash` (Neon Lane Dash, seeded, `SuggestMove`) | `World/ArcadeScreen.cs`, the cabinet overlay |

Map: gen_region.py `CANYON` (Gull Point re-cut; the `GullLookout` zone, a parked car and a pickup moved to the new overlook).
Tests: `Round7WorldTests` (13).

## Round 8 events, collectibles, calendar (phases 17-24; Unity-only, in `Events/`)

| Area | NeonCore | Unity |
|---|---|---|
| Calendar | `EventCalendar`: the city day (the sky's 13-minute day, counted when the clock passes midnight; day 0 is a Friday), festival / market / finals days, `Forecast` (fog night, heatwave, thunderstorm; same for every save), `WeatherNow` windows, `Upcoming`, morning `Reminders`, the weather log | `Meta/EventsFeatures.cs` (Bootstrap partial; hooks declared in GameFeatures.cs), CALENDAR app (`UI/EventsPhone.cs`) |
| Weather events | `CityWeather`: fog thicker over the bay neighbourhoods, `Shade`/`SeekShade` (heatwave walkers head for plaza/park shade), `PaceTraffic` (storm caps everyday drivers' cruise at 78%), `BeachSpots` | `Atmosphere.FogBank/Heat`, `WeatherView.Wind`, `World/FestivalWeather.cs` (puddle splashes, heat shimmer), beach crowd |
| Tidelight Festival | `Festival`: three days every 28, string lights / stalls / pier lanterns / fireworks positions, `Visit`, `SawFireworks`, `ApplyMarket` (festival week for the businesses while it runs, put back after), two festival jobs (`Jobs`, pay ×1.5) | `World/FestivalDressing.cs`, pooled crowd |
| Night market | `NightMarket`: Friday/Saturday 6 PM-2 AM in Aurora Plaza, six stalls, food (heal, sprint boost), crafts (souvenirs), Second Gear Swap (three rare paints, a weekly used rim deal at 45%); `EventPaints` (PaintShop.Colours 15-18; `PaintShop.Unlocked/LockedHint`) | stall sheet (`UI/EventsPanels.cs`) |
| Race league | `RaceLeague`: weekly seasons, points per series race (10/7/4/2, best counts), qualify at 14, Thursday finals (canyon road, Tidewater Drive, the Harborline; 8 gates; rivals as ghosts at 1.07/1.03/0.99 of a reference line), prizes once a season, Finals Flare paint | finals countdown, three ghost cars, HUD place |
| Helicopter | `PoliceHelicopter`: arrives at 5★, circles the last sighting, searchlight spot moves at 22 m/s; `Covered` (Ember Hill tunnel, Hideout garages, the hill parks' groves, forest); leaves at ≤3★ | `Police/PoliceHeliView.cs`; while it sees the player the heat can't cool and searching patrols get the position |
| Stunt jumps | `StuntJumps` (10 ramps, two on the canyon road), `Detect`, `Flight`, `StuntRun` (arc, landing, score; crash when the sim stops the car mid-air) | `World/CollectiblesView.cs` ramps, view lift + slow motion (Time.timeScale, live game only) |
| Neon tags, photo hunt | `NeonTags` (30, rewards per 10, map reveal after 20), `PhotoHunt` (`Verify` by camera position/angle against Discovery's ten landmarks) | murals atlas (`CollectiblesView`), `Photo.CaptureTapped` → `SnapHunt` |
| Save | `Round8State` ("round8" beside "round7", partial with `CloneExtra/EncodeExtra/DecodeExtra/MigrateExtra` hooks for other round-8 blocks), `EventsCodec`; no schema bump: a save without the block is migrated (series wins seed the first season's points) | — |

Trophies: 15 more in `Economy/Achievements.cs`. Tests: `Round8EventsTests` (14).

## Round 9 vehicles (phases 17-22; NeonCore `Vehicles9/`, Unity `Game/Vehicles`, `Game/Aircraft`)

| Area | NeonCore | Unity |
|---|---|---|
| Arcade handling | `ArcadeDrive` (grip, speed-sensitive steering, handbrake / flick drift, angle hold + counter-steer assist by `DriveAssist`, NITRO meter from drift / near miss / air / slipstream, boost); `VehicleDynamics.Arcade` + `StepPlayer` (City.Drive only; traffic, patrols and the Swift tests keep `Step`) | `Vehicles9Features.cs` (NITRO button / N / pad, FOV kick, roll, speed lines, nitro flames `NitroFx`) |
| Exotics | 6 invented brands appended to `CarBrand`, 12 cars + 6 bikes in `CarLineup`, `Round9Fleet` (specs, models, voices, paints, `Pick`, `Street` = rare rich-area street exotics when `RichTraffic` is on) | `ExoticKit` (active wing, scissor / butterfly doors, flatbed deck), `ExoticSpawner.Spawn(VehicleID, anchor)` |
| Aircraft | `Flight` / `FlightSpec` (plane + helicopter model, stall, gear, landing / crash rules) | `AircraftView`, `FlightFeatures.cs` (hangar at Airfield / Helipad anchors, controls, chase + overlook camera), `SkyLayers` (clouds, haze, glare, fallback far terrain) |
| Towing | `TowHitch` (flatbed / wheel-lift / hitch, trailing with a fold limit, events, delivery destinations), `City.Carried` | HOOK / DROP button, deck tilt, towed car drawn on the deck |
| Audio | `EngineVoice`, `EngineVoices` (per-brand combustion shapes, electric whine, prop / jet / rotor), `StreetSynth.Wind` | `AudioDirector.FlightEngine / Wind` |
| Save | `VehiclesBlock9` ("vehicles9": assist, nitro, aircraft, flight / tow / wheelie records) | — |

VehicleIDs appended after `Speedboat` (Tempesta = 23 ... FlatbedTow = 47). Tests: `Round9VehiclesTests`.

## Round 9 Solara State (map)

The game now runs on **`District.Solara`**: Port Aurora (same 120 × 64 tiles, zones, streets, flow, landuse, at the
same sim positions) with the whole state around it. `District.PortAurora` is unchanged and still walled in, so every
older test of it holds. Any tile outside Port Aurora's grid comes from `SolaraTiles` (generated on demand, 640 m chunks,
thread-safe, deterministic, ~2.4 ms a chunk on a desktop core).

| Area | NeonCore (`State/`) | Unity (`Game/World/State/`, `Game/UI/MapView.State.cs`) |
|---|---|---|
| Frame | `SolaraFrame`: geo km (north up, origin at Port Aurora's north-east corner) ↔ sim points ↔ geo tiles. **Geo north is sim -y, geo east is sim -x** (Port Aurora was built as San Francisco turned half round: ocean +x, bay -y). 31 × 38 km, 10 m tiles; the bay area is drawn ~2.7× larger than the rest (≈1:40) | the sun now rises over the East Bay and sets over the ocean (Atmosphere azimuth +180°) |
| Shape | `SolaraShape`: the outline traced from the reference map, Aurora Bay + Dawnline Strait + Pelican Reach, islands (Sentinel Isles, Isla Coral), lakes (Mirrormere, Saltmere, reservoirs), rivers, Harvest Valley, the Ember Desert; ridges and peaks (Grizzly crest ~1150 m, Mount Kodiak 1420 m, Mount Hesper 1500 m); `Height` (visual + aircraft), `BiomeAt` | `StateChunkBuilder` terrain on 20 m cells (same triangle split as `StateChunk.HeightAt`), skirts |
| Roads | `SolaraRoads`: interstates/highways/roads as polylines (coast highway = coastline pushed 250 m inland), town avenues, the valley's 1.6 km section grid, town access roads; graph split at crossings and T-junctions; A* `Route`; bridge `Spans` + `DeckAt` (the Dawnline keeps the city's own deck profile) | ribbons along centre lines with markings, bridge decks/piers, the Tidegate suspension towers; tiles stay the sim's collision |
| Towns | `SolaraTowns`: 60+ towns/districts (all invented names), `Pattern` per kind (downtown, suburb, mansion, hood, industrial, farm, beach, tech, resort, desert, mountain, village); regions for the HUD (`District.NeighborhoodName` outside the city) | buildings from tile rectangles styled by town, trees by biome, kerbs |
| Places | `SolaraSites` (lots beside a named road + a drive; gate = anchor) → `StateAnchors` built-ins (Port Aurora's own places snapped onto open ground + 120+ state places). `SolaraLandmarks` (hill sign, observatory, pier wheel, Glow Tower, arches, geyser, giant trees, capitol, Ashgrove's water tower, the Marquee, Raisin Bowl, derricks, wind farm, lighthouse, castle, mission, sky towers) | site dressing (runways, helipads, wrecks, impound rows, cranes, overlooks), landmark meshes |
| GPS | `StateGps.Fill`: long trips = tile route to a junction → graph → tile route; `GpsRoute.Recompute` calls it first | route dots on the minimap and the state map |
| Density | `StateDensity.At` (traffic/walkers/parked fractions and car mix per town kind/region). Traffic and patrols already follow the player via `RoadTilesNear` (now includes generated state roads); walkers via `Crowd.NearbyFootpaths` (+ state footpaths) | — |
| Sim hooks (targeted) | `District.Tile` (outside the grid → state), `RoadTilesNear`, `NeighborhoodName`, search caps (`OuterSearchCap` = 60 000 tiles) in `Reachable`/`Path`/`DrivingRoute`; `Gps.Recompute`; `Crowd.NearbyFootpaths` | `WorldGround.HeightSim` (+ state ground), `Bootstrap.KerbAt` (+ state ground for people), CityBuilder skips the painted hills/far shore when `StateAround` |

Streaming (`StateWorld`): chunks within 2 rings of the camera's ground point (pushed ahead with altitude) are generated
and meshed on a worker thread, copied into pooled meshes under `BudgetMs` (2.5 ms) a frame, unloaded beyond 3 rings.
`StateFar`: the whole state at 160 m (+5 km beyond the border) in 5 km blocks, highways as ribbons; cells under loaded
chunks are cut out by re-setting the block's triangles only. The sea is one 2 km-quad mesh around Port Aurora's water.
Aircraft: raise `Camera.farClipPlane`, `Atmosphere.ViewDistance` and `Atmosphere.FogScale` when flying high.

Tests: `Round9MapTests` (frame, Port Aurora unchanged, gates, shape, tiles, graph connectivity, GPS across the state,
every anchor kind placed and drivable, invented names, HUD names, nearby roads, mixes, search caps). Smoke:
`Meta/Map9Smoke.cs`. Renders: `state_aerial`, `bay_area_aerial`, `grizzly_mountains`, `valley_city`, `southern_city`,
`desert`, `state_street`.

## Round 9 movement (phases 13-16; Unity-only unless `City.EnableMovement()` is called, in `Movement/`)

| Area | NeonCore | Unity |
|---|---|---|
| Climb map | `ClimbMap`: blocks (sim rect + bottom/top metres + `ClimbKind`: Building, LowWall, Fence, Container, Overhead, Pole, Tower) in a 5 m grid; `SurfaceAt`, `RoofAt`, `Resolve` (walls at a height), `Probe` (the face ahead), `FaceSpan`; owners for streamed chunks (`Add(..., owner)`, `RemoveOwner`); `AddDistrict` fallback from tiles; `ClimbMap.Current` | `Movement/ClimbWorld.cs`: every `ColliderBoxes.Box` of the city builder is a block (`House` = flat roof + front parapet); chunks: `BeginChunk/EndChunk/UnloadChunk` |
| Parkour + locomotion | `Parkour` (state machine, no allocation): gears walk/jog/run/sprint with stamina and winded, momentum turning circles, plant-and-turn, turn in place, carry load; vault (walls, fences, still cars), mantle/step-up, wall run, climb (≤ 24 m), hang + shimmy + drop, pull-up, jumps with air control and ledge grabs, landing (soft / roll / stumble + fall damage, timed JUMP roll), slide under overheads, dodge roll (fists up), swim + climb out; `MoveHint` for the button | `Movement/MovePoser.cs` (sim → root height + `ParkourPose`), `People/HumanAnimatorParkour.cs` (key poses + hand IK, 0.12 s cross-fades), `Movement/MovementFeatures.cs` (Bootstrap hooks: input, pose, camera, fidgets) |
| City hook | `Movement/CityMovement.cs`: `City.EnableMovement(map)`, `Moves`, `MoveIn` (JUMP), `MoveStance`, `PlayerElevation`, `PlaceOnFoot`, `QueueAirStrike` (flying knee), barges and vault-punches through `StrikeWith`/`KnockDownPerson`; `Movement.SetCarryLoad(kg)` | JUMP touch button (`TouchControls`), `PadAction.FootJump` (East), space bar |

`City.Walk` calls `MovesWalk` first (one line); `City.Step` calls `MovesAfterWalk(events)`. Without `EnableMovement` the walk is
the original FootDynamics. Tests: `Round9MovementTests` (21).

## Round 10 driving (phases 16-20; NeonCore `Driving/` + `Vehicles9/ArcadeDrive.cs`, Unity `Game/Driving`)

| Area | NeonCore | Unity |
|---|---|---|
| Chassis | `DriveCore`: planar two-axle model at 240 Hz sub-steps in metres; weight transfer (filtered by stiffness, CG height from ride height), slip-angle tyres with fall-off (shape per `TyreCompound`), friction circle per axle (`LongGrip` = longitudinal grip share), drivetrains (front / rear / all), torque curve per gear, auto box (holds a lower gear in a slide) or manual (`RequestShift`), limiter, engine braking, turbo spool + blow-off, drag sets the top speed, damage (power, grip, pull), speed-sensitive steering with a rate limit, `DriveAids` (ABS, TC, ESC, counter-steer, braking aid). Forces use `WorldG` = 3.2 g so the compact city stays drivable | — |
| Profiles | `CarProfiles.For(id)` (drivetrain, mass, wheelbase, weight split, CG, gears, turbo / electric / bike, red line); `HandlingSetup.Sane()` (zero struct = stock, clamped) | — |
| Player model | `ArcadeDrive` (same public API as round 9 + `Core`, `Vehicle` (City sets it), `SetupOverride`, `ManualGearbox`, `ShiftUp/Down`, `SteerSensitivity`, `DriftStart`, `BrakeDrifts`, `ClutchKicks`, `CleanExits`, `Spins`, `CleanExitNow`, `SpunOutNow`, `TractionLostNow`, `DriftPoints`). Brake-to-drift, handbrake, power-over, clutch-kick, flick; throttle sets the angle; clean exit = drift ≥ 1 s ended straight, back on the gas, no hit, no spin (+0.1 nitro, ×1.25 points). Assist: Full auto-feathers + ESC (never spins), Light ABS + mild TC + a catch past ~37°, Off raw | `Driving/DrivingFeatures10.cs` (Bootstrap hooks), `DriveInput10` (Racing pad pedals RT/LT analog, tilt, touch feather aid) |
| AI | `RacingLineDriver` (line of sim points → `DriveCommand` {Steer, Throttle, Brake, Handbrake, Nitro}; `Drive(state, model, spec, dt)` / `StepCar(...)`; `Pace`, `Skill`, `UseNitro`, `Index`, `Laps`) on its own `ArcadeDrive` per car | — |
| Settings / save | `DrivingBlock10` ("driving10": gearbox, sensitivity, `SteerMode`, feather aid, camera shake, `PadPedals`, records), `ThrottleFeather` | `Driving/DrivingSettings.cs` (Settings › Driving) |
| Touch layout | `TouchLayout10` (one cluster: BRAKE corner, DRIFT, GEAR −, EXIT / NITRO / GEAR + above, HOOK over the dash; gaps ≥ 48 units ≥ 24 pt; scales with button size) | `Driving/DriveLayout10.cs` (places TouchControls' BRAKE / DRIFT / EXIT, Vehicles9Ui's NITRO / HOOK / meter / assist label, the paddles and gear box, the Hud speed), `Driving/DriveHud10.cs` (gear, rev bar, paddles, drift count, CLEAN EXIT pop-up, `BrakeGlow10`) |
| Audio | `DriveSynth` (turbo whistle, blow-off, shift clunk, scrub) | `AudioDirector.DriveRpm / DriveSlip` overrides |

Traffic, patrols, ghosts and the Swift-parity tests keep `VehicleDynamics.Step`. Tests: `Driving10Tests` (26).

## Round 11 driving + racing polish (NeonCore `Driving/`, `Racing/`; Unity `Game/Driving`, `Game/Racing`)

| Area | NeonCore | Unity |
|---|---|---|
| AI launch | `RacePlanner.Challenge(..., leadIn)` starts the road where the cars will be at GO and only accepts roads that leave the way they face (`StartsAhead`; a through-a-point-ahead fallback); `RacePlanner.ChallengerSpot` (on road, nothing parked between); `RaceDriver`: keeps its grid lane off the start (`RacingLineDriver.Offset`), overtakes / passes stopped cars when the side is open (`Streets`), the player counts as traffic once racing, three-point turns toward the road, quicker stuck recovery; `RacingLineDriver` no longer brakes (= reverses harder) while rolling backwards | `SpawnChallenger` uses `ChallengerSpot`; `AcceptChallenge` passes the lead-in |
| Planning hitch | `District.PrivateRouteTables` ([ThreadStatic]): a worker thread's `DrivingRoute` uses its own tables | `RacingFeatures.Plan`: challenge / meet routes planned on a worker (`PlanInBackground`, off in batch mode), finished in `TickPlan` |
| Touch | `TouchSteer` (stick curve, speed-sensitive rate, yaw damping, auto brake-dab → lift on Off/Light, corner throttle with the feather aid, counter-steer aid) | `DriveInput10` (stick path only); Settings › Driving: counter-steer aid (Off; Light/Full always), `DrivingBlock10.CounterSteerAid` ("csAid") |
| Tilt | `TiltSteer` (gravity → screen axes for both landscapes, with or without the Input System's orientation compensation; roll from a calibrated centre, dead zone, full at 24°) | calibrates on switching on / getting in; RECENTRE on the dash (tilt only) and in Settings |
| Feel | — | `DriveFx11` (tyre marks from the chassis' slips, pooled ring, 20-35 s fade; day-readable drift smoke; `StreetFx.ExternalTyreFx` turns the round 5 ones off), `BrakeGlow10` discs outside the rim + halo |

Tests: `Racing11Tests` (7, incl. the in-game challenge reproduction), `Driving11Tests` (10). Smoke: `Meta/DriveSmoke11.cs`.

## Round 10 NPC life (NeonCore `Npc10/`, Unity `Game/People10/`)

| Area | NeonCore | Unity |
|---|---|---|
| Animation vocabulary | `NpcMotion.cs`: `GaitStyle` (12), `NpcMood` (5), `ArmCarriage` (8), `PropHeld` (4), `WeatherFeel` (5), `Asymmetry` (4), `LookStyle` (5), `LifeAct` (46 acts with `ActInfo`: hands, standing-only, duration, phone); `Motion10.CountCombinations` (114,000 walking signatures, 5,190,000 whole-body states; hand conflicts excluded) | `People10/HumanAnimatorLife10.cs` (HumanAnimator partial: `SetLife10`, `PlayAct10`, `ActTarget10`, `Face10`; posture, carriage IK budgeted per frame, legs re-solved for crouches and dances; one hook line in `Update`, `ResetLife10` in `Restart`, `ApplyFace10` called from HumanFace) |
| Personality, routines | `NpcPersona` (seeded traits, gait/carriage/look from traits, 7 routines), `NpcBrain` (mood swings, habits, deviations, surprises, reactions to near misses / crashes / car music; deterministic), `ICrowdPace` + `Crowd.PaceHook` (stop / jog for real in the sim) | `People10/NpcLife10.cs` (per pedestrian, pooled; implements `ICrowdPace`), `People10/BootstrapNpc10.cs` (hooks) |
| Lines | `NpcLines` (523 lines in 42 categories, tone-tagged), `NpcChat` (gap, cap of 3 bubbles, recent ring, tone-weighted pick, gossip callbacks) | `People10/SpeechBubbles10.cs` (world-space bubbles; text size, high contrast, reduced motion, subtitles caption), `People10/NpcVoice.cs` (public API: `Say`, `React`, `IsSpeaking`, `Hush`) |
| Outfits, stares | `OutfitTalk` (items, colours, matching/clashing, pairings, weather mismatches; clothes only), `StareWatch` (glance ~1 s, ask at 3-5 s by personality, react +2.6 s, cooldown 25 s; `Looking` cone) | camera / body-facing stare detection in `NpcLife10`, not while driving over 3 m/s or in combat |

Tests: `Npc10Tests` (17). Smoke: `Meta/NpcSmoke10.cs`. Renders: `people_npc_crowd`, `people_npc_walkers`, `people_npc_bubble`, `people_npc_outfit`, `anim_npc_acts`, `anim_npc_acts2`, `anim_npc_stare`.

## Round 11 state life (phases 16-18; NeonCore `State/StateLife11.cs`, Unity `Game/World/State/StateLife11.cs`)

| Area | NeonCore | Unity |
|---|---|---|
| Climbable state towns | `ClimbMap`: emptied grid cells go back to a pool (`Cells`), so streamed chunks add and remove blocks without allocating once warm | `StateChunkBuilder` records each building as a climb block in `StateMeshData.Climb` / `ClimbKinds` on the worker (towers by shape with `ClimbMap.Classify` on their relative height; houses as walls-to-eaves + a ridge step over the middle third; wings; state fence tiles as `Fence`). Heights are absolute (terrain), so the kind is stored, not guessed from the bottom. `StateWorld` copies them per view on apply and adds them to `ClimbMap.Current` a slice a frame (`ClimbBudgetMs` 0.8 ms, nearest chunk first) with owner `StateWorld.ClimbOwner(key)` = 1 000 000 + chunk key; `Unload` removes them; a new climb map (rebuilt city) gets every loaded chunk again; `FlushClimb` for renders and the smoke |
| Regional traffic | `RegionalTraffic.ModelFor(spot / mix, current, salt)` (Port Aurora and cars already of the local mix keep their model); `City.RegionalRespawn` replaces the two far-traffic respawn bodies in `Traffic.cs` (one line each) and swaps the vehicle record at the same index when the model changes (`RegionalSwaps`) | `Bootstrap.Model11Changed / Model11Built`: a car view built for another model is released and rebuilt (two lines in the vehicle loop) |
| Parked cars | `StateParking` (≤ 12 real, stealable street cars; kerbside road tiles next to a sidewalk, a hashed share by the region's parked fraction, scanned 240 tiles a step, never generating a chunk (`Peek` only), farthest moved up; cars driven off or shoved > 48 points are released); `City.EnableStateParking`, `City.StepStateParking` | `StateLife11Tick` (from `StateTick`) enables it on District.Solara and steps it while playing |
| Arrivals | — | `StatePrefetch` (a background thread generates `SolaraTiles` chunks round a point, nearest ring first; `Ready`, `Request`); `Bootstrap.ArriveAt(sim, heading, place, arrived)`: instant inside Port Aurora; otherwise fade, "Arriving in {0}" card, teleport once rings ≤ 2 are made (cap 8 s), wait for the detail chunks and climb blocks (cap 5 s), fade back; `Arrival11Frozen` in `Frozen`. SimTour's state stops use it. `StateFar`: the first build of the far blocks is spread over frames (`BuildBudgetMs` 4 ms, the outer ring in a frame of its own; `BuildNow` still builds all at once) |

Measured in the cloud (desktop core, `District.Solara`): the first sim steps after a cross-state teleport generated
5-19 chunks on the main thread (30-680 ms; the ~2.2 s iPhone frame); with the arrival they are made on the prefetch
thread first. Tests: `StateLife11Tests` (6). Smoke: `Meta/StateSmoke11.cs` (`state arrival`, `state climb`,
`state traffic`, `state climb unload`, `state loc`). Renders: `state_climb_house`, `state_valley_traffic`.

## Round 11 localization (phase 19, release agent)

Loot labels (`LootFeatures.PlaceLabel`, cached per `Loc.Version`), the loot sheets' banner / line / title / message
helpers (`Loc.Toast`) and their interpolated headings, and the round-10 garage's glued fragments are `Loc.F`
templates now. es.txt re-scanned for every literal passed to Loc.T / Loc.F / Ui labels / toasts across the project;
prefixes of glued strings in older screens ("CAM: ", "Why: ", "Saved ") are left English (the whole line differs).

## Round 11 street life (phases 11-15; NeonCore `Npc10/`, `Robbery/`, Unity `Game/People10/`, `Game/Robbery/`)

| Area | NeonCore | Unity |
|---|---|---|
| Settings › People | `PeoplePrefs11` (chatter On / Fewer / Off, outfit comments, bubble size Same as text / Smaller / Larger; key `neon.unity.people.v1`, never the game save; `Allows(cat)`: Off keeps only answers to a stare; Fewer: ×0.35 small talk, gap ×2.5, 2 bubbles) | `People10/PeopleSettings11.cs` (section, save, `Apply`: `NpcLife10.Prefs`, `SpeechBubbles10.SizeMul`, `RobberySpeech.SizeMul`); bubbles scale with `Ui.TextScale × SizeMul` |
| Sight lines | `SightLine.Clear(a, ha, b, hb, district, map)` (1.25 m steps; climb blocks by height, fences / poles see-through; a Building tile with no block blocks; ends skipped 0.6 m; no allocation); `ClimbMap.BlockAt(p, height, out any)` | `Sight11.Clear(world a, world b)`; `NpcLife10`: stare candidates, outfit comments and greetings need a clear eye line; `Speak` skips speakers hidden from the camera; `SpeechBubbles10` / `RobberySpeech` hide bubbles behind buildings (re-checked ~5×/s) |
| Robbery polish | `Carjack`: locked doors end after `LockMin`-`LockMax` (8-12 s; `TimedOut`, `LockLeft`, `RobLine.CarLockGone`) | `Robbery/RobberyPolish11.cs`: `RobberySlotPose11` (one line in `CombatFeatures.PoseHostiles`: a held-up crew member surrenders / cowers / bolts, gun lowered), glass shards + road glints (two `FxParticles`), a pooled broken-window panel on the car view's driver side |
| Racers and meets | `RacerVoices11` (3 budgeted voices, 110 m, pan, `Doppler.Factor`, the model's `EngineVoices` shape; Begin / Add / End on the main thread, `Render` on the audio thread), `MeetCrowd11.React` (idle / rev / countdown / GO / finish by persona) | `People10/StreetLife11.cs` (own `SynthSource`; race entrants, the challenger, the meet's parked cars with throttle blips; `SpatialAudio.SkipEngine` keeps the street engines off racer cars; crowd acts on `RaceViews.CrowdViews`, `MeetCheer` / `MeetRev` lines) |
| Variety | `ChatterSim11` (30 simulated minutes through the real picker and robbery machines); `NpcLines11.cs` (+129 lines in thin categories, + `MeetCheer` 20 / `MeetRev` 16), `RobberyLines11.cs` (+43, + `CarLockGone` 8); `NpcChat.Spend` (a callback topic rests 150 s); `LineDeck.Street` (`RobLineMemory`, 48 lines shared across encounters; null in tests) | Bootstrap sets `LineDeck.Street` |

Variety, 10 × 30 simulated minutes: before, the worst street line came round 7 times (2.9 lines said 3+ times per
session; CallbackStare 4.1 picks per line), robbery worst 3-5; after, worst 2 and 2 (none 3+). Tests: `Life11Tests` (9).
Smoke: `Meta/LifeSmoke11.cs`. Renders: `people11_settings`, `robbery11_crew_hands_up`, `robbery11_window_glass`,
`robbery11_window_broken`, `people11_meet_cheer`. SimTour: `People11` (two stops).
