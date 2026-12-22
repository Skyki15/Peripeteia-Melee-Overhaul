# Makes Melee Overhaul's katana sheath (saya) from scratch, shaped to the Katana's blade (Models\Katana\model.glb).
# Usage: py -I make_sheath.py <Models folder>
# Output: Models\Sheath\model.glb, in the Katana's own item space (glTF coords: game x = -glTF x), so the Katana fits
# into it with no offset. Parts: lacquered body, horn mouth ring (koiguchi), end cap (kojiri), cord knob (kurikata).
import sys, json, struct, math

models = sys.argv[1]

def read_glb_positions(path):
    b = open(path, 'rb').read()
    jl = struct.unpack_from('<I', b, 12)[0]
    g = json.loads(b[20:20 + jl])
    bin_ = b[20 + jl + 8:]
    a = g['accessors'][g['meshes'][0]['primitives'][0]['attributes']['POSITION']]
    v = g['bufferViews'][a['bufferView']]
    off = v.get('byteOffset', 0) + a.get('byteOffset', 0)
    return [struct.unpack_from('<3f', bin_, off + 12 * i) for i in range(a['count'])]

P = read_glb_positions(f"{models}/Katana/model.glb")
MOUTH, TIP = 0.197, 0.914          # item y: just past the guard; the blade's tip
blade = [p for p in P if MOUTH - 0.002 < p[1] < TIP + 0.01]

