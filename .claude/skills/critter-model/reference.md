# Recipe reference

A recipe is one JSON object. Comments (`//`) and trailing commas are allowed; keys starting with `_` are
ignored (use `"_about"` for notes). Unknown keys are reported as warnings, so typos show up in the build output.
`Tools~/critter` also accepts a `.critter` file instead of a recipe (to render or re-export a creature made in the app).

## Coordinates

- +Y is up, the creature **faces +Z**, the ground is y = 0, the middle is x = 0. A typical creature is ~1 unit tall.
- Mirrored parts: model the **+X** side; `"mirror": true` adds the −X copy. The app calls +X parts `.L`.
- Seen from the front (yaw 0), +X is on the **screen's left**. In the TOP view the face points up the image.
- `rot` is Euler degrees, Unity order (Z, then X, then Y). Useful turns for shapes whose long axis is Y:
  `[90, 0, 0]` points local +Y forward (+Z); `[-90, 0, 0]` points it back (−Z);
  `[0, 0, -90]` points it to +X; `[0, 0, 90]` points it to −X; `[180, 0, 0]` turns it upside down.
  `[0, 30, 0]` swings a part's front (+Z) 30° towards +X.
- Colours: `"#rrggbb"`, or `[r, g, b]` with 0–1 or 0–255 values.
- Vectors: `[x, y, z]`. `scale` also takes a single number for a uniform size.

## Top level

| key | default | meaning |
|---|---|---|
| `name` | "Critter" | file names come from this |
| `parts` | — (required) | list of shapes, in order (see below) |
| `eyes`, `mouths`, `paint`, `sculpt` | [] | see below |
| `style` | off | watercolour / ink / outline look (see below) |
| `rig` | "auto" | "auto" builds a skeleton from part roles (guessed from names when missing); "none" skips it |
| `quality` | "Normal" | Draft, Normal, High, Ultra (mesh resolution of the final build) |
| `textureSize` | 1024 | texture pixels |
| `hardEdgeAngle` | 50 | edges sharper than this get split normals |
| `simplify` | 0 | 0–0.95, fewer triangles for the whole creature |
| `blink` | on | `{ "enabled", "minInterval", "maxInterval", "duration", "synchronized" }` |
| `n64` | off | Pyrite64/N64 mode: `{ "enabled": true, "triangleBudget": 1200, "textureSize": 64, "height": 100 }` |

## Parts

Each part is one of: a basic `shape`, a library `preset`, a `spline`, or a `sketch`.

| key | default | meaning |
|---|---|---|
| `name` | "Part n" | used by `cut`, `paint` and the auto rig's role guess |
| `shape` | "Sphere" | a basic shape (table below) |
| `preset` | — | a library preset instead (table below) |
| `spline` | — | `[[x, y, z, radius], …]` points relative to `pos` (≥ 2); a smooth tube through them, radius per point |
| `sketch` | — | `[[x, z], …]` closed outline inside the −0.5..0.5 square, pulled up along Y; `scale` sizes it |
| `pos` | [0,0,0] | centre (splines: the origin their points are relative to) |
| `rot` | [0,0,0] | Euler degrees |
| `scale` | 0.5 (splines 1) | full size of the shape's unit box, per axis |
| `color` | green | base colour of the part |
| `blend` | "smooth" | smooth (clay melt), hard (crisp seam), subtract (cut away), intersect (keep only the overlap) |
| `k` / `blendRadius` | smooth 0.08, subtract 0.02, hard 0 | how far the melt / cut rounding reaches, world units |
| `cut` | everything above | subtract only: name(s) of the parts to cut, e.g. `"cut": ["Head", "Snout"]`; mirrored names cut both sides |
| `mirror` | false | add a mirrored copy on −X (part must be off-centre, \|x\| > 0.02) |
| `role` | guessed | Body, Head, Neck, Arm, Hand, Leg, Foot, Tail, Ear, Wing, Fin, Tentacle, Antenna, Horn, Mouth, Jaw, Cheek, Nose, Brow, Eye, Hair, Accessory |
| `roundness` | 0.05 | edge rounding (cube, cylinder, cone, pyramid, prisms, wedge, tube, star, leaf, sketch, bolt) |
| `thickness` | 0.15 | wall / ring / tube thickness (torus, tube, arc, link, bean, crescent, leaf, bolt) |
| `taper` | 0.3 | cone top radius (0 = point), egg narrowing, teardrop tip, star sharpness, tapered capsule tip |
| `angle` | 180 | arc opening, bean bend (≤ 180), bolt lean |
| `count` | 5 | star points, bolt zigzags |
| `bend` | 0 | bends the shape along its height, degrees (90 = quarter circle) |
| `bendDirection` | 0 | which way it bends, degrees around its own Y (0 = towards its +X) |
| `topTaper` | [0,0] | narrows the top: [x, z], 0.5 = top half as wide; negative flares |
| `subdivisions` | 4 | spline smoothness per segment |
| `simplify` | 0 | fewer triangles on this part only |
| `visible` | true | |

