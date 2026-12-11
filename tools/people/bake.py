#!/usr/bin/env python3
"""Bakes MakeHuman's adult body data into OpenFPS.Graphics/People.bin.br (docs/GRAPHICS.md, stage 7).

    python3 -I tools/people/bake.py [--cache DIR]

Fetches the files below from MPFB2 at a pinned commit into DIR (default ~/.cache/openfps-build/mpfb-<commit>), then
writes the base mesh's skin and eyes, the joint cubes the skeleton is placed by, the targets adults are shaped by, and
the game-engine skeleton and its weights, the four heaviest at each vertex renormalised to one (the most a GPU
skin can take and what Filament's BONE_INDICES and BONE_WEIGHTS hold). Everything MPFB2 calls an asset (the base mesh,
targets, rigs, weights) is CC0 (its LICENSE.md, section C); none of its program code is used. Everything downloaded is
data: read, never run.

The file is Brotli (quality 11, a 16 MB window, through the brotli program) over this layout, little-endian:
    "OFPP", uint32 version
    uint32 V, then V x 3 float32: the kept vertices, metres, y up, the body facing +z, as the base mesh has them
    uint32 Q, then Q x (4 uint16 vertices, uint8 part): quads, part 0 skin, 1 eyes
    uint32 T, then T targets: name (uint8 length, ASCII), uint32 N, N uint16 vertex steps from the last vertex
                           (the first from 0), then N int16 x, N y and N z, each in tenths of a millimetre
    uint32 B, then B bones: name, int16 parent (-1 for none), head and tail each a list of vertices whose mean it is
                         (uint16 count, count x uint16), then uint32 W, W x (uint16 vertex, float32 weight)
A target's offsets are exact: MakeHuman writes them to a thousandth of a decimetre, a tenth of a millimetre.
Targets are stored a column at a time because the targets repeat one another: the same file whole compresses to
1.8 MB, by columns to 1.28 MB, against 16 MB raw. Adults take the child targets too: at 20 the body is part child.
"""
import array
import argparse
import gzip
import json
import os
import struct
import subprocess
import sys
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(REPO, "OpenFPS.Graphics", "People.bin.br")
COMMIT = "3dd4b202ab5c2f1ac47e391d89302e0258ca3803"
RAW = f"https://raw.githubusercontent.com/makehumancommunity/mpfb2/{COMMIT}/src/mpfb/data/"
VERSION = 1
# The base mesh is in decimetres.
METRES = 0.1

GENDERS = ("female", "male")
# Adults are between "child" (10 years) and "old" (90): 20 is part child, part young.
AGES = ("child", "young", "old")
MUSCLES = ("minmuscle", "averagemuscle", "maxmuscle")
WEIGHTS = ("minweight", "averageweight", "maxweight")
RACES = ("african", "asian", "caucasian")
RIG = "game_engine"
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
    # GPU draws takes four. It was 608 vertices of 14,076 on the 12-11 bake; heavier weights barely move.
    by_vertex = {}
    for bone, pairs in weights.items():
        for v, w in pairs:
            if v in new and w > 0:
                by_vertex.setdefault(v, []).append((bone, w))
    pruned = {b: [] for b in bones}
    for v, pairs in by_vertex.items():
        keep = sorted(pairs, key=lambda p: (-p[1], p[0]))[:4]
        total = sum(w for _, w in keep)
        for bone, w in keep:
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


def depth(rig, bone):
    d = 0
    while rig[bone]["parent"]:
        bone = rig[bone]["parent"]
        d += 1
    return d


if __name__ == "__main__":
    main()
