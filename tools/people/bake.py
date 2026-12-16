#!/usr/bin/env python3
"""Bakes MakeHuman's adult body and fitted garments into OpenFPS.Graphics/People.bin.br and Garments.bin.br
(docs/GRAPHICS.md, stage 7).

    python3 -I tools/people/bake.py [--cache DIR]

Fetches the body files below from MPFB2 at a pinned commit into DIR (default ~/.cache/openfps-build/mpfb-<commit>),
and the three CC0 garment packs into people-garments beside it under ~/.cache/openfps-build; then writes the base
mesh's skin and eyes, the joint cubes the skeleton is placed by, the targets adults are shaped by, and the game-engine
skeleton and its weights, the four heaviest at each vertex renormalised to one (the most a GPU skin can take and what
Filament's BONE_INDICES and BONE_WEIGHTS hold). The helper-tights and helper-skirt vertices are kept too (not drawn):
fitted skirts bind to them. Everything MPFB2 calls an asset (the base mesh, targets, rigs, weights) is CC0 (its
LICENSE.md, section C); none of its program code is used. The garment packs are the MakeHuman community's CC0 packs;
only each item's .mhclo and .obj are read, and only the chosen items whose own header says CC0. Nothing downloaded is
run.

People.bin.br is Brotli (quality 11, a 16 MB window, through the brotli program) over this layout, little-endian:
    "OFPP", uint32 version (2)
    uint32 V, then V x 3 float32: the kept vertices, metres, y up, the body facing +z, as the base mesh has them
    uint32 Q, then Q x (4 uint16 vertices, uint8 part): quads, part 0 skin, 1 eyes
    uint32 T, then T targets: name (uint8 length, ASCII), uint32 N, N uint16 vertex steps from the last vertex
                           (the first from 0), then N int16 x, N y and N z, each in tenths of a millimetre
    uint32 B, then B bones: name, int16 parent (-1 for none), head and tail each a list of vertices whose mean it is
                         (uint16 count, count x uint16), then uint32 W, W x (uint16 vertex, float32 weight)
A target's offsets are exact: MakeHuman writes them to a thousandth of a decimetre, a tenth of a millimetre.
Targets are stored a column at a time because the targets repeat one another. Adults take the child targets too: at
20 the body is part child.

Garments.bin.br has "OFGP", uint32 version 1, uint32 count, then per garment: uint8 kind (1 coat, 2 skirt, 3 hood),
uint8 name length and ASCII name, uint32 V and V x 3 float32 own vertices (metres), uint32 U and U x 2 float32 UVs,
uint32 T and T x (3 uint32 vertex indices, 3 uint32 UV indices), float32 metres per UV unit, three scale references
(uint16 pair, float32 reference length in metres), V x (3 uint16 bound vertices, 3 float32 weights, 3 float32 offset
metres), uint32 D and D x uint16 delete_verts (baked body indices), then uint32 T1 and T1 x (3 uint32 vertex indices,
3 uint32 UV indices) for the quarter-triangle LOD 1 mesh.
"""
import argparse
import array
import gzip
import heapq
import json
import os
import struct
import subprocess
import sys
import urllib.request
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(REPO, "OpenFPS.Graphics", "People.bin.br")
OUT_GARMENTS = os.path.join(REPO, "OpenFPS.Graphics", "Garments.bin.br")
COMMIT = "3dd4b202ab5c2f1ac47e391d89302e0258ca3803"
RAW = f"https://raw.githubusercontent.com/makehumancommunity/mpfb2/{COMMIT}/src/mpfb/data/"
VERSION = 2
GARMENT_VERSION = 1
# The base mesh is in decimetres.
METRES = 0.1

