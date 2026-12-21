#!/usr/bin/env python3
"""Bakes five CC BY 4.0 Sketchfab car bodies into OpenFPS.Graphics/Vehicles.bin.br (docs/GRAPHICS.md, stage 6).

    blender -b --factory-startup --python tools/vehicles/bake.py -- --models ~/.cache/openfps-build/inbox-models
                                                                   [--only NAME] [--sheets DIR]

Run it with Blender 4.5 (its bundled Python and numpy). The downloaded models are data: they are opened only by
Blender's glTF importer, and nothing inside their folders is ever run. Only MODELS below names a model; every row
says why it is there.

Per model: import, drop the helper objects and everything that carries a maker's mark (badges, logos, lettering,
plates), scale to metres by a measured figure, turn to the game's axes (x right, y up, z forward, the road at y 0),
throw every texture away but keep nothing of a material except the slot it belongs to, take the wheels out of the
body (the game draws its own from the vehicle's chassis, so only each tyre's place and size is kept), sort what is
left into the game's slots (MeasuredBody.Slot), and reduce it to MAX_TRIANGLES with Blender's collapse decimator,
slot by slot so a slot never takes another's faces.

The file is Brotli (quality 11, a 16 MB window, through the brotli program) over this layout, little-endian:
    "OFPV", uint32 version
    uint32 N, then N cars, each:
      name (uint8 length, ASCII)
      4 x float32: length, width (without mirrors), height and wheelbase, m, as baked
      4 x float32: the front axle's z, the rear axle's z, the hub height and the tyre's radius, m
      2 x float32: the tyre's section width and the track, m
      4 x float32: the cabin's front z, rear z, its waist (the sill of the side glass) and its underside, m
      3 x float32 offset and float32 step: a position is offset + step x int16, per axis
      uint32 V, then V x 3 int16 positions, V x 3 int8 normals (127 is 1), split where a crease is sharper than 30 degrees
      uint32 T, then T x 3 uint16 indices wound counter-clockwise seen from outside, and T uint8 slots
      uint8 L, then L lamps: uint8 kind (0 head, 1 tail, 2 indicator), int8 side (-1 left, 1 right), x, y, z, width,
                 height, each float32: the lamp's lit face, on the body's front (head, indicator at z > 0) or back
"""
import argparse
import math
import os
import struct
import subprocess
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(REPO, "OpenFPS.Graphics", "Vehicles.bin.br")
NAMES = os.path.join(HERE, "kept_names.tsv")
VERSION = 2
MAX_TRIANGLES = 40000
# MeasuredBody.Slot, by number.
SLOTS = ["Panel", "Door", "Glass", "Roof", "Floor", "Bumper", "Grille", "HeadLamp", "TailLamp", "Stripe", "Interior", "Indicator",
         "Chrome", "Rubber", "MirrorGlass", "Plate", "Trim"]
SLOT = {n: i for i, n in enumerate(SLOTS)}
# Each slot's share of the triangles, at most: a car's paint and glass are seen from everywhere, its seats through a
# window. A slot with fewer than its share keeps all it has, and the rest goes to the paint.
BUDGET = {"Panel": 0, "Door": 0, "Roof": 0, "Glass": 3500, "Floor": 2500, "Bumper": 3500, "Grille": 3000, "HeadLamp": 700,
          "TailLamp": 700, "Stripe": 0, "Interior": 5000, "Indicator": 300, "Chrome": 3000, "Rubber": 1500, "MirrorGlass": 600,
          "Plate": 100, "Trim": 3000}
# A side mirror's part is named with this mark: it is kept and drawn, but the car's size is measured without it, as a
# published width is.
MIRROR = "@mirror"
# A face of a mirror whose normal points further back than this is its glass, where the row names no glass of its own.
MIRROR_FACING = -0.8
# Vertices closer than this are one, m.
WELD = 0.0005
# A crease sharper than this is kept sharp (the game's own: WorldPicture.Flat.SmoothCosine).
CREASE = math.radians(30.0)
# Words a maker's mark is made of; the table must leave none in a name that survives, and the tests check the file.
MAKER = ("dodge", "chrysler", "ram", "srt", "hellcat", "redeye", "charger", "plymouth", "cadillac", "deville", "fleetwood",
         "chevrolet", "chevy", "corvette", "stingray", "honda", "civic", "scorpion", "logo", "badge", "emblem", "plate",
         "decal", "sticker", "toyota", "trueno", "levin", "ae86", "nissan")

