# People pipeline (round 3, extended in round 5)

Builds every person mesh the game uses - bodies, heads, faces, clothes, shoes, hair, beards,
lashes, eyes, hats and glasses - from the **CC0** data of the MakeHuman project, and writes them
into `Assets/Resources/People/*.bytes` (the NGP1 container read by
`Assets/Game/People/HumanLibrary.cs`). Textures are not shipped: the game paints skin, cloth,
hair and eyes at runtime (`HumanTextures` / `HumanDetail`) from the masks and shade maps baked
here.

## Rebuild

```
pip install --break-system-packages numpy scipy pillow     # once
git clone --depth 1 https://github.com/makehumancommunity/makehuman.git /home/claude/mh-src/makehuman
python3 Tools/people/build.py          # ~2 minutes, deterministic
python3 Tools/people/cost.py           # triangle/vertex budget report
python3 Tools/people/sheet.py <Logs/shots folder>   # contact sheet from the Unity check's renders
```

The MakeHuman checkout lives **outside** the Unity project and is never committed. Point
`MH_SRC` at its `makehuman/data` folder if it is somewhere else. Only data files are read
(`3dobjs/base.obj`, `targets/**.target`, `rigs/default.mhskel`, `rigs/default_weights.mhw`); each
is checked for its CC0 notice before use (`mhdata.license_ok`) and listed in `THIRD_PARTY.md`,
which `build.py` regenerates. No MakeHuman program code (AGPL) is used or copied - every tool here
is our own.

## What it makes

