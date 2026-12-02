# Neon Getaway vehicles (Tools/vehicles)

Original, unbranded designs generated in Python into the NGV1 format the game loads
(`Assets/Resources/Vehicles/<name>.bytes`, wheels in `<name>_w<i>.bytes`).

    python3 Tools/vehicles/vehicles.py Assets/Resources/Vehicles [--preview] [names...]

`--preview` also writes software-rendered PNGs (3/4, side, rear, cockpit, through-the-window) next to the output.

## Conventions
- Generator space: metres, y up, nose +z, right-handed; the loader mirrors x, so generator **+x is the car's
  left** in the game. Every part has negative signed volume (`mesh.signed_volume`).
- Left-hand drive is built in: the steering wheel and the driver's seat are on generator +x.
- Material slots (`mesh.py`, mirrored by `VehicleLibrary.Slot`): paint, glass (transparent in game), trim,
  chrome, head, tail, well, tyre, rim, disc, caliper, carbon, seat, plate, indicator (left), dash, gauge, stitch,
  livery, drl, reverse, indicator_r, sign, livery2, mirror.
- Rig points: 0 wheel, 1 steering wheel, 2 seat, 3 handlebar, 4 eye (cockpit camera), 5 speedometer centre
  (radius = dial radius), 6 rev counter.
- Liveries (fixed fleet colours) live in `vehicles.LIVERIES` and `VehicleLibrary.liveries` (keep them in step).

## Models (VehicleLibrary.All)
| model       | what it is                                      | round | suggested VehicleID (Bootstrap.ModelFor) |
|-------------|-------------------------------------------------|-------|------------------------------------------|
| kestrel     | front-engined sports coupe                      | 1     | Vesper, Kestrel, KestrelMidnight*        |
| razor       | mid-engined supercar                            | 1     | Razor, RazorNoir, Stormhawk              |
| meridian    | four-door executive saloon (also patrol car)    | 1     | Dorado, HarborPatrol                     |
| haulmark    | full-size crew-cab pickup                       | 1     | Ridgeback                                |
| atlas       | semi tractor                                    | 1     | Hauler                                   |
| vexa        | supersport motorcycle                           | 1     | Flicker, Vandal                          |
| pipit       | compact city hatchback                          | 5     | (traffic; Solace* if wanted)             |
| bastion     | full-size three-row SUV, roof rails             | 5     | Summit                                   |
| metrocab    | city taxi, marigold/teal livery, lit roof sign  | 5     | (a taxi ID when one exists)              |
| tidebus     | 12 m low-floor city bus, kerb-side doors        | 5     | Bus                                      |
| hookline    | tow truck: boom, cable and hook, under-lift     | 5     | TowTruck                                 |
| zipp        | delivery scooter with a delivery box (a bike)   | 5     | Scooter                                  |
| seabreeze   | late-50s style convertible cruiser, fins        | 5     | Seabreeze                                |
| aerin       | electric saloon, light bar, panoramic roof      | 5     | Arc                                      |

Mapped in round 5: Bus, TowTruck, Scooter, Summit, Arc, Seabreeze, Vandal (Vandal was falling back to a car).
`*` not mapped (left to the gameplay side): Bruiser, Solace, KestrelMidnight, Ombra still use the fallback.

Bikes are detected from the handlebar rig point (VehicleView.IsBike), so `zipp` rides like `vexa`.
Overall sizes incl. mirrors, bumpers and the tow boom (L × W × H, m): pipit 4.08×1.98×1.53, bastion 5.18×2.26×1.98,
metrocab 4.84×2.10×1.65, tidebus 12.33×3.02×3.12, hookline 7.49×2.42×2.82, zipp 1.90×0.67×1.28,
seabreeze 5.52×2.03×1.34, aerin 4.88×2.12×1.41.

