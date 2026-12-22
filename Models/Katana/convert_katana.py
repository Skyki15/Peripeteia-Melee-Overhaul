# Katana OBJ (Colorado Stark, CC0) -> model.glb for Melee Overhaul, placed in the Sabre's item space.
# Usage: py -I obj2glb.py <Katana folder> <out folder>
import sys, json, struct, io, math
from PIL import Image

src, out = sys.argv[1], sys.argv[2]
S = 0.0014                 # model units -> metres: blade 0.72 m, handle 0.28 m, 1.0 m in all
GUARD_X = 155.0            # the tsuba's middle along the model's length
YC, ZC = 1.0, -1.0         # the blade's middle across (thickness y, width z)
GUARD_ITEM_Y = 0.19        # where the sabre's guard is (item y, up the blade)
ITEM_X, ITEM_Z = 0.035, 0.015  # the sabre's grip line (game x, z)

V, VT, VN, F = [], [], [], []
for line in open(f"{src}/Katana_LP_Final.obj"):
    p = line.split()
    if not p: continue
    if p[0] == 'v': V.append(tuple(map(float, p[1:4])))
    elif p[0] == 'vt': VT.append(tuple(map(float, p[1:3])))
    elif p[0] == 'vn': VN.append(tuple(map(float, p[1:4])))
    elif p[0] == 'f':
        idx = [tuple(int(i) if i else 0 for i in c.split('/')) for c in p[1:]]
        for k in range(1, len(idx) - 1): F.append((idx[0], idx[k], idx[k + 1]))

# obj -> glTF (proper rotation): obj -x -> +Y (up the blade), obj z -> +Z (edge side), obj y -> +X.
# The game mirrors glTF X, so game x = -glTF x.
def pos(v):
    x, y, z = v
    return ((y - YC) * S - ITEM_X, (GUARD_X - x) * S + GUARD_ITEM_Y, (z - ZC) * S + ITEM_Z)
def nrm(n):
    x, y, z = n
    l = math.sqrt(x * x + y * y + z * z) or 1.0
    return (y / l, -x / l, z / l)

verts, index, key = [], [], {}
for tri in F:
    for (vi, ti, ni) in tri:
        k = (vi, ti, ni)
        if k not in key:
            u, w = VT[ti - 1][:2] if ti else (0.0, 0.0)
            key[k] = len(verts)
            verts.append((pos(V[vi - 1]), nrm(VN[ni - 1]) if ni else (0, 1, 0), (u, 1.0 - w)))
        index.append(key[k])

# Textures: the old specular workflow -> metallic/roughness.
d = Image.open(f"{src}/Katana_d.tga").convert('RGB')
n = Image.open(f"{src}/Katana_n.tga").convert('RGB')
s = Image.open(f"{src}/Katana_s.tga").convert('RGBA')
W, H = d.size
dp, sp = d.load(), s.load()
base = Image.new('RGB', (W, H)); bp = base.load()
mr = Image.new('RGB', (W, H)); mp = mr.load()
def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)
for yy in range(H):
    for xx in range(W):
        dr, dg, db = dp[xx, yy]
        sr, sg, sb, sa = sp[xx, yy]
        lum = (0.3 * sr + 0.59 * sg + 0.11 * sb) / 255.0
        metal = smooth(0.38, 0.6, lum)           # blade, guard and fittings; the wrap stays cloth
        cloth = (max(dr, sr * 0.3), max(dg, sg * 0.3), max(db, sb * 0.3))  # its weave from the spec map
        col = tuple(int(cloth[i] * (1 - metal) + (sr, sg, sb)[i] * metal) for i in range(3))
        bp[xx, yy] = col
        rough = 1.0 - (sa / 255.0) * 0.9
        mp[xx, yy] = (255, int(rough * 255), int(metal * 255))

def png(im):
    b = io.BytesIO(); im.save(b, 'PNG', optimize=True); return b.getvalue()
imgs = [png(base), png(n), png(mr)]
base.resize((512, 512)).save(f"{out}/preview_base.png")

# glb
bin_ = bytearray(); views = []; accs = []
def view(data, target=None):
    while len(bin_) % 4: bin_.append(0)
    off = len(bin_); bin_.extend(data)
    v = {"buffer": 0, "byteOffset": off, "byteLength": len(data)}
    if target: v["target"] = target
    views.append(v); return len(views) - 1
P = [c for v in verts for c in v[0]]; N = [c for v in verts for c in v[1]]; T = [c for v in verts for c in v[2]]
mn = [min(P[i::3]) for i in range(3)]; mx = [max(P[i::3]) for i in range(3)]
accs.append({"bufferView": view(struct.pack(f"<{len(P)}f", *P), 34962), "componentType": 5126, "count": len(verts), "type": "VEC3", "min": mn, "max": mx})
accs.append({"bufferView": view(struct.pack(f"<{len(N)}f", *N), 34962), "componentType": 5126, "count": len(verts), "type": "VEC3"})
accs.append({"bufferView": view(struct.pack(f"<{len(T)}f", *T), 34962), "componentType": 5126, "count": len(verts), "type": "VEC2"})
accs.append({"bufferView": view(struct.pack(f"<{len(index)}H", *index), 34963), "componentType": 5123, "count": len(index), "type": "SCALAR"})
images = []
for name, data in zip(["katana_base", "katana_normal", "katana_metal_rough"], imgs):
    images.append({"bufferView": view(data), "mimeType": "image/png", "name": name})
while len(bin_) % 4: bin_.append(0)
gltf = {
    "asset": {"version": "2.0", "generator": "Melee Overhaul katana converter",
              "copyright": "Katana by Colorado Stark (OpenGameArt), CC0"},
    "scene": 0, "scenes": [{"nodes": [0]}],
    "nodes": [{"name": "Katana", "mesh": 0}],
    "meshes": [{"name": "Katana", "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}, "indices": 3, "material": 0}]}],
    "materials": [{"name": "Katana", "normalTexture": {"index": 1},
                   "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}, "metallicRoughnessTexture": {"index": 2},
                                            "metallicFactor": 1.0, "roughnessFactor": 1.0}}],
    "samplers": [{"magFilter": 9729, "minFilter": 9987}],
    "textures": [{"sampler": 0, "source": i} for i in range(3)],
    "images": images, "accessors": accs, "bufferViews": views, "buffers": [{"byteLength": len(bin_)}],
}
j = json.dumps(gltf, separators=(',', ':')).encode()
while len(j) % 4: j += b' '
glb = struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(j) + 8 + len(bin_)) + struct.pack('<II', len(j), 0x4E4F534A) + j + struct.pack('<II', len(bin_), 0x004E4942) + bin_
open(f"{out}/model.glb", 'wb').write(glb)
print(f"{len(verts)} verts, {len(index)//3} tris, bounds {[round(c,3) for c in mn]} .. {[round(c,3) for c in mx]}, {len(glb)/1e6:.2f} MB")
