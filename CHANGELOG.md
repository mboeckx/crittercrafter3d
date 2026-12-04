# Changelog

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
