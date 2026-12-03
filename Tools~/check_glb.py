# Checks a .glb against the parts of the glTF 2.0 spec Critter Crafter uses, then renders it:
# rest pose, and one frame of each animation, skinned on the CPU straight from the file's data.
# usage: python3 check_glb.py file.glb out.png      (numpy + Pillow)
import sys, json, struct, io
import numpy as np
from PIL import Image

path, out = sys.argv[1], sys.argv[2]
data = open(path, 'rb').read()
problems = []
def fail(msg): problems.append(msg)

magic, version, length = struct.unpack_from('<III', data, 0)
if magic != 0x46546C67 or version != 2 or length != len(data): fail('bad GLB header')
jlen, jtype = struct.unpack_from('<II', data, 12)
if jtype != 0x4E4F534A or jlen % 4: fail('bad JSON chunk')
gl = json.loads(data[20:20 + jlen])
blen, btype = struct.unpack_from('<II', data, 20 + jlen)
if btype != 0x004E4942 or blen % 4: fail('bad BIN chunk')
bin_ = data[28 + jlen:28 + jlen + blen]
if gl['asset']['version'] != '2.0': fail('asset.version')
if gl['buffers'][0]['byteLength'] > len(bin_): fail('buffer longer than BIN chunk')

COMP = {5120: ('b', 1), 5121: ('B', 1), 5122: ('h', 2), 5123: ('H', 2), 5125: ('I', 4), 5126: ('f', 4)}
NCOMP = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}
for i, v in enumerate(gl['bufferViews']):
    if v['byteOffset'] % 4: fail(f'bufferView {i} not 4-byte aligned')
    if v['byteOffset'] + v['byteLength'] > gl['buffers'][0]['byteLength']: fail(f'bufferView {i} out of range')

def acc(i):
    a = gl['accessors'][i]
    v = gl['bufferViews'][a['bufferView']]
    fmt, size = COMP[a['componentType']]
    n = NCOMP[a['type']]
    need = a['count'] * n * size
    if a.get('byteOffset', 0) + need > v['byteLength']: fail(f'accessor {i} overruns its view')
    arr = np.frombuffer(bin_, dtype='<' + fmt, count=a['count'] * n, offset=v['byteOffset'] + a.get('byteOffset', 0))
    arr = arr.reshape(a['count'], n) if n > 1 else arr
    if 'min' in a and not np.allclose(np.atleast_2d(arr).min(0) if n > 1 else arr.min(), a['min'], atol=0): fail(f'accessor {i} min wrong')
    if 'max' in a and not np.allclose(np.atleast_2d(arr).max(0) if n > 1 else arr.max(), a['max'], atol=0): fail(f'accessor {i} max wrong')
    if fmt == 'f' and not np.isfinite(arr).all(): fail(f'accessor {i} has NaN/inf')
    return arr

nodes = gl['nodes']
parent = {}
for i, n in enumerate(nodes):
    for c in n.get('children', []):
        if c in parent: fail(f'node {c} has two parents')
        parent[c] = i
    if 'rotation' in n and abs(np.linalg.norm(n['rotation']) - 1) > 1e-4: fail(f'node {i} rotation not unit')

def qmat(q):
    x, y, z, w = q
    return np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
                     [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
                     [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])
def local(i, over=None):
    n = nodes[i]; o = (over or {}).get(i, {})
    m = np.eye(4)
    s = np.array(o.get('scale', n.get('scale', [1, 1, 1])))
    m[:3, :3] = qmat(o.get('rotation', n.get('rotation', [0, 0, 0, 1]))) * s
    m[:3, 3] = o.get('translation', n.get('translation', [0, 0, 0]))
    return m
def world(i, over=None):
    m = local(i, over)
    while i in parent:
        i = parent[i]; m = local(i, over) @ m
    return m

# meshes and skins
skin = gl['skins'][0]
joints = skin['joints']
ibm = acc(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1)  # column-major -> row-major
for k, j in enumerate(joints):
    if not np.allclose(world(j) @ ibm[k], np.eye(4), atol=1e-4): fail(f'joint {k}: inverse bind matrix is not the inverse of its rest pose')
meshes = []
for mi, mesh in enumerate(gl['meshes']):
    for p in mesh['primitives']:
        at = p['attributes']
        pos = acc(at['POSITION']).astype(float)
        nrm = acc(at['NORMAL']).astype(float)
        if np.abs(np.linalg.norm(nrm, axis=1) - 1).max() > 1e-3: fail(f'mesh {mi}: normals not unit length')
        jn = acc(at['JOINTS_0']).astype(int); wt = acc(at['WEIGHTS_0']).astype(float)
        if jn.max() >= len(joints): fail(f'mesh {mi}: joint index out of range')
        if np.abs(wt.sum(1) - 1).max() > 2e-3: fail(f'mesh {mi}: weights do not sum to 1')
        if ((wt == 0) & (jn != 0)).any(): fail(f'mesh {mi}: unused joint slots are not 0')
        idx = acc(p['indices']).astype(int).reshape(-1, 3)
        if idx.max() >= len(pos): fail(f'mesh {mi}: index out of range')
        uv = acc(at['TEXCOORD_0']).astype(float) if 'TEXCOORD_0' in at else None
        mat = gl['materials'][p['material']]
        meshes.append(dict(pos=pos, nrm=nrm, jn=jn, wt=wt, idx=idx, uv=uv, mat=mat))