GENDERS = ("female", "male")
# Adults are between "child" (10 years) and "old" (90): 20 is part child, part young.
AGES = ("child", "young", "old")
MUSCLES = ("minmuscle", "averagemuscle", "maxmuscle")
WEIGHTS = ("minweight", "averageweight", "maxweight")
RACES = ("african", "asian", "caucasian")
RIG = "game_engine"
# The three silhouette garments: kind, name, pack, item folder in the pack. All CC0 (each item's own .mhclo says so).
GARMENTS = (
    (1, "coat", "suits02", "donitz_monk_robe"),
    (2, "skirt", "skirts01", "toigo_skirt_with_lace_ruffle"),
    (3, "hood", "masks01", "culturalibre_hero-heroine_hood_1"),
)
# Each part's girth past the weight slider's end, by the targets Human.Parts names for it.
GIRTHS = ("torso/measure-waist-circ", "torso/measure-hips-circ", "torso/measure-bust-circ", "torso/measure-underbust-circ",
          "stomach/stomach-pregnant", "buttocks/buttocks-volume", "legs/measure-thigh-circ", "neck/measure-neck-circ",
          *(f"{limb}/{side}-{part}-fat" for limb, parts in (("legs", ("upperleg", "lowerleg")), ("arms", ("upperarm", "lowerarm")))
            for part in parts for side in "lr"))


def targets():
    for g in GENDERS:
        for a in AGES:
            for r in RACES:
                yield f"macrodetails/{r}-{g}-{a}"
            for m in MUSCLES:
                for w in WEIGHTS:
                    yield f"macrodetails/universal-{g}-{a}-{m}-{w}"
                    for h in ("minheight", "maxheight"):
                        yield f"macrodetails/height/{g}-{a}-{m}-{w}-{h}"
    # Girth past the weight slider's end: its heaviest body is BMI 23, and a fifth of adults are over 35.
    for name in GIRTHS:
        for way in ("decr", "incr"):
            yield f"{name}-{way}"


def fetch(cache, path):
    local = os.path.join(cache, path)
    if not os.path.exists(local):
        os.makedirs(os.path.dirname(local), exist_ok=True)
        with urllib.request.urlopen(RAW + path, timeout=60) as r:
            data = r.read()
        with open(local + ".part", "wb") as f:
            f.write(data)
        os.replace(local + ".part", local)
    return local


def fetch_garment(cache, pack):
    root = os.path.join(os.path.dirname(os.path.abspath(cache)), "people-garments")
    folder = os.path.join(root, pack)
    path = os.path.join(folder, pack + "_cc0.zip")
    if not os.path.exists(path):
        os.makedirs(folder, exist_ok=True)
        url = f"https://files.makehumancommunity.org/asset_packs/{pack}/{pack}_cc0.zip"
        with urllib.request.urlopen(url, timeout=180) as r:
            data = r.read()
        with open(path + ".part", "wb") as f:
            f.write(data)
        os.replace(path + ".part", path)
    return path


def read_obj(path):
    vertices, quads, groups = [], [], []
    group = None
    with open(path) as f:
        for line in f:
            t = line.split()
            if not t:
                continue
            if t[0] == "v":
                vertices.append(tuple(float(x) for x in t[1:4]))
            elif t[0] == "g":
                group = t[1]
            elif t[0] == "f":
                quads.append(tuple(int(c.split("/")[0]) - 1 for c in t[1:]))
                groups.append(group)
    return vertices, quads, groups


