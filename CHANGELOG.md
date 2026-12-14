# Changelog

## 0.8.0
- **Android app** for phones and tablets, with an interface redesigned for touch. Tall screens get a top bar, the six steps as icons along the bottom and the step's controls in a sheet that slides up (closed, half, full); square and wide screens get the steps down the left and the controls in a side panel that hides away. Every icon shows what it does when held (and on hover on a desktop). One finger uses the tool or turns the view, two fingers move and zoom, taps select and place; the keyboard-only tools (handle modes, box select, multi-select, snap, keep placing, colour picker, paint-on-parts) are buttons over the view, with upright brush-size and strength sliders. Bigger rows, sliders that only move on a sideways slide (so the panel still scrolls under a finger), a finger-sized colour picker and file dialog, and the back button closes things one at a time. The layout stays inside the screen's safe area and follows rotation. Exports and gifs are copied to *Download/Critter Crafter*. CI builds an `.apk` next to the Windows zip (optionally signed with your own key).
- **Rename parts** from the parts list: the pencil on a row (touch) or a double click (mouse). A part with a mirrored partner can rename it at the same time: the dialog suggests the partner's name with the side swapped (.L/.R, _L/_R, left/right, or the side it had) and it can be edited. On phones, text and number boxes use the system keyboard directly.
- **Part tags glow**: in the skeleton step, the part whose tag is being picked lights up on the model (a pulsing rim, and a faint ghost where it is hidden). A tap or click on a part in the view opens its tag.
- The desktop app can show the touch interface too (`--touch-ui`, or the *Touch interface on desktop* menu item in the Unity project).
- **Models from a description or a reference picture with Claude**: a Claude Code skill (`.claude/skills/critter-model`) that writes a creature as a recipe of shapes, eyes, mouths and paint, builds it, looks at the renders, corrects it over a few rounds (comparing silhouettes and colours with a reference picture when there is one), and delivers a `.critter` file to keep editing in the app, a rigged `.glb` and OBJ + PNG.
- **Command-line builder** `Tools~/critter`: a JSON recipe or a `.critter` file in; `.critter`, `.glb`, OBJ + MTL + PNG and a six-view (or single-angle) preview out, with no Unity install. Eyes, mouths and paint dabs snap onto the surface; mirrored parts, cuts, sketches, sculpt strokes, the storybook look and the auto rig all work from the recipe. The report lists the size, parts that float free of the body, parts that don't show, and where each eye and mouth landed.
- The builder can make its preview an **animated GIF** (`--preview gif`, or `both`): a turntable, or with `--gif-clip` one pass of an animation clip, posed on the CPU with the exported skin weights.