# The blade's middle line and size, sampled along its length (y), smoothed.
def sample(y, span=0.05):
    near = [p for p in blade if abs(p[1] - y) < span]
    while len(near) < 4:
        span *= 1.5; near = [p for p in blade if abs(p[1] - y) < span]
    xs = [p[0] for p in near]; zs = [p[2] for p in near]
    return ((min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2, (max(xs) - min(xs)) / 2, (max(zs) - min(zs)) / 2)

END = TIP + 0.03                    # the sheath is a little longer than the blade
N_RING = 20
ys = [MOUTH + (END - MOUTH) * i / 40 for i in range(41)]
raw = [sample(min(y, TIP - 0.01)) for y in ys]
# middle line: a smooth quadratic fit (the katana's gentle curve), size: the widest the blade gets, a little tapered
def fit(vals):
    n = len(ys); sx = sum(ys); sxx = sum(y * y for y in ys); sxxx = sum(y ** 3 for y in ys); s4 = sum(y ** 4 for y in ys)
    sv = sum(vals); sxv = sum(y * v for y, v in zip(ys, vals)); sxxv = sum(y * y * v for y, v in zip(ys, vals))
    import numpy as np
    A = np.array([[n, sx, sxx], [sx, sxx, sxxx], [sxx, sxxx, s4]]); B = np.array([sv, sxv, sxxv])
    c = np.linalg.solve(A, B); return lambda y: c[0] + c[1] * y + c[2] * y * y
cx = fit([r[0] for r in raw]); cz = fit([r[1] for r in raw])
HALF_T0, HALF_W0 = 0.0125, 0.0215   # half thickness (x) and half width (z) at the mouth: blade + wall
HALF_T1, HALF_W1 = 0.0100, 0.0175   # at the end

def frame(y):
    # the sheath's direction at y, and the two across it (x and z, kept square to the direction)
    d = 0.002
    t = (cx(y + d) - cx(y - d), 2 * d, cz(y + d) - cz(y - d))
    l = math.sqrt(sum(c * c for c in t)); t = tuple(c / l for c in t)
    ax = (1.0, 0.0, 0.0)
    az = (t[1] * ax[2] - t[2] * ax[1], t[2] * ax[0] - t[0] * ax[2], t[0] * ax[1] - t[1] * ax[0])  # t x ax
    la = math.sqrt(sum(c * c for c in az)); az = tuple(c / la for c in az)
    ax = (az[1] * t[2] - az[2] * t[1], az[2] * t[0] - az[0] * t[2], az[0] * t[1] - az[1] * t[0])  # az x t
    return t, ax, az

def section(y, grow=0.0, k=None):
    u = (y - MOUTH) / (END - MOUTH)
    ht = HALF_T0 + (HALF_T1 - HALF_T0) * u + grow
    hw = HALF_W0 + (HALF_W1 - HALF_W0) * u + grow
    t, ax, az = frame(y)
    c = (cx(y), y, cz(y))
    pts, nrms = [], []
    for i in range(N_RING):
        a = 2 * math.pi * i / N_RING
        # a rounded diamond-ish oval: the edge side (+z) a little narrower, like a real saya
        ca, sa = math.cos(a), math.sin(a)
        e = 2.6  # superellipse exponent: flatter sides
        sx = math.copysign(abs(ca) ** (2 / e), ca); sz = math.copysign(abs(sa) ** (2 / e), sa)
        wz = hw * (0.9 if sz > 0 else 1.0)
        px, pz = ht * sx, wz * sz
        pts.append(tuple(c[j] + ax[j] * px + az[j] * pz for j in range(3)))
        nx, nz = ca / ht, sa / wz  # the oval's normal (close enough for the superellipse)
        n = tuple(ax[j] * nx + az[j] * nz for j in range(3)); ln = math.sqrt(sum(q * q for q in n)) or 1
        nrms.append(tuple(q / ln for q in n))
    return pts, nrms, c, t

class Mesh:
    def __init__(s): s.P, s.N, s.I = [], [], []
    def add(s, p, n): s.P.append(p); s.N.append(n); return len(s.P) - 1
    def tube(s, ys_, grow=0.0):
        rings = []
        for y in ys_:
            pts, nrms, c, t = section(y, grow)
            rings.append([s.add(p, n) for p, n in zip(pts, nrms)])
        for r0, r1 in zip(rings, rings[1:]):
            for i in range(N_RING):
                j = (i + 1) % N_RING
                s.I += [r0[i], r1[i], r1[j], r0[i], r1[j], r0[j]]
        return rings
    def cap(s, y, grow, outward):
        pts, nrms, c, t = section(y, grow)
        n = tuple(q * outward for q in t)
        ci = s.add(c, n); ring = [s.add(p, n) for p in pts]
        for i in range(N_RING):
            j = (i + 1) % N_RING
            s.I += ([ci, ring[j], ring[i]] if outward > 0 else [ci, ring[i], ring[j]])
    def box(s, center, axes, half):
        # an axis box in the given frame (axes: 3 unit vectors), 6 faces with flat normals
        for f in range(3):
            for sign in (-1, 1):
                n = tuple(axes[f][j] * sign for j in range(3))
                u, v = axes[(f + 1) % 3], axes[(f + 2) % 3]; hu, hv = half[(f + 1) % 3], half[(f + 2) % 3]
                base = tuple(center[j] + n[j] * half[f] for j in range(3))
                q = [s.add(tuple(base[j] + u[j] * hu * a + v[j] * hv * b for j in range(3)), n) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
                s.I += ([q[0], q[1], q[2], q[0], q[2], q[3]] if sign > 0 else [q[0], q[2], q[1], q[0], q[3], q[2]])

body, horn = Mesh(), Mesh()
KOI = MOUTH + 0.022; KOJ = END - 0.045
body.tube([KOI + (KOJ - KOI) * i / 36 for i in range(37)])
horn.tube([MOUTH + (KOI - MOUTH) * i / 3 for i in range(4)], grow=0.0012)  # mouth ring
horn.cap(MOUTH, 0.0012, -1)                                                  # its face (the blade goes in here)
horn.tube([KOJ + (END - KOJ) * i / 4 for i in range(5)], grow=0.0012)       # end cap
horn.cap(END, 0.0012, +1)
# cord knob (kurikata) on the side, 9 cm down from the mouth
yk = MOUTH + 0.09
t, ax, az = frame(yk)
u = (yk - MOUTH) / (END - MOUTH); ht = HALF_T0 + (HALF_T1 - HALF_T0) * u
kc = (cx(yk) + ax[0] * (ht + 0.004), yk + ax[1] * (ht + 0.004), cz(yk) + ax[2] * (ht + 0.004))
kc = tuple(kc[j] + az[j] * 0.007 for j in range(3))  # toward the edge side, as on a real saya
horn.box(kc, (ax, t, az), (0.005, 0.012, 0.007))

# glb with two materials, flat colours (no textures)
bin_ = bytearray(); views, accs, prims = [], [], []
def view(data, target):
    while len(bin_) % 4: bin_.append(0)
    off = len(bin_); bin_.extend(data); views.append({"buffer": 0, "byteOffset": off, "byteLength": len(data), "target": target}); return len(views) - 1
for mi, m in enumerate((body, horn)):
    # The shapes above wind their triangles clockwise seen from outside; glTF's front faces are counter-clockwise, so
    # every triangle is turned round here (until 1.5.1 they weren't: the game culled the sheath's near side and it
    # looked see-through, the blade showing inside it).
    m.I = [m.I[k + o] for k in range(0, len(m.I), 3) for o in (0, 2, 1)]
    Pf = [c for p in m.P for c in p]; Nf = [c for n in m.N for c in n]
    mn = [min(Pf[i::3]) for i in range(3)]; mx = [max(Pf[i::3]) for i in range(3)]
    accs.append({"bufferView": view(struct.pack(f"<{len(Pf)}f", *Pf), 34962), "componentType": 5126, "count": len(m.P), "type": "VEC3", "min": mn, "max": mx})
    accs.append({"bufferView": view(struct.pack(f"<{len(Nf)}f", *Nf), 34962), "componentType": 5126, "count": len(m.P), "type": "VEC3"})
    accs.append({"bufferView": view(struct.pack(f"<{len(m.I)}H", *m.I), 34963), "componentType": 5123, "count": len(m.I), "type": "SCALAR"})
    prims.append({"attributes": {"POSITION": len(accs) - 3, "NORMAL": len(accs) - 2}, "indices": len(accs) - 1, "material": mi})
while len(bin_) % 4: bin_.append(0)
gltf = {
    "asset": {"version": "2.0", "generator": "Melee Overhaul sheath maker", "copyright": "Made for Melee Overhaul"},
    "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"name": "Sheath", "mesh": 0}],
    "meshes": [{"name": "Sheath", "primitives": prims}],
    "materials": [
        {"name": "Lacquer", "pbrMetallicRoughness": {"baseColorFactor": [0.018, 0.016, 0.016, 1], "metallicFactor": 0.0, "roughnessFactor": 0.28}},
        {"name": "Horn", "pbrMetallicRoughness": {"baseColorFactor": [0.06, 0.045, 0.035, 1], "metallicFactor": 0.0, "roughnessFactor": 0.45}},
    ],
    "accessors": accs, "bufferViews": views, "buffers": [{"byteLength": len(bin_)}],
}
j = json.dumps(gltf, separators=(',', ':')).encode()
while len(j) % 4: j += b' '
glb = struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(j) + 8 + len(bin_)) + struct.pack('<II', len(j), 0x4E4F534A) + j + struct.pack('<II', len(bin_), 0x004E4942) + bin_
open(f"{models}/Sheath/model.glb", 'wb').write(glb)
tris = (len(body.I) + len(horn.I)) // 3
print(f"sheath: {tris} triangles, y {MOUTH:.3f}..{END:.3f}, mouth middle x {cx(MOUTH):.4f} z {cz(MOUTH):.4f}, end x {cx(END):.4f} z {cz(END):.4f}")
