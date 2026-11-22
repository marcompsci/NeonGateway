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
