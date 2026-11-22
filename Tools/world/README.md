# Port Aurora world tools and runtime builders

`gen_atlas.py` draws the two city atlases (`Assets/Resources/World/*.png`), `gen_region.py` and
`plan_preview.py` lay out and preview the region. Everything here is our own code; no third-party data.

## Round 6: interiors (for the gameplay side)

`Assets/Game/World/Interiors.cs` builds cheap enterable-looking rooms at runtime (one baked mesh, about 6-10
draw calls, two point lights, closed on every side so the sun stays out, windows that glow like daylight):

```csharp
public enum InteriorKind { Home, ClothingStore, BarberShop }

InteriorInfo info = Interiors.Build(InteriorKind.Home, parent);   // the door sits at parent's origin,
                                                                   // the room extends along parent's +z
```

`InteriorInfo` (positions are world space at the moment of building; feet on the floor):

| member | meaning |
|---|---|
| `GameObject Root` (+ `Transform Transform`) | the room's root under `parent` - move, hide or destroy it |
| `Vector3 Spawn`, `float SpawnYaw` | just inside the door, facing into the room |
| `Vector3 Exit` | the door (walking within ~0.8 m of it = leaving); also `Points["exit"]` |
| `Dictionary<string, Vector3> Points` | where to stand to use a thing (see below) |
| `Dictionary<string, float> Facing` | yaw (degrees) to face the thing from its point |
| `Dictionary<string, Vector3> Seats` | hip position for sitting (HumanView `Sit`) where there is a seat |
| `bool Point(name, out Vector3 world)` | the same points, following `Root` if it moved after building |
| `Bounds Bounds` | the room's inside (keep the camera in it) |
| `int DrawCalls` | sub-meshes of the room mesh (for the performance notes) |
| `InteriorKind Kind` | |

Interaction point names:

* **Home** (8 x 6.5 m, 2.8 m ceiling): `wardrobe`, `mirror` (on the wardrobe door), `bed` (seat), `tv`, `sofa`
  (seat), `kitchen` (sink), `counter`, `fridge`, `exit`.
* **ClothingStore** (8 x 6 m): `rack`, `rack2`, `rack3`, `wardrobe` (= the middle rack: the try-on rail),
  `shelf`, `mirror`, `changing` (booth with a curtain), `counter` (register), `exit`.
* **BarberShop** (6.5 x 5.5 m): `chair` (= `chair1`), `chair2`, `chair3` (all seats, facing the mirror wall),
  `mirror`, `counter` (reception), `waiting` (bench, seat), `sink`, `exit`.

`Interiors.Size(kind)` gives the inside size (x width, y height, z depth). Build is not per-frame work (a few ms);
build a room when the player enters and destroy `Root` when they leave, or keep one per kind under a hidden
parent. The rooms are original designs; the shop signs use invented names (Tideline Supply Co, Sharp Corner).

## Round 6: street props

`Assets/Game/World/PropKit.cs` holds the modelled props that `StreetLifeViews` (Assets/Game/Meta, public API
unchanged) places: skate plaza features (kicker, funbox, quarter pipe, hip, ledge), three-level parking garages
on the Hideout zones (decks, perimeter columns only so the ground floor stays drivable, parapets, a ramp, a stair
core, deck lights on at night, PARK/level/EXIT signs, a height bar), bus shelters with Harbor Loop route flags
(invented routes 7 and 22 and the stop names), the Low Tide Body & Paint spray booth, police sawhorse barricades
with cones and a flasher, and the tow hook on the tow line. Each structure is one baked object of 3-6 draw calls:
concrete/asphalt/wood use the ground atlas (`CityAtlas.Terrain`), plain matte colours fold into the shared
vertex-coloured material (`Mats.PlainCity`), steel, glass, lamps and sign faces keep their own.
`StreetLifeViews.ShowBarriersForShot(a, b)` is a preview aid only.

## Round 6: draw calls

* `MeshBuilder.MergePlain` folds every matte untextured colour (`Mats.Lit` with smoothness <= 0.62 and metallic
  <= 0.35) of a chunk layer into one sub-mesh drawn with `Mats.PlainCity()` (NGCity, white map, vertex colour).
  `CityBuilder.BakeChunks` runs it on every layer; the build log reports how many sub-meshes were folded.
* Satin metals (smoothness <= 0.62, metallic up to 0.85: poles, meters, guardrails) fold too, darkened a little to
  match how they read under URP Lit; glossy paint and polished steel keep their highlights (own material).
