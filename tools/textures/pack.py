#!/usr/bin/env python3
"""Packs the world's texture sets (docs/GRAPHICS.md section 5, stage 4) for the client to fetch.

    python3 -I tools/textures/pack.py [--out DIR] [--only ID,...] [--force]

Reads the set ids from OpenFPS.Materials/SurfaceSets.cs, fetches each from Poly Haven or ambientCG (both CC0) at
the publisher's own 2K and 1K, and writes two KTX2 files a set and tier into DIR (default
~/.cache/openfps-build/textures/pack): the colour with the roughness in its alpha, and the normal map. Then it
writes OpenFPS.Graphics/SurfaceTextures.json, the manifest the client fetches by: each file's sha256 and size, and
the linear mean colour and mean roughness of each tier, which the shader divides by so the card sets the level and
the set only the pattern. Upload DIR's 2k and 1k folders to the texture host as they are.

Both maps are UASTC 4x4 with RDO (lambda 1) and Zstandard, through the Filament release's basisu. UASTC kept the
concrete's tint where ETC1S lost it: on concrete_floor_worn_001 at 2K, transcoded to BC7, colour 45.7 dB PSNR and
roughness 41.6 dB, against ETC1S's 40.2 dB with the tint gone; normals 44.6 dB against 34.1. About 7.6 MB a set at
2K, 1.9 MB at 1K. Everything downloaded is data: read through PIL and zipfile, never extracted or run.
"""
import argparse
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import urllib.request
import zipfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
SETS_CS = os.path.join(REPO, "OpenFPS.Materials", "SurfaceSets.cs")
MANIFEST = os.path.join(REPO, "OpenFPS.Graphics", "SurfaceTextures.json")
BASISU = os.path.expanduser("~/.cache/openfps-build/filament-v1.81.1/filament/bin/basisu")
TIERS = {"2k": ("2k", "2K"), "1k": ("1k", "1K")}  # tier: (Poly Haven's name, ambientCG's)
AGENT = {"User-Agent": "open-fps-texture-pack/1"}
# Half the machine, at low priority, as tools/test-local.sh runs the tests.
CPUS = f"{max(0, os.cpu_count() - 12)}-{os.cpu_count() - 1}"


def set_ids():
    """The ids SurfaceSets.cs names, in its order, once each."""
    text = open(SETS_CS, encoding="utf-8").read()
    ids = []
    for kind, name in re.findall(r'\b(P|A|AJudged)\("([^"]+)"', text):
        sid = ("polyhaven/" if kind == "P" else "ambientcg/") + name
        if sid not in ids:
            ids.append(sid)
    return ids


def fetch(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=AGENT), timeout=120) as r:
        return r.read()


def image(data, what):
    im = Image.open(io.BytesIO(data))
    im.load()
    if im.format not in ("JPEG", "PNG"):
        raise ValueError(f"{what} is {im.format}, not a JPEG or PNG")
    return im


def polyhaven(name, tier):
    """Colour, normal (OpenGL) and roughness images, and the page and authors."""
    files = json.loads(fetch(f"https://api.polyhaven.com/files/{name}"))
    res = TIERS[tier][0]

    def get(key):
        return image(fetch(files[key][res]["jpg"]["url"]), f"{name} {key}")

    color, normal = get("Diffuse"), get("nor_gl")
    # A set without its own roughness map packs it in arm's green (ambient occlusion, roughness, metalness).
    rough = get("Rough").convert("L") if "Rough" in files else get("arm").getchannel("G")
    info = json.loads(fetch(f"https://api.polyhaven.com/info/{name}"))
    return color, normal, rough, f"https://polyhaven.com/a/{name}", sorted(info.get("authors", {}))


def ambientcg(name, tier):
    data = fetch(f"https://ambientcg.com/get?file={name}_{TIERS[tier][1]}-JPG.zip")
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        def get(suffix, need=True):
            hits = [n for n in z.namelist() if n.endswith(suffix) and "/" not in n]
            if not hits:
                if need:
                    raise ValueError(f"{name}: no *{suffix} in the zip ({', '.join(z.namelist())})")
                return None
            return image(z.read(hits[0]), f"{name}{suffix}")

        color, normal, rough = get("_Color.jpg"), get("_NormalGL.jpg"), get("_Roughness.jpg", need=False)
    return color, normal, rough and rough.convert("L"), f"https://ambientcg.com/view?id={name}", ["ambientCG"]


def to_linear(v):
    c = v / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


LINEAR = [to_linear(i) for i in range(256)]


def means(color, rough):
    """The colour's mean in linear light, per channel, and the roughness map's mean."""
    h = color.histogram()
    n = color.width * color.height
    rgb = [sum(h[c * 256 + i] * LINEAR[i] for i in range(256)) / n for c in range(3)]
    hr = rough.histogram()
    return rgb, sum(hr[i] * i for i in range(256)) / 255.0 / n


