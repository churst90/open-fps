using System.Numerics;

namespace OpenFPS.Graphics;

public static partial class Wheels
{
    internal sealed partial record Geometry
    {
        /// <summary>How a style's count is read off its geometry: spokes covering a circle, openings left in it, or the
        /// ends of thin parts clustering by angle on a band of radii.</summary>
        internal enum Probe { Covered, Open, Ends }

        /// <summary>What a style declares: its count of spokes, slots, ribs or nuts, and where to look, in fractions of
        /// the rim's radius (<paramref name="High"/> only for <see cref="Probe.Ends"/>).</summary>
        internal readonly record struct Layout(int Count, float Low, float High, Probe How);

        /// <summary>The count a style of rim declares, for the tests; null for the three older ones.</summary>
        internal static Layout? LayoutOf(RimKind kind) => kind switch
        {
            RimKind.Rally => new(10, 0.60f, 0f, Probe.Open),
            RimKind.Mag5 => new(5, 0.60f, 0f, Probe.Covered),
            RimKind.Slot5 => new(5, 0.57f, 0f, Probe.Open),
            RimKind.DogDish => new(0, 0.80f, 0f, Probe.Open),
            RimKind.Cover => new(48, 0.68f, 0.72f, Probe.Ends),
            RimKind.Mesh => new(24, 0.86f, 0.95f, Probe.Ends),
            RimKind.Spoke10 => new(10, 0.60f, 0f, Probe.Covered),
            RimKind.Split5 => new(10, 0.78f, 0f, Probe.Covered),
            RimKind.Wire => new(36, 0.915f, 0.945f, Probe.Ends),
            RimKind.Lug8 => new(8, 0.37f, 0.52f, Probe.Ends),
            RimKind.BikeSpoke => new(32, 0.928f, 0.945f, Probe.Ends),
            RimKind.MotoCast => new(3, 0.60f, 0f, Probe.Covered),
            RimKind.MotoWire => new(36, 0.928f, 0.945f, Probe.Ends),
            RimKind.Budd => new(5, 0.74f, 0f, Probe.Open),
            _ => null,
        };

        /// <summary>
        /// One side of a styled rim, measured out from the wheel's middle plane: x is how far out, a magnitude, and
        /// <c>S</c> the side's sign. Everything is a flat piece with its normal taken from its own corners and turned
        /// to face the way it is meant to be seen, so no piece can be inside out. The metal is the face's paint, the
        /// trim the bright second finish, the tyre's mesh the dark rubber a well's floor shows through the openings.
        /// </summary>
        private sealed class Styled(Builder tyre, Builder metal, Builder trim, float side, float half, float rim)
        {
            private readonly Builder _tyre = tyre, _metal = metal, _trim = trim;
            private readonly float _s = side, _h = half, _r = rim;

            private Vector3 Out => new(_s, 0f, 0f);
            private Vector3 P(float x, float r, float a) => new(_s * x, r * MathF.Cos(a), r * MathF.Sin(a));
            private Vector3 Q(float x, Vector2 yz) => new(_s * x, yz.X, yz.Y);
            private static Vector2 Y(float r, float a) => new(r * MathF.Cos(a), r * MathF.Sin(a));
            private static float Pitch(int n) => 2f * MathF.PI / n;

            // How deep a spoked face's well is, m: as the cast wheel's, so the styles sit alike under a car.
            private float Deep => MathF.Min(0.045f, _h * 0.8f);

            public void Draw(RimKind kind)
            {
                switch (kind)
                {
                    case RimKind.Rally: Rally(); break;
                    case RimKind.Mag5: Spokes(5, 0.26f, 0.10f, 0.05f, 0.88f, true); break;
                    case RimKind.Slot5: Slot5(); break;
                    case RimKind.DogDish: DogDish(); break;
                    case RimKind.Cover: Cover(); break;
                    case RimKind.Mesh: Mesh(); break;
                    case RimKind.Spoke10: Spoke10(); break;
                    case RimKind.Split5: Split5(); break;
                    case RimKind.Wire: Wire(); break;
                    case RimKind.Lug8: Lug8(); break;
                    case RimKind.BikeSpoke: Laced(16, 0.07f, 0.04f, 0.0033f); break;
                    case RimKind.MotoCast: Spokes(3, 0.30f, 0.14f, 0.09f, 0.90f, false); break;
                    case RimKind.MotoWire: Laced(18, 0.20f, 0.20f, 0.006f); break;
                    case RimKind.Budd: Budd(); break;
                }
            }