def read_mhclo(text):
    meta = {"verts": [], "delverts": [], "license": None, "author": None, "basemesh": None,
            "obj_file": None, "material": None, "name": None, "z_depth": 50,
            "x_scale": None, "y_scale": None, "z_scale": None}
    status = None
    for line in text.splitlines():
        w = line.split()
        if not w:
            status = None
            continue
        if w[0].startswith("#"):
            lower = line.lower()
            if "license" in lower:
                if "cc0" in lower or "cc-0" in lower:
                    meta["license"] = "CC0"
                elif "by" in lower:
                    meta["license"] = "CC-BY"
                elif "agpl" in lower or "apgl" in lower:
                    meta["license"] = "AGPL"
                else:
                    meta["license"] = "other"
            if len(w) > 2 and w[1].lower().rstrip(":") == "author":
                meta["author"] = w[2]
            continue
        if w[0] == "material":
            meta["material"] = w[1] if len(w) > 1 else None
            continue
        if w[0].startswith("vertexboneweights"):
            continue
        if w[0] == "tag":
            continue
        if status == "verts":
            if len(w) == 1:
                if not w[0].isdigit():
                    status = None
                    continue
                v = int(w[0])
                meta["verts"].append(((v, v, v), (1.0, 0.0, 0.0), (0.0, 0.0, 0.0)))
                continue
            if len(w) >= 9 and all(x.isdigit() for x in w[:3]):
                meta["verts"].append((tuple(int(x) for x in w[:3]),
                                      tuple(float(x) for x in w[3:6]),
                                      tuple(float(x) for x in w[6:9])))
                continue
            status = None
            continue
        if status == "del":
            if not (w[0].isdigit() or w[0] == "-"):
                status = None
                continue
            seq = False
            v0 = 0
            for tok in w:
                if tok == "-":
                    seq = True
                elif tok.isdigit():
                    v1 = int(tok)
                    if seq:
                        meta["delverts"].extend(range(v0, v1 + 1))
                        seq = False
                    else:
                        meta["delverts"].append(v1)
                    v0 = v1
                else:
                    sys.exit(f"bad delete_verts token {tok!r}")
            continue
        key = w[0]
        if key == "verts":
            if len(w) > 1 and w[1].isdigit():
                status = "verts"
        elif key == "delete_verts":
            status = "del"
        elif key == "basemesh":
            meta["basemesh"] = w[1]
        elif key == "obj_file":
            meta["obj_file"] = w[1]
        elif key == "name":
            meta["name"] = w[1]
        elif key == "z_depth":
            meta["z_depth"] = int(w[1])
        elif key in ("x_scale", "y_scale", "z_scale"):
            meta[key] = (int(w[1]), int(w[2]), float(w[3]))
    return meta


def read_cloth_obj(text):
    vertices, uvs, tris, uv_tris = [], [], [], []
    for line in text.splitlines():
        w = line.split()
        if not w:
            continue
        if w[0] == "v":
            vertices.append(tuple(float(x) for x in w[1:4]))
        elif w[0] == "vt":
            uvs.append((float(w[1]), float(w[2])))
        elif w[0] == "f":
            corners = []
            for token in w[1:]:
                bits = token.split("/")
                vi = int(bits[0]) - 1
                ti = int(bits[1]) - 1 if len(bits) > 1 and bits[1] else -1
                corners.append((vi, ti))
            if len(corners) < 3:
                sys.exit("a garment face has fewer than three corners")
            for k in range(1, len(corners) - 1):
                tri = (corners[0], corners[k], corners[k + 1])
                tris.append(tuple(c[0] for c in tri))
                uv_tris.append(tuple(c[1] for c in tri))
    if not uvs:
        uvs.append((0.0, 0.0))
        uv_tris = [tuple(0 for _ in t) for t in uv_tris]
    for t in uv_tris:
        for u in t:
            if u < 0 or u >= len(uvs):
                sys.exit("a garment face's UV index is out of range")
    return vertices, uvs, tris, uv_tris


def _sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def _cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def _dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def _len2(a):
    return _dot(a, a)


def _turn(a, b):
    d = _dot(a, b)
    return d <= 0.0 or d * d <= 0.04 * _len2(a) * _len2(b)