# One row a model. `forward` is the way the car faces in Blender's frame after the glTF import (z up); `scale` is
# (what, metres, source): the figure the whole model is scaled by; `figures` are what the baked car is tested against.
# `split` regexes cut an object at the middle of the car into its front and rear halves (named "@front", "@rear"); `drop` are regexes on "object|material" removed outright (helpers, badges, lettering, plates); `box` removes faces
# inside a box in the car's frame (x right, y up from the road, z forward; metres, after scaling) where a mark sits on
# something that must stay; `tyre` picks the tyre objects (one a wheel), `wheel` everything else that turns with a wheel;
# `slots` sort what is left, first match wins, on "object|material", and `other` takes the rest. Side mirrors are kept
# but left out of the car's size: `mirror` names their parts, `mirror_box` cuts them from a door skin, and `mirror_glass`
# names their glass (without it, the faces that look back are the glass).
MODELS = {
    # The widebody Charger: a full interior and named parts, so every mark is dropped by name.
    "hellcat": dict(
        folder="dodge_charger_srt_hellcat__high_quality",
        title="Muscle saloon",
        forward=(0, -1, 0),
        scale=("length", 5.084, "Dodge Charger LD, 200.2 in long (en.wikipedia.org/wiki/Dodge_Charger_(LD), Dodge specifications)"),
        # Widebody: 78.3 in (1.989 m) wide without mirrors, 58.5 in (1.485 m) high, 120 in (3.048 m) between axles; the same page.
        figures=dict(length=5.084, width=1.989, height=1.485, wheelbase=3.048),
        drop=[r"^Plate_Rear", r"^extra_1", r"plate_light", r"redeye", r"\|srt", r"srt_0", r"hellcat_15_(doortags|symbols)",
              r"key_hole", r"^gauges_", r"^speedo", r"^tahook", r"brembo", r"^suspension", r"wipers", r"dtr_",
              r"^bumper_f\.006", r"^boot_SUB1_EXT_Chrome", r"\|EXT_Red$", r"navigation|screen|tech-slide",
              # The fender badges are the chrome "hellcat" part; the honeycombs are 170,000 triangles of grille mesh.
              r"EXT_Chrome_hellcat", r"^bumper_f\.00[12]_EXT_Plastic"],
        box=[((0.25, 0.65, 0.55, 0.85, 2.0, 2.7), r"^bumper_f\.004_EXT_Chrome")],
        # The mirrors are part of the door objects: past the door skin's reach (0.89 m at the mirror's height) in their box.
        mirror_box=[((0.9, 1.2, 0.97, 1.16, 0.45, 0.85), r"^door_"), ((-1.2, -0.9, 0.97, 1.16, 0.45, 0.85), r"^door_")],
        mirror_glass=[r"\|Mirror$"],
        tyre=[r"^wheel_..?_SUB0_pzero"],
        wheel=[r"^wheel_", r"^hub_"],
        slots=[("Glass", r"^(window|windscreen|sunroof)"),
               ("HeadLamp", r"^(headlight|light_front|glass_light_f|lights_ind|bumper_f_glass)"),
               ("Indicator", r"\|indi$"),
               ("TailLamp", r"^(light_rear|brakelight|taillight|misc_a\.001|misc_c\.00[37]|misc_c_light_misc|bumper_r_glass|bumper_r_side)|\|(tailred|light1)"),
               ("Glass", r"\|(Glass|EXT_Black_Glass)$"),
               ("Door", r"^door_.*\|SKIN_0"),
               ("Panel", r"\|SKIN_0"),
               ("Bumper", r"\|(EXT|INTEXT|INT)_Chrome"),
               ("Grille", r"\|(EXT_(Plastic|Rubber|grille)|INTEXT_Plastic)"),
               ("Floor", r"\|(frame|undercarriage|black|diff)"),
               ("Interior", r"")],
    ),

    # A full-size 1980s saloon, drawn about twice life size: scaled by its wheelbase. The chrome is one lump, so marks go by object.
    "cadillac": dict(
        folder="1980s_cadillac",
        title="Luxury saloon",
        forward=(0, -1, 0),
        scale=("wheelbase", 3.086, "121.5 in, the 1983-84 DeVille/Fleetwood's wheelbase (en.wikipedia.org/wiki/Cadillac_DeVille, fifth generation)"),
        # 221.0 in long, 76.4 in wide, 56.7 in high (four doors, 1978-84): the same page. The model is 1.8 % short in length.
        figures=dict(length=5.613, width=1.941, height=1.440, wheelbase=3.086),
        drop=[r"^(Emblem|Duck|Icosphere|PlateText|Plate_|PlateLight|Lights_Plane|Cube\.00[78]_|Plane\.017_)", r"\|(Plate|Emblem)",
              r"\|Speedometer", r"^(Text|ignitionlock|lock)"],
        # The rear plate is one chrome piece of the bumper, 0.34 m wide, at the middle.
        box=[((-0.2, 0.2, 0.55, 0.78, -2.8, -2.6), r"^cadillac_Circle_3\.001\|Chrome")],
        tyre=[r"^Wheel(\.00\d)?_Torus\.001_0\|"],
        tyre_size=(0.24, 0.70),
        wheel=[r"^(Wheel|TireSegment)"],
        slots=[("Glass", r"\|Window$"),
               ("Indicator", r"\|Blink$"),
               ("HeadLamp", r"\|(Headlight|Headlight_light|Light)$", "front"),
               ("TailLamp", r"\|(Brake|Backlight_light|Light)$", "rear"),
               ("Interior", r"^(instrumentpanel|steeringwheel|InnerDoorHandle|Cube(\.\d+)?_Cube|Transmission|Circle_Circle|Cylinder)"),
               ("Door", r"^cadillac\.00[13]_.*\|Paint"),
               ("Panel", r"\|Paint"),
               ("Bumper", r"\|(Chrome|Chrome\.001|Front)$"),
               ("Grille", r"\|(Material\.001|TireBand|Black)$"),
               ("Interior", r"")],
    ),
    # The front-drive panel van: metres but a stretched wheelbase, so scaled by the wheelbase of the Caravan it is built on.
    "ramvan": dict(
        folder="dodge_mini_ram_van_1984",
        title="Panel van",
        forward=(0, -1, 0),
        scale=("wheelbase", 2.847, "112.1 in, the Mini Ram Van's wheelbase (en.wikipedia.org/wiki/Dodge_Caravan, first generation, 1984-88)"),
        # 175.9 in long, 69.5 in wide, 64.4 in high: the same page, the short Caravan and cargo van.
        figures=dict(length=4.468, width=1.765, height=1.636, wheelbase=2.847),
        # The chrome pieces me_003, 013, 028, 029 and 042 are all lettering and pentastars (found by their connected pieces).
        # me_023 and me_027 are the window seals: thin ribbons that collapse into black wedges when reduced.
        drop=[r"me_00[12]_Material", r"me_(003|013|028|029|042)_chrome", r"me_0(23|27)_black"],
        mirror=[r"me_032_black"],
        box=[],
        tyre=[r"^.*me_0(43|46|49|52)_tire"],
        wheel=[r"me_0(4[3-9]|5[0-4])_"],
        split=[r"\|clearglass$"],
        slots=[("HeadLamp", r"\|clearglass@front$"),
               ("Glass", r"\|(clearglass(@rear)?|windowglass)$"),
               ("Indicator", r"\|orangeglass$"),
               ("TailLamp", r"\|redglass$"),
               ("Interior", r"\|interior$"),
               ("Panel", r"\|carpaint$"),
               ("Bumper", r"\|(chrome|mirror)$"),
               ("Grille", r"\|(black|mattemetal)$"),
               ("Interior", r"")],
    ),
    # The 2014 sports coupe: generic object names, so marks go by material and by number.
    "sports": dict(
        folder="corvette_stingray",
        title="Sports coupe",
        forward=(0, -1, 0),
        scale=("length", 4.493, "176.9 in, the C7's length (en.wikipedia.org/wiki/Chevrolet_Corvette_(C7))"),
        # 73.9 in wide, 48.6 in high, 106.7 in between axles: the same page.
        figures=dict(length=4.493, width=1.877, height=1.234, wheelbase=2.710),
        drop=[r"\|(Shadow|Logo|Plate)$", r"^Object_(134|138)\|", r"^Object_(93|108)\|"],
        mirror=[r"^Object_(104|106)\|"],
        mirror_glass=[r"^Object_106"],
        whole=[r"^Object_(81|83|85|110)\|"],
        box=[],
        tyre=[r"^Object_(198|204|210|216)\|"],
        wheel=[r"^Object_(19[5-8]|20[1-4]|20[7-9]|21[0346]|2[1-4]\d)\|"],
        slots=[("HeadLamp", r"\|(Light|Glass\.001|RoughGlass)$", "front"),
               ("Indicator", r"\|Glass_Red$", "front"),
               ("TailLamp", r"\|(Light|Glass\.001|Glass_Red)$", "rear"),
               ("Glass", r"\|(Glass|TintedGlass|Glass\.001)$"),
               ("Bumper", r"\|(Mirror|RoughMirror)$"),
               ("Grille", r"\|(Border|Rubber)$"),
               ("Panel", r"\|material"),
               ("Interior", r"")],
    ),
    # A compact saloon, drawn in odd units (scaled by wheelbase). The wheels are loose cylinders; the badge is a 27,000-triangle plane.
    "compact": dict(
        folder="honda_civic",
        title="Compact saloon",
        forward=(-1, 0, 0),
        scale=("wheelbase", 2.700, "106.3 in, the tenth-generation Civic's wheelbase (en.wikipedia.org/wiki/Honda_Civic_(tenth_generation))"),
        # Saloon: 4.630-4.662 m long, 1.799 m wide, 1.416 m high: the same page.
        figures=dict(length=4.646, width=1.799, height=1.416, wheelbase=2.700),
        drop=[r"^Plane\.031_chrom", r"^Plane\.039_chrom"],
        box=[],
        tyre=[r"^Cylinder\.0(06|13|20|27)_black_0\|"],
        wheel=[r"^Cylinder(\.0(0[0-6]|1[3-9]|2\d|3[0-3]))?_"],
        mirror=[r"^Cube\.02[345]_"],
        mirror_glass=[r"^Cube\.024_"],
        # The clear lens on the mirror (Cube.025) is in the head lamps' material, and is not a head lamp.
        slots=[("Glass", r"^Cube\.025_"),
               ("Indicator", r"\|(kaca_kuning|kuning)$"),
               ("HeadLamp", r"\|(kaca_lampu_depan|emiter)$", "front"),
               ("TailLamp", r"\|(kaca_lampu_depan|Lampu_belakang|emiter_Back.*|emiter)$", "rear"),
               ("Glass", r"\|kaca$"),
               ("Panel", r"\|main_material$"),
               ("Bumper", r"\|(chrom.*)$"),
               ("Floor", r"^(Plane\.00[4-9]|Plane\.026|Cube(\.0[01]\d)?|Plane\.04[34]|Plane\.03[239]|Plane\.029)_black"),
               ("Grille", r"\|(black|black_chrom|blackkkk|jaring|spion|material)$"),
               ("Interior", r"")],
    ),
}