            // Rally: a pressed steel face with a ring of ten rectangular slots, a bright trim ring at the lip and a
            // small domed cap.
            private void Rally()
            {
                float dish = 0.12f * _h, face = _h - dish, lip = 0.88f * _r;
                Lip(_trim, lip, face, _metal);
                Floor(face);
                SlotBand(_metal, face, 0.22f * _r, lip, 10, 0f, 0.60f * _r, 0.18f * _r, 0.08f, false);
                Cap(_trim, new Vector2(0f, 0f), 0.22f * _r, face, 0.9f * dish, 24);
            }

            // Slot5: a flat disc face with five oval slots and a low hub dome, one finish all over.
            private void Slot5()
            {
                float dish = 0.14f * _h, face = _h - dish, lip = 0.90f * _r;
                Lip(_metal, lip, face, _metal);
                Floor(face);
                SlotBand(_metal, face, 0.20f * _r, lip, 5, 0f, 0.57f * _r, 0.25f * _r, 0.30f, true);
                Cap(_metal, new Vector2(0f, 0f), 0.20f * _r, face, dish, 24);
            }

            // DogDish: a plain pressed steel face, no holes, with a stamped ridge and a small domed chrome cap.
            private void DogDish()
            {
                float dish = 0.10f * _h, face = _h - dish, lip = 0.92f * _r;
                Lip(_metal, lip, face, _metal);
                Disc(_metal, face, 0.47f * _r, lip);
                Revolve(_metal, default, Sides, new[]
                {
                    (0.72f * _r, face), (0.705f * _r, face + 0.35f * dish), (0.645f * _r, face + 0.35f * dish), (0.63f * _r, face),
                });
                Cap(_trim, default, 0.48f * _r, face, 0.85f * dish, 24);
            }

            // Cover: a shallow dish over the whole face with a raised centre and fine radial ribs.
            private void Cover()
            {
                float dish = 0.15f * _h, face = _h - dish;
                Revolve(_metal, default, Sides, new[]
                {
                    (0.995f * _r, _h), (0.96f * _r, _h - 0.15f * dish), (0.90f * _r, _h - 0.55f * dish), (0.78f * _r, face),
                    (0.34f * _r, face), (0.30f * _r, face + 0.25f * dish), (0.22f * _r, face + 0.7f * dish),
                    (0.12f * _r, face + 0.95f * dish), (0f, face + dish),
                });
                float rib = 0.2f * dish;
                for (int k = 0; k < 48; k++)
                {
                    float a = k * Pitch(48);
                    Strip(_metal, face + rib, Y(0.34f * _r, a), face + rib, Y(0.70f * _r, a), 0.011f * _r, 0.011f * _r, rib, false);
                }
            }

            // Mesh: two sets of broad bars crossing in a lattice from a small hub to a deep polished lip.
            private void Mesh()
            {
                float floor = _h - MathF.Min(0.07f, _h * 0.8f), hubTop = _h - 0.01f, hub = 0.24f * _r;
                Lip(_trim, 0.82f * _r, floor, _trim);
                Disc(_tyre, floor, 0f, _r);
                Wall(_metal, hub, floor, hubTop, false);
                Disc(_metal, hubTop, 0f, hub);
                Cap(_trim, default, 0.12f * _r, hubTop, 0.004f, 16);
                const int N = 24;
                for (int i = 0; i < N; i++)
                {
                    float e = i * Pitch(N), s = i % 2 == 0 ? 1f : -1f;
                    // The two sets stand 1.5 mm apart so where they cross neither hides the other's edge.
                    float x = hubTop + 0.002f + (i % 2 == 0 ? 0f : 0.0015f);
                    Strip(_metal, x, Y(0.22f * _r, e + s * 0.55f), x, Y(0.90f * _r, e), 0.026f * _r, 0.026f * _r, x - floor, false);
                }
            }