def reduce_garment(vertices, tris, uv_tris, divisor=4):
    n = len(vertices)
    m = len(tris)
    tri = [list(t) for t in tris]
    alive = [True] * n
    talive = [True] * m
    on = [[] for _ in range(n)]
    for ti, t in enumerate(tri):
        for v in t:
            on[v].append(ti)
    counts = {}
    for a, b, c in tri:
        for x, y in ((a, b), (b, c), (c, a)):
            key = (x, y) if x < y else (y, x)
            counts[key] = counts.get(key, 0) + 1
    fixed = [False] * n
    for (x, y), cnt in counts.items():
        if cnt != 2:
            fixed[x] = fixed[y] = True
    original = []
    quadric = [[0.0] * 10 for _ in range(n)]
    for ti, t in enumerate(tri):
        p0, p1, p2 = vertices[t[0]], vertices[t[1]], vertices[t[2]]
        cr = _cross(_sub(p1, p0), _sub(p2, p0))
        ln = _len2(cr) ** 0.5
        original.append(cr)
        if ln < 1e-12:
            continue
        nx, ny, nz = cr[0] / ln, cr[1] / ln, cr[2] / ln
        weight = ln * 0.5
        pd = -(nx * p0[0] + ny * p0[1] + nz * p0[2])
        for v in t:
            q = quadric[v]
            q[0] += weight * nx * nx
            q[1] += weight * nx * ny
            q[2] += weight * nx * nz
            q[3] += weight * nx * pd
            q[4] += weight * ny * ny
            q[5] += weight * ny * nz
            q[6] += weight * ny * pd
            q[7] += weight * nz * nz
            q[8] += weight * nz * pd
            q[9] += weight * pd * pd

    versions = {}
    heap = []

    def evaluate(a, b, p):
        qa, qb = quadric[a], quadric[b]
        x, y, z = p
        return ((qa[0] + qb[0]) * x * x + 2.0 * (qa[1] + qb[1]) * x * y
                + 2.0 * (qa[2] + qb[2]) * x * z + 2.0 * (qa[3] + qb[3]) * x
                + (qa[4] + qb[4]) * y * y + 2.0 * (qa[5] + qb[5]) * y * z
                + 2.0 * (qa[6] + qb[6]) * y + (qa[7] + qb[7]) * z * z
                + 2.0 * (qa[8] + qb[8]) * z + qa[9] + qb[9])

    def push(a, b):
        lo, hi = (a, b) if a < b else (b, a)
        ca = evaluate(lo, hi, vertices[lo])
        cb = evaluate(lo, hi, vertices[hi])
        target = lo if ca < cb else hi if cb < ca else lo
        key = (lo, hi)
        version = versions.get(key, 0) + 1
        versions[key] = version
        heapq.heappush(heap, (ca if ca < cb else cb, lo, hi, target, version))

    for key in sorted(counts):
        push(*key)

    def collapsible(a, b):
        edge_tris = 0
        neigh = set()
        for ti in on[a]:
            if not talive[ti]:
                continue
            t = tri[ti]
            if b in t:
                edge_tris += 1
            else:
                for v in t:
                    if v != a:
                        neigh.add(v)
        if edge_tris != 2:
            return False
        common = set()
        for ti in on[b]:
            if not talive[ti]:
                continue
            for v in tri[ti]:
                if v != b and v in neigh:
                    common.add(v)
        return len(common) == edge_tris

    def flips(a, b, target):
        touched = set(on[a]) | set(on[b])
        for ti in touched:
            if not talive[ti]:
                continue
            t = tri[ti]
            if a in t and b in t:
                continue
            nt = [target if (v == a or v == b) else v for v in t]
            now = _cross(_sub(vertices[nt[1]], vertices[nt[0]]), _sub(vertices[nt[2]], vertices[nt[0]]))
            if _len2(now) == 0.0:
                return True
            before = original[ti]
            if _len2(before) >= 1e-14 and _turn(before, now):
                return True
        return False

    alive_triangles = m
    target_tris = m // divisor
    while heap and alive_triangles > target_tris:
        cost, a, b, target, version = heapq.heappop(heap)
        if not alive[a] or not alive[b]:
            continue
        key = (a, b) if a < b else (b, a)
        if versions.get(key) != version:
            continue
        if fixed[a] or fixed[b]:
            continue
        if not collapsible(a, b):
            continue
        if flips(a, b, target):
            continue
        source = b if target == a else a
        qs, qt = quadric[source], quadric[target]
        for k in range(10):
            qt[k] += qs[k]
        alive[source] = False
        around = set(on[target]) | set(on[source])
        for ti in around:
            if not talive[ti]:
                continue
            t = tri[ti]
            has_a, has_b = a in t, b in t
            if has_a and has_b:
                talive[ti] = False
                alive_triangles -= 1
                continue
            for k in range(3):
                if t[k] == source:
                    t[k] = target
        on[source] = []
        on[target] = [ti for ti in around if talive[ti] and target in tri[ti]]
        pushed = set()
        for ti in on[target]:
            t = tri[ti]
            for k in range(3):
                x, y = t[k], t[(k + 1) % 3]
                if x == y or x == source or y == source:
                    continue
                e = (x, y) if x < y else (y, x)
                if e in pushed:
                    continue
                pushed.add(e)
                if alive[x] and alive[y]:
                    push(x, y)
    kept_tris, kept_uvs = [], []
    for ti in range(m):
        if not talive[ti]:
            continue
        kept_tris.append(tuple(tri[ti]))
        kept_uvs.append(uv_tris[ti])
    return kept_tris, kept_uvs