# winding: front faces must agree with the stored normals
m0 = meshes[0]
tri = m0['pos'][m0['idx']]
fn = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
agree = (np.einsum('ij,ij->i', fn, m0['nrm'][m0['idx']].mean(1)) > 0).mean()
if agree < 0.97: fail(f'winding disagrees with normals on {100*(1-agree):.1f}% of triangles')

tex = None
if 'images' in gl:
    v = gl['bufferViews'][gl['images'][0]['bufferView']]
    tex = np.array(Image.open(io.BytesIO(bin_[v['byteOffset']:v['byteOffset'] + v['byteLength']])).convert('RGB')).astype(float)

anims = gl.get('animations', [])
for a in anims:
    for s in a['samplers']:
        t = acc(s['input'])
        if (np.diff(t) <= 0).any(): fail(f'animation {a["name"]}: times not strictly increasing')
    for c in a['channels']:
        o = acc(a['samplers'][c['sampler']]['output'])
        if c['target']['path'] == 'rotation' and np.abs(np.linalg.norm(o, axis=1) - 1).max() > 1e-3: fail(f'animation {a["name"]}: rotation not unit')

def pose_at(a, frac):
    over = {}
    for c in a['channels']:
        s = a['samplers'][c['sampler']]
        t = acc(s['input']); o = acc(s['output'])
        tt = t[0] + (t[-1] - t[0]) * frac
        k = min(np.searchsorted(t, tt), len(t) - 1)
        val = list(o[k] if o.ndim > 1 else [o[k]])
        if c['target']['path'] == 'rotation': val = list(np.array(val) / np.linalg.norm(val))
        over.setdefault(c['target']['node'], {})[c['target']['path']] = val
    return over

def skinned(m, over):
    J = np.stack([world(j, over) @ ibm[k] for k, j in enumerate(joints)])
    M = np.einsum('vk,vkij->vij', m['wt'], J[m['jn']])
    p = np.einsum('vij,vj->vi', M[:, :3, :3], m['pos']) + M[:, :3, 3]
    return p

def render(over, W=420, yaw=35, pitch=15):
    img = np.full((W, W, 3), 40.0); zb = np.full((W, W), -1e9)
    cy, sy = np.cos(np.radians(yaw)), np.sin(np.radians(yaw)); cp, sp = np.cos(np.radians(pitch)), np.sin(np.radians(pitch))
    R = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]); P = np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]])
    body = skinned(meshes[0], over)
    c = body.mean(0); X0 = (body - c) @ R.T @ P.T; s = W * 0.4 / np.abs(X0[:, :2]).max()
    for m in meshes:
        X = (skinned(m, over) - c) @ R.T @ P.T
        sx = X[:, 0] * s + W / 2; syy = W / 2 - X[:, 1] * s; z = X[:, 2]
        flat = m['mat'].get('extensions', {}).get('KHR_materials_unlit') is not None
        base = np.array(m['mat']['pbrMetallicRoughness'].get('baseColorFactor', [1, 1, 1, 1])[:3]) * 255
        for f in m['idx']:
            xs, ys = sx[f], syy[f]
            area = (xs[1] - xs[0]) * (ys[2] - ys[0]) - (xs[2] - xs[0]) * (ys[1] - ys[0])
            if area >= 0: continue  # glTF front faces are counter-clockwise (screen y points down here)
            x0, x1 = int(max(0, xs.min())), int(min(W - 1, xs.max() + 1)); y0, y1 = int(max(0, ys.min())), int(min(W - 1, ys.max() + 1))
            if x1 < x0 or y1 < y0: continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
            d = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
            if abs(d) < 1e-12: continue
            a = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / d
            b = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / d
            cc = 1 - a - b; msk = (a >= 0) & (b >= 0) & (cc >= 0)
            if not msk.any(): continue
            zz = a * z[f[0]] + b * z[f[1]] + cc * z[f[2]]
            iy, ix = np.nonzero(msk); iy += y0; ix += x0; zz = zz[msk]
            up = zz > zb[iy, ix]; iy, ix, zz = iy[up], ix[up], zz[up]; zb[iy, ix] = zz
            if flat or tex is None or m['uv'] is None: img[iy, ix] = base
            else:
                uv = a[msk][up, None] * m['uv'][f[0]] + b[msk][up, None] * m['uv'][f[1]] + cc[msk][up, None] * m['uv'][f[2]]
                H, Wt = tex.shape[:2]
                img[iy, ix] = tex[np.clip((uv[:, 1] * H).astype(int), 0, H - 1), np.clip((uv[:, 0] * Wt).astype(int), 0, Wt - 1)]
    return img.clip(0, 255).astype(np.uint8)

frames = [render({})] + [render(pose_at(a, 0.5 if a['name'] != 'Blink' else 0.5)) for a in anims]
Image.fromarray(np.concatenate(frames, 1)).save(out)
print('meshes', len(gl['meshes']), 'joints', len(joints), 'animations', [a['name'] for a in anims])
print('PROBLEMS:' if problems else 'OK: no problems found')
for p in problems: print('  -', p)
sys.exit(1 if problems else 0)