            // Spoke10: five pairs of spokes, each pair two parallel bars a hand apart, over a boss.
            private void Spoke10()
            {
                float floor = _h - Deep, hubTop = _h - 0.006f, hub = 0.26f * _r, lip = 0.90f * _r;
                Lip(_metal, lip, floor, _metal);
                Disc(_tyre, floor, 0f, _r);
                Wall(_metal, hub, floor, hubTop, false);
                Disc(_metal, hubTop, 0f, hub);
                Cap(_metal, default, 0.12f * _r, hubTop, 0.004f, 16);
                float x = hubTop + 0.003f;
                for (int k = 0; k < 5; k++)
                {
                    float a = k * Pitch(5);
                    var lateral = new Vector2(-MathF.Sin(a), MathF.Cos(a));
                    foreach (float off in new[] { -0.075f, 0.075f })
                        Strip(_metal, x, Y(0.22f * _r, a) + lateral * (off * _r), x, Y(0.92f * _r, a) + lateral * (off * 1.3f * _r),
                              0.036f * _r, 0.046f * _r, x - floor, false);
                }
            }

            // Split5: five spokes, each forking in two towards the lip.
            private void Split5()
            {
                float floor = _h - Deep, hubTop = _h - 0.006f, hub = 0.26f * _r, lip = 0.90f * _r;
                Lip(_metal, lip, floor, _metal);
                Disc(_tyre, floor, 0f, _r);
                Wall(_metal, hub, floor, hubTop, false);
                Disc(_metal, hubTop, 0f, hub);
                Cap(_metal, default, 0.12f * _r, hubTop, 0.004f, 16);
                float x = hubTop + 0.003f;
                for (int k = 0; k < 5; k++)
                {
                    float a = k * Pitch(5);
                    var lateral = new Vector2(-MathF.Sin(a), MathF.Cos(a));
                    Strip(_metal, x, Y(0.22f * _r, a), x, Y(0.48f * _r, a), 0.085f * _r, 0.07f * _r, x - floor, false);
                    foreach (float s in new[] { -1f, 1f })
                        Strip(_metal, x, Y(0.46f * _r, a) + lateral * (s * 0.035f * _r), x, Y(0.92f * _r, a + s * 0.19f),
                              0.05f * _r, 0.052f * _r, x - floor, false);
                }
            }

            // Mag5 and the motorcycle's three-spoke cast wheel: broad spokes tapering from the boss to a polished lip.
            private void Spokes(int n, float hubFrac, float wHub, float wLip, float lipFrac, bool bright)
            {
                float floor = _h - Deep, hubTop = _h - 0.006f, hub = hubFrac * _r, lip = lipFrac * _r;
                var lipPaint = bright ? _trim : _metal;
                Lip(lipPaint, lip, floor, lipPaint);
                Disc(_tyre, floor, 0f, _r);
                Wall(_metal, hub, floor, hubTop, false);
                Disc(_metal, hubTop, 0f, hub);
                Cap(bright ? _trim : _metal, default, 0.5f * hub, hubTop, 0.004f, 16);
                float x = hubTop + 0.003f;
                for (int k = 0; k < n; k++)
                {
                    float a = k * Pitch(n);
                    Strip(_metal, x, Y(0.92f * hub, a), x, Y(lip + 0.02f * _r, a), wHub * _r, wLip * _r, x - floor, false);
                }
            }

            // Budd: a 22.5 in disc wheel (Accuride 51487: 5 oval hand holes and 10 bolt holes; 220 mm hub bore
            // and 285.75 mm bolt circle): a deep steel or polished aluminium dish, five hand holes over the
            // dark well, ten hex lug nuts and a bright hub cover over the centre.
            private void Budd()
            {
                float dish = 0.30f * _h, face = _h - dish, lip = 0.95f * _r, hub = 0.44f * _r;
                Lip(_metal, lip, face, _metal);
                Floor(face);
                Disc(_metal, face, 0f, hub);
                SlotBand(_metal, face, hub, lip, 5, 0f, 0.74f * _r, 0.12f * _r, 0.12f, true);
                Cap(_trim, default, 0.42f * _r, face, 0.85f * dish, 24);
                for (int k = 0; k < 10; k++)
                {
                    float a = (k + 0.5f) * Pitch(10);
                    float nut = 0.072f * _r;
                    Revolve(_trim, Y(0.52f * _r, a), 6, new[]
                    {
                        (nut, face), (nut, face + 0.30f * dish), (0f, face + 0.30f * dish),
                    }, true);
                }
            }

