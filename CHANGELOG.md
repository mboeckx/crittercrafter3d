# Changelog

## 0.1.0
First version.
- Build: 22 basic primitives and 12 spline-based advanced shapes. Each shape can smooth-blend (clay), hard-union, subtract (globally or only from chosen shapes) or intersect. Click-to-place on the body, X-symmetry, part prefabs, importing external meshes as shapes.
- Sculpt: liquify-style Grab, Inflate and Deflate brushes, stored as editable strokes.
- Eyes: 6 styles with optional eyelids, placed on the surface.
- Skeleton: bone chains, mirroring, ball or hinge joints with angle limits, rigid or smooth binding, automatic skin weights.
- Animate: keyframe timeline (set key / auto-key), smooth interpolation, squash and stretch, random eye blinking (synced or per eye).
- Paint: brush and fill, on all parts or only selected parts. Paint is stored in 3D and re-baked after edits.
- Export: prefab with skinned mesh, PNG texture, material, AnimationClips, Animator Controller and a blink component. Also OBJ, and FBX through Unity's FBX Exporter package.