# The second batch: Comrade1280's "Generic passenger car pack" (CC BY 4.0), ten low-poly cars on one turntable, each a Body, a Glass
# and an Optics object over three materials, with the wheels apart. A row takes one car's objects and the four wheels standing
# in its footprint; the cars lie at all angles, so `forward` is found from the pack (the wheels' line, and the red tail lamps
# behind). The materials do not name the slots, so the Body and Optics triangles are sorted by the colour of the texture under
# them (`texture`): saturated texels are paint, dark and grey ones are trim (bumpers, grille, sills, window frames, and a
# panel's black edges), and a lens is red (tail), amber (indicator) or clear (head, or reversing). Trim at the two ends of the
# car (`ends`) is bumper, the rest grille.
PACK = dict(
    batch=2,
    # About four thousand triangles a car, not collapsed: no long thin triangle is a sliver of a collapse here, so none is dropped.
    low_poly=True,
    load_floor=(r"\|Body[^|]*@trim@mid$", 0.72),
    mirror_trim=(r"\|Body[^|]*@paint$", r"\|Body[^|]*@trim$"),
    folder="generic_passenger_car_pack",
    wheels=r"^Wheel_",
    texture={r"^Body": "body", r"^Optics": "lamp"},
    ends=[(r"\|Body[^|]*@trim$", 0.12)],
    split=[r"\|Optics[^|]*@(red|amber|clear)$"],
    tyre=[r"^Wheel_"],
    wheel=[r"^Wheel_"],
    drop=[],
    slots=[("Glass", r"\|Glass"),
           ("Indicator", r"\|Optics[^|]*@amber@front$"),
           ("TailLamp", r"\|Optics[^|]*@red"),
           ("HeadLamp", r"\|Optics[^|]*@(clear|amber)@front$"),
           ("TailLamp", r"\|Optics[^|]*@(clear|amber)@rear$"),
           ("Grille", r"\|Optics[^|]*@dark"),
           ("Floor", r"@mid@load$"),
           ("Panel", r"\|Body[^|]*@paint"),
           ("Bumper", r"\|Body[^|]*@trim@end$"),
           ("Grille", r"\|Body[^|]*@trim"),
           ("Interior", r"")],
)
MODELS.update({
    "pack_sedan": dict(PACK, objects=r"^Sedan Body", title="Saloon", forward=(0.001, 1, 0),
                       scale=("wheelbase", 2.70, "Toyota Corolla (E170) saloon, 2013 on: wheelbase 2,700 mm, length 4,620, width 1,775, height 1,455-1,460 (en.wikipedia.org/wiki/Toyota_Corolla_(E170), fetched 2026-12-12)"),
                       figures=dict(length=4.62, width=1.775, height=1.46, wheelbase=2.70)),
    "pack_hatchback": dict(PACK, objects=r"^Hatchback Body", title="Hatchback", forward=(0.574, -0.819, 0),
                       scale=("wheelbase", 2.637, "Volkswagen Golf Mk7 3-door: wheelbase 2,637 mm, length 4,255, width 1,799, height 1,452 (en.wikipedia.org/wiki/Volkswagen_Golf_Mk7, fetched 2026-12-12: hatchback length 4,255-4,280, wheelbase 2,631-2,637, width 1,791-1,799, height 1,435-1,514)"),
                       figures=dict(length=4.255, width=1.799, height=1.452, wheelbase=2.637)),
    "pack_wagon": dict(PACK, objects=r"^Wagon Body", title="Estate", forward=(-0.579, 0.816, 0),
                       scale=("wheelbase", 2.635, "Volkswagen Golf Mk7 Variant: wheelbase 2,635 mm, length 4,562, width 1,799, height 1,481 (en.wikipedia.org/wiki/Volkswagen_Golf_Mk7, fetched 2026-12-12: estate length 4,562-4,679)"),
                       figures=dict(length=4.562, width=1.799, height=1.481, wheelbase=2.635)),
    "pack_pickup": dict(PACK, objects=r"^Pickup Body", title="Double-cab pickup", forward=(0, -1, 0),
                       scale=("wheelbase", 3.236, "Toyota Tacoma (N300) double cab, short bed: wheelbase 127.4 in, length 5,392 mm, width 1,910, height 1,793 (en.wikipedia.org/wiki/Toyota_Tacoma, fetched 2026-12-12: wheelbase 127.4 in, length 212.3 in, width 1,890-1,910, height 70.6 in)"),
                       figures=dict(length=5.392, width=1.91, height=1.793, wheelbase=3.236)),
    "pack_coupe": dict(PACK, objects=r"^Coupe Body", title="Coupe", forward=(0.953, 0.304, 0),
                       scale=("wheelbase", 2.720, "Ford Mustang (S197) coupe 2010-14: wheelbase 107.1 in = 2,720 mm, length 4,780, width 1,880, height 1,410 (en.wikipedia.org/wiki/Ford_Mustang_(fifth_generation), fetched 2026-12-12)"),
                       figures=dict(length=4.78, width=1.88, height=1.41, wheelbase=2.72)),
    "pack_sport": dict(PACK, objects=r"^Sport body", title="Sports car", forward=(-0.585, -0.811, 0),
                       scale=("wheelbase", 2.660, "Koenigsegg CCX: wheelbase 2,660 mm, length 4,293, width 1,996, height 1,120 (en.wikipedia.org/wiki/Koenigsegg_CCX, fetched 2026-12-12)"),
                       figures=dict(length=4.293, width=1.996, height=1.120, wheelbase=2.66)),
})

# The AE86 (modelled with a wide body kit, so scaled by its wheelbase): the glTF is a whole car with its engine, springs
# and cabin, so those go by material; the four wheels are one object, cut in quarters for their places.
MODELS["ae86"] = dict(
    batch=2,
    folder="toyota_gt_apex_trueno_ae86_stock_jdm",
    title="Sports hatchback",
    forward=(0, 1, 0),
    scale=("wheelbase", 2.400, "Toyota Sprinter Trueno / Corolla Levin (AE86): wheelbase 2,400 mm, length 4,215, width 1,625, height 1,335 (en.wikipedia.org/wiki/Toyota_AE86, fetched 2026-12-12: Trueno 1985-87 length 4,215)"),
    figures=dict(length=4.215, width=1.625, height=1.335, wheelbase=2.40),
    rename=[(r"^levin_carbody2", "body_kit"), (r"^trueno_trunkb", "tail_panel")],
    low_poly=True,
    box=[((-0.32, 0.32, 0.2, 1.0, -2.4, -1.5), r"\|(lights__env_50_spec|vehiclelights_R|vehiclelights)$"),
         ((-0.32, 0.32, 0.2, 1.0, 1.5, 2.4), r"\|(lights_lod0__env_(25_spec|50_trans)|vehiclelights|misc__env_19_spec)$"),
         # The maker's name in letters, rear (a cluster of small faces on the lid) and the emblem on the nose.
         ((-0.12, 0.12, 0.72, 0.92, -2.05, -1.9), r"\|body__env_50_spec$"), ((-0.12, 0.12, 0.4, 0.52, 2.05, 2.15), r"\|kuzov_remap__env_13_spec$")],
    mirror_box=[((0.74, 1.2, 0.8, 1.15, -0.2, 1.1), r"\|(body_black|body__spec|remap|body__env_50_spec)$"),
                ((-1.2, -0.74, 0.8, 1.15, -0.2, 1.1), r"\|(body_black|body__spec|remap|body__env_50_spec)$")],
    # The pop-up lamps stand open in the model: each pod is swung down into its hole in the bonnet.
    popups=(0.36, 0.66, 0.54, 1.0, 1.80, 2.03),
    quarters=r"\|wheels_tyre$",
    tyre=[r"^Object_42@q"],
    wheel=[r"^Object_(42|41|29)", r"\|rim__spec$"],
    drop=[r"\|decal_toyota", r"\|digits", r"\|engine__spec", r"\|jzs161", r"\|ae86_(spring|susp)", r"\|Matte__",
          # The black garnish between the tail lamps (black__env_50), the plate's backing (black) and the panel above them
          # (tail_panel) stay: without them the boot showed a hole to the spare wheel. Their lettering was texture only.
          r"\|(carpet|salon|seat|plastic|under2?|remapnissan200sx|zad_xod)(__spec)?$", r"\|trunc__spec",
          r"\|grey__env_14_spec"],
    slots=[("Glass", r"\|tint$"),
           ("Indicator", r"\|misc__env_19_spec$"),
           ("HeadLamp", r"\|(lights_lod0__env_(25_spec|50_trans)|vehiclelights(128__F[LR])?)$", "front"),
           ("TailLamp", r"\|(lights__env_50_spec|vehiclelights_R|vehiclelights)$", "rear"),
           ("Panel", r"\|(remap|body__env_50_spec|kuzov_remap__env_13_spec)$"),
           ("Bumper", r"\|body_kit__spec"),
           ("Grille", r"\|(body_black|body__spec|tail_panel__spec|black__env_50)"),
           ("Plate", r"\|black$"),
           ("Interior", r"")],
)


def parse():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--models", required=True)
    p.add_argument("--models2", help="the folder of the second batch of models (rows with batch=2)")
    p.add_argument("--only")
    p.add_argument("--sheets")
    p.add_argument("--no-write", action="store_true")
    return p.parse_args(argv)


def match(patterns, text):
    return any(re.search(p, text, re.I) for p in patterns)


class Part:
    """One object's faces under one material, in the car's frame once `frame` has run."""

    def __init__(self, obj, mat, v, t, colour):
        self.obj, self.mat, self.v, self.t, self.colour = obj, mat, v, t, colour
        self.key = f"{obj}|{mat}"


def texture_of(mat):
    """The base-colour image of a material, as a (height, width, 4) array of Blender's pixel values, or None."""
    if mat is None or not mat.use_nodes:
        return None
    for n in mat.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image is not None:
            img = n.image
            if img.name not in TEXTURES:
                a = np.empty(len(img.pixels), dtype=np.float32)
                img.pixels.foreach_get(a)
                TEXTURES[img.name] = a.reshape(img.size[1], img.size[0], 4)
            return TEXTURES[img.name]
    return None


TEXTURES = {}


def texel_class(rgb, kind):
    """What a texel is, by its colour. Paint is saturated and trim is dark or grey ("body": paint or trim); a lamp's lens is
    red (a tail lamp), amber (an indicator), clear (a head or reversing lamp) or black (its housing)."""
    v = float(rgb.max())
    sat = (v - float(rgb.min())) / max(v, 1e-6)
    if kind == "body":
        return "trim" if (sat < TRIM_SATURATION or v < TRIM_VALUE) else "paint"
    if v < 0.12:
        return "dark"
    if sat < 0.3:
        return "clear"
    return "red" if rgb[1] < 0.55 * rgb[0] and rgb[2] < 0.55 * rgb[0] and rgb[1] < 0.3 * rgb[0] + 0.1 else "amber"


# Paint is saturated; a texel under this saturation, or this dark, is trim (the packs paint bumpers, grilles, sills and
# window frames black or grey in the same texture as the paint).
TRIM_SATURATION = 0.35
TRIM_VALUE = 0.1


