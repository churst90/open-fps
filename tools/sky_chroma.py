#!/usr/bin/env python3
"""Make OpenFPS.Graphics/SkyChroma.cs: the clear sky's colour from a physical reference (docs/GRAPHICS.md, "Sky colour").

    tools/sky_chroma.py > OpenFPS.Graphics/SkyChroma.cs

Preetham, Shirley and Smits (1999) fit luminance well but draw the chromaticity too saturated, and too warm toward the
horizon at a sun a few tens of degrees up (Hosek and Wilkie, 2012, make the same complaint). The reference here is a
clear atmosphere integrated by ray marching, in the three wavelengths and the air the sun's own colour is made in
(Sunlight.Color): Rayleigh scattering (the formula of Sunlight.RayleighOpticalDepth, scale height 1/0.104 km), the haze of
turbidity 2.5 (optical depth (T-1) times the molecules', Angstrom exponent 1.3, Henyey-Greenstein with g 0.7, scale height
1/0.657 km; Garstang 1986), the ozone layer's Chappuis absorption (300 Dobson units, tent-shaped about 25 km), a
lambertian ground of albedo 0.15, single scattering and a second order over a sphere of directions, and the orders above
as a geometric series of ratio 0.35 (about the third order's share of the second in a Rayleigh atmosphere). What is kept
is the colour at luminance 1; the luminance stays Preetham's.

The table is by sun height, view height and the angle between the view's and the sun's bearings (the sun is in the
plane). Pure python, a few minutes on 4 processes.
"""
import math, sys
from multiprocessing import Pool

RE = 6371e3
HR = 1000 / 0.104
HM = 1000 / 0.657
T = 2.5
LAM = [0.600, 0.550, 0.450]
G = 0.7
O3 = [0.043, 0.027, 0.0057]   # optical depth of 300 DU at the three wavelengths (Chappuis band)
RHO = 0.15
HIGHER = 0.35

SUN = [0, 2, 5, 10, 15, 20, 30, 45, 60, 90]
VIEW = [0.5, 3, 8, 15, 30, 50, 75, 90]
AZ = [0, 20, 45, 90, 135, 180]


def tau_r(l):
    i = 1 / (l * l)
    return 0.008569 * i * i * (1 + 0.0113 * i + 0.00013 * i * i)


BR = [tau_r(l) / HR for l in LAM]
BM = [(T - 1) * tau_r(0.55) * (l / 0.55) ** -1.3 / HM for l in LAM]


def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def add(p, d, s): return (p[0] + d[0] * s, p[1] + d[1] * s, p[2] + d[2] * s)
def o3(h): return max(0.0, 1 - abs(h - 25e3) / 15e3) / 15e3
def pr(c): return 3 / (16 * math.pi) * (1 + c * c)
def pm(c): return (1 - G * G) / (4 * math.pi * (1 + G * G - 2 * G * c) ** 1.5)


def tau_path(p, d, length, n):
    ds = length / n
    t = [0.0, 0.0, 0.0]
    for k in range(n):
        q = add(p, d, ds * (k + .5))
        h = max(math.sqrt(dot(q, q)) - RE, 0.0)
        r, m, o = math.exp(-h / HR), math.exp(-h / HM), o3(h)
        for c in range(3):
            t[c] += (BR[c] * r + BM[c] * m + O3[c] * o) * ds
    return t


def top(p, d, h=80e3):
    b = dot(p, d)
    return -b + math.sqrt(b * b - (dot(p, p) - (RE + h) ** 2))


def ground(p, d):
    b = dot(p, d)
    disc = b * b - (dot(p, p) - RE * RE)
    if disc < 0: return None
    t = -b - math.sqrt(disc)
    return t if t > 0 else None


def sun_through(p, sd):
    if ground(p, sd): return [0.0, 0.0, 0.0]
    return [math.exp(-x) for x in tau_path(p, sd, top(p, sd), 10)]


