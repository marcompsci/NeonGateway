# People pipeline (round 3)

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
| `shoes.py` | parametric lasts fitted to the measured foot (sneaker, boot, dress shoe, pump with kitten heel) |
| `hair.py` | 12 hair styles (scalp shells + curtains/braids/locs/tails/bun), 4 beards (shells over the face that carry the face's shapes), lashes, eyeball, beanie, cap, glasses |
| `build.py` | runs everything, writes the `.bytes` and `THIRD_PARTY.md` |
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
* `people_heads`: `head_f{frame}_{lod}` (expression + `id_*` shapes), `face_f{frame}_{A..D}` masks,
  `anchors_f{frame}` (eye centres, lobes, crown, eye radius, iris angle, face-texture landmarks),
  `lashes_f{frame}_hi`, `hair_{style}_f{frame}_{lod}`, `beard_{style}_f{frame}_{lod}`,
  `hat_{beanie,cap}_f{frame}_{lod}`, `glasses_{clear,sun}_f{frame}_{lod}`, `eye`.
* Identity shapes are baked per person by `HumanLibrary.Personal` (weights from
  `FaceShape.Weights(look)`); expression shapes stay blend shapes and are written in the same
  order on every level of detail.