def split_by_texel(co, tri, uvs, img, kind, depth=3):
    """Each face's class by the texture under it. A face whose sample texels disagree (the middle and a third of the way to
    each corner) is cut in four by its edges' middles and each piece sampled again, to `depth` cuts, so that a stripe or a
    trim band follows the texture's own edge at the size of the texture's detail, not at the size of the model's large faces,
    which gave a sawtooth. What still disagrees at the last cut takes the colour averaged over its samples.
    Returns the vertices (the cut faces' own appended), the faces and a class a face."""
    h, w = img.shape[:2]

    def at(u):
        return img[np.clip((u[:, 1] % 1.0 * h).astype(int), 0, h - 1), np.clip((u[:, 0] % 1.0 * w).astype(int), 0, w - 1), :3]

    def samples(uv):
        c = uv.mean(axis=1)
        return [c] + [(2 * c + uv[:, j]) / 3 for j in range(3)]

    keep_i, keep_c = [], []
    cut_p, cut_c = [], []
    pos, uv, idx = co[tri], uvs, np.arange(len(tri))
    for level in range(depth + 1):
        if not len(pos):
            break
        rgb = np.stack([at(u) for u in samples(uv)])
        each = np.array([[texel_class(c, kind) for c in r] for r in rgb])
        agree = (each == each[0]).all(axis=0)
        mean = np.array([texel_class(c, kind) for c in rgb.mean(axis=0)])
        done = agree | (level == depth)
        cls = np.where(agree, each[0], mean)
        if level == 0:
            keep_i.append(idx[done]); keep_c.append(cls[done])
        else:
            cut_p.append(pos[done]); cut_c.append(cls[done])
        pos, uv, idx = pos[~done], uv[~done], idx[~done]
        if not len(pos):
            break
        m = lambda x: 0.5 * (x[:, [0, 1, 2]] + x[:, [1, 2, 0]])
        mp, mu = m(pos), m(uv)
        a, b, c = pos[:, 0], pos[:, 1], pos[:, 2]
        d, e, f = mp[:, 0], mp[:, 1], mp[:, 2]
        ua, ub, uc = uv[:, 0], uv[:, 1], uv[:, 2]
        ud, ue, uf = mu[:, 0], mu[:, 1], mu[:, 2]
        pos = np.concatenate([np.stack(x, axis=1) for x in ((a, d, f), (d, b, e), (f, e, c), (d, e, f))])
        uv = np.concatenate([np.stack(x, axis=1) for x in ((ua, ud, uf), (ud, ub, ue), (uf, ue, uc), (ud, ue, uf))])
        idx = np.tile(idx, 4)
    base = tri[np.concatenate(keep_i)] if keep_i else np.zeros((0, 3), dtype=np.int64)
    cls_all = list(np.concatenate(keep_c)) if keep_c else []
    if cut_p:
        cp = np.concatenate(cut_p)
        n = len(co)
        co = np.concatenate([co, cp.reshape(-1, 3)])
        base = np.concatenate([base, n + np.arange(len(cp) * 3).reshape(-1, 3)])
        cls_all += list(np.concatenate(cut_c))
    return co, base, np.array(cls_all)


def load(folder, row=None):
    """Every mesh object of the glTF as parts: world-space vertices and triangles, one part a material. A row with `texture`
    (material regex -> "body" or "lamp") has those materials' triangles split by the colour of the base-colour texture at
    their UVs, each class its own part with "@class" added to the material's name."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(folder, "scene.gltf"))
    parts = []
    for o in bpy.context.scene.objects:
        if o.type != "MESH":
            continue
        me = o.data
        me.calc_loop_triangles()
        n = len(me.vertices)
        co = np.empty(n * 3)
        me.vertices.foreach_get("co", co)
        m = np.array(o.matrix_world)
        co = co.reshape(n, 3) @ m[:3, :3].T + m[:3, 3]
        k = len(me.loop_triangles)
        tri = np.empty(k * 3, dtype=np.int64)
        me.loop_triangles.foreach_get("vertices", tri)
        tri = tri.reshape(k, 3)
        if np.linalg.det(m[:3, :3]) < 0:
            tri = tri[:, ::-1]
        mi = np.empty(k, dtype=np.int64)
        me.loop_triangles.foreach_get("material_index", mi)
        for i in np.unique(mi):
            mat = me.materials[i] if i < len(me.materials) else None
            colour = tuple(mat.diffuse_color) if mat else (0.5, 0.5, 0.5, 1.0)
            kind = next((kd for pat, kd in (row or {}).get("texture", {}).items() if mat and re.search(pat, mat.name)), None)
            img = texture_of(mat) if kind else None
            if img is None or not me.uv_layers:
                parts.append(Part(o.name, mat.name if mat else "-", co, tri[mi == i], colour))
                continue
            sel = np.nonzero(mi == i)[0]
            loops = np.empty(k * 3, dtype=np.int64)
            me.loop_triangles.foreach_get("loops", loops)
            loops = loops.reshape(k, 3)
            uvs = np.empty(len(me.loops) * 2)
            me.uv_layers.active.data.foreach_get("uv", uvs)
            uvs = uvs.reshape(-1, 2)[loops[sel]]
            co, tri_new, cls = split_by_texel(co, tri[sel], uvs, img, kind)
            for name in sorted(set(cls)):
                parts.append(Part(o.name, f"{mat.name}@{name}", co, tri_new[cls == name], colour))
    return parts


def select(parts, row):
    """A pack's one car: the objects `objects` names, and the wheels (`wheels` names every wheel in the pack) whose middle
    stands within the footprint of that car's objects. Turntables, other cars and other cars' wheels go."""
    if "objects" not in row:
        return parts
    body = [p for p in parts if re.search(row["objects"], p.obj)]
    pts = np.concatenate([p.v[np.unique(p.t.ravel())] for p in body])
    lo, hi = pts.min(axis=0), pts.max(axis=0)
    out = list(body)
    taken = set()
    for p in parts:
        if p in body or not re.search(row["wheels"], p.obj) or p.obj in taken:
            continue
        c = p.v[np.unique(p.t.ravel())].mean(axis=0)
        if lo[0] - 0.1 <= c[0] <= hi[0] + 0.1 and lo[1] - 0.1 <= c[1] <= hi[1] + 0.1:
            out.append(p)
    return out


def frame(parts, row):
    """Turns the parts to x right, y up, z forward. That reflects, so each triangle's winding is turned back."""
    f = np.array(row["forward"], dtype=float)
    f = f / np.linalg.norm(f)
    up = np.array([0.0, 0.0, 1.0])
    basis = np.array([np.cross(f, up), up, f])
    for p in parts:
        p.v = p.v @ basis.T
        p.t = p.t[:, [0, 2, 1]]


def compact(p):
    """Keeps only the vertices a part's triangles use, welded, with no empty or doubled triangle."""
    used, inv = np.unique(p.t.ravel(), return_inverse=True)
    v = p.v[used]
    t = inv.reshape(-1, 3)
    key = np.round(v / WELD).astype(np.int64)
    _, first, back = np.unique(key, axis=0, return_index=True, return_inverse=True)
    v = v[first]
    t = back.ravel()[t]
    ok = (t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2])
    t = t[ok]
    _, keep = np.unique(np.sort(t, axis=1), axis=0, return_index=True)
    p.v, p.t = v, t[np.sort(keep)]
    return p


def bounds(ps):
    """The box round the parts, without the mirrors: a car's size is published without them."""
    ps = [p for p in ps if MIRROR not in p.obj] or ps
    v = np.concatenate([p.v[np.unique(p.t.ravel())] for p in ps])
    return v.min(axis=0), v.max(axis=0)


def mark(p):
    """Names a part as a side mirror's."""
    p.obj += MIRROR
    p.key = f"{p.obj}|{p.mat}"
    return p


def tyres_of(parts, row):
    """Each tyre's centre and size: the bounding box of the parts of a tyre object, one wheel a tyre object."""
    objs = {}
    for p in parts:
        if match(row["tyre"], p.key):
            objs.setdefault(p.obj, []).append(p)
    found = []
    for name, ps in sorted(objs.items()):
        lo, hi = bounds(ps)
        found.append((0.5 * (lo + hi), hi - lo, name))
    return found


def cull(parts, row):
    """Takes out what the row drops and the wheels' parts."""
    return [p for p in parts if not match(row["drop"], p.key) and not match(row["wheel"], p.key)]


def inside(p, box):
    c = p.v[p.t].mean(axis=1)
    x0, x1, y0, y1, z0, z1 = box
    return (c[:, 0] >= x0) & (c[:, 0] <= x1) & (c[:, 1] >= y0) & (c[:, 1] <= y1) & (c[:, 2] >= z0) & (c[:, 2] <= z1)


def piece_labels(n, tri):
    """Each vertex's piece: the smallest vertex index it is joined to through triangles."""
    label = np.arange(n)
    for _ in range(4000):
        m = np.minimum(np.minimum(label[tri[:, 0]], label[tri[:, 1]]), label[tri[:, 2]])
        new = label.copy()
        for c in range(3):
            np.minimum.at(new, tri[:, c], m)
        new = new[new]
        if (new == label).all():
            break
        label = new
    return label


# A piece of trim narrower than this in both its short directions is a thread, not a surface, m: a collapse leaves such a
# strip as a sliver a pixel wide that catches the sky alone (measured on the Cadillac: docs/GRAPHICS.md, stage 6).
THREAD = 0.012
# A triangle whose shortest height is under this is a speck, m.
ALTITUDE = 0.005