def encode(png, out, *flags):
    tmp = out + ".part"
    cmd = ["taskset", "-c", CPUS, "nice", "-n", "10", BASISU, "-uastc", "-uastc_level", "2", "-uastc_rdo_l", "1",
           "-ktx2", "-mipmap", *flags, png, "-output_file", tmp]
    subprocess.run(cmd, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
    os.replace(tmp, out)


def entry(out, rel):
    data = open(os.path.join(out, rel), "rb").read()
    return {"file": rel, "sha256": hashlib.sha256(data).hexdigest(), "bytes": len(data)}


def pack(sid, out, work, force):
    publisher, name = sid.split("/", 1)
    flat = f"{publisher}_{name}"
    result = {}
    for tier in TIERS:
        rel_c, rel_n = f"{tier}/{flat}_color.ktx2", f"{tier}/{flat}_normal.ktx2"
        meta_path = os.path.join(work, f"{flat}_{tier}.json")
        done = all(os.path.exists(os.path.join(out, r)) for r in (rel_c, rel_n)) and os.path.exists(meta_path)
        if not done or force:
            color, normal, rough, page, authors = (polyhaven if publisher == "polyhaven" else ambientcg)(name, tier)
            color = color.convert("RGB")
            normal = normal.convert("RGB").resize(color.size, Image.LANCZOS) if normal.size != color.size else normal.convert("RGB")
            # No roughness map: an even mid grey, so the card's roughness is drawn unvaried.
            rough = Image.new("L", color.size, 128) if rough is None else rough.resize(color.size, Image.LANCZOS) if rough.size != color.size else rough
            mean_rgb, mean_rough = means(color, rough)
            folder = os.path.join(work, flat, tier)
            os.makedirs(folder, exist_ok=True)
            os.makedirs(os.path.join(out, tier), exist_ok=True)
            cr_png, n_png = os.path.join(folder, "colour_rough.png"), os.path.join(folder, "normal.png")
            Image.merge("RGBA", (*color.split(), rough)).save(cr_png)
            normal.save(n_png)
            # The colour is sRGB and filtered in linear light; the alpha (roughness) stays linear either way.
            encode(cr_png, os.path.join(out, rel_c), "-srgb", "-mip_srgb")
            encode(n_png, os.path.join(out, rel_n), "-normal_map", "-mip_renorm")
            json.dump({"page": page, "authors": authors, "width": color.width, "height": color.height,
                       "meanColor": [round(v, 5) for v in mean_rgb], "meanRoughness": round(mean_rough, 5)},
                      open(meta_path, "w"))
        meta = json.load(open(meta_path))
        result.setdefault("page", meta["page"])
        result.setdefault("authors", meta["authors"])
        result.setdefault("tiers", {})[tier] = {
            "width": meta["width"], "height": meta["height"],
            "meanColor": meta["meanColor"], "meanRoughness": meta["meanRoughness"],
            "color": entry(out, rel_c), "normal": entry(out, rel_n)}
        t = result["tiers"][tier]
        print(f"{sid} {tier}: {t['width']}x{t['height']} mean {t['meanColor']} rough {t['meanRoughness']}"
              f" {(t['color']['bytes'] + t['normal']['bytes']) / 1e6:.1f} MB", flush=True)
    return result


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=os.path.expanduser("~/.cache/openfps-build/textures/pack"))
    ap.add_argument("--only", default="", help="comma-separated set ids")
    ap.add_argument("--force", action="store_true", help="fetch and encode again what is already packed")
    args = ap.parse_args()
    ids = set_ids()
    only = [s for s in args.only.split(",") if s]
    unknown = [s for s in only if s not in ids]
    if unknown:
        sys.exit(f"not in SurfaceSets.cs: {', '.join(unknown)}")
    work = os.path.join(args.out, "work")
    os.makedirs(work, exist_ok=True)
    manifest = json.load(open(MANIFEST)) if os.path.exists(MANIFEST) else {}
    sets = manifest.get("sets", {})
    for sid in ids:
        if not only or sid in only:
            sets[sid] = pack(sid, args.out, work, args.force)
    sets = {sid: sets[sid] for sid in ids if sid in sets}
    with open(MANIFEST, "w") as f:
        json.dump({"licence": "CC0 1.0", "encoding": "UASTC 4x4, RDO lambda 1, Zstandard; colour sRGB with "
                   "roughness in alpha, normal maps OpenGL (green up)", "sets": sets}, f, indent=1)
        f.write("\n")
    total = {t: sum(s["tiers"][t]["color"]["bytes"] + s["tiers"][t]["normal"]["bytes"] for s in sets.values())
             for t in TIERS}
    print(f"{len(sets)} of {len(ids)} sets in {MANIFEST}: " + ", ".join(f"{t} {b / 1e6:.0f} MB" for t, b in total.items()))


if __name__ == "__main__":
    main()