def uv_metres_per_unit(vertices, uvs, tris, uv_tris):
    total3 = total2 = 0.0
    for ti, (a, b, c) in enumerate(tris):
        ua, ub, uc = uv_tris[ti]
        for i, j, ui, uj in ((a, b, ua, ub), (b, c, ub, uc), (c, a, uc, ua)):
            d3 = sum((vertices[i][k] - vertices[j][k]) ** 2 for k in range(3)) ** 0.5
            d2 = ((uvs[ui][0] - uvs[uj][0]) ** 2 + (uvs[ui][1] - uvs[uj][1]) ** 2) ** 0.5
            if d3 > 1e-9 and d2 > 1e-9:
                total3 += d3
                total2 += d2
    return total3 / total2 if total2 > 0 else 1.0


def bake_garments(cache, new):
    out = bytearray(b"OFGP" + struct.pack("<I", GARMENT_VERSION))
    out += struct.pack("<I", len(GARMENTS))
    for kind, kind_name, pack, item in GARMENTS:
        path = fetch_garment(cache, pack)
        with zipfile.ZipFile(path) as z:
            names = z.namelist()
            mhclo_name = f"clothes/{item}/{item}.mhclo"
            if mhclo_name not in names:
                cand = [n for n in names if n.startswith(f"clothes/{item}/") and n.endswith(".mhclo")]
                if not cand:
                    sys.exit(f"{pack}/{item}: no .mhclo")
                mhclo_name = cand[0]
            meta = read_mhclo(z.read(mhclo_name).decode("utf-8", errors="replace"))
            if meta["basemesh"] != "hm08":
                sys.exit(f"{item}: basemesh is {meta['basemesh']!r}, not hm08")
            if meta["license"] != "CC0":
                sys.exit(f"{item}: licence is {meta['license']!r}, not CC0")
            obj_name = f"clothes/{item}/{meta['obj_file']}"
            if obj_name not in names:
                sys.exit(f"{item}: no {meta['obj_file']}")
            obj_vertices, uvs, tris, uv_tris = read_cloth_obj(z.read(obj_name).decode("utf-8", errors="replace"))
        if len(meta["verts"]) != len(obj_vertices):
            sys.exit(f"{item}: {len(meta['verts'])} mhclo vertices against {len(obj_vertices)} in the obj")
        if any(v < 0 or v >= len(obj_vertices) for t in tris for v in t):
            sys.exit(f"{item}: vertex index out of range")
        own = [tuple(c * METRES for c in v) for v in obj_vertices]
        bound = []
        for idx, ws, off in meta["verts"]:
            if any(i not in new for i in idx):
                sys.exit(f"{item}: a bound vertex {idx} is not in the baked base mesh")
            bound.append((tuple(new[i] for i in idx), ws, tuple(o * METRES for o in off)))
        refs = []
        for key in ("x_scale", "y_scale", "z_scale"):
            if meta[key] is None:
                refs.append((0, 0, 1.0))
            else:
                a, b, ref = meta[key]
                if a not in new or b not in new:
                    sys.exit(f"{item}: a scale reference vertex is not in the baked base mesh")
                refs.append((new[a], new[b], ref * METRES))
        deletes = sorted(set(new[v] for v in meta["delverts"] if v in new))
        tris1, uv1 = reduce_garment(own, tris, uv_tris)
        uv_m = uv_metres_per_unit(own, uvs, tris, uv_tris)
        name_b = item.encode("ascii")
        out += struct.pack("<BB", kind, len(name_b)) + name_b
        out += struct.pack("<I", len(own))
        for v in own:
            out += struct.pack("<3f", *v)
        out += struct.pack("<I", len(uvs))
        for uv in uvs:
            out += struct.pack("<2f", *uv)
        out += struct.pack("<I", len(tris))
        for t, u in zip(tris, uv_tris):
            out += struct.pack("<3I", *t) + struct.pack("<3I", *u)
        out += struct.pack("<f", uv_m)
        for a, b, ref in refs:
            out += struct.pack("<HHf", a, b, ref)
        for idx, ws, off in bound:
            out += struct.pack("<3H", *idx) + struct.pack("<3f", *ws) + struct.pack("<3f", *off)
        out += struct.pack("<I", len(deletes))
        for v in deletes:
            out += struct.pack("<H", v)
        out += struct.pack("<I", len(tris1))
        for t, u in zip(tris1, uv1):
            out += struct.pack("<3I", *t) + struct.pack("<3I", *u)
        print(f"garment {kind_name} ({item}): {len(own)} vertices, {len(tris)} triangles, {len(tris1)} at LOD 1, "
              f"{len(deletes)} delete_verts, {uv_m:.3f} m/UV")
    packed = subprocess.run(["brotli", "-q", "11", "-w", "24", "-c"], input=bytes(out), capture_output=True,
                            check=True).stdout
    with open(OUT_GARMENTS, "wb") as f:
        f.write(packed)
    print(f"{OUT_GARMENTS}: {len(packed)} bytes ({len(out)} unpacked)")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cache", default=os.path.expanduser(f"~/.cache/openfps-build/mpfb-{COMMIT[:8]}"))
    args = ap.parse_args()

    vertices, quads, groups = read_obj(fetch(args.cache, "3dobjs/base.obj"))
    rig = json.load(open(fetch(args.cache, f"rigs/standard/rig.{RIG}.json")))
    weights = json.load(open(fetch(args.cache, f"rigs/standard/weights.{RIG}.json")))["weights"]

    # Each joint cube's vertices: the skeleton is placed at their means, after the targets have moved them.
    cubes = {}
    for q, g in zip(quads, groups):
        if g.startswith("joint-"):
            cubes.setdefault(g, set()).update(q)

    parts = {"body": 0, "helper-l-eye": 1, "helper-r-eye": 1}
    kept_quads = [(q, parts[g]) for q, g in zip(quads, groups) if g in parts]
    keep = set(v for q, _ in kept_quads for v in q)
    # Fitted skirts bind to MakeHuman's helper surfaces, which move with the targets and carry rig weights.
    for q, g in zip(quads, groups):
        if g in ("helper-tights", "helper-skirt"):
            keep.update(q)

    def ends(bone, end):
        e = rig[bone][end]
        if e["strategy"] == "CUBE":
            return sorted(cubes[e["cube_name"]])
        if e["strategy"] == "MEAN":
            return sorted(e["vertex_indices"])
        sys.exit(f"{bone} {end}: strategy {e['strategy']} not read")

    bones = sorted(rig, key=lambda b: (depth(rig, b), b))
    for b in bones:
        for end in ("head", "tail"):
            keep.update(ends(b, end))
    old = sorted(keep)
    if len(old) > 65535:
        sys.exit("too many vertices for uint16")
    new = {v: i for i, v in enumerate(old)}

    out = bytearray(b"OFPP" + struct.pack("<I", VERSION))
    out += struct.pack("<I", len(old))
    for v in old:
        out += struct.pack("<3f", *(c * METRES for c in vertices[v]))
    out += struct.pack("<I", len(kept_quads))
    for q, part in kept_quads:
        out += struct.pack("<4HB", *(new[v] for v in q), part)

    names = list(targets())
    out += struct.pack("<I", len(names))
    largest = 0
    for name in names:
        entries = []
        with gzip.open(fetch(args.cache, f"targets/{name}.target.gz"), "rt") as f:
            for line in f:
                t = line.split()
                if not t or t[0].startswith("#"):
                    continue
                v = int(t[0])
                if v not in new:
                    continue
                d = [round(float(x) * 1000) for x in t[1:4]]
                largest = max(largest, *(abs(x) for x in d))
                entries.append((new[v], *d))
        entries.sort()
        short = name.split("/")[-1]
        out += struct.pack("<B", len(short)) + short.encode("ascii") + struct.pack("<I", len(entries))
        steps = [e[0] - (entries[i - 1][0] if i else 0) for i, e in enumerate(entries)]
        out += array.array("H", steps).tobytes()
        for c in (1, 2, 3):
            out += array.array("h", [e[c] for e in entries]).tobytes()
    if largest > 32767:
        sys.exit(f"a target moves a vertex {largest / 10000:.3f} m, past int16")

    index = {b: i for i, b in enumerate(bones)}
    # A vertex keeps its four heaviest bones, renormalised: MPFB's game-engine rig leaves up to six, and the skin a
    # GPU draws takes four.
    by_vertex = {}
    for bone, pairs in weights.items():
        for v, w in pairs:
            if v in new and w > 0:
                by_vertex.setdefault(v, []).append((bone, w))
    pruned = {b: [] for b in bones}
    for v, pairs in by_vertex.items():
        kept = sorted(pairs, key=lambda p: (-p[1], p[0]))[:4]
        total = sum(w for _, w in kept)
        for bone, w in kept:
            pruned[bone].append((v, w / total))
    weights = {b: sorted(ws) for b, ws in pruned.items()}
    out += struct.pack("<I", len(bones))
    for b in bones:
        out += struct.pack("<B", len(b)) + b.encode("ascii")
        parent = rig[b]["parent"]
        out += struct.pack("<h", index[parent] if parent else -1)
        for end in ("head", "tail"):
            vs = ends(b, end)
            out += struct.pack("<H", len(vs)) + b"".join(struct.pack("<H", new[v]) for v in vs)
        ws = [(new[v], w) for v, w in weights.get(b, []) if v in new and w > 0]
        out += struct.pack("<I", len(ws))
        for v, w in ws:
            out += struct.pack("<Hf", v, w)

    if sys.byteorder != "little":
        sys.exit("array writes in the machine's order; this needs a little-endian machine")
    packed = subprocess.run(["brotli", "-q", "11", "-w", "24", "-c"], input=bytes(out), capture_output=True,
                            check=True).stdout
    with open(OUT, "wb") as f:
        f.write(packed)
    print(f"{OUT}: {len(packed)} bytes ({len(out)} unpacked), {len(old)} vertices, {len(kept_quads)} quads, {len(names)} targets, "
          f"{len(bones)} bones, largest offset {largest / 10000:.3f} m")
    bake_garments(args.cache, new)


def depth(rig, bone):
    d = 0
    while rig[bone]["parent"]:
        bone = rig[bone]["parent"]
        d += 1
    return d


if __name__ == "__main__":
    main()