def drop_threads(v, t):
    """Takes out every piece of a slot whose bounding box is under THREAD in its two shorter sides, or whose area is
    under a square of that size: thin trim strips and loose slivers. Returns the triangles kept and how many pieces went."""
    label = piece_labels(len(v), t)
    lab = label[t[:, 0]]
    ids, inv = np.unique(lab, return_inverse=True)
    lo = np.full((len(ids), 3), np.inf)
    hi = np.full((len(ids), 3), -np.inf)
    for c in range(3):
        for a in range(3):
            np.minimum.at(lo[:, a], inv, v[t[:, c], a])
            np.maximum.at(hi[:, a], inv, v[t[:, c], a])
    side = np.sort(hi - lo, axis=1)
    area = 0.5 * np.linalg.norm(np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]), axis=1)
    total = np.bincount(inv, weights=area)
    thread = (side[:, 1] < THREAD) | (total < THREAD * THREAD)
    return t[~thread[inv]], int(thread.sum()), len(ids)


def drop_small_pieces(me, target):
    """Pieces that will not collapse any further (a lamp's many loose parts) go smallest first until the slot fits."""
    n = len(me.vertices)
    co = np.empty(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    me.calc_loop_triangles()
    nt = len(me.loop_triangles)
    tri = np.empty(nt * 3, dtype=np.int64); me.loop_triangles.foreach_get("vertices", tri); tri = tri.reshape(-1, 3)
    label = np.arange(n)
    for _ in range(2000):
        m = np.minimum(np.minimum(label[tri[:, 0]], label[tri[:, 1]]), label[tri[:, 2]])
        new = label.copy()
        for c in range(3):
            np.minimum.at(new, tri[:, c], m)
        new = new[new]
        if (new == label).all():
            break
        label = new
    lab = label[tri[:, 0]]
    area = 0.5 * np.linalg.norm(np.cross(co[tri[:, 1]] - co[tri[:, 0]], co[tri[:, 2]] - co[tri[:, 0]]), axis=1)
    ids, inv = np.unique(lab, return_inverse=True)
    size = np.bincount(inv, weights=area)
    count = np.bincount(inv)
    keep = np.ones(len(ids), bool)
    total = nt
    for i in np.argsort(size):
        if total <= target:
            break
        if total - count[i] < target * 0.5:
            continue
        keep[i] = False
        total -= count[i]
    t = tri[keep[inv]]
    out = bpy.data.meshes.new("kept")
    out.from_pydata(co.tolist(), [], t.tolist())
    return out


def reduce_mesh(v, t, target):
    """Collapse-decimates one slot to about `target` triangles; returns vertices, triangles and per-corner normals."""
    me = bpy.data.meshes.new("slot")
    me.from_pydata(v.tolist(), [], t.tolist())
    ob = bpy.data.objects.new("slot", me)
    bpy.context.scene.collection.objects.link(ob)
    if len(t) > target:
        md = ob.modifiers.new("d", "DECIMATE")
        md.ratio = target / len(t)
        md.use_collapse_triangulate = True
    bpy.context.view_layer.update()
    ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    me2 = bpy.data.meshes.new_from_object(ev)
    # A lattice of small pieces collapses only so far in one pass; each pass takes what the last one could not.
    for _ in range(4):
        if len(me2.polygons) <= target * 1.15:
            break
        ob.data = me2
        ob.modifiers["d"].ratio = target / len(me2.polygons)
        bpy.context.view_layer.update()
        me2 = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    if len(me2.polygons) > target * 1.3:
        me2 = drop_small_pieces(me2, target)
    bm = bmesh.new()
    bm.from_mesh(me2)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=WELD)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    for fc in bm.faces:
        fc.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) != 2 or e.calc_face_angle(0.0) < CREASE
    me3 = bpy.data.meshes.new("slot3")
    bm.to_mesh(me3)
    bm.free()
    me3.calc_loop_triangles()
    nv = len(me3.vertices)
    co = np.empty(nv * 3)
    me3.vertices.foreach_get("co", co)
    nt = len(me3.loop_triangles)
    tri = np.empty(nt * 3, dtype=np.int64)
    me3.loop_triangles.foreach_get("vertices", tri)
    loops = np.empty(nt * 3, dtype=np.int64)
    me3.loop_triangles.foreach_get("loops", loops)
    nrm = np.empty(len(me3.loops) * 3)
    me3.corner_normals.foreach_get("vector", nrm)
    nrm = nrm.reshape(-1, 3)[loops]
    bpy.data.objects.remove(ob)
    for d in (me, me2, me3):
        bpy.data.meshes.remove(d)
    return co.reshape(nv, 3), tri.reshape(nt, 3), nrm.reshape(nt, 3, 3)


def pack(slots_geo):
    """One vertex list from every slot: a vertex is split where its normals differ (as the file keeps them, in 1/127)."""
    verts, norms, tris, slots = [], [], [], []
    index = {}
    for slot, (v, t, nr) in slots_geo:
        q = np.clip(np.round(nr * 127.0), -127, 127).astype(np.int8)
        for ti in range(len(t)):
            tri = []
            for c in range(3):
                key = (slot, int(t[ti, c]), q[ti, c].tobytes())
                at = index.get(key)
                if at is None:
                    at = index[key] = len(verts)
                    verts.append(v[t[ti, c]])
                    norms.append(q[ti, c])
                tri.append(at)
            tris.append(tri)
            slots.append(SLOT[slot])
    return np.array(verts), np.array(norms, dtype=np.int8), np.array(tris, dtype=np.int64), np.array(slots, dtype=np.uint8)


def lamps_of(v, t, slots, length):
    """Each lamp's lit face from the head, tail and indicator triangles at the car's ends."""
    out = []
    centre = v[t].mean(axis=1)
    for kind, name in ((0, "HeadLamp"), (1, "TailLamp"), (2, "Indicator")):
        on = slots == SLOT[name]
        for front in (True, False):
            if (kind == 0 and not front) or (kind == 1 and front):
                continue
            end = (centre[:, 2] > 0.8 * length / 2) if front else (centre[:, 2] < -0.8 * length / 2)
            for side in (-1, 1):
                sel = on & end & (centre[:, 0] * side > 0.05)
                if not sel.any():
                    continue
                # Loose strips and stray pieces of a lamp's slot would stretch a box over the whole face, so the lit
                # face is the 10th to 90th percentile of the triangles' centres, and no lamp is wider than 0.4 m or taller than 0.3 m.
                c = centre[sel]
                lo, hi = np.percentile(c, 10, axis=0), np.percentile(c, 90, axis=0)
                # The face stands at the middle of the lamp's depth, not its foremost point: the box is flat and the nose
                # it sits in is raked and curved, so a face at the extreme tip floats ahead of the body at the corners.
                z0 = v[t[sel].ravel()][:, 2]
                lo[2] = hi[2] = np.percentile(z0, 85 if front else 15)
                mid = 0.5 * (lo[0] + hi[0])
                lo[0], hi[0] = max(lo[0], mid - 0.2), min(hi[0], mid + 0.2)
                z = hi[2] if front else lo[2]
                mid = 0.5 * (lo[1] + hi[1])
                lo[1], hi[1] = max(lo[1], mid - 0.15), min(hi[1], mid + 0.15)
                out.append((kind, side, 0.5 * (lo[0] + hi[0]), 0.5 * (lo[1] + hi[1]), z, hi[0] - lo[0], hi[1] - lo[1]))
    return out