            // Wire: many thin crossed spokes from a deep hub to the rim's barrel, and a spinner cap on the hub.
            private void Wire()
            {
                float floor = 0.25f * _h, barrel = 0.62f * _h, hub = 0.15f * _r;
                Lip(_trim, 0.90f * _r, barrel, _trim);
                Disc(_tyre, floor, 0f, _r);
                Wall(_metal, hub, floor, 0.60f * _h, false);
                Revolve(_trim, default, Sides, new[]
                {
                    (0.17f * _r, 0.60f * _h), (0.155f * _r, 0.78f * _h), (0.10f * _r, 0.93f * _h), (0.04f * _r, 0.99f * _h),
                    (0f, _h * 0.995f),
                });
                const int N = 36;
                for (int i = 0; i < N; i++)
                {
                    float e = i * Pitch(N), s = i % 2 == 0 ? 1f : -1f;
                    Strip(_metal, 0.42f * _h, Y(hub, e + s * 0.5f), 0.70f * _h, Y(0.93f * _r, e), 0.007f * _r, 0.007f * _r, 0f, true);
                }
            }

            // Lug8: a heavy wheel with a deep centre, a boss with a chrome cap, and eight chrome lug nuts around it.
            private void Lug8()
            {
                float dish = 0.22f * _h, face = _h - dish, lip = 0.88f * _r, boss = 0.28f * _r;
                Lip(_metal, lip, face, _metal);
                Disc(_metal, face, boss, lip);
                float bossTop = face + 0.4f * dish;
                Wall(_metal, boss, face, bossTop, false);
                Disc(_metal, bossTop, 0.16f * _r, boss);
                Cap(_trim, default, 0.16f * _r, bossTop, 0.4f * dish, 16);
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Pitch(8) + 0.5f * Pitch(8);
                    Revolve(_trim, Y(0.44f * _r, a), 6, new[] { (0.065f * _r, face), (0.065f * _r, face + 0.35f * dish), (0f, face + 0.35f * dish) }, true);
                }
            }

            // BikeSpoke and MotoWire: a thin box-section rim and tangent-laced spokes from two hub flanges, a spoke
            // to every other place on the rim from each flange, leading and trailing in turn.
            private void Laced(int perSide, float flangeFrac, float hubFrac, float wire)
            {
                float inner = 0.92f * _r, flangeX = 0.9f * _h, flange = flangeFrac * _r, hub = hubFrac * _r;
                Disc(_metal, _h, inner, _r);
                Wall(_metal, inner, 0f, _h, true);
                Wall(_metal, hub, 0f, flangeX, false);
                Disc(_metal, flangeX, 0f, flange);
                float end = 0.935f * _r, lean = MathF.Acos(flange / end);
                for (int i = 0; i < perSide; i++)
                {
                    float e = (i + (_s > 0f ? 0.5f : 0f)) * Pitch(perSide), s = i % 2 == 0 ? 1f : -1f;
                    Strip(_metal, flangeX, Y(flange, e - s * lean), 0f, Y(end, e), wire * _r, wire * _r, 0f, true);
                }
            }

            // The tyre's dark well, behind a face's openings.
            private void Floor(float face) => Disc(_tyre, MathF.Max(0.1f * _h, face - 0.03f), 0f, _r);

            // The lip: a ring at the rim's end from lip radius to the rim, and its wall inward, down to bottom.
            private void Lip(Builder ring, float lip, float bottom, Builder wall)
            {
                Disc(ring, _h, lip, _r);
                Wall(wall, lip, _h, bottom, true);
            }

            // A dome of the given radius on the point of the face at base, rising rise: a paraboloid.
            private void Cap(Builder b, Vector2 centre, float radius, float baseX, float rise, int segs)
            {
                var profile = new (float R, float X)[5];
                for (int i = 0; i < profile.Length; i++)
                {
                    float f = 1f - i / (float)(profile.Length - 1);
                    profile[i] = (radius * f, baseX + rise * (1f - f * f));
                }
                Revolve(b, centre, segs, profile);
            }

