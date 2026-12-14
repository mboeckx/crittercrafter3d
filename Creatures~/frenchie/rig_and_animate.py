#!/usr/bin/env python3
"""Hand-built quadruped skeleton and a sit -> stand -> sit clip for Frenchie.

Reads Frenchie.critter (built from frenchie.json), replaces the auto rig with a dog skeleton
(separate front and hind legs, chest-pivoted body), and adds the clip "StandUp". Leg angles for the
standing pose are solved with planar (Y/Z) forward kinematics so the paws stay on the ground.

usage: python3 rig_and_animate.py Frenchie.critter
"""
import json
import math
import sys

import numpy as np

path = sys.argv[1]
doc = json.load(open(path))
m = doc["model"]


def v(x, y, z):
    return {"x": x, "y": y, "z": z}


# ---------------------------------------------------------------- skeleton (sitting rest pose)
# id, name, parent, position, mirror partner
B = []
def bone(i, name, parent, pos, partner=-1, hinge=False):
    B.append({"id": i, "name": name, "parentId": parent, "position": v(*pos),
              "joint": 1 if hinge else 0, "hingeAxis": 0,
              "minAngles": v(-150, 0, 0) if hinge else v(-120, -60, -60),
              "maxAngles": v(150, 0, 0) if hinge else v(120, 60, 60),
              "mirrorPartnerId": partner})

bone(1, "Root", -1, (0, 0.0, 0.12))
bone(2, "Chest", 1, (0, 0.42, 0.04))
bone(3, "Pelvis", 2, (0, 0.2, -0.14))
bone(4, "Tail1", 3, (0, 0.12, -0.27))
bone(5, "Tail2", 4, (0, 0.1, -0.34))
bone(6, "Neck", 2, (0, 0.53, 0.06))
bone(7, "Head", 6, (0, 0.66, 0.1))
bone(8, "Snout", 7, (0, 0.62, 0.3))
LEGS = {}
for side, sx, off in ((".L", 1, 0), (".R", -1, 1)):
    o = 10 + off * 20
    p = 10 + (1 - off) * 20
    bone(o + 0, "Shoulder" + side, 2, (0.09 * sx, 0.36, 0.12), p + 0)
    bone(o + 1, "Elbow" + side, o + 0, (0.09 * sx, 0.20, 0.135), p + 1, hinge=True)
    bone(o + 2, "Wrist" + side, o + 1, (0.085 * sx, 0.05, 0.15), p + 2)
    bone(o + 3, "FrontToe" + side, o + 2, (0.085 * sx, 0.03, 0.23), p + 3)
    bone(o + 4, "Hip" + side, 3, (0.18 * sx, 0.2, -0.12), p + 4)
    bone(o + 5, "Stifle" + side, o + 4, (0.2 * sx, 0.12, 0.0), p + 5, hinge=True)
    bone(o + 6, "Hock" + side, o + 5, (0.2 * sx, 0.06, -0.11), p + 6, hinge=True)
    bone(o + 7, "HindPaw" + side, o + 6, (0.21 * sx, 0.03, 0.03), p + 7)
    bone(o + 8, "HindToe" + side, o + 7, (0.21 * sx, 0.03, 0.1), p + 8)
m["bones"] = B
m["nextId"] = max(m["nextId"], 100)

pos = {b["id"]: np.array([b["position"]["y"], b["position"]["z"]]) for b in B}  # (y, z) plane
parent = {b["id"]: b["parentId"] for b in B}

# rigid binding for the face and ears; the rest gets smooth automatic skin weights
HEAD_PARTS = ("Head", "Cheek", "Muzzle", "Flew", "Nose", "Nostril", "Brow", "Ear", "Inner Ear")
# body and hind-leg parts follow one bone each, so the haunch lifts off the floor and the legs unfold
RIGID = {"Chest": 2, "Front Leg": 10, "Haunch": 3, "Tail": 4, "Thigh": 14, "Shin": 15, "Hock": 16, "Hind Paw": 17, "Front Paw": 12}
for s in m["shapes"]:
    side = s["name"][-2:] if s["name"].endswith((".L", ".R")) else ""
    base = s["name"][:-2] if side else s["name"]
    b = 7 if base in HEAD_PARTS else RIGID.get(base, -1)
    if b >= 10 and side == ".R":
        b += 20
    s["boneId"] = b
    s["lockedBones"] = []
for e in m["eyes"]:
    e["boneId"] = 7
for mo in m.get("mouths", []):
    mo["boneId"] = 7


# ---------------------------------------------------------------- planar forward kinematics
def rot(a):
    """Rotation about +X by a degrees in the (y, z) plane: +Y turns towards +Z."""
    r = math.radians(a)
    return np.array([[math.cos(r), -math.sin(r)], [math.sin(r), math.cos(r)]])


def fk(angles, root_off=(0.0, 0.0), scales=None):
    """angles: bone id -> X rotation, scales: bone id -> uniform scale. Returns world (y, z) of every bone head."""
    scales = scales or {}
    world_pos, world_rot = {}, {}
    order = [b["id"] for b in B]
    for i in order:
        p = parent[i]
        R = rot(angles.get(i, 0.0)) * scales.get(i, 1.0)
        if p < 0:
            world_pos[i] = pos[i] + np.array(root_off)
            world_rot[i] = R
        else:
            world_pos[i] = world_pos[p] + world_rot[p] @ (pos[i] - pos[p])
            world_rot[i] = world_rot[p] @ R
    return world_pos