def close_popups(key, verts, norms, tris, slots, lamps, box):
    """Swings a model's raised pop-up lamps down into the bonnet. A pod is each piece lying wholly in `box` (|x|, y, z);
    it turns about its cover's rear edge until the cover, the faces looking up and back, slopes as the bonnet round it
    does, and rises to 3 mm under it. The lamps keep their open faces, which are drawn only while lit; each head lamp's
    `raised` is how far its face's foot stands over the closed bonnet, at least 1 cm, so its pod is drawn then too."""
    x0, x1, y0, y1, z0, z1 = box
    cen = verts[tris].mean(axis=1)
    label = piece_labels(len(verts), tris)
    tl = label[tris[:, 0]]
    ins = (np.abs(cen[:, 0]) >= x0) & (np.abs(cen[:, 0]) <= x1) & (cen[:, 1] >= y0) & (cen[:, 1] <= y1) & \
          (cen[:, 2] >= z0) & (cen[:, 2] <= z1)
    out_pieces = np.unique(tl[~ins])
    pod = ins & ~np.isin(tl, out_pieces)
    fn = np.cross(verts[tris[:, 1]] - verts[tris[:, 0]], verts[tris[:, 2]] - verts[tris[:, 0]])
    fn = fn / np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12)
    paint = (slots == SLOT["Panel"]) | (slots == SLOT["Door"])
    verts, norms = verts.astype(float).copy(), norms.copy()
    lamps = list(lamps)
    for side in (-1.0, 1.0):
        mine = pod & (np.sign(cen[:, 0]) == side)
        cover = mine & paint & (fn[:, 1] > 0.3) & (fn[:, 2] < -0.3)
        # The bonnet's height where the pod stands, from the paint just outside the box on either side of it.
        near = paint & ~pod & (fn[:, 1] > 0.3) & (cen[:, 2] >= z0) & (cen[:, 2] <= z1)
        inner = near & (side * cen[:, 0] < x0) & (side * cen[:, 0] > x0 - 0.08)
        outer = near & (side * cen[:, 0] > x1) & (side * cen[:, 0] < x1 + 0.08)
        assert cover.sum() >= 6 and inner.sum() >= 3 and outer.sum() >= 3, f"{key}: no pop-up pod on side {side}"
        def bonnet(x, z):
            a, b = np.polyfit(cen[inner, 2], cen[inner, 1], 1), np.polyfit(cen[outer, 2], cen[outer, 1], 1)
            k = (np.abs(x) - x0) / (x1 - x0)
            return (1 - k) * np.polyval(a, z) + k * np.polyval(b, z)
        cz, cy = cen[cover, 2], cen[cover, 1]
        zs = np.linspace(cz.min(), cz.max(), 8)
        slope_bonnet = np.polyfit(zs, bonnet(np.full(8, side * 0.5 * (x0 + x1)), zs), 1)[0]
        turn = math.atan(slope_bonnet) - math.atan(np.polyfit(cz, cy, 1)[0])
        used = np.unique(tris[mine].ravel())
        pv = verts[used]
        hz, hy = cz.min(), cy[np.argmin(cz)]
        c, s = math.cos(turn), math.sin(turn)
        dz, dy = pv[:, 2] - hz, pv[:, 1] - hy
        pv[:, 2], pv[:, 1] = hz + dz * c - dy * s, hy + dz * s + dy * c
        nz, ny = norms[used, 2].astype(float), norms[used, 1].astype(float)
        norms[used, 2] = np.clip(np.round(nz * c - ny * s), -127, 127).astype(np.int8)
        norms[used, 1] = np.clip(np.round(nz * s + ny * c), -127, 127).astype(np.int8)
        verts[used] = pv
        cc = verts[tris[cover]].mean(axis=1)
        lift = float(np.median(bonnet(cc[:, 0], cc[:, 2]) - cc[:, 1])) - 0.003
        verts[used, 1] += lift
        print(f"  {key}: pop-up pod side {side:+.0f}, {int(mine.sum())} triangles turned {math.degrees(turn):.1f} degrees "
              f"about z {hz:.3f}, y {hy:.3f} and raised {lift * 1000:.0f} mm")
        for i, (kind, sd, x, y, z, w, h, raised) in enumerate(lamps):
            if kind == 0 and sd == side:
                lamps[i] = (kind, sd, x, y, z, w, h, max(float(y - h / 2 - bonnet(np.array([x]), np.array([z]))[0]), 0.01))
    return verts, norms, lamps