            // A face with slots through it: the hub and the lip rings are left to the caller, the band between them
            // is cut in cells that follow each slot's outline, so an oval is an oval and a rectangle a wedge.
            private void SlotBand(Builder b, float x, float hub, float lip, int n, float phase, float rc, float ar,
                                  float halfAngle, bool oval)
            {
                int steps = oval ? 8 : 1;
                int web = Math.Max(1, (int)MathF.Ceiling((Pitch(n) - 2f * halfAngle) / 0.18f));
                for (int k = 0; k < n; k++)
                {
                    float centre = phase + k * Pitch(n);
                    for (int i = 0; i < steps; i++)
                    {
                        float t0 = -halfAngle + 2f * halfAngle * i / steps, t1 = -halfAngle + 2f * halfAngle * (i + 1) / steps;
                        float e0 = oval ? ar * MathF.Sqrt(MathF.Max(0f, 1f - t0 * t0 / (halfAngle * halfAngle))) : ar;
                        float e1 = oval ? ar * MathF.Sqrt(MathF.Max(0f, 1f - t1 * t1 / (halfAngle * halfAngle))) : ar;
                        Plane(b, P(x, hub, centre + t0), P(x, rc - e0, centre + t0), P(x, rc - e1, centre + t1), P(x, hub, centre + t1), Out);
                        Plane(b, P(x, rc + e0, centre + t0), P(x, lip, centre + t0), P(x, lip, centre + t1), P(x, rc + e1, centre + t1), Out);
                    }
                    float from = centre + halfAngle, span = Pitch(n) - 2f * halfAngle;
                    for (int i = 0; i < web; i++)
                    {
                        float a0 = from + span * i / web, a1 = from + span * (i + 1) / web;
                        Plane(b, P(x, hub, a0), P(x, lip, a0), P(x, lip, a1), P(x, hub, a1), Out);
                    }
                }
            }

            private void Disc(Builder b, float x, float r0, float r1)
            {
                for (int i = 0; i < Sides; i++)
                {
                    float a0 = i * Pitch(Sides), a1 = (i + 1) * Pitch(Sides);
                    if (r0 <= 0f) Tri(b, P(x, 0f, a0), P(x, r1, a0), P(x, r1, a1), Out);
                    else Plane(b, P(x, r0, a0), P(x, r1, a0), P(x, r1, a1), P(x, r0, a1), Out);
                }
            }

            // A cylinder's wall between two distances out, facing in or out.
            private void Wall(Builder b, float r, float x0, float x1, bool inward)
            {
                for (int i = 0; i < Sides; i++)
                {
                    float a0 = i * Pitch(Sides), a1 = (i + 1) * Pitch(Sides), am = 0.5f * (a0 + a1);
                    var radial = new Vector3(0f, MathF.Cos(am), MathF.Sin(am));
                    Plane(b, P(x0, r, a0), P(x1, r, a0), P(x1, r, a1), P(x0, r, a1), inward ? -radial : radial);
                }
            }

            // A flat bar between two points of the face, tapering, its top at x0 at the first and x1 at the second and
            // its sides thick down from the top; thin wire is drawn from both sides instead.
            private void Strip(Builder b, float x0, Vector2 p0, float x1, Vector2 p1, float w0, float w1, float thick, bool both)
            {
                var d = p1 - p0;
                var perp = Vector2.Normalize(new Vector2(-d.Y, d.X));
                Vector3 a = Q(x0, p0 + perp * w0), bb = Q(x0, p0 - perp * w0), c = Q(x1, p1 - perp * w1), dd = Q(x1, p1 + perp * w1);
                Plane(b, a, bb, c, dd, Out);
                if (both) { Plane(b, a, bb, c, dd, -Out); return; }
                if (thick <= 0f) return;
                var down = -Out * thick;
                var side = new Vector3(0f, perp.X, perp.Y);
                Plane(b, a, dd, dd + down, a + down, side);
                Plane(b, bb, c, c + down, bb + down, -side);
            }

