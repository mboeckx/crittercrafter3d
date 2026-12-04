# Changelog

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