def l1(p, d, sd, n):
    th = ground(p, d)
    length = top(p, d) if th is None else th
    out = [0.0, 0.0, 0.0]
    cos = dot(d, sd)
    prev = 0.0
    for k in range(n):
        s = length * ((k + 1) / n) ** 2
        ds = s - prev
        mid = prev + ds / 2
        prev = s
        q = add(p, d, mid)
        h = max(math.sqrt(dot(q, q)) - RE, 0.0)
        r, m = math.exp(-h / HR), math.exp(-h / HM)
        tv, ts = tau_path(p, d, mid, 4), sun_through(q, sd)
        for c in range(3):
            out[c] += (BR[c] * r * pr(cos) + BM[c] * m * pm(cos)) * math.exp(-tv[c]) * ts[c] * ds
    if th is not None:
        q = add(p, d, th)
        mu = dot((q[0] / RE, q[1] / RE, q[2] / RE), sd)
        if mu > 0:
            ts, tv = sun_through(q, sd), tau_path(p, d, th, 6)
            for c in range(3):
                out[c] += RHO * mu * ts[c] / math.pi * math.exp(-tv[c])
    return out


def sphere(nel, naz):
    res = []
    for i in range(nel):
        mu = -1 + 2 * (i + .5) / nel
        s = math.sqrt(1 - mu * mu)
        for j in range(naz):
            a = 2 * math.pi * (j + .5) / naz
            res.append(((s * math.cos(a), mu, s * math.sin(a)), 4 * math.pi / (nel * naz)))
    return res


DIRS = sphere(10, 14)


def l2(eye, v, sd, n=14):
    length = top(eye, v)
    out = [0.0, 0.0, 0.0]
    prev = 0.0
    for k in range(n):
        s = length * ((k + 1) / n) ** 2.2
        ds = s - prev
        mid = prev + ds / 2
        prev = s
        q = add(eye, v, mid)
        h = math.sqrt(dot(q, q)) - RE
        r, m = math.exp(-h / HR), math.exp(-h / HM)
        tv = tau_path(eye, v, mid, 4)
        src = [0.0, 0.0, 0.0]
        for w, dw in DIRS:
            a = l1(q, w, sd, 10)
            cos = dot(w, v)
            for c in range(3):
                src[c] += a[c] * (BR[c] * r * pr(cos) + BM[c] * m * pm(cos)) * dw
        for c in range(3):
            out[c] += src[c] * math.exp(-tv[c]) * ds
    return out


def colour(job):
    sun, view, az = job
    e = math.radians(sun)
    sd = (math.cos(e), math.sin(e), 0.0)
    eye = (0.0, RE + 1.7, 0.0)
    vr, a = math.radians(view), math.radians(az)
    v = (math.cos(vr) * math.cos(a), math.sin(vr), math.cos(vr) * math.sin(a))
    one, two = l1(eye, v, sd, 40), l2(eye, v, sd)
    t = [one[c] + two[c] / (1 - HIGHER) for c in range(3)]
    l = .2126 * t[0] + .7152 * t[1] + .0722 * t[2]
    return [x / l for x in t]


def main():
    jobs = [(s, v, a) for s in SUN for v in VIEW for a in AZ]
    with Pool(4) as pool:
        results = pool.map(colour, jobs, chunksize=4)
    out = sys.stdout
    out.write("// Generated by tools/sky_chroma.py; do not edit by hand (docs/GRAPHICS.md, \"Sky colour\").\n")
    out.write("namespace OpenFPS.Graphics;\n\n")
    out.write("public static partial class SkyChroma\n{\n")
    out.write("    internal static readonly float[] SunHeights = { %s };\n" % ", ".join("%gf" % s for s in SUN))
    out.write("    internal static readonly float[] ViewHeights = { %s };\n" % ", ".join("%gf" % s for s in VIEW))
    out.write("    internal static readonly float[] Bearings = { %s };\n\n" % ", ".join("%gf" % s for s in AZ))
    out.write("    /// <summary>Linear sRGB at luminance 1, by sun height, view height and bearing from the sun, three each, in thousandths.</summary>\n")
    out.write("    internal static readonly short[] Table =\n    {\n")
    i = 0
    for s in SUN:
        for v in VIEW:
            row = []
            for a in AZ:
                row.append("%d, %d, %d" % tuple(round(x * 1000) for x in results[i]))
                i += 1
            out.write("        // sun %g, view %g\n        %s,\n" % (s, v, ",\n        ".join(row)))
    out.write("    };\n}\n")


if __name__ == "__main__":
    main()