def bake_one(key, row, root, root2=None):
    parts = select(load(os.path.join(root2 if row.get("batch") == 2 else root, row["folder"]), row), row)
    if SHEETS:
        render_source(key, row)
    # A material named for the model's own badge ("levin_carbody2") is kept under a plain name.
    for p in parts:
        for pattern, plain in row.get("rename", []):
            if re.search(pattern, p.mat):
                p.mat = re.sub(pattern, plain, p.mat)
                p.key = f"{p.obj}|{p.mat}"
    before = sum(len(p.t) for p in parts)
    frame(parts, row)
    parts = [compact(p) for p in parts]
    # One object holding all four wheels is cut into its four quarters, each a tyre object of its own.
    if row.get("quarters"):
        cut = []
        for p in parts:
            if not re.search(row["quarters"], p.key, re.I):
                cut.append(p)
                continue
            c = p.v[p.t].mean(axis=1)
            mid = 0.5 * (p.v[p.t.ravel()].min(axis=0) + p.v[p.t.ravel()].max(axis=0))
            for i, on in enumerate([(c[:, 0] < mid[0]) & (c[:, 2] < mid[2]), (c[:, 0] >= mid[0]) & (c[:, 2] < mid[2]),
                                    (c[:, 0] < mid[0]) & (c[:, 2] >= mid[2]), (c[:, 0] >= mid[0]) & (c[:, 2] >= mid[2])]):
                if on.any():
                    cut.append(Part(f"{p.obj}@q{i}", p.mat, p.v, p.t[on], p.colour))
        parts = [compact(p) for p in cut]
    tyres = tyres_of(parts, row)
    assert len(tyres) == 4, f"{key}: {len(tyres)} tyres"
    parts = cull(parts, row)
    for p in parts:
        if match(row.get("mirror", []), p.key):
            mark(p)
    what, metres, source = row["scale"]
    lo, hi = bounds(parts)
    if what == "length":
        factor = metres / (hi[2] - lo[2])
    else:
        zs = sorted(c[2] for c, s, n in tyres)
        factor = metres / (0.5 * (zs[2] + zs[3]) - 0.5 * (zs[0] + zs[1]))
    for p in parts:
        p.v = p.v * factor
    tyres = [(c * factor, s * factor, n) for c, s, n in tyres]
    if "tyre_size" in row:
        # Some models split a tyre over several objects; the hub is found from the rim and the size is stated.
        w, d = row["tyre_size"]
        tyres = [(c, np.array([w, d, d]), n) for c, s, n in tyres]
    lo, hi = bounds(parts)
    # The road is the tyres' lowest point; the middle of the body is the origin along the car and across it.
    road = min(c[1] - 0.5 * s[1] for c, s, n in tyres)
    shift = np.array([0.5 * (lo[0] + hi[0]), road, 0.5 * (lo[2] + hi[2])])
    for p in parts:
        p.v = p.v - shift
    tyres = [(c - shift, s, n) for c, s, n in tyres]
    if row.get("mirror_trim"):
        # In a pack the mirrors are trim triangles standing out past the paint's width.
        mirrors = []
        paint = [p for p in parts if re.search(row["mirror_trim"][0], p.key)]
        reach = max(float(np.abs(p.v[np.unique(p.t.ravel())][:, 0]).max()) for p in paint)
        for p in parts:
            if re.search(row["mirror_trim"][1], p.key):
                out = np.abs(p.v[p.t].mean(axis=1)[:, 0]) > reach
                if out.any():
                    mirrors.append(mark(Part(p.obj, p.mat, p.v, p.t[out], p.colour)))
                p.t = p.t[~out]
        parts = [compact(p) for p in parts + mirrors if len(p.t)]
    for box, only in row.get("box", []):
        for p in parts:
            if re.search(only, p.key, re.I):
                p.t = p.t[~inside(p, box)]
    # Where a mirror is one with the door skin it stands on, a box takes its faces into a part of their own.
    mirrors = []
    for box, only in row.get("mirror_box", []):
        for p in parts:
            if MIRROR not in p.obj and re.search(only, p.key, re.I):
                on = inside(p, box)
                if on.any():
                    mirrors.append(mark(Part(p.obj, p.mat, p.v, p.t[on], p.colour)))
                p.t = p.t[~on]
    parts = [compact(p) for p in parts + mirrors if len(p.t)]
    # The glass of a mirror the row does not name is the faces of the mirror that look back along the car.
    if not row.get("mirror_glass"):
        halves = []
        for p in parts:
            if MIRROR not in p.obj:
                halves.append(p)
                continue
            a, b, c = (p.v[p.t[:, i]] for i in range(3))
            n = np.cross(b - a, c - a)
            back = n[:, 2] < MIRROR_FACING * np.maximum(np.linalg.norm(n, axis=1), 1e-12)
            for obj, on in ((p.obj + "@glass", back), (p.obj, ~back)):
                if on.any():
                    halves.append(Part(obj, p.mat, p.v, p.t[on], p.colour))
        parts = halves
    # An object that is a lens at each end (the van's clear lenses, head lamps and reversing lamps) is cut at the middle,
    # each half named for its end, so a slot rule can take them apart.
    for pattern in row.get("split", []):
        halves = []
        for p in parts:
            if not re.search(pattern, p.key, re.I):
                halves.append(p)
                continue
            along = p.v[p.t].mean(axis=1)[:, 2]
            for end, on in (("front", along > 0), ("rear", along <= 0)):
                if on.any():
                    halves.append(Part(p.obj, f"{p.mat}@{end}", p.v, p.t[on], p.colour))
        parts = halves
    # A slot that depends on where on the car a face is: trim at the two ends of the car is bumper, the rest grille.
    lo, hi = bounds(parts)
    for pattern, share in row.get("ends", []):
        halves = []
        for p in parts:
            if not re.search(pattern, p.key, re.I):
                halves.append(p)
                continue
            along = np.abs(p.v[p.t].mean(axis=1)[:, 2] - 0.5 * (lo[2] + hi[2])) / (0.5 * (hi[2] - lo[2]))
            for name, on in (("end", along > 1.0 - share), ("mid", along <= 1.0 - share)):
                if on.any():
                    halves.append(Part(p.obj, f"{p.mat}@{name}", p.v, p.t[on], p.colour))
        parts = halves
    # Dark trim that faces up and lies low is a load floor or a bed's liner, not a grille: it is the Floor.
    if row.get("load_floor"):
        pattern, height = row["load_floor"]
        halves = []
        for p in parts:
            if not re.search(pattern, p.key, re.I):
                halves.append(p)
                continue
            a, b, c = (p.v[p.t[:, i]] for i in range(3))
            n = np.cross(b - a, c - a)
            up = (n[:, 1] > 0.7 * np.linalg.norm(n, axis=1)) & (p.v[p.t].mean(axis=1)[:, 1] < height * hi[1])
            for name, on in (("load", up), ("rest", ~up)):
                if on.any():
                    halves.append(Part(p.obj, f"{p.mat}@{name}", p.v, p.t[on], p.colour))
        parts = halves
    parts = [compact(p) for p in parts if len(p.t)]
    lo, hi = bounds(parts)
    mlo, mhi = lo, hi
    zf = sorted(c[2] for c, s, n in tyres)
    front, rear = 0.5 * (zf[2] + zf[3]), 0.5 * (zf[0] + zf[1])
    hub = float(np.mean([c[1] for c, s, n in tyres]))
    radius = float(np.mean([0.5 * max(s[1], s[2]) for c, s, n in tyres]))
    section = float(np.mean([s[0] for c, s, n in tyres]))
    track = 2.0 * float(np.mean([abs(c[0]) for c, s, n in tyres]))
    figures = dict(length=float(hi[2] - lo[2]), width=float(mhi[0] - mlo[0]), height=float(hi[1]), wheelbase=float(front - rear))
    bins = {}
    for p in parts:
        end = float(p.v[np.unique(p.t.ravel())][:, 2].mean())
        if MIRROR in p.obj and (p.obj.endswith("@glass") or match(row.get("mirror_glass", []), p.key)):
            bins.setdefault("MirrorGlass", []).append(p)
            continue
        for slot, pattern, *where in row["slots"]:
            # A rule may name the end of the car it applies to: the same lens material is a head lamp in front, a tail lamp behind.
            if where and (end > 0) != (where[0] == "front"):
                continue
            if re.search(pattern, p.key, re.I):
                # A mirror's dark housing is trim of its own budget, so ten thousand faces of it do not starve the grille.
                bins.setdefault("Trim" if slot == "Grille" and MIRROR in p.obj else slot, []).append(p)
                break
    # The Cadillac's objects are all prefixed with the model's own name ("cadillac.001_Circle.007"), a prefix on its
    # chrome, paint and tyres alike and no mark; it is taken off before the names are checked and kept.
    names = sorted({re.sub(r"^cadillac(\.\d+)?_", "", p.key) for ps in bins.values() for p in ps})
    for n in names:
        words = {w.lower() for w in re.findall(r"[A-Za-z]+", re.sub(r"([a-z])([A-Z])", r"\1 \2", n))}
        assert not words & set(MAKER), f"{key}: a maker's word survives in {n}"
    sizes = {s: sum(len(p.t) for p in ps) for s, ps in bins.items()}
    paint = sum(sizes[s] for s in bins if BUDGET[s] == 0)
    geo = []
    spent = 0
    # The fixed slots go first: a lattice does not always reduce to its budget, and the paint takes what is left.
    for slot in sorted(bins, key=lambda s: BUDGET[s] == 0):
        ps = [p for p in bins[slot] if not match(row.get("whole", []), p.key)]
        kept_whole = [p for p in bins[slot] if match(row.get("whole", []), p.key)]
        if kept_whole:
            # Small pieces that a collapse would turn into wedges (a hood vent's louvres) are kept as they are.
            wv = np.concatenate([p.v for p in kept_whole])
            wo = np.cumsum([0] + [len(p.v) for p in kept_whole])[:-1]
            wt = np.concatenate([p.t + o for p, o in zip(kept_whole, wo)])
            geo.append((slot, reduce_mesh(wv, wt, 10 ** 9)))
            spent += len(wt)
        if not ps:
            continue
        v = np.concatenate([p.v for p in ps])
        offs = np.cumsum([0] + [len(p.v) for p in ps])[:-1]
        t = np.concatenate([p.t + o for p, o in zip(ps, offs)])
        target = BUDGET[slot] if BUDGET[slot] > 0 else int((MAX_TRIANGLES - spent) * 0.93 * sizes[slot] / max(paint, 1))
        if slot in ("Bumper", "Grille"):
            t, gone, pieces = drop_threads(v, t)
            print(f"  {key} {slot}: {gone} of {pieces} pieces are threads; {len(t)} triangles left")
        rv, rt, rn = reduce_mesh(v, t, max(target, 50))
        if slot in ("Grille", "Bumper", "Interior", "Trim") and not row.get("low_poly"):
            # Collapsing thin trim leaves long slivers that read as black spikes; a long, thin triangle is dropped.
            e = [np.linalg.norm(rv[rt[:, a]] - rv[rt[:, b]], axis=1) for a, b in ((0, 1), (1, 2), (2, 0))]
            longest = np.maximum(np.maximum(e[0], e[1]), e[2])
            area = 0.5 * np.linalg.norm(np.cross(rv[rt[:, 1]] - rv[rt[:, 0]], rv[rt[:, 2]] - rv[rt[:, 0]]), axis=1)
            keep = ~((longest > 0.4) | ((longest > 0.2) & (area < 0.1 * longest * longest)))
            # Trim a collapse thinned to under ALTITUDE across is under a pixel at any distance the game draws a car from
            # and reflects the sky alone, a speck: it goes too (the interior's seats keep theirs, and a mirror's housing, made
            # of small faces all over, would be left in holes).
            alt = 2.0 * area / np.maximum(longest, 1e-9)
            thin = (alt < ALTITUDE) & (slot not in ("Interior", "Trim"))
            print(f"  {key} {slot}: after the collapse {len(rt)} triangles, {int((alt < 0.005).sum())} under 5 mm across, "
                  f"{int((~keep).sum())} slivers and {int((thin & keep).sum())} specks dropped")
            keep &= ~thin
            rt, rn = rt[keep], rn[keep]
        geo.append((slot, (rv, rt, rn)))
        if BUDGET[slot] > 0:
            spent += len(geo[-1][1][1])
        else:
            paint -= sizes[slot]
            spent += len(geo[-1][1][1])
        print(f"  {key} {slot}: {sizes[slot]} -> {len(geo[-1][1][1])}")
    verts, norms, tris, slots = pack(geo)
    # The game draws its own wheel in each arch; what is left of the model's wheel well inside a tyre's cylinder goes.
    cen = verts[tris].mean(axis=1)
    cut = np.zeros(len(tris), dtype=bool)
    for z in (front, rear):
        for side in (-1.0, 1.0):
            radial = np.hypot(cen[:, 1] - hub, cen[:, 2] - z)
            cut |= (radial < radius * 0.97) & (np.abs(cen[:, 0] - side * track / 2.0) < section / 2.0 * 0.97)
    if cut.any():
        print(f"  {key}: {int(cut.sum())} triangles inside a tyre's cylinder taken out")
        tris, slots = tris[~cut], slots[~cut]
        used = np.unique(tris.ravel())
        remap = np.full(len(verts), -1, dtype=np.int64)
        remap[used] = np.arange(len(used))
        verts, norms, tris = verts[used], norms[used], remap[tris]
    # The dark lining of a wheel arch (liner, splash guard, flap) shows from outside as black patches where the baked
    # fender is thin; the game's own wheel stands in an arch of paint, so dark trim in the ring above a tyre goes.
    cen = verts[tris].mean(axis=1)
    liner = np.zeros(len(tris), dtype=bool)
    dark = np.isin(slots, [SLOT["Grille"], SLOT["Floor"]])
    if row.get("low_poly"):
        # A low-poly car's arch is one dark skin and nothing behind it: taking it out leaves a hole to the road.
        dark[:] = False
    for z in (front, rear):
        radial = np.hypot(cen[:, 1] - hub, cen[:, 2] - z)
        liner |= dark & (radial < radius * 1.45) & (cen[:, 1] > hub - 0.1 * radius)
        # Interior trim right at the wheel's side of the arch (its inner skin, a seat well) is the same lining.
        side = (np.abs(cen[:, 0]) > 0.8 * track / 2.0) & (cen[:, 1] < hub + radius)
        liner |= (slots == SLOT["Interior"]) & side & (radial < radius * 1.45) & (cen[:, 1] > hub - 0.1 * radius)
    if liner.any():
        print(f"  {key}: {int(liner.sum())} dark triangles lining a wheel arch taken out")
        tris, slots = tris[~liner], slots[~liner]
        used = np.unique(tris.ravel())
        remap = np.full(len(verts), -1, dtype=np.int64)
        remap[used] = np.arange(len(used))
        verts, norms, tris = verts[used], norms[used], remap[tris]
    fn = np.cross(verts[tris[:, 1]] - verts[tris[:, 0]], verts[tris[:, 2]] - verts[tris[:, 0]])
    fn = fn / np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-9)
    glass = (slots == SLOT["Glass"]) & (np.abs(fn[:, 0]) > 0.6)
    gv = verts[tris[glass].ravel()]
    body = (slots == SLOT["Panel"]) | (slots == SLOT["Door"])
    cabin = (float(gv[:, 2].max()), float(gv[:, 2].min()), float(gv[:, 1].min()),
             float(max(0.15, verts[tris[body].ravel()][:, 1].min())))
    lamps = [(*l, 0.0) for l in lamps_of(verts, tris, slots, figures["length"])]
    if row.get("popups"):
        verts, norms, lamps = close_popups(key, verts, norms, tris, slots, lamps, row["popups"])
    # A lamp's slot can hold more than its lit face (a housing running down the corner, a trim strip): what lies outside
    # the box the lamp is given, with a margin, is not a lamp and stays out of the lamp slots.
    cen = verts[tris].mean(axis=1)
    stray = np.zeros(len(tris), dtype=bool)
    for kind, name in ((0, "HeadLamp"), (1, "TailLamp"), (2, "Indicator")):
        on = slots == SLOT[name]
        for k, side, x, y, z, w, h, raised in lamps:
            if k != kind:
                continue
            near = on & (np.sign(cen[:, 0]) == side) & (np.sign(cen[:, 2]) == np.sign(z)) & (np.abs(cen[:, 2]) > 0.8 * figures["length"] / 2)
            stray |= near & ((np.abs(cen[:, 1] - y) > h / 2 + 0.04) | (np.abs(cen[:, 0] - x) > w / 2 + 0.04))
    if stray.any():
        print(f"  {key}: {int(stray.sum())} lamp triangles outside their lamp's box taken out")
        tris, slots = tris[~stray], slots[~stray]
    print(f"  {key}: {before} -> {len(tris)} triangles, {len(verts)} vertices, {figures}, scale {factor:.4f} by {what} ({source})")
    car = dict(name=key, figures=figures, axles=(float(front), float(rear), hub, radius), tyre=(section, track), cabin=cabin,
                verts=verts, norms=norms, tris=tris, slots=slots, lamps=lamps, names=names)
    if SHEETS:
        render_baked(car)
    return car


