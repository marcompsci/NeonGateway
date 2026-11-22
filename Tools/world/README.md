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