| Module | Does |
|---|---|
| `mhdata.py` | reads the OBJ, `.target` deltas, skeleton joints and weights (licence-checked) |
| `compose.py` | macro sliders -> weighted macro targets (gender, age, muscle, weight, height, proportions, ancestry blend, breast) with our own interpolation |
| `rig.py` | re-poses the mesh into the game's bind pose (straight arms 24 degrees out, palms in) with our own linear-blend skinning; maps MakeHuman's 163 bones onto the game's 41 (HumanAnimator names) and sums their weights |
| `body.py` | per frame: scale to 1.774 m (head top, shoes on), the neck seam shared with the head, build fade, body parts, the metric cloth/skin atlas UVs |
| `meshops.py` | QEM decimation by half-edge collapse (keeps original vertices, so targets/weights carry over), normals, smoothing, ambient occlusion |
| `face.py` | the shared head: decimated face/scalp/ears + CC0 teeth/tongue/eye helpers, cylindrical face UVs with a strip for the mouth/eyes, expression blend shapes (CC0 expression units) and identity shapes (`id_*`: ancestry, age, build, 20 feature axes) |
| `masks.py` | face feature masks (lips, brows, lash line, lids, nostrils, scalp, beard area, AO, flush, teeth/tongue/gums, eyes) evaluated per texel from the rasterised 3D surface |
| `garments.py`, `clothes.py` | clothes cut from the body along smooth hem/neck/cuff lines, pushed off into fabric shells that bridge hollows, hanging sleeve/trouser tubes, level hems, turned-back hems with inner facings, collars/hood/stand collar, layering (tops over waistbands, jackets over tops) |
| `shoes.py` | parametric lasts fitted to the measured foot (sneaker, boot, dress shoe, pump with block heel); round 5: real sole geometry (sneaker outsole + flared midsole, boot/dress outsole + welt + heel block, pump sole), laces with a bow and a tongue on sneakers/boots (close-ups only) |
| `hair.py` | 12 hair styles (scalp shells + curtains/braids/locs/tails/bun), 4 beards (shells over the face that carry the face's shapes), lashes, eyeball, beanie, cap, glasses |
| `strands.py` | round 5: grown strand cards for all 12 hair styles (blue-noise roots on the scalp, per-style flow fields, gravity, head/body collision at per-layer offsets, clumping, 2-3 layers), twisted/lobed real geometry for braids, locs and cornrows, beard cards and card brows rooted on face vertices |
| `cardview.py` | round 5: offline preview of heads with cards (z-buffered head + painter-sorted cards) |
| `build.py` | runs everything, writes the `.bytes` and `THIRD_PARTY.md` (`--heads` rebuilds only the head file) |
| `ngp.py` | NGP1 writer (format documented in the file) |
| `cost.py`, `sheet.py`, `preview.py`, `render.py`, `raster.py` | reports, contact sheet, software previews |

`head.py` and `sdf.py` are the previous round's signed-distance generators, kept for reference;
they are no longer used.

## Levels of detail

`hi` (player and close-ups), `mid` (crowd within ~10 m of the camera) and `lo` (crowd further
away). `HumanView` builds `hi` for `hiDetail` views; crowd views build `mid` and swap every part
to `lo` (and back, with hysteresis) by distance to the camera - shared meshes only, no allocation.

## Runtime contract (what the C# expects)

* body files `people_b{build}_f{frame}`: `skel`, `body_{lod}` (one group per body part, see
  `body.PARTS` / `HumanView.PartNames`), `skin_shade`, `cloth_{kind}_{lod}` + `cloth_{kind}_shade`,
  `shoe_{kind}_{lod}`.
* round 5 body files also carry `cloth_{boardshorts,vest,puffer}_*`; every `cloth_*_shade` PNG
  is R occlusion, G looseness (gap to the body, for fold depth), B concavity (hollows).
  Shoe groups: 0 upper (+ tongue), 1 pump heel, 2 sole parts, 3 laces.
* round 5 head entries: `hairc_{style}_f{frame}_hi` (strand cards, u >= 16 + layer),
  `beardc_{style}_f{frame}_hi` and `brows_{0,1,2}_f{frame}_hi` (cards; `<name>_src` holds each
  card vertex's root index in `head_f{frame}_hi`, the runtime copies weights and shapes from it),
  `hat_{bucket,sunhat}_f{frame}_{lod}`. The close-up shells of braids/locs/cornrows contain the
  twisted strand geometry.
* `people_heads`: `head_f{frame}_{lod}` (expression + `id_*` shapes), `face_f{frame}_{A..D}` masks,
  `anchors_f{frame}` (eye centres, lobes, crown, eye radius, iris angle, face-texture landmarks),
  `lashes_f{frame}_hi`, `hair_{style}_f{frame}_{lod}`, `beard_{style}_f{frame}_{lod}`,
  `hat_{beanie,cap}_f{frame}_{lod}`, `glasses_{clear,sun}_f{frame}_{lod}`, `eye`.
* Identity shapes are baked per person by `HumanLibrary.Personal` (weights from
  `FaceShape.Weights(look)`); expression shapes stay blend shapes and are written in the same
  order on every level of detail.

## Round 6

* Clothes (`clothes.py`, `garments.py`): tops stand further off the body over the chest, back and belly
  (`drape()` in `specs`), long sleeves are a little looser, every turned hem is thicker (`Spec.hem_thick`, about
  7 mm by default) and its edge swells slightly (`add_hems`: a rolled edge instead of a knife edge), and tees and
  long sleeves get a knitted neck rib (`neck_band(kind="rib")`). At runtime (`HumanDetail.ClothNormal`) the elbow
  and knee creases only touch the sleeve or leg they belong to (they used to ripple the torso beside them: the ring
  artefacts across plain long sleeves and hoodies), the under-arm folds are straight diagonal drag lines instead of
  rings round the shoulder joint, plain tops get long soft drape folds, and the fold/weave relief is stronger.
* Hair (`hair.py`, `strands.py`): the crop's shell thins out at the hairline (no rim); the female crop is a pixie
  (tapered sides and nape, a soft sparse hairline, length and lift on top, a fringe swept across to one side); the
  afro's close-up cards are coils (`_coils`: helical cards rooted through the whole volume, inner layers sunk into
  it, the outer ones making the curly edge) over a slightly smaller dense core; long hair and bobs can't rise above
  the shell on top of the head (`_layer_cards(cap=...)`) and the parting gets short flat cards combed away from it.
  Card seeds use `zlib.crc32` (Python's `hash()` of a string changes per process, so heads weren't reproducible).
* Cockpit view (`HumanView.SetFirstPerson`, automatic in `Pose`): a seated close-up person whose head is within
  0.42 m of the camera has every head part (head, hair, cards, brows, lashes, beard, eyes, hat, glasses, earrings,
  chain) switched to shadows-only (or off when it casts none); the arms and hands stay. The wheel grip clamps the
  wrist twist to 40 degrees (`HumanAnimator.ClampTwist`).

## Round 7

* Wrist spikes (cockpit view, hands on the wheel): not skinning - the hidden-skin cut. Every sleeved top hides the
  forearm skin group (`HumanView.Hides`), and the forearm/hand group boundary followed the dominant bone weight, which
  on the decimated mesh zigzagged from 3.4 cm up the forearm to 4.4 cm into the hand: long slivers of hand skin with
  holes between them where the hidden forearm group was cut out, which read as spikes once the cuff rode up on the
  wheel. `build.py` now starts the skin's hand group on a straight ring `WRIST_CUT` (4.5 cm) up the forearm
  (`wrist_cut_labels`, `wrist_face_parts`: faces across the cut go by their centre, then slivers and notches along the
  edge are smoothed away), under every sleeve's cuff, and the
  close-up level keeps the source mesh's vertices in a band round that ring (`decimate(..., locked=...)`), the crowd
  level one ring of them. Boundary of the hand group along the forearm, hi level: was -3.4..+4.4 cm (male) /
  -2.8..+3.9 cm (female) from the wrist joint, now -5.5..-3.3 / -5.0..-4.3 cm. Clothes and their part labels are
  unchanged; the hand/forearm atlas island is shared, so UVs don't move.
* Long-hair crown: skinned (swinging) hair shells carry their strand directions in their tangents
  (`HumanMeshes.CrownTangents`, NGHair `_Crown.w = 2`): the shader's object-space crown is head-joint space, right for
  rigid hair but not for a skinned mesh, where the direction went degenerate on top of the head. The short parting and
  crown-whorl cards of bob/long hair use only the root part of the strand texture (`ribbons(v_end=0.3)`): with the
  full root-to-tip ramp their light tips made a pale patch among the long hair's dark roots.
* `sheet.py <shots> Tools/people/round7_sheet.png` tiles the round 7 renders (wheel hands, cockpit, hair from above,
  UI audit sheets).

## Round 8

* Passengers: `DriveInput.Passenger` (hands rest on the thighs, feet still, no mirror glances). The Gullway rider
  (`People/RiderVisuals.cs`: waits at the kerb on the phone, looks up at the car, walks to the rear kerb-side door, rides in
  the back, gets out at the drop-off and walks off; the car is held on the brake while they get in or out, at most 6 s) and
  the hangout friend in the front passenger seat (Meta/SocialFeatures.cs: walks round to the passenger door when you get in,
  turns to talk to you - mouth moving - and looks out at the road or the side window, gets out with you).
* Boats: `HumanView.SetBoat` (hands on the jet ski's bars / the speedboat's wheel).
* The beach pitch's goalkeeper is a HumanView driven by Meta/Soccer3D.cs (set on his line, a dive: lateral move, lift, a roll
  of up to ~80 degrees toward the side he guessed, the near hand reaching for the ball's line).