## Round 6: fewer draw calls, a solid door opening
- **Swatch atlas.** At load (`VehicleLibrary.Load`) every plain opaque slot - trim, chrome, wells, tyres, discs,
  calipers, carbon, seats, plates, dash, stitching, mirrors - is merged into one sub-mesh (`Slot.Atlas`) drawn with
  one material shared by every car (`VehicleLibrary.AtlasMaterial()`: URP Lit with a 32 px colour swatch map and a
  metallic/smoothness map; the base material `NGLitAtlas` is saved by `NGBuild.MakeMaterials`). Each atlas vertex's
  UV points at its slot's cell, so `VehicleLibrary.AtlasSlotOf(uv)` still tells what it was (the steering wheel and
  the door card are found that way). Paint, glass, rims (aftermarket rims swap them), lamps, gauges, signs and the
  fleet liveries keep their own slots. A coupe goes from 16 + 4x4 sub-meshes to 9 + 4x2. The parked scenery copies
  use `Model.ExteriorMesh` (no interior, atlas-merged).
- **Split parts carry only their sub-meshes.** The cut-out door, the steering wheel and the new jamb mesh keep just
  the sub-meshes they have triangles in (`Split.DoorSubs/WheelSubs/JambSubs` map them to the body's materials);
  before, each carried all of the body's sub-meshes, mostly empty.
- **Door opening.** `VehicleView.Openings` measures the door skin's outer profile (half-width per height) and adds
  the hinge and lock pillar faces (painted, with rubber seals), the header, a sill with a dark scuff plate and a
  carpeted floor across to the tunnel (body, mesh "Jamb"), and to the door its front, rear and bottom edges, the
  window ledge and an inner card - so the opening and the open door look solid from outside and in.

## Round 8: passenger doors, the boats' controls, the taco van

### Every side door (`VehicleView`)
* Door ids: 0 driver (front left), 1 front passenger (right), 2 rear left, 3 rear right (four-door bodies). Seats: 0 driver,
  1 front passenger (the driver's seat mirrored), 2 the rear kerb-side seat (`rearSeats`: meridian, haulmark, pipit, bastion,
  metrocab, aerin have rear doors; seabreeze's rear bench is reached through the front door; two-seaters fall back to seat 1).
* A car keeps the driver-only cut until someone uses a passenger door: `UsePassengerDoors(true)` (VehicleTransition does it)
  swaps to the all-doors cut (cached per model), `false` swaps back once they're shut. Four-door bodies use the shorter front
  door line in both cuts, so the swap doesn't show. `SetDoor(d, x)`, `GetDoor(d)`, `DoorForSeat`, `DoorSideOf`,
  `SeatWorldOf(seat)`, `DoorStandWorldOf/DoorOutWorldOf/DoorHandleWorldOf/DoorInsideWorldOf/DoorEdgeWorldOf(door)`.
  `DoorOpen` and the old single-door points are door 0.
* `VehicleTransition.BeginEnter/BeginExit(..., seat)`: the same walk / open / duck in / pull shut moves to any seat; a
  passenger's hands go to their lap (`DriveInput.Passenger`, `HumanView.SetVehicle(v, t, b, passenger: true)`).

### The boats (`BoatView`)
* The jet ski's bars and the speedboat's wheel are separate parts that turn with the steering (`BoatShapes.Bars`, `Helm`;
  the moored fleet keeps them baked in). The speedboat's helm sits on a raked console panel in reach of the (moved forward)
  driver's seat. `HumanView.SetBoat(view, throttle)`: grips + footwells + lean for the jet ski (Ride), the wheel for the boat
  (Sit). Spray: `BoatSpray` (bow sheets both sides once planing, the jet ski's rooster tail; one mesh, one draw).
* Engine voice: `SpatialAudio.Boat` (the last slot, an Engine voice): `SetBoat(on, at, velocity, rpm, jetSki)`; pitch x1.55-1.95
  for the jet ski, x0.62-0.8 for the outboard, on top of the doppler factor.

### The taco van (`Vehicles/TacoTruck.cs`)
* `VehicleView.SetTacoTruck(true)` fits the "Tacoluna" kitchen box over the Haulmark's bed: an original painted mural (a
  crescent moon over a sunset sea, chillies, leaves, stars, the name in cream capitals; drawn in code with the 5x7 sign font),
  a kerb-side serving hatch hinged at the top that swings up into an awning with a striped valance over a steel counter and a
  warm-lit kitchen (`Taco.SetSelling`), a chalk menu board (invented items, prices in credits) and a crescent-moon sign over
  the cab. The game fits it to the van you drive while you own the taco truck business (BootstrapAnimation
  `UpdateTacoTruck`); the hatch follows `Truck.Open`.

## Round 9: exotics, superbikes, aircraft, the flatbed (`round9.py`)

    python3 Tools/vehicles/round9.py Assets/Resources/Vehicles [--preview] [names...]

Same conventions and NGV1 format as `vehicles.py` (it imports its Body / wheel / cockpit / light helpers). Every design
and maker is invented (no real model's body, lamp signature or grille copied). Contact sheet: `round9_sheet.png`.

| model | VehicleID | maker (feel) | what it is |
|-------|-----------|--------------|------------|
| tempesta | Tempesta | Fulmara (Italian) | V12 hypercar, scissor doors, active wing, louvred bay, hex exhausts |
| brezza | Brezza | Fulmara | mid-engined V8, twin round tails, ducktail |
| kreis | KreisR | Stahlberg (German) | track supercar, roof scoop, canards, swan-neck active wing |
| vierling | Vierling | Stahlberg | four-door fast saloon, blade DRLs, quad pipes |
| sovereign | Sovereign | Ashcombe (British) | long-bonnet V12 GT, chrome strakes, bonnet bulge |
| regent | Regent | Ashcombe | big luxury saloon, low slatted grille, coach line |
| raijin | Raijin | Akatora (Japanese) | hybrid supercar, butterfly doors, floating blue blade, fixed wing |
| kaiten | KaitenR | Akatora | light drift GT, riveted flares, ducktail |
| thunderline | Thunderline | Vantor (American) | mid-engined V8, hood vents, twin bar tails, active wing |
| overdrive | Overdrive | Vantor | supercharged muscle saloon, power dome |
| ion | VoltaraIon | Voltara (electric) | EV hypercar, glass canopy, light bars, butterfly doors, active wing |
| lumen | VoltaraLumen | Voltara | EV GT saloon, wrap-around light bar |
| furia / kiba / pfeil / afterburn | Furia / Kiba / Pfeil / Afterburn | Fulmara / Akatora / Stahlberg / Vantor | superbikes (afterburn naked, supercharged) |
| doro | DirtBike | Akatora | dirt bike, wire wheels, knobbly tyres |
| drifter | Drifter | Vantor | V-twin cruiser |
| wren | Wren | Skywright | high-wing prop plane (`_r0` propeller) |
| altair | Altair | Skywright | twin-jet business jet (`_gear` retracts) |
| starling | Starling | Skywright | two-seat air-show jet, civilian and unarmed (`_gear`) |
| firefly | Firefly | Skywright | light helicopter (`_r0` main, `_r1` tail rotor) |
| aurelia | Aurelia | Skywright | luxury twin-turbine helicopter (`_r0`, `_r1`) |
| deckhand | FlatbedTow | - | flatbed tow truck (`_deck` tilts) |

Extra rig kinds: 7 rotor / prop hub (radius = disc radius, width = spin axis 0 z / 1 y / 2 x, flag bits 2-4 = `_r<i>`),
8 landing gear pivot (`_gear`), 9 active wing pivot (`_wing`), 10 deck pivot (`_deck`). The game: `ExoticKit` (wing,
deck, scissor / butterfly doors), `AircraftView` (rotors, gear, wreck). Paints: `Round9Fleet.Paint`; liveries in
`round9.LIVERIES` and `VehicleLibrary.liveries` (keep in step).