def write(cars, path):
    out = bytearray(b"OFPV" + struct.pack("<II", VERSION, len(cars)))
    for c in cars:
        nm = c["name"].encode("ascii")
        f = c["figures"]
        out += struct.pack("<B", len(nm)) + nm
        out += struct.pack("<4f", f["length"], f["width"], f["height"], f["wheelbase"])
        out += struct.pack("<4f", *c["axles"])
        out += struct.pack("<2f", *c["tyre"])
        out += struct.pack("<4f", *c["cabin"])
        v = c["verts"]
        lo, hi = v.min(axis=0), v.max(axis=0)
        mid = 0.5 * (lo + hi)
        step = float(max((hi - lo).max() * 0.5, 1e-6) / 32767.0)
        out += struct.pack("<3ff", *mid, step)
        q = np.clip(np.round((v - mid) / step), -32767, 32767).astype("<i2")
        assert len(v) < 65536, "a car has more vertices than a uint16 holds"
        out += struct.pack("<I", len(v)) + q.tobytes() + c["norms"].astype("i1").tobytes()
        out += struct.pack("<I", len(c["tris"])) + c["tris"].astype("<u2").tobytes() + c["slots"].tobytes()
        out += struct.pack("<B", len(c["lamps"]))
        for kind, side, x, y, z, w, h, raised in c["lamps"]:
            out += struct.pack("<Bb6f", kind, side, x, y, z, w, h, raised)
    raw = path + ".raw"
    with open(raw, "wb") as fh:
        fh.write(out)
    subprocess.run(["brotli", "-f", "-q", "11", "-w", "24", "-o", path, raw], check=True)
    os.remove(raw)
    print(f"wrote {path}: {os.path.getsize(path)} bytes ({len(out)} raw)")

SHEETS = None
COLOURS = {"Panel": (0.15, 0.35, 0.8), "Door": (0.25, 0.5, 0.9), "Glass": (0.55, 0.85, 0.95), "Roof": (0.1, 0.3, 0.7),
           "Floor": (0.25, 0.25, 0.25), "Bumper": (0.85, 0.85, 0.85), "Grille": (0.05, 0.05, 0.05), "HeadLamp": (1.0, 0.95, 0.4),
           "TailLamp": (0.9, 0.1, 0.1), "Stripe": (1, 1, 1), "Interior": (0.8, 0.45, 0.15), "Indicator": (1.0, 0.6, 0.0),
           "Chrome": (0.9, 0.9, 0.95), "Rubber": (0.1, 0.1, 0.1), "MirrorGlass": (0.7, 0.9, 1.0), "Plate": (0.95, 0.95, 0.8),
           "Trim": (0.15, 0.15, 0.15)}
# Six views of a car, each a direction (right, up, forward) from the car and how far away, in lengths of its diagonal: the
# side, both three-quarters, then the front and the back close enough to read what is on them.
VIEWS = [((1.0, 0.12, 0.0), 1.25), ((0.8, 0.4, 0.8), 1.25), ((0.8, 0.4, -0.8), 1.25),
         ((0.0, 0.25, 1.0), 0.75), ((0.0, 0.25, -1.0), 0.75), ((1.0, 0.1, 0.9), 0.75)]


def render_sheet(path, basis):
    """Renders the scene from four sides into one picture; `basis` rows are the car's right, up and forward in its frame."""
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.render.resolution_x, sc.render.resolution_y = 720, 450
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sh = sc.display.shading
    sh.light, sh.color_type, sh.show_backface_culling = "STUDIO", "MATERIAL", True
    w = bpy.data.worlds.new("w")
    w.color = (0.72, 0.72, 0.72)
    sc.world = w
    pts = np.array([o.matrix_world @ Vector(c) for o in sc.objects if o.type == "MESH" for c in o.bound_box])
    lo, hi = pts.min(axis=0), pts.max(axis=0)
    centre, size = 0.5 * (lo + hi), float(np.linalg.norm(hi - lo))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.lens = 50
    cam.data.clip_end = 1000
    tiles = []
    for i, (d, far) in enumerate(VIEWS):
        world = np.array(d) @ basis
        world = world / np.linalg.norm(world)
        cam.location = Vector(centre + world * size * far)
        cam.rotation_euler = (Vector(centre) - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = path + f".{i}.png"
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(sc.render.filepath)
        px = np.empty(len(img.pixels), dtype=np.float32)
        img.pixels.foreach_get(px)
        tiles.append(px.reshape(450, 720, 4))
        bpy.data.images.remove(img)
        os.remove(sc.render.filepath)
    sheet = np.concatenate([np.concatenate(tiles[:3], axis=1), np.concatenate(tiles[3:], axis=1)], axis=0).astype(np.float32)
    out = bpy.data.images.new("sheet", 2160, 900)
    out.pixels.foreach_set(sheet.ravel())
    out.filepath_raw = path
    out.file_format = "PNG"
    out.save()


def render_source(key, row):
    f = np.array(row["forward"], dtype=float)
    f = f / np.linalg.norm(f)
    up = np.array([0.0, 0.0, 1.0])
    render_sheet(os.path.join(SHEETS, f"before_{key}.png"), np.array([np.cross(f, up), up, f]))


def render_baked(car):
    """The baked car in Blender's own frame (z up, facing +y), its wheels as discs where the bake put them."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    swap = lambda a: np.asarray(a)[..., [0, 2, 1]]
    for slot in sorted(set(car["slots"].tolist())):
        t = car["tris"][car["slots"] == slot]
        used, inv = np.unique(t.ravel(), return_inverse=True)
        me = bpy.data.meshes.new(SLOTS[slot])
        me.from_pydata(swap(car["verts"][used]).tolist(), [], inv.reshape(-1, 3)[:, [0, 2, 1]].tolist())
        mat = bpy.data.materials.new(SLOTS[slot])
        mat.diffuse_color = (*COLOURS[SLOTS[slot]], 1.0)
        me.materials.append(mat)
        bpy.context.scene.collection.objects.link(bpy.data.objects.new(SLOTS[slot], me))
        for p in me.polygons:
            p.use_smooth = True
    ax = car["axles"]
    for z in (ax[0], ax[1]):
        for side in (-1, 1):
            bpy.ops.mesh.primitive_cylinder_add(radius=ax[3], depth=car["tyre"][0], rotation=(0, math.pi / 2, 0),
                                                location=(side * car["tyre"][1] / 2, z, ax[2]))
            m = bpy.data.materials.new("tyre")
            m.diffuse_color = (0.02, 0.02, 0.02, 1.0)
            bpy.context.object.data.materials.append(m)
    render_sheet(os.path.join(SHEETS, f"after_{car['name']}.png"), np.array([[1.0, 0, 0], [0, 0, 1.0], [0, 1.0, 0]]))


def main():
    global SHEETS
    a = parse()
    SHEETS = a.sheets
    root = os.path.expanduser(a.models)
    cars = []
    for key, row in MODELS.items():
        if a.only and a.only != key:
            continue
        cars.append(bake_one(key, row, root, os.path.expanduser(a.models2) if a.models2 else None))
    if not a.no_write and not a.only:
        write(cars, OUT)
        # What is kept of each model by name (object|material), for the tests that look for a maker's mark.
        with open(NAMES, "w") as f:
            for c in cars:
                for n in c["names"]:
                    f.write(f"{c['name']}\t{n}\n")


import re  # noqa: E402

main()