## 0.7.0
- **New shapes take the size of the last one.** Placing a shape from a tile again gives it the size and shape settings (roundness, taper, bend, detail, a spline's points) of the last one placed from that tile, as it is now, so resizing one carries over to the next. On by default; switch it off under *add parts*.
- **Place a copy**: select a part (or several, or an eye), press *place a copy* (Ctrl+Shift+D in the app) and click the creature. The copy lands there, grows out of the surface the way the original grew out of its own, and with symmetry on it gets a mirror partner. Several selected parts keep their layout around the first one. Shift-click keeps placing.
- **Fewer triangles**: a creature-wide *fewer triangles* slider (and a *smoothness* slider) under *mesh detail*, a *detail* slider on each shape for a less detailed version of that part only, and an extra *fewer triangles* for one export. The mesh is thinned where it is flattest (edge collapses by least shape change), so it stays closed and on the surface.
- **Pyrite64 (N64) mode**, for the Pyrite64 engine: a triangle budget for the whole creature (eyes and mouth included), one bone per vertex, a small texture (32 to 256 px, 64 by default) with the paint also in the vertex colours, simple eyes and mouths, no ink outline, and the export sized in engine units so positions keep their precision as 16-bit integers. A checklist shows how the creature measures up while you build it. It can also be switched on for one export only. Pyrite64 imports glTF made in Blender with fast64 materials, so the .glb goes through Blender (give the material a fast64 setup there).
- **Crash recovery** in the app: unsaved work is written to a recovery file every few seconds, and straight away when an error is logged. After a crash or a forced close, the next start offers to restore it. The file goes when the work is saved or the app closes normally.
- The app starts on an **empty canvas** (the sample creature is a button away), and *new* starts empty too.
- Rebuilding large meshes is faster, and triangles with no area (at the poles of eyes) are no longer exported.

## 0.6.0
- **Auto updater** in the desktop app. At start (at most twice a day, can be switched off) it looks for a newer release on GitHub and shows a banner: *update now* downloads the zip for your system, the app restarts, and a small script swaps the files once it has closed, then starts the new version. *What's new* opens the release, *skip this version* stops asking about that one. The Export step shows the version and has *check now*. If the app's folder can't be written to, or the release has no download for your system, it opens the release page instead.
- The app's version now follows `package.json`.

## 0.5.0
- New shapes: a configurable **lightning bolt** (zigzag count, angle, thickness, taper), **draw in the air** (a stroke drawn in the viewport becomes a tube, thinner at the ends if you like) and **draw a shape** (draw an outline on a pad and it is pulled up into a solid of the height you choose; you can also reshape an existing sketch).
- Every shape can **bend** and **taper at the top**, separately in X and Z (a cone, a tapered capsule, a shape half as wide at the top but full width at the bottom).
- Smoother surfaces: sharp shapes such as the star no longer look pixelated when stretched, and painted edges stay crisp.
- Eyes: new **serious**, **angry**, **anime** and **anime star** styles.
- **Mouths**: smile, toothy, monster, fangs, anime, cat and beak styles, with lips, teeth, tongue and their own colours. Each mouth has four bones, so it can be posed and animated in the Animate step: open, wide, smile and round sliders, plus speech and scream presets (A, E, I, O, U, M B P, F V, L Th, smile, frown, scream, roar). The mouth exports to glTF with the rest of the rig.
- Painting: **mirror** across the middle, an **eraser** that can be limited to one colour, **gradients** (linear, radial or mirrored) with a chosen direction, brush shapes (round, square, flat, star, spray), and much smaller brush sizes.
- Skeleton: **auto rig** tags each part (body, head, neck, arm, hand, leg, foot, tail, ear, wing, mouth, eye…), guesses the tags from names and placement, and builds a skeleton from them, with hinged knees and elbows, left/right pairs and a jaw. **Draw bones** turns a stroke into a chain of as many bones as you choose. The skeleton step is reorganised around these. While you set a joint's limits, the bone swings through its allowed range on the preview (and holds on a limit while you change it). The bone dots follow it. Parts can be locked from a bone, so turning that bone (or one below it) leaves them where they are.
- Animate: **drag keyframes** along the timeline, change a key's time with a slider, and **copy and paste** keys (Ctrl+C / Ctrl+V in the app).
- Build: a combined **move, rotate and scale** handle (Y in the app). Changing a setting with several parts selected changes it on all of them. **Box select**: drag a rectangle to select every part inside it (from empty space, or anywhere with the tool on; B in the app).
- **Animated GIF** capture of a clip or a turntable, in the app (top-bar button, settings in the Export step) and in the Unity tool's Export tab.
- The app has an icon: the sample creature in the cut-paper style, generated by code when the project is set up.
- App: **dark mode** (button in the top bar, remembered between sessions); the UI-size controls stay reachable at any size (also Ctrl + / Ctrl − / Ctrl 0); the selection box lines up at every UI size.

## 0.4.0
- GitHub Actions workflow: tests on every pull request, then a Windows build of the app (macOS and Linux can be switched back on) published as a pre-release for the pull request, and as a versioned release from `main`. The app project targets Unity 6.6 (6000.6.11f1).
- Standalone desktop app (Windows, macOS, Linux) in `StandaloneApp~/`: the same six steps on the same core, with its own interface in the tool's look, an orbit camera, move/rotate/scale handles, a colour picker, undo and redo, and saved parts. Build it once with Unity from the *Critter Crafter App* menu; the result runs without Unity.
- glTF 2.0 (.glb) export, in the app and in the Unity tool: skinned mesh, texture, ink outline, every clip and a separate Blink animation.
- `.critter` files (plain JSON) to move creatures between the app and the Unity tool.
- The app imports `.obj` files as shapes.
- Editing operations, the blink timer, the build pipeline and the preview now live in the runtime assembly, shared by the editor and the app. They are covered by the headless tests.
- `Tools~/check_glb.py` checks a .glb and renders it skinned from the file's own data.

## 0.3.0
- Watercolour finish for the texture: thin washes, bleeding ragged borders, pooled edges, blotchiness, grain and paper texture, and painted shading with white highlights. Your paint is not changed, and all of it is baked into the PNG.
- Ink lines on the texture where colours meet, around eyes and hard parts, and in folds, with brush-pen line weight.
- Silhouette outline: an inverted-hull skinned mesh with a flat unlit material (Built-in, URP, HDRP), shown in the preview and included in exported prefabs.
- "Storybook" preset that turns on all of the above.
- Texture baking is now deterministic: texels on shared triangle edges no longer depend on thread timing.

## 0.2.0
- New look for the editor window: warm neutral colours with a terracotta accent, numbered workflow steps, hairline section labels, key-style buttons and quiet notes in place of help boxes. Works on both editor skins.
- The shape library is now a grid of tiles with icons generated from each shape's actual definition. Eyes get their own icons.
- The parts list shows colour swatches and blend tags; the bone list draws a tree.
- Scene handles, the timeline and keyframes use the same palette.
- Removed emoji and symbol glyphs from the UI, since they render inconsistently across platforms.

## 0.1.0
First version.
- Build: 22 basic primitives and 12 spline-based advanced shapes. Each shape can smooth-blend (clay), hard-union, subtract (globally or only from chosen shapes) or intersect. Click-to-place on the body, X-symmetry, part prefabs, importing external meshes as shapes.
- Sculpt: liquify-style Grab, Inflate and Deflate brushes, stored as editable strokes.
- Eyes: 6 styles with optional eyelids, placed on the surface.
- Skeleton: bone chains, mirroring, ball or hinge joints with angle limits, rigid or smooth binding, automatic skin weights.
- Animate: keyframe timeline (set key / auto-key), smooth interpolation, squash and stretch, random eye blinking (synced or per eye).
- Paint: brush and fill, on all parts or only selected parts. Paint is stored in 3D and re-baked after edits.
- Export: prefab with skinned mesh, PNG texture, material, AnimationClips, Animator Controller and a blink component. Also OBJ, and FBX through Unity's FBX Exporter package.