            // A surface of revolution about a line parallel to the axle through centre (y, z), from a profile of radius
            // and distance out, its normals smoothed across the profile's soft bends and kept at its sharp ones; flat
            // for a nut, whose six faces are each a plane.
            private void Revolve(Builder b, Vector2 centre, int segs, (float R, float X)[] profile, bool flat = false)
            {
                int m = profile.Length - 1;
                var sn = new Vector2[m];
                for (int j = 0; j < m; j++)
                {
                    float dr = profile[j + 1].R - profile[j].R, dx = profile[j + 1].X - profile[j].X;
                    var n = MathF.Abs(dr) < 1e-7f ? new Vector2(1f, 0f) : Vector2.Normalize(new Vector2(dx, -dr));
                    if (n.Y < 0f) n = -n;
                    sn[j] = n;
                }
                Vector2 At(int j, int seg)
                {
                    int other = j == seg ? j - 1 : j;
                    if (other < 0 || other >= m || Vector2.Dot(sn[seg], sn[other]) < 0.6f) return sn[seg];
                    return Vector2.Normalize(sn[seg] + sn[other]);
                }
                Vector3 Pt(int j, float a) => new(_s * profile[j].X, centre.X + profile[j].R * MathF.Cos(a), centre.Y + profile[j].R * MathF.Sin(a));
                Vector3 Nm(Vector2 n, float a) => new(_s * n.Y, n.X * MathF.Cos(a), n.X * MathF.Sin(a));
                for (int i = 0; i < segs; i++)
                {
                    float a0 = i * Pitch(segs), a1 = (i + 1) * Pitch(segs);
                    for (int j = 0; j < m; j++)
                    {
                        var (n0, n1) = (At(j, j), At(j + 1, j));
                        Vector3 pa = Pt(j, a0), pb = Pt(j + 1, a0), pc = Pt(j + 1, a1), pd = Pt(j, a1);
                        Vector3 na = Nm(n0, a0), nb = Nm(n1, a0), nc = Nm(n1, a1), nd = Nm(n0, a1);
                        if (flat)
                        {
                            var hint = na + nb + nc + nd;
                            if (profile[j].R <= 0f) Tri(b, pa, pb, pc, hint);
                            else if (profile[j + 1].R <= 0f) Tri(b, pa, pb, pd, hint);
                            else Plane(b, pa, pb, pc, pd, hint);
                            continue;
                        }
                        if (profile[j].R <= 0f) Smooth(b, pa, na, pb, nb, pc, nc);
                        else if (profile[j + 1].R <= 0f) Smooth(b, pa, na, pb, nb, pd, nd);
                        else
                        {
                            Smooth(b, pa, na, pb, nb, pc, nc);
                            Smooth(b, pa, na, pc, nc, pd, nd);
                        }
                    }
                }
            }

            // A triangle with its own normals, wound to face the way they point.
            private static void Smooth(Builder b, Vector3 a, Vector3 na, Vector3 c, Vector3 nc, Vector3 d, Vector3 nd)
            {
                if (Vector3.Cross(c - a, d - a).LengthSquared() < 1e-16f) return;
                if (Vector3.Dot(Vector3.Cross(c - a, d - a), na + nc + nd) < 0f) { (c, d) = (d, c); (nc, nd) = (nd, nc); }
                int i = b.Positions.Count;
                b.Positions.Add(a + b.Shift); b.Positions.Add(c + b.Shift); b.Positions.Add(d + b.Shift);
                b.Normals.Add(na); b.Normals.Add(nc); b.Normals.Add(nd);
                b.Indices.Add(i); b.Indices.Add(i + 1); b.Indices.Add(i + 2);
            }

            // A flat quad seen from the side hint points to: the normal comes from its corners, so only the side is chosen.
            private static void Plane(Builder b, Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 hint)
            {
                var n = Vector3.Cross(c - a, d - a) + Vector3.Cross(d - a, e - a);
                if (n.LengthSquared() < 1e-16f) return;
                n = Vector3.Normalize(n);
                if (Vector3.Dot(n, hint) < 0f) n = -n;
                b.Facing(a, c, d, e, n);
            }

            private static void Tri(Builder b, Vector3 a, Vector3 c, Vector3 d, Vector3 hint)
            {
                var n = Vector3.Cross(c - a, d - a);
                if (n.LengthSquared() < 1e-16f) return;
                n = Vector3.Normalize(n);
                if (Vector3.Dot(n, hint) < 0f) { n = -n; (c, d) = (d, c); }
                b.Triangle(a, c, d, n);
            }
        }
    }
}