### Basic shapes: size and orientation (unrotated)

All live in a unit box (−0.5..0.5) multiplied by `scale`. "Axis Y" means the long/symmetry axis is vertical.

| shape | what it is |
|---|---|
| `Sphere` (Ball) | ellipsoid filling the box |
| `Cube` (Box) | box; `roundness` rounds the edges (0.5 ≈ pillow) |
| `Cylinder` | axis Y; diameter = scale.x / scale.z, height = scale.y |
| `Cone` | axis Y, wide base at the bottom, point at the top (`taper` > 0 cuts the tip flat) |
| `Capsule` | axis Y, total height = scale.y, but its **diameter is only half** of scale.x / scale.z |
| `Torus` | ring lying flat in XZ (hole along Y); `thickness` = tube radius (≤ 0.25) |
| `Egg` | like a sphere, narrower towards +Y by `taper` |
| `Pyramid` | square base at the bottom, apex at the top |
| `Octahedron` (Diamond) | double pyramid, points along X, Y and Z |
| `HexPrism`, `TriPrism` | prisms, axis Y |
| `Wedge` | ramp: full height at the back (−Z), sloping down to nothing at the front (+Z) |
| `Dome` | half sphere, flat side down; it only fills the **middle half** of the box's height |
| `Tube` | hollow cylinder, axis Y, `thickness` = wall |
| `Arc` | an arch (∩) in the XY plane, open at the bottom, facing ±Z; `angle` = how much of the ring, `thickness` = tube radius. Eyebrows, handles, horns |
| `Star` | star outline in XZ pulled up along Y (a flat star needs a small scale.y; stand it up with rot [90,0,0]) |
| `Link` (Chain Link) | chain link in the XY plane, long along Y |
| `RoundCone` (Tapered Capsule) | fat round bottom, thinner round top (`taper` = top radius fraction). Limbs, fingers, snouts |
| `Bean` | a capsule bent into an arch (∩) in the XY plane, spanning X; `angle` = bend, `thickness` = radius |
| `Crescent` | a sphere with its +Z side scooped out (a bowl facing +Z) |
| `Teardrop` | round at the bottom, point at the top |
| `Leaf` (Fin) | flat leaf lying in XZ: length along **Z** = scale.z, width = **half** of scale.x, thickness = `thickness` × scale.y. Use scale.y 1 and set `thickness` (0.03–0.08). Fins, ears, feet, wings, petals |
| `Bolt` (Lightning Bolt) | zigzag band in the XY plane, flat along Z |

### Presets (library tiles; splines with sensible starting points)

`Snake Body`, `Tentacle` (hangs down, curls forward), `Claw`, `Horn` (rises then sweeps back), `Spike`
(straight up), `Leg` (hangs down from `pos`, about 0.46 long), `Arm` (reaches out to +X), `Tail` (goes back
and up from `pos`), `Ear` (stands up, flattened in Z), `Beak` (points forward), `Mouth Cutter` (a smile-shaped
subtract), `Sketch` (flower outline), plus every basic shape by its tile name (`Ball`, `Tapered Capsule`, …).
Presets keep their own scale (1) and colour unless you set them; `scale` multiplies the spline points, `rot` turns
them. For anything specific, write your own `spline` instead.

### Tips

- Pick shapes by silhouette: Egg for bodies, Sphere/Egg for heads, RoundCone or splines for limbs and snouts,
  Leaf for flat things, Cone/Horn/Spike for points, Crescent/Dome for shells and caps.
- `k` larger than the smaller of two touching parts makes it vanish into the bigger one; keep `k` under about
  half the thickness of the thinner part.
- A belly or face patch of a different colour: a flattened sphere just inside the surface with a small `k`
  (0.03–0.06), so it shows through as a colour region with a soft edge. Or use paint.
- Cuts: a `subtract` part cuts everything listed **before** it (or only its `cut` targets). Mouth holes,
  nostrils, eye sockets, hollow shells.
- Hard-blended parts (`"blend": "hard"`) don't melt in, so they must overlap the body a little to stay attached.

## Eyes