def solve(chest, neck, root_off, front_target, hind_target, leg_scale=1.0):
    """Find front and hind leg angles that put the paws on the targets (y, z) and keep the feet flat."""
    best = None
    rng = np.random.default_rng(1)

    def cost(x):
        a = {2: chest, 6: neck, 10: x[0], 11: x[1], 12: x[2], 14: x[3], 15: x[4], 16: x[5], 17: x[6]}
        w = fk(a, root_off, {10: leg_scale, 14: leg_scale})
        c = np.sum((w[12] - front_target) ** 2) * 50 + np.sum((w[17] - hind_target) ** 2) * 50
        # feet flat: toe at the same height as the wrist / paw
        c += (w[13][0] - w[12][0] - (pos[13][0] - pos[12][0])) ** 2 * 20
        c += (w[18][0] - w[17][0]) ** 2 * 20
        # knees bend the natural way: hock behind the stifle line, elbow roughly straight
        c += 1e-5 * np.sum(np.array(x) ** 2)
        # dog-like hind leg: stifle forward of the hip, hock behind the stifle and the paw
        c += max(0.0, w[14][1] - w[15][1] + 0.02) ** 2 * 20
        c += max(0.0, w[16][1] - w[15][1] + 0.04) ** 2 * 20
        c += max(0.0, w[16][1] - w[17][1] + 0.02) ** 2 * 20
        return c

    x = np.zeros(7)
    # simple coordinate-descent search with shrinking steps
    for start in range(6):
        y = rng.uniform(-60, 60, 7) if start else np.zeros(7)
        step = 30.0
        cy = cost(y)
        while step > 0.05:
            improved = False
            for k in range(7):
                for d in (step, -step):
                    t = y.copy(); t[k] += d
                    ct = cost(t)
                    if ct < cy:
                        y, cy, improved = t, ct, True
            if not improved:
                step *= 0.5
        if best is None or cy < best[1]:
            best = (y, cy)
    x = best[0]
    a = {2: chest, 6: neck, 10: x[0], 11: x[1], 12: x[2], 14: x[3], 15: x[4], 16: x[5], 17: x[6]}
    return a, best[1]


LEG = {"sit": 1.0, "mid": 1.1, "stand": 1.2}   # legs stretch a little as it rises (toy squash & stretch)
ROOT_OFF = {"sit": (0, 0), "mid": (0.05, 0), "stand": (0.1, 0)}
front_paw_rest = pos[12].copy()          # wrist stays where it is
hind_paw_rest = pos[17].copy()

poses = {}
poses["sit"] = {}
# half way: body tipping forward, hips lifting, hind paws start to come back under the body
poses["mid"], c1 = solve(chest=26, neck=-20, root_off=(0.05, 0.0),
                         front_target=front_paw_rest, hind_target=np.array([0.03, -0.14]), leg_scale=LEG["mid"])
# standing: back level, head a little lower and forward (sniffing, like the reference photo)
poses["stand"], c2 = solve(chest=52, neck=-36, root_off=(0.1, 0.0),
                           front_target=front_paw_rest, hind_target=np.array([0.03, -0.27]), leg_scale=LEG["stand"])
print(f"IK residuals: mid {c1:.2e}, stand {c2:.2e}")
for k in ("mid", "stand"):
    w = fk(poses[k], ROOT_OFF[k], {10: LEG[k], 14: LEG[k]})
    print(k, "pelvis y,z", np.round(w[3], 3), "hind paw", np.round(w[17], 3), "front wrist", np.round(w[12], 3),
          "angles", {i: round(a, 1) for i, a in poses[k].items()})

ROOT_OFF = {"sit": (0, 0), "mid": (0.05, 0), "stand": (0.1, 0)}


def key(t, name, extra=None):
    ps = []
    for b in B:
        i = b["id"]
        rx = poses[name].get(i, 0.0)
        # mirror the solved left leg onto the right leg
        src = {30: 10, 31: 11, 32: 12, 33: 13, 34: 14, 35: 15, 36: 16, 37: 17, 38: 18}.get(i)
        if src is not None:
            rx = poses[name].get(src, 0.0)
        off = v(0, 0, 0)
        if i == 1:
            dy, dz = ROOT_OFF[name]
            off = v(0, dy, dz)
        r = v(rx, 0, 0)
        if extra and i in extra:
            e = extra[i]
            r = v(rx + e.get("x", 0), e.get("y", 0), e.get("z", 0))
        sc = LEG[name] if i in (10, 14, 30, 34) else 1.0
        ps.append({"boneId": i, "rotation": r, "scale": v(sc, sc, sc), "offset": off})
    return {"time": t, "poses": ps}


wag = lambda y: {4: {"y": y}, 5: {"y": y * 1.4}}
clip = {
    "name": "StandUp", "length": 4.0, "loop": True,
    "keys": [
        key(0.0, "sit"),
        key(0.4, "sit"),
        key(0.9, "mid"),
        key(1.4, "stand", {**wag(0), 7: {"y": 0}}),
        key(1.75, "stand", {**wag(25), 7: {"y": 8}}),
        key(2.1, "stand", {**wag(-25), 7: {"y": -8}}),
        key(2.45, "stand", {**wag(0), 7: {"y": 0}}),
        key(3.0, "mid"),
        key(3.5, "sit"),
    ],
}
m["clips"] = [clip]
json.dump(doc, open(path, "w"), indent=2)
print("wrote", path, "with", len(B), "bones and clip", clip["name"])
