# Critter Crafter

A Spore-style creature creator that runs inside the **Unity Editor**, or on its own as a **desktop app** (see [Standalone app](#standalone-app)). You build creatures from simple and advanced shapes that you blend like clay or cut with each other, then sculpt, rig, animate and paint them. You export them as normal Unity assets that are **yours to use in commercial games**.

There's no AI-generated art and no third-party art. Every shape is generated mathematically by the tool.

![Sample critter](Documentation~/images/sample-critter.png)
*The built-in sample ("Sample" button), rendered from the exported mesh and texture: smooth clay blends, hard-edged plates and hat, a ball cut out of the hat only, a mouth cut, lidded eyes, part colours and painted spots.*

![Posed](Documentation~/images/sample-critter-posed.png)
*The same mesh skinned to its skeleton, with the head turned 40° and the tail swung 45°.*

## Install

Requires Unity **2021.3 LTS or newer**. It works with the Built-in pipeline, URP and HDRP, because the preview picks the pipeline's own lit and unlit shaders.

* **Package Manager → + → Add package from git URL…** and enter the repository URL (for example `https://github.com/mboeckx/crittercrafter3d.git`), **or**
* copy the repository into your project's `Packages/` folder.

Then open **Window → Critter Crafter** (Ctrl/Cmd+Shift+K) and click **new critter** or **open blobby**. Work in an empty scene: the creature is shown at the world origin. The preview object is never saved into your scene.

## Workflow

| Tab | What you do |
|---|---|
| **Build** | Pick a shape from the library, then click on the creature to place it. A shape's **Blend** setting decides how it meets the rest: **Smooth** melts like clay (adjustable reach), **Hard** keeps its own corners, **Subtract** cuts it out of everything above it or only out of the shapes you tick ("cut this ball out of this cube"), and **Intersect** keeps the overlap. Use the normal Move/Rotate/Scale tools (W/E/R), or the combined transform tool, on the selected part. Every shape can also **bend** and **taper at the top**, separately in X and Z. Besides the library you can **draw in the air** (the stroke becomes a tube) or **draw a shape** on a pad and pull it up into a solid. With several parts selected, a changed setting applies to all of them. Spline shapes (snake, tentacle, claw, horn, leg, arm, tail, ear, beak…) have points you can drag and make thicker or thinner one by one, and you can add or insert as many as you like for more bends. Eyes come in 10 styles (including serious, angry and anime) with optional lids. **Mouths** (smile, toothy, monster, fangs, anime, cat, beak) have lips, teeth and a tongue, and are rigged so they can talk. **Symmetry** keeps left/right copies in sync. A new shape takes the size of the last one placed from the same tile. **Place copy** puts copies of the selected parts wherever you click on the creature, turned to grow out of the surface there. Under **mesh detail**, *fewer triangles* thins the whole mesh and each shape has its own *detail* slider; **Pyrite64 (N64) mode** keeps the creature inside that engine's limits (see below). Select several parts (Ctrl/Cmd-click, or drag a box: from empty space, or anywhere with **box select**) and **Save selection as prefab** to reuse them later; they then appear under *My part prefabs*. **Import external mesh** turns any mesh in your project into a shape that blends and cuts like the built-in ones. |
| **Sculpt** | A liquify tool: **Grab** drags the surface around, **Inflate**/**Deflate** push it out or in. `[` and `]` change the brush size. Strokes are stored, so you can still move the shapes underneath afterwards. |
| **Skeleton** | **Auto rig**: tag each part as body, head, arm, leg, tail, ear, mouth and so on (or let it guess the tags), then build a whole skeleton from the tags in one click. **Draw bones** turns a stroke into a chain of as many bones as you ask for. You can also add bone chains for spines, tails and limbs, or fit a chain to a spline shape. Mirror bones to the other side. Each bone is a **Ball** joint or a **Hinge** (one axis), with min/max angles. While you set the angles, the selected bone (and its mirror) keeps swinging through everything the limits allow, and holds on a limit for a moment as you change it, so you can see the range on the creature itself. The bone dots follow the swing too. Under **parts this bone can't move** you can tick parts that stay put when that bone (or one further down its chain) turns, for example a body that should not be pulled along by the tail. Tick parts to make them follow a bone rigidly (hinged objects such as jaws, shells, claws, hats). Unticked parts bend smoothly with the nearest bones. Skin weights are computed automatically. |
| **Animate** | Choose a time on the timeline, pose the bones (rotation within the joint limits, squash and stretch, root offset), then press **Set keyframe**, or turn on **Auto-key**. Drag keys along the timeline to retime them, and copy and paste keys to repeat a pose. Mouths get their own pose panel with sliders and speech and scream presets (A, E, I, O, U, M B P, F V, scream, roar…). The motion between keys is interpolated smoothly. Clips can loop. **Eye blinking** is separate from the keyframes: blink at a random interval between a min and max number of seconds, with all eyes in sync or each eye on its own timer. |
| **Paint** | A **Brush** (size, hardness, opacity, and a round, square, flat, star or spray tip), an **Eraser** that can be limited to one colour, a **Gradient** tool (linear, radial or mirrored, in the direction you drag) and a **Fill** tool. **Mirror** paints both sides at once. They work on all surfaces, or only on the parts you tick or Ctrl-click. Fill one part, or Shift-click to fill the whole creature. Under **Look** you can give the texture a **watercolour** finish and **ink lines**, and add an **outline** around the silhouette (see below). |
| **Export** | Creates a prefab with a SkinnedMeshRenderer, a PNG texture, a material, one AnimationClip per clip, an Animator Controller and a `CritterEyeBlink` component. It can also export a rigged, animated **glTF (.glb)**, a static OBJ+PNG and, if Unity's *FBX Exporter* package is installed, a rigged, animated FBX. **.critter** files move creatures between the Unity tool and the standalone app. **Animated GIF** records one pass of a clip, or a turntable, from the Scene view's angle. |

Every change supports Undo.

## Watercolour and ink

The **Look** section of the Paint step adds a hand-made finish on top of your paint. Your paint stays as it is, so you can switch the finish off at any time.

* **Watercolour** gives you thin washes with the paper showing through, ragged borders where colours run into each other, and darker rims where pigment pools at colour edges. It also adds blotchy washes, pigment grain and paper texture, plus painted shading: a second, darker wash on the side away from the light and in folds, with the paper left white on top. Each effect has its own slider, and **reshuffle** gives the same settings with different brush marks.
* **Ink lines** are drawn into the texture where colours meet, around eyes and hard-joined parts, and along folds. Lines swell and thin like a brush pen.
* **Outline** adds a second skinned mesh, an inverted hull, that draws the outer contour from every angle with a flat unlit material. It uses Unity's own unlit shader for Built-in, URP or HDRP, so no custom shader is needed.
* **Storybook preset** turns all three on at once: the look of old hand-painted monster-guide illustrations.

The watercolour and ink lines are baked into the PNG, so they work with any shader, in any engine and in the OBJ export. The outline is part of the exported prefab, but not of the OBJ.

![Plain paint (left) and the storybook preset (right)](Documentation~/images/style-watercolour-ink.png)

*Left: plain paint. Right: the storybook preset, with one extra hard-edged patch painted on the back to show an ink line where colours meet. Both are rendered unlit from the test suite's output.*

## The look

The window doesn't use Unity's stock toolbars and help boxes. It has warm neutral colours with one terracotta accent, the six steps as numbered lowercase tabs on a hairline, section labels followed by a thin rule, and flat buttons with a darker bottom edge, like keys. Library tiles show icons drawn from the shapes' real definitions in a flat, three-tone cut-paper style. Parts are listed with their colour swatch and a short tag (*clay*, *hard*, *cut*, *keep*). No emoji or stock icons are used. Both the light and dark editor skins are supported.

![Build tab (mockup)](Documentation~/images/ui-build-tab-mockup.png)

*A mockup drawn with the same colours and the real generated icons, not a screenshot from Unity.*

## Standalone app

<img src="Documentation~/images/app-icon.png" width="96" align="right" alt="App icon">

The same tool also runs as its own program on Windows, macOS, Linux and Android phones and tablets, for people who don't use Unity. It has the same six steps on the same core, so creatures look and behave the same. Its icon is the sample creature, drawn by the same code as the library icons.

It is a small Unity project in `StandaloneApp~/` that uses this package. You build it once with Unity, and the result runs without Unity installed:

1. In Unity Hub, **Add project from disk** and choose the `StandaloneApp~` folder (it is set up for Unity 6.6, 6000.6.11f1; older versions from 2021.3 should also work, with the Build Support module for each platform you want).
2. When it opens, it sets itself up: an empty scene, two materials and the player settings.
3. Use the **Critter Crafter App** menu: *Build for Windows*, *Build for macOS*, *Build for Linux* or *Build for Android (.apk)*. The app lands in `StandaloneApp~/Builds/<platform>/`. You can also press Play to try it inside Unity (*Touch interface on desktop* in the same menu shows the phone interface there).

From a terminal:

```
Unity -batchmode -quit -projectPath StandaloneApp~ -executeMethod CritterCrafter.App.EditorTools.CritterAppBuild.BuildFromCommandLine -target win
```

What is different from the Unity tool:

* **Files.** Creatures are saved as `.critter` files in `Documents/Critter Crafter/Creatures`. Saved parts (the app's part prefabs) go to `Parts`, and exports to `Exports`. Put `.obj` files in `Import` to turn them into shapes. The Unity tool's Export tab can save and open `.critter` files too.
* **Export.** **glTF (.glb)** carries the skinned mesh, the texture, the ink outline, every clip and a separate *Blink* animation. It opens in Blender, Godot, Unreal, three.js and most 3D tools, and Unity can import it with a glTF package. Static OBJ + PNG and the texture alone are also available.
* **Controls.** Right-drag (or Alt+left-drag) turns the view, middle-drag (or Shift+right-drag) pans, the wheel zooms and F frames the creature. W/E/R/Y switch the handles between move, rotate, scale and all three at once. Ctrl+Z / Ctrl+Shift+Z undo and redo, Ctrl+S saves, and keys 1-6 jump between the steps. The **ui** button in the top bar (or Ctrl + / Ctrl − / Ctrl 0) makes everything bigger for high-DPI screens, and **dark** switches to dark mode. The **gif** button records an animated GIF of the view: one pass of the current clip in the Animate step, a turntable everywhere else (size, speed and turn time are in the Export step; files go to `Exports`). In the Animate step Ctrl+C / Ctrl+V copy and paste keys. In the Build step Ctrl+D duplicates and Ctrl+Shift+D places a copy where you click.
* Undo keeps the last 120 steps while the app is open.
* **Phones and tablets (Android).** A touch interface made for fingers: a top bar (menu, undo, redo), the six steps as icons along the bottom on a tall screen or down the left on a square or wide one, and each step's controls in a sheet that slides up from the bottom (drag its edge or tap the arrow: closed, half or full) or sits on the right (it hides to give the view the room). Hold any icon to see what it does. In the view, one finger uses the tool when it starts on the creature and turns the view when it starts beside it, two fingers move and pinch-zoom, and a tap selects or places. The tools that need a key on a desktop are buttons over the view: move/turn/size handles, box select, select several, snap, symmetry, keep placing, the colour picker and *paint only on these parts*, with upright sliders for the brush size and strength. Android's back button closes what is open, one thing at a time. The interface keeps out of notches and rounded corners, follows the phone's rotation and has its own size setting in the menu. Files stay in the app's own storage (`Android/data/com.crittercrafter.app/files` on a computer over USB); exports and gifs are also copied to `Download/Critter Crafter`, where the files app and gallery see them. The updater opens the release page for the new `.apk`. To install, open the `.apk` on the phone and allow installs from the browser or files app when asked (Android 8 or later, 64-bit).
* **Crash recovery.** While a creature has unsaved changes, the app writes it to a recovery file every few seconds (in the app's data folder, under `recovery`). After a crash the next start offers to restore it. The file is deleted when you save or close normally.
* **Empty start.** The app opens on an empty canvas; *open the sample creature* is under *add parts*.
* **Updates.** The app checks GitHub for a newer release when it starts (at most twice a day; switch it off in the Export step, which also shows the version and has *check now*). *Update now* downloads the build for your system and restarts into it. The repository's releases must be public for the app to see them; with a private repository the check finds nothing and says so. A fork can point the updater at its own releases by changing `Updater.Repository` in `StandaloneApp~/Assets/CritterApp/Updater.cs`.

![glTF export](Documentation~/images/gltf-export.png)
*A `.glb` written by the exporter, read back and skinned on the CPU straight from the file's own data (`Tools~/check_glb.py`): rest pose, halfway through the Idle clip (the tail swings), and halfway through the Blink animation (the lids close).*

## How it works (for the curious)

* Every shape is a **signed distance field** (SDF), so smooth blends, hard unions, cuts and intersections are cheap, exact operations. Sculpt strokes are extra entries: Grab warps the space around the brush (like liquify), and Inflate/Deflate add a bump to the field.
* The field is turned into a mesh with **dual contouring**, which keeps hard corners crisp, unlike marching cubes. It only samples a narrow band around the surface and runs multi-threaded. While you drag, a low-resolution draft is shown, and the full-quality mesh is rebuilt when you let go.
* Textures use an automatic UV layout. **Paint is stored in 3D**, anchored to the part it was painted on, so the texture can be re-baked after any shape edit without losing paint.
* Skin weights blend between parts in the clay-blend zones, are smoothed over the surface, and are combined with distance-to-bone weights.
* Animation keys are written to `AnimationClip`s with the same curve tangents the preview uses, so the clip plays in your game exactly as it did in the editor.

The core (everything in `Runtime/Core`) doesn't depend on the Unity Editor, so it can also generate creatures at runtime.

## Licence

The tool is MIT licensed (see `LICENSE`). **Creatures you make with it are entirely yours** and can be used in commercial games without attribution. Meshes you import yourself keep their own licence.

## Pyrite64 (N64)

[Pyrite64](https://github.com/HailToDodongo/pyrite64) is an N64 engine built on [tiny3d](https://github.com/HailToDodongo/tiny3d). With **Pyrite64 (N64) mode** on (build step, *mesh detail*), the creature you see is the creature you export:

* a **triangle budget** for the whole creature, eyes and mouth included (1200 by default), met by thinning the mesh where it is flattest, so parts set to less detail give up their triangles first;
* **one bone per vertex**, as tiny3d skins (each vertex follows its strongest bone);
* a **small texture**, 64 x 64 by default (it fits the N64's 4 KB texture memory at 4 or 8 bits a pixel), with the paint also stored as **vertex colours**;
* simple eyes and mouths, and **no ink outline** (it would be a second mesh and material);
* the export scaled to a **height in engine units** (100 by default), so positions keep their precision as 16-bit integers after Pyrite64's x16 import scale.

A checklist under the settings shows triangles, vertices, bones, texture and position range against the limits. In the app the export step can also switch the mode on for one export only. Pyrite64 imports glTF from Blender with **fast64** materials, so open the exported `.glb` in Blender, give its material a fast64 setup (the texture and vertex colours are already in the file) and export it for Pyrite64. The limits come from the tiny3d documentation. Pyrite64's own model page could not be read when this was written, so treat the texture size and the x16 import scale as defaults to check.

## Models from a description or a picture (with Claude)

The repository includes a [Claude Code](https://claude.com/claude-code) skill, `critter-model` (in `.claude/skills/`).
Ask Claude, working in this repository, for a creature ("a grumpy owl with a top hat", or a reference picture of
your mascot) and it writes a **recipe**: a short JSON list of the same shapes, eyes, mouths and paint you'd place
by hand. It builds the recipe with the command-line builder, looks at the rendered views, corrects proportions and
placement over a few rounds (with a picture, also by overlaying the silhouettes), and hands you a `.critter` file
to open and keep editing in the app or the Unity tool, plus a rigged `.glb` and OBJ + PNG. The shapes are still
generated by the tool's own maths: no AI-generated meshes or textures.

The builder works on its own too:

```
Tools~/critter my-creature.json --draft        # quick build + six-view preview (a second or two)
Tools~/critter my-creature.json                # full quality: .critter, .glb, .obj + .png, preview
Tools~/critter some.critter --view 30 15       # render a saved creature from one angle
Tools~/critter my-creature.json --preview gif  # an animated turntable GIF instead of the still preview
Tools~/critter some.critter --gif-clip Idle    # a GIF of one of its animation clips
```

It needs the .NET 8 SDK and fetches Unity's reference assemblies from NuGet on first use. The recipe format is
described in `.claude/skills/critter-model/reference.md`, with examples next to it.

## Status and limitations

* **The standalone app hasn't been built or run yet.** It compiles against Unity's reference assemblies and uses the same tested core, but its interface, camera and handles have only been checked by reading the code. The glTF files it writes have been checked by `Tools~/check_glb.py` (structure, accessor bounds, skin matrices, winding, animation data, and a skinned render), but not yet by the official Khronos validator.
* **It hasn't been run inside the Unity Editor yet.** The whole package compiles against Unity's 2021 reference assemblies, and the core pipeline (shapes → mesh → UVs → paint → rig → skinning → posing) is covered by a headless test suite, but the editor UI itself still needs a first real session in Unity. Please report anything odd.
* **Liquify inside the animation timeline isn't there yet.** Planned as per-keyframe blend shapes. Squash and stretch works today through bone scale.
* At *Normal* quality a rebuild takes about 1 s on a 4-core machine. *Draft* is used while dragging, and *High*/*Ultra* are meant for export.
* Shapes with very non-uniform scale blend a little less accurately.
* The automatic UV layout is simple (cube projection plus packing), so texture space is not used very efficiently. Raise the texture size if paint looks blurry.
* Hinge axes are in creature space, because bones have no rest rotation.
* The watercolour shading is baked, so the light direction is fixed (upper left, in front). It's meant for unlit or softly lit games. With strong real-time lighting you'll want *Painted shading* low.
* With watercolour or ink switched on, each texture bake takes longer: about 0.5 s at 1024, plus a few seconds the first time after a mesh rebuild, while fold depths are measured. On a 4-core machine a brush dab takes about 50 ms.
* The outline is a constant thickness in world units, so it gets thinner on screen when the creature is far away.

## Development

```
# compile the whole package against Unity's reference assemblies
dotnet build "Tools~/CompileCheck" -p:UnityLib=<folder containing UnityEngine.dll and UnityEditor.dll>

# run the headless core tests (writes critter.obj / .ppm / critter_posed.obj to the output folder)
dotnet run -c Release --project "Tools~/CoreTests" -p:UnityLib=<folder> -- <output folder>

# write a contact sheet of all library icons (icons.ppm), dark and light skin
dotnet run -c Release --project "Tools~/CoreTests" -p:UnityLib=<folder> -- <output folder> icons

# build a recipe (or a .critter) into .critter, .glb, OBJ + PNG and a preview (see "Models from a description")
Tools~/critter .claude/skills/critter-model/examples/frog.json --draft

# render an OBJ + texture to a PNG contact sheet (numpy + Pillow)
python3 "Tools~/render_obj.py" critter.obj critter.ppm render.png

# check a .glb (the tests write critter.glb) and render it skinned: rest pose and one frame per animation
python3 "Tools~/check_glb.py" critter.glb glb.png
```

The compile check includes the standalone app's code in `StandaloneApp~/Assets/CritterApp`.

Reference assemblies are available on NuGet, for example the `Unity3D.SDK` package (it contains `UnityEngine.dll` and `UnityEditor.dll`). Folders ending in `~` are ignored by Unity.

### Continuous builds

`.github/workflows/build.yml` runs on every pull request and every push to `main`:

1. the compile check, the headless tests and the glTF check (no Unity needed);
2. a Windows build of the desktop app and an Android `.apk` (macOS and Linux are switched off in the workflow for now) with [GameCI](https://game-ci.com) and Unity 6.6 (the version in `StandaloneApp~/ProjectSettings/ProjectVersion.txt`);
3. a GitHub release with the zip and the `.apk`: a pre-release `pr-<number>` for a pull request (replaced on each push), and `v<version>` from `package.json` for `main`.

Steps 2 and 3 need the repository secrets `UNITY_EMAIL` and `UNITY_PASSWORD` (a Personal licence needs nothing else; add `UNITY_SERIAL` for a Plus/Pro seat). Use a separate Unity account just for CI, without two-factor sign-in: a headless build can't answer a verification prompt. Without the secrets only step 1 runs. The `.apk` is debug-signed unless `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASS`, `ANDROID_KEYALIAS_NAME` and `ANDROID_KEYALIAS_PASS` are set; a debug-signed copy installs, but a phone only updates an app signed with the same key, so set them before handing builds out. If you switch macOS and Linux back on, the builds run one after another so they never need more than one seat.