| key | default | meaning |
|---|---|---|
| `pos` | — | roughly where the eye goes; it is moved onto the surface |
| `facing` | [0,0,1] | which way the eye looks; also the direction it is snapped along |
| `snap` | true | false = use `pos` and `facing` / `rot` exactly |
| `sink` | 0.2 | how deep into the surface, as a fraction of `size` (0.5 = half buried, -0.2 = pops out) |
| `size` | 0.12 | eyeball diameter |
| `style` | Round | Round, Slit, Goat, Cartoon, Bug, Almond, Serious, Angry, Anime, AnimeStar |
| `sclera`, `iris`, `pupil` | white, green, black | colours |
| `irisSize`, `pupilSize` | 0.55, 0.45 | fractions |
| `lid` | style default | eyelid on/off; `lidColor` (defaults to the part it sits on), `lidOpen` 0–90°, `lidTilt` −45..45 (+ = angry) |
| `mirror` | false | add the −X eye |
| `name`, `rot`, `visible` | | |

## Mouths

| key | default | meaning |
|---|---|---|
| `pos`, `facing`, `snap` | | as for eyes (`facing` usually [0,0,1] or slightly down) |
| `sink` | 0 | fraction of `size` pushed into the surface (0.05–0.1 if a wide mouth's corners stand out on a round face; too much buries it) |
| `style` | Smile | Smile, Toothy, Monster, Fangs, Anime, Cat, Beak |
| `size` | 0.22 | width |
| `open` 0–1, `wide` −1..1, `smile` −1..1, `round` 0–1, `lipThickness` | style defaults | resting shape |
| `teeth`, `tongue` | style defaults | |
| `lipColor`, `insideColor`, `teethColor`, `tongueColor` | | |

A mouth gets four bones (lips and corners) so it can talk in the app's Animate step. The build prints where each
eye and mouth landed (`placed ...`), with the part it sits on and its facing: check those lines when one is missing
from the preview. A mouth under an overhang (snout, beak, brow) snaps to the underside; move `pos` or the overhang.

## Paint

Applied in order on top of the part colours.

- Fill a part: `{ "fill": "Belly", "color": "#f0e0b0" }` (a mirrored name fills both sides).
- Gradient on a part: `{ "gradient": "Body", "at": [0, 0.1, 0], "to": [0, 0.8, 0], "color": "#…", "color2": "#…", "form": "Linear" }`
  (forms: Linear, Radial, Mirrored; points in world space).
- Dab (spot, stripe piece): `{ "on": "Body", "at": [0.2, 0.5, 0], "radius": 0.06, "color": "#…" }`
  - `at` is snapped onto the surface (outwards from the part's centre, or along `facing`);
  - `only` (default true with `on`): paint only that part; `mirror`: also on −X;
  - `hardness` 0–1 (0.7), `opacity` 0–1, `brush`: Round, Square, Flat, Star, Spray (`seed` for spray).
  Rows of dabs make stripes; varied radii make natural spots.

## Sculpt

Liquify strokes applied after the shapes: `{ "mode": "Inflate", "at": [x, y, z], "radius": 0.1, "strength": 0.03 }`,
`"Deflate"` pushes in, `"Grab"` drags the surface by `"offset": [dx, dy, dz]`. `mirror` repeats it on −X. Use
sparingly for cheekbones, brow ridges, knuckles, a pulled-out lip.

## Style (the hand-made look)

`{ "preset": "storybook" }` turns on watercolour, ink lines and the outline. Fine control: `watercolor`, `wash`,
`edgeDarkening`, `bleed`, `granulation`, `unevenness`, `paintedShading`, `paperColor`, `seed`, `inkLines`,
`inkColorEdges`, `inkPartEdges`, `inkCreases`, `inkWidth`, `inkWobble`, `outline`, `outlineWidth`, `inkColor`
(all 0–1 sliders except the colours and flags). The preview shows the baked watercolour and ink; the outline
mesh is only in the .glb and the app.

## Command line

```
Tools~/critter RECIPE.json|FILE.critter [--draft] [--quality Q] [--preview-only] [--view YAW PITCH]
                                       [--size N] [--unlit] [--out DIR]
                                       [--preview png|gif|both] [--gif-clip NAME] [--gif-seconds S] [--gif-fps N]
Tools~/critter --sample [--out DIR]     the built-in sample creature (a .critter to study or start from)
```
`--preview gif` writes `<name>_preview.gif` instead of the PNG: one full turn of the creature (starting at `--view`'s
yaw, at its pitch, default 15°), or with `--gif-clip NAME` one pass of that animation clip from a fixed angle.
`--unlit` shows the paint without shading (useful to check colours against a reference palette).