* Far parked-car boxes use matte copies of the paints (they fold into the far layer's plain material).
* Chunk levels of detail tightened: full detail within ~130 m (`LodFull` 1.1, was ~145 m), no dressing or parked
  cars beyond ~220 m (0.66, was ~240 m).
* `CityBuilder.MaterialCensus` (diagnostics) counts the remaining materials per chunk layer. What is left per
  near chunk is mostly textured or emissive: the ground/facade atlases, the signal lamps (six emissive materials
  driven by the signal phases - gameplay-owned), signs, lamp heads and glass.
* Vehicles: see Tools/vehicles/README.md (swatch atlas).

## Round 7: water, the canyon road, the tunnel, the diner, the arcade, the beach pitch

### Water vehicles (NeonCore `Systems/VehicleWater.cs`, Unity `Vehicles/BoatView.cs`, `Meta/WaterFeatures.cs`)
* `VehicleID.JetSki` ("Gullwing 110") and `VehicleID.Speedboat` ("Brightwater 19 bow rider"); `id.IsWatercraft()`. Not in
  `Drivable`, not for sale, `MarketValue` 0. Low lateral grip (0.93 / 0.95) so hulls slide; `Boat.WaterDrag` on top.
* `BayWater.IsWater(d, p)` / `WaterCell` / `Shore(d, p, r)`: Water tiles inside the map plus open water beyond it (560 m
  south into the bay, 300 m east), minus the hulls (`BayWater.Hulls`: the terminal ship, the ship at anchor, two tugs, the
  marina slips, the jet ski float), the seven sailboats (`BayWater.Sailboats`, the same spots CityCoast draws) and the
  headland. A `Boat` (`new Boat(model, at, heading)`, `Step(input, d, dt)`) collides with everything else: it cannot get
  onto land. `Boat.Swell(t, speedFraction, seed, ...)` is the bob the view uses; `Boat.Wake` 0..1 drives the trail.
* `Marina`: `Docks` (Brightwater Marina - rentals - the fish market pier, the end of Sundial Pier, the old Ironside pier),
  each `Land` (stand on foot) + `Berth` (the boat). `CanRent(...)`, `Cost(model, seconds)` (per started minute: jet ski
  15, speedboat 30), `Settle(p, model, seconds, now)` (takes what the player has, ledger `Travel`).
* Game side (`Bootstrap`, public): `RentBoat(VehicleID)` (null = on the water, else the reason), `StepOffBoat()`, `OnWater`,
  `Boat`, `BoatView`, `OpenRentals()`. On the marina quay the context button reads BOATS; beside a dock afloat, DOCK.
  While afloat the street's player stands on the nearest shore tile (the map, traffic and people follow the boat).

### Timed courses (`TimedCourse`, `WaterCourses`)
* Brightwater Bay loop: 8 buoys (`WaterCourses.BayBuoys`, world metres) from the green-flagged start off the marina, out
  round the tugs and the sailboats, back round the ship at anchor (~1.9 km, a loop). `Bootstrap.BayCourse`.
* Paloma Canyon descent: 7 gates down the hairpins (`Canyon.TrialGates`), any car or bike. `Bootstrap.CanyonTrial`.
* Bests (and the arcade high score) are in `WorldRecords` under SaveBridge key `WorldRecords.Key` (the main save is untouched).

### Paloma Canyon Road (`Content/PortAuroraRound7.cs` `Canyon`, renderer `World/CityRound7.cs`)
* Map: gen_region.py `CANYON` (keep in step with `Canyon.Segments`): a two-lane serpentine through the Gull Point headland
  (columns 100-109, rows 1-26) from the end of Crest Road to Tidewater Drive at Overlook Street; landuse `j` road, `u` the
  overlook car park (cols 104-109, rows 12-14, the `GullLookout` zone now), `c` cut rock (solid).
* Height: the sim is flat; `Canyon.HeightAt(sim)` (metres, 0 off the road) gives the rise and fall - level at both ends,
  a 4.5 m crest 85 m in, then the long descent. `WorldGround.Height(world)` is the view's hook: `VehicleView.Pose` lifts and
  pitches cars on it, Bootstrap lifts the player on foot. (Pedestrians are not lifted; none use this road.)
* Drawn: raised asphalt with edge lines and a double yellow round the bends, cut slopes and a ridge above Tidewater Drive
  (heightfield, rock where steep), a verge falling to the cliffs with guardrails, curve boards, name signs, the overlook's
  retaining wall, parapet, viewers, benches and lamp. All in the city's chunk layers and shared materials.

### Ember Hill tunnel
* Ridge Road between Wick Street and Zenith Avenue (cols 52-57, rows 16-19, both footpaths inside). `Round7Places.EmberTunnel`
  / `EchoTunnels` / `InTunnel(sim)`: the street echo's lookup (`SpatialAudio.Classify` checks it first). A lit cut-and-cover
  box: tiled walls, light strips and amber markers, three point lights (no shadows), portals with the name, a roof park,
  a roof collider for the look-up test. Lamps, trees, poles and furniture are kept off its footpaths.

### Interiors (round 7 kinds) - `Interiors.Build(InteriorKind.Diner / Arcade, parent)`
* **Diner** (Satellite Diner, 10 x 8 m, door at `Round7Places.DinerDoor`): `booth` (= `booth1`), `booth2`, `booth3` (seats,
  `SeatYaw` faces the table), `counter` (= `stool1`) .. `stool5` (seats, facing the counter), `jukebox`, `pass` (kitchen
  window), `register`, `exit`. For the life-sim: `Round7Places.DinerEatInHealMultiplier` (1.5) and `Bootstrap.DinerJukebox()`
  (next station + a toast).
* **Arcade** (Pixel Pier Arcade, 10 x 9 m, door `Round7Places.ArcadeDoor` on the Sundial boardwalk, front drawn on col 101
  rows 44-45): `cabinet` (= `cabinet1`, the playable Neon Lane Dash), `cabinet2`..`cabinet8`, `prizes`, `change`, `exit`.
  The cabinet screen is `ArcadeScreen.Shared` (a 96x128 emissive texture). `Bootstrap.OpenArcade()` plays it full screen
  (also the PLAY prompt at the arcade door); the game is `NeonCore.LaneDash` (pure, seeded; `SuggestMove()` attract player).
  Round 8: the business `PropertyID.Arcade` is now "Pixel Pier Arcade" too (one name for the spec, the interior sign, the
  front, the map place and the help text; the interior sign's top line was clipped at scale 4 and is now scale 3).

### Sundial Beach pitch (for the street-soccer game)
* 32 x 18 m on the sand between the pier and the skate plaza (world x 1035-1067, z 221-239), goals 5 x 2 m at the west
  (`goal_a`) and east (`goal_b`) ends; a roped volleyball court beside it (x 1072-1088, z 226-234).
* Points (sim): `Round7Places.PitchPoints` - `pitch_center`, `goal_a`, `goal_b`, `penalty_spot` (6 m out from goal A),
  `penalty_spot_b`, `corner_a1/a2/b1/b2`, `volley_net`, `volley_a`, `volley_b`. World (y on the sand):
  `Bootstrap.PitchPointsWorld`. Beach umbrellas are kept off it.

### Draw calls
Everything static is baked into the chunk layers (ground/marks/props/blocks/far) with the shared atlas and plain
materials; the bay buoys are one object; a boat view is ~4-6 draws plus one for its wake. Smoke logs
`[NG Perf] world7 view <place>` estimates; the shots log theirs.

## Round 8: the hill over the tunnel, the beach nets, the marina wake

### Ember Hill over the tunnel (`CityRound7.cs` `TunnelHill`, `HillH`)
* The roof park is gone: the tunnel now runs through a hill. A 2.5 m heightfield over the tunnel's footprint (x 520-580,
  z 160-200) rises from the portal cornices (roof + 0.75 m) to a rounded crown ~16 m up (`HillH`: smoothstep from each
  portal over 17 m, lower along the flanks, Perlin lumps); grass and dry grass where gentle, rock (tinted sand cell) where a
  quad rises more than 1.35 m. Rubble-stone retaining walls with a coping along both flanks hold it back from the houses
  either side; boulders at the portals' shoulders; 16 oaks, cypresses and shrubs on top. `TunnelHillQuads/Trees` count it.
* Portals: a deep concrete collar standing 0.9 m proud of the headwall, pilasters down to the footpaths, a cornice, the name,
  lamps under the lintel and an amber light on each pilaster (lit day and night), stepped wing walls along both footpaths.
* The far layer draws the same hill on a 10 m grid.

### The beach pitch's nets (`CityRound7Coast.Goal`, `Meta/Soccer3D.cs` `GoalNet`)
* Each goal's net is its own small mesh with a knotted-cord texture (see-through, both faces): `CityBuilder.GoalNetA` (the
  west goal, the penalty end) and `GoalNetB`. `Ripple(point, power)` bulges the back slope where the ball hit and sends rings
  out; the mesh is only rewritten while a ripple lives (about 2.5 s).

### The wake (`Vehicles/BoatView.cs` `WakeTrail`)
* The marina shot's pale rectangle was the wake ribbon: a flat untextured sheet 4 cm over the mean water level, so in open
  water it sat under the NGWater swell (~0.15 m RMS, ~0.33 m peak) and only showed in patches. It is now 0.2 m up
  (`BoatView.WakeLift`) with a foam texture (soft edges, two wash lines, streaks along the run) and explicit bounds.
