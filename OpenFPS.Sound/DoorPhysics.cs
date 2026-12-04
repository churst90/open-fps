using System.Collections.Generic;
using OpenFPS.Materials;

namespace OpenFPS.Sound;

/// <summary>
/// The parts every simulated door is built from (<see cref="KnobDoor"/>, <see cref="PushBarDoor"/>):
/// modes stepped exactly, plates whose radiation comes from the Rayleigh integral, contacts, LuGre
/// friction, small parts on mounts, and the hand's paths. The approved door renders depend on these bit
/// for bit.
/// </summary>
internal static class DoorPhysics
{
    /// <summary>The air a door radiates into, kg/m³ (<see cref="Air.Reference"/>), and its speed of sound, m/s.</summary>
    internal static readonly double Rho0 = Air.Reference.Density;
    internal const double C0 = 343.0;
    internal const double Poisson = 0.3;
    /// <summary>LuGre bristle stiffness per newton of load, 1/m: about 50 nm of pre-sliding before a
    /// hardened pin breaks away. Softer than this, a squeak never leaves the pre-slide and comes out a
    /// pure tone.</summary>
    internal const double BristlePerNewton = 1.0e7;
    internal const double BristleDamping = 0.1;

    internal const int Oversample = 4;

    /// <summary>Below this a force is no force and a mode is at rest. A mode left alone decays without end, and
    /// under 1e-308 a number is subnormal: a processor that works on those in microcode (Intel's) takes about
    /// a hundred times as long over each. This is far above them and far below anything that reaches a
    /// sample, so a render is the same bit for bit.</summary>
    internal const double Rest = 1e-200;

    /// <summary>Modes stepped exactly: with the force held over a step each damped oscillator moves by a
    /// fixed 2x2 matrix, so a mode at 14 kHz is as accurate as one at 40 Hz.</summary>
    internal sealed class Modes
    {
        public readonly int N;
        public readonly double[] Q, V, F, Mass, Gain, GainQuad, Hz, Acc;
        private readonly double[] a11, a12, a21, a22, b1, b2, w2, twoZw, w1;

        /// <summary><paramref name="gainQuad"/> is the imaginary part of each mode's radiation at the
        /// listener: the phase its pressure arrives with, applied to the quadrature (w times velocity).</summary>
        public Modes(IList<double> hz, IList<double> loss, IList<double> mass, IList<double> gain, double dt,
                     IList<double>? gainQuad = null)
        {
            N = hz.Count;
            Q = new double[N]; V = new double[N]; F = new double[N]; Acc = new double[N];
            Mass = new double[N]; Gain = new double[N]; GainQuad = new double[N]; Hz = new double[N]; w1 = new double[N];
            a11 = new double[N]; a12 = new double[N]; a21 = new double[N]; a22 = new double[N];
            b1 = new double[N]; b2 = new double[N]; w2 = new double[N]; twoZw = new double[N];
            for (int k = 0; k < N; k++)
            {
                double w = 2 * Math.PI * hz[k], z = Math.Min(0.9, loss[k] / 2);
                double s = z * w, wd = w * Math.Sqrt(1 - z * z);
                double e = Math.Exp(-s * dt), c = Math.Cos(wd * dt), sn = Math.Sin(wd * dt);
                a11[k] = e * (c + s / wd * sn); a12[k] = e * sn / wd;
                a21[k] = -e * w * w / wd * sn; a22[k] = e * (c - s / wd * sn);
                b1[k] = (1 - a11[k]) / (w * w); b2[k] = -a21[k] / (w * w);
                w2[k] = w * w; twoZw[k] = 2 * z * w;
                Mass[k] = mass[k]; Gain[k] = gain[k]; Hz[k] = hz[k]; w1[k] = w;
                GainQuad[k] = gainQuad != null ? gainQuad[k] : 0;
            }
        }

        /// <summary>Radiated pressure now, then one step, then the forces are cleared.</summary>
        public double Step()
        {
            double p = 0;
            for (int k = 0; k < N; k++)
            {
                double acc = F[k] / Mass[k] - twoZw[k] * V[k] - w2[k] * Q[k];
                Acc[k] = acc;
                p += Gain[k] * acc - GainQuad[k] * w1[k] * V[k];
                double a = F[k] / Mass[k];
                double q = Q[k], v = V[k];
                Q[k] = a11[k] * q + a12[k] * v + b1[k] * a;
                V[k] = a21[k] * q + a22[k] * v + b2[k] * a;
                if (Math.Abs(Q[k]) < Rest && Math.Abs(V[k]) < Rest) { Q[k] = 0; V[k] = 0; }
                F[k] = 0;
            }
            return p;
        }

        public void Push(double[] shape, double force)
        {
            if (Math.Abs(force) < Rest) return;
            for (int k = 0; k < N; k++) F[k] += shape[k] * force;
        }

        public double At(double[] shape)
        {
            double w = 0;
            for (int k = 0; k < N; k++) w += shape[k] * Q[k];
            return w;
        }

        public double RateAt(double[] shape)
        {
            double w = 0;
            for (int k = 0; k < N; k++) w += shape[k] * V[k];
            return w;
        }
    }

    /// <summary>A plate's modes from separable shapes, each one's radiation from the Rayleigh integral over
    /// the face (baffled, far field, averaged over the half space in front).</summary>
    internal sealed class Plate
    {
        public readonly List<(int M, int N)> Index = new();
        public readonly List<double> Hz = new(), Loss = new(), Mass = new(), Gain = new(), GainQuad = new();
        private readonly double a, b;
        private readonly bool hinged; // pinned at x = 0 and free at x = a (a leaf); else simply supported

        /// <param name="shearStiffness">A sandwich's core shear stiffness (shear modulus times depth), N/m:
        /// above the frequency where the core gives, the plate bends more easily than its skins' spacing
        /// says and its modes crowd together. Zero for a plate that is solid through.</param>
        public Plate(double a, double b, double d, double rhoH, double materialLoss, double maxHz,
                     bool hingedLeaf, Random rng, double scatter, double shearStiffness = 0,
                     double minHz = 0, int keepEvery = 1)
        {
            int counted = 0;
            this.a = a; this.b = b; hinged = hingedLeaf;
            double root = Math.Sqrt(d / rhoH);
            for (int m = 1; m < 400; m++)
            {
                bool any = false;
                for (int n = hingedLeaf ? 0 : 1; n < 400; n++)
                {
                    if (hingedLeaf && m == 1 && n == 0) continue; // that is the rigid rotation
                    double kx = Kx(m), ky = Ky(n);
                    double k2 = kx * kx + ky * ky;
                    double f = root * k2 / (2 * Math.PI);
                    if (shearStiffness > 0) f /= Math.Sqrt(1 + d * k2 / shearStiffness);
                    if (f > maxHz) break;
                    any = true;
                    // A dense field thinned: one mode kept in every keepEvery above minHz, each carrying the
                    // radiation of those it stands for (gain times the root of keepEvery).
                    if (f < minHz) continue;
                    if (keepEvery > 1 && (counted++ % keepEvery) != 0) continue;
                    // Wood is not uniform and a hung leaf's edges are not ideal.
                    f *= 1 + scatter * (rng.NextDouble() * 2 - 1);
                    Index.Add((m, n));
                    Hz.Add(f);
                    double modalMass = rhoH * (a / 2) * (hingedLeaf && n == 0 ? b : b / 2);
                    Mass.Add(modalMass);
                    double sigma = Radiation(m, n, f, out double gain, out double gainQuad);
                    double w = 2 * Math.PI * f;
                    // Radiation loss: the power the face sends out, against what the mode holds.
                    double radLoss = Rho0 * C0 * sigma / (w * rhoH);
                    Loss.Add(materialLoss + radLoss);
                    double share = Math.Sqrt(keepEvery);
                    Gain.Add(gain * share);
                    GainQuad.Add(gainQuad * share);
                }
                if (!any) break;
            }
        }

        private double Kx(int m) => hinged ? (2 * m - 1) * Math.PI / (2 * a) : m * Math.PI / a;
        private double Ky(int n) => hinged ? n * Math.PI / b : n * Math.PI / b;
        private double X(int m, double x) => Math.Sin(Kx(m) * x);
        private double Y(int n, double y) => hinged ? Math.Cos(Ky(n) * y) : Math.Sin(Ky(n) * y);
        /// <summary>The slope across the leaf at its hinge edge, which is what a hinge's moment drives.</summary>
        public double SlopeAtHinge(int k, double y) => Kx(Index[k].M) * Y(Index[k].N, y);
        public double ShapeAt(int k, double x, double y) => X(Index[k].M, x) * Y(Index[k].N, y);

        public double[] Shape(double x, double y)
        {
            var s = new double[Index.Count];
            for (int k = 0; k < s.Length; k++) s[k] = ShapeAt(k, x, y);
            return s;
        }

        /// <summary>The listener: 35 degrees off the face's normal, a little towards the latch side and
        /// above. The modes take their phases from here; summed all in step, as if each radiated
        /// straight at the listener, a struck leaf came out 20 dB loud.</summary>
        internal const double ListenerTheta = 35 * Math.PI / 180, ListenerPhi = 20 * Math.PI / 180;

        /// <summary>Radiation efficiency (power over the half space), and the complex pressure at a metre at
        /// the listener per unit modal acceleration.</summary>
        private double Radiation(int m, int n, double f, out double gain, out double gainQuad)
        {
            double k = 2 * Math.PI * f / C0;
            const int rings = 10, spokes = 16;
            double sumP2 = 0, sumW = 0;
            for (int i = 0; i < rings; i++)
            {
                double th = (i + 0.5) * (Math.PI / 2) / rings;
                double wgt = Math.Sin(th) * (Math.PI / 2 / rings) * (2 * Math.PI / spokes);
                for (int j = 0; j < spokes; j++)
                {
                    double ph = (j + 0.5) * 2 * Math.PI / spokes;
                    double kxd = k * Math.Sin(th) * Math.Cos(ph), kyd = k * Math.Sin(th) * Math.Sin(ph);
                    var ix = Integral(x => X(m, x), a, kxd, Kx(m));
                    var iy = Integral(y => Y(n, y), b, kyd, Ky(n));
                    double re = ix.re * iy.re - ix.im * iy.im, im = ix.re * iy.im + ix.im * iy.re;
                    sumP2 += (re * re + im * im) * wgt;
                    sumW += wgt;
                }
            }
            double scale = Rho0 / (2 * Math.PI);
            double meanP2 = sumP2 / sumW * scale * scale;     // |p|^2 at 1 m per unit acceleration
            double lx = k * Math.Sin(ListenerTheta) * Math.Cos(ListenerPhi), ly = k * Math.Sin(ListenerTheta) * Math.Sin(ListenerPhi);
            var cx = Integral(x => X(m, x), a, lx, Kx(m));
            var cy = Integral(y => Y(n, y), b, ly, Ky(n));
            // Level from the power over the half space, which a room hears; phase from the listener, so the
            // modes add as they would there and not all in step.
            double pr = cx.re * cy.re - cx.im * cy.im, pi = cx.re * cy.im + cx.im * cy.re;
            double mag = Math.Sqrt(pr * pr + pi * pi);
            if (mag < 1e-30) { pr = 1; pi = 0; mag = 1; }
            gain = Math.Sqrt(meanP2) * pr / mag;
            gainQuad = Math.Sqrt(meanP2) * pi / mag;
            // sigma = W / (rho c S <v^2>), with W = meanP2 * 2 pi / (2 rho c) for unit acceleration and
            // <v^2> = (1/2)(1/w^2) mean(phi^2).
            double w = 2 * Math.PI * f;
            double meanPhi2 = (hinged && n == 0 ? 1.0 : 0.5) * 0.5;
            double power = meanP2 * 2 * Math.PI / (2 * Rho0 * C0);
            double sigma = power / (Rho0 * C0 * a * b * 0.5 * meanPhi2 / (w * w));
            return Math.Min(sigma, 2.0);
        }

        internal static (double re, double im) Integral(Func<double, double> shape, double len, double kd, double km)
        {
            int pts = Math.Max(48, (int)(len * (Math.Abs(kd) + km) / (2 * Math.PI) * 16));
            if ((pts & 1) == 1) pts++;
            double h = len / pts, re = 0, im = 0;
            for (int i = 0; i <= pts; i++)
            {
                double x = i * h, s = shape(x);
                double wgt = (i == 0 || i == pts) ? 1 : ((i & 1) == 1 ? 4 : 2);
                re += wgt * s * Math.Cos(kd * x);
                im += wgt * s * Math.Sin(kd * x);
            }
            return (re * h / 3, im * h / 3);
        }
    }

    /// <summary>A Hunt-Crossley contact: force for a penetration and its rate, never pulling.</summary>
    internal static double Contact(double k, double lambda, double depth, double rate)
    {
        if (depth <= 0) return 0;
        double f = k * depth * Math.Sqrt(depth) * (1 + lambda * rate);
        return f > 0 ? f : 0;
    }

    /// <summary>
    /// A Hertz contact whose loss gives back the same share of the speed whatever the speed (Flores et al.
    /// 2011: damping 8(1 - e) / (5 e v) on the approach speed v). Hunt-Crossley's fixed damping gives back
    /// almost all of a slow approach, so a part settling onto a lossy stop bounced a dozen times.
    /// <paramref name="approach"/> holds the speed the contact began at, per contact; it is reset when apart.
    /// </summary>
    internal static double ContactRestitution(double k, double e, double depth, double rate, ref double approach)
    {
        if (depth <= 0) { approach = 0; return 0; }
        if (approach <= 0) approach = Math.Max(Math.Abs(rate), 1e-4);
        double f = k * depth * Math.Sqrt(depth) * (1 + 8 * (1 - e) / (5 * e) * rate / approach);
        return f > 0 ? f : 0;
    }

    /// <summary>LuGre friction: a bristle that holds while the surfaces stick and lets go past the static
    /// limit. The exact update relaxes it toward its sliding deflection, so stiff bristles need no tiny
    /// step.</summary>
    internal struct LuGre
    {
        public double Z, MuStatic, MuSliding, StribeckSpeed, Viscous, Bristle;

        public double Force(double v, double load, double mass, double dt)
        {
            if (load <= 0) { Z = 0; return 0; }
            // A bristle stiffer than the step can follow on this mass rings numerically; past that it is
            // no stiffer for the sound, only for the arithmetic.
            double sigma0 = Math.Min((Bristle > 0 ? Bristle : BristlePerNewton) * load, 0.25 * mass / (dt * dt));
            double g = MuSliding + (MuStatic - MuSliding) * Math.Exp(-(v / StribeckSpeed) * (v / StribeckSpeed));
            double zOld = Z;
            double av = Math.Abs(v);
            if (av < 1e-12) { /* stuck, bristle holds */ }
            else
            {
                double perN = sigma0 / load;
                double target = g * Math.Sign(v) / perN;
                double rate = perN * av / g;
                Z = target + (Z - target) * Math.Exp(-rate * dt);
            }
            double zDot = (Z - zOld) / dt;
            double sigma1 = 2 * BristleDamping * Math.Sqrt(sigma0 * mass);
            return sigma0 * Z + sigma1 * zDot + Viscous * load * v;
        }
    }

    /// <summary>A small part held to a bigger body by a spring: a stop moulding on its brads, a strike
    /// plate on its screws, a bolt in its bore. What it does to its host is its spring's force.</summary>
    internal sealed class Mount
    {
        public readonly double M, K, C;
        public double X, V, F;
        public double Acc;
        public Mount(double mass, double k, double zeta) { M = mass; K = k; C = 2 * zeta * Math.Sqrt(k * mass); }
        public double Reaction => K * X + C * V;
        public void Step(double dt)
        {
            Acc = (F - K * X - C * V) / M;
            V += Acc * dt; X += V * dt; F = 0;
        }
    }

    /// <summary>A small rigid radiator: its swept volume's pressure at a metre, which follows its
    /// acceleration below the frequency where it is a wavelength round and its velocity above.</summary>
    internal sealed class SmallRadiator
    {
        private readonly double gain, alpha;
        private double low;
        public SmallRadiator(double area, double dt)
        {
            gain = Rho0 / (2 * Math.PI) * area;
            double corner = C0 / (2 * Math.PI * Math.Sqrt(area / Math.PI));
            alpha = 1 - Math.Exp(-2 * Math.PI * corner * dt);
        }
        public double Pressure(double acc) { low += alpha * (acc - low); return gain * low; }
    }

    /// <summary>A rough surface round a circumference: noise smoothed over the grain, wrapped, RMS one.</summary>
    internal static double[] SurfaceProfile(Random rng, double circumference, double grain)
    {
        int n = Math.Max(64, (int)(circumference / (grain / 8)));
        var raw = new double[n];
        for (int i = 0; i < n; i++) raw[i] = rng.NextDouble() * 2 - 1;
        int w = Math.Max(1, (int)(n * grain / circumference));
        var s = new double[n];
        double sum2 = 0;
        for (int i = 0; i < n; i++)
        {
            double acc = 0;
            for (int j = -w; j <= w; j++) acc += raw[((i + j) % n + n) % n] * (1 - Math.Abs(j) / (double)(w + 1));
            s[i] = acc; sum2 += acc * acc;
        }
        double rms = Math.Sqrt(sum2 / n);
        for (int i = 0; i < n; i++) s[i] /= rms;
        return s;
    }

    /// <summary>A clamped or free beam's mode: (beta L)^2 / (2 pi L^2) * sqrt(E I / rho A).</summary>
    internal static double Beam(double len, double t, double rho, double e, double betaL)
        => betaL * betaL / (2 * Math.PI * len * len) * t * Math.Sqrt(e / (12 * rho));

    /// <summary>A thin ring's bending mode n.</summary>
    internal static double Ring(double radius, double t, double rho, double e, int n)
        => t / (2 * Math.PI * radius * radius) * Math.Sqrt(e / (12 * rho * (1 - Poisson * Poisson)))
           * n * (n * n - 1) / Math.Sqrt(n * n + 1);

    /// <summary>A small plate flush in a surface radiates as a baffled source of its swept volume.</summary>
    internal static double SmallPlateGain(double area, double volumeShare) => Rho0 / (2 * Math.PI) * area * volumeShare;

    internal static double MinJerk(double u) => u * u * u * (10 - 15 * u + 6 * u * u);

    internal static (double P, double V) Hermite(double u, double p0, double v0, double p1, double v1)
    {
        // Quintic with zero acceleration at both ends.
        double u2 = u * u, u3 = u2 * u, u4 = u3 * u, u5 = u4 * u;
        double h0 = 1 - 10 * u3 + 15 * u4 - 6 * u5, h1 = u - 6 * u3 + 8 * u4 - 3 * u5;
        double h3 = -4 * u3 + 7 * u4 - 3 * u5, h5 = 10 * u3 - 15 * u4 + 6 * u5;
        double d0 = -30 * u2 + 60 * u3 - 30 * u4, d1 = 1 - 18 * u2 + 32 * u3 - 15 * u4;
        double d3 = -12 * u2 + 28 * u3 - 15 * u4, d5 = 30 * u2 - 60 * u3 + 30 * u4;
        return (h0 * p0 + h1 * v0 + h3 * v1 + h5 * p1, d0 * p0 + d1 * v0 + d3 * v1 + d5 * p1);
    }

    // ── Dense fields ─────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A thin panel's bending modes at their real density, n(f) = sqrt(3) S / (h c_L) per hertz (Irvine): a
    /// mode every 1.7 Hz for a 1 mm steel skin, and where they overlap (f n eta above one) the response to a
    /// blow is statistically noise. Stood in for by effective modes about CapSpacing apart at random, each
    /// with the energy of the real modes it stands for (modal mass M/K), radiating by the panel's efficiency
    /// (Maidanik) and losing by its loss law. A sparse set rang as sines, "tonal and synthetic". One-way: the
    /// field takes the contact forces and radiates, and does not push back.
    /// </summary>
    internal sealed class DenseField
    {
        public readonly Modes Modes;
        private readonly Random rng;
        public const double CapSpacing = 40;
        /// <summary>The panel's point impedance as an infinite plate, 8 sqrt(D rho h), N s/m: what it takes in
        /// at a point is this times the point's velocity, and no more.</summary>
        public readonly double Impedance;
        /// <summary>The patch a blow moves before the panel answers: a quarter bending wavelength round, at
        /// 2 kHz, kg.</summary>
        public readonly double PatchMass;

        public DenseField(double width, double height, double thickness, double e, double rho, double poisson,
                          Func<double, double> loss, double fLow, double fHigh, Random rng, double dt,
                          double capSpacing = CapSpacing, double faceWidth = 0)
        {
            this.rng = rng;
            double area = width * height, rhoH = rho * thickness;
            double cL = Math.Sqrt(e / (rho * (1 - poisson * poisson)));
            double perHz = Math.Sqrt(3) * area / (thickness * cL);
            double d = e * thickness * thickness * thickness / (12 * (1 - poisson * poisson));
            double fc = C0 * C0 / (2 * Math.PI) * Math.Sqrt(rhoH / d);
            double mass = rhoH * area;
            Impedance = 8 * Math.Sqrt(d * rhoH);
            double kb = Math.Sqrt(2 * Math.PI * 2000) * Math.Pow(rhoH / d, 0.25);
            double r = Math.PI / (2 * kb);
            PatchMass = rhoH * Math.PI * r * r;
            var hz = new List<double>(); var l = new List<double>(); var m = new List<double>(); var g = new List<double>();
            double spacing = Math.Max(capSpacing, 1 / perHz);
            for (double f0 = fLow; f0 < fHigh; f0 += spacing)
            {
                double f = f0 + rng.NextDouble() * spacing;   // random within its slot: no regular comb
                double k = Math.Max(1, perHz * spacing);      // real modes it stands for
                double eta = loss(f);
                double w = 2 * Math.PI * f;
                // A folded part (a channel, a box) radiates from its faces between the folds: each fold is an
                // edge, so below coincidence it radiates as strips of its face's width, not as one flat sheet.
                double sigma = faceWidth > 0 ? RadiationEfficiency(f, fc, faceWidth, area / faceWidth)
                                             : RadiationEfficiency(f, fc, width, height);
                double mEff = mass / k;
                // Radiated power eta_rad w E with eta_rad = rho c sigma / (w rho h), spread over the half
                // space at a metre, gives the pressure per unit acceleration of the effective coordinate.
                double gain = Rho0 * C0 / w * Math.Sqrt(sigma * mEff / (2 * Math.PI * rhoH));
                hz.Add(f); m.Add(mEff); l.Add(eta + Rho0 * C0 * sigma / (w * rhoH));
                g.Add(gain * (rng.NextDouble() < 0.5 ? -1 : 1));
            }
            Modes = new Modes(hz, l, m, g, dt);
        }

        /// <summary>A point on the panel: each mode's shape there, random in sign and size as a mode shape
        /// at an unremarkable point is (RMS one, so the energy per real mode comes out right).</summary>
        public double[] Point()
        {
            var s = new double[Modes.N];
            for (int i = 0; i < s.Length; i++) s[i] = (rng.NextDouble() * 2 - 1) * Math.Sqrt(3);
            return s;
        }
    }

    /// <summary>
    /// Where a contact meets a dense field: a patch of panel with its own mass on a spring to the structure
    /// behind, driving the field with the point impedance times its velocity, so the field never takes more
    /// than the contact gives. Fed the full contact force, a thin case radiated more than the pad that struck it.
    /// </summary>
    internal sealed class Port
    {
        private readonly double m, k, z;
        public double X, V, Acc;
        public double Mass => m;
        public Port(double mass, double stiffness, double impedance) { m = mass; k = stiffness; z = impedance; }
        /// <summary>One step under <paramref name="force"/>: returns the force into the field; HostForce is what
        /// the spring passes to the structure behind.</summary>
        public double Step(double force, double dt, out double hostForce)
        {
            double drive = z * V;
            hostForce = k * X;
            Acc = (force - hostForce - drive) / m;
            V += Acc * dt; X += V * dt;
            return drive;
        }
    }

    /// <summary>Radiation efficiency of a simply supported panel (Maidanik, with Leppington's correction near
    /// coincidence): edge and corner radiation below coincidence, about one above.</summary>
    internal static double RadiationEfficiency(double f, double fc, double a, double b)
    {
        double lc = C0 / fc, area = a * b, perimeter = 2 * (a + b);
        if (f >= fc)
        {
            double above = 1 / Math.Sqrt(Math.Max(1e-3, 1 - fc / f));
            double near = Math.Sqrt(a / lc) + Math.Sqrt(b / lc);
            return Math.Min(above, near);
        }
        double alpha = Math.Sqrt(f / fc);
        double g1 = f < fc / 2 ? 4 / Math.Pow(Math.PI, 4) * (1 - 2 * alpha * alpha) / (alpha * Math.Sqrt(1 - alpha * alpha)) : 0;
        double g2 = ((1 - alpha * alpha) * Math.Log((1 + alpha) / (1 - alpha)) + 2 * alpha)
                    / (4 * Math.PI * Math.PI * Math.Pow(1 - alpha * alpha, 1.5));
        double sigma = lc * lc / area * g1 + perimeter * lc / area * g2;
        return Math.Clamp(sigma, 1e-5, Math.Sqrt(a / lc) + Math.Sqrt(b / lc));
    }

    /// <summary>Loss of a bare thin metal panel or rail (Irvine's SEA figure).</summary>
    internal static double ThinPanelLoss(double f) => Math.Max(0.002, 1.8 / Math.Pow(Math.Max(f, 10), 0.87));
    /// <summary>A built-up sandwich (a cored steel door): 0.05 below 500 Hz, falling as 1/f above.</summary>
    internal static double SandwichLoss(double f) => f < 500 ? 0.05 : 0.05 * 500 / f;
    /// <summary>Wood (Ren, Yeh and Lin's fit, Rayleigh form): alpha/w + beta w.</summary>
    internal static double WoodLoss(double f) => 2.14 / (2 * Math.PI * f) + 3.08e-6 * 2 * Math.PI * f;

    /// <summary>
    /// Acceleration noise: a small hard part (a bolt, a plunger, a crank) has its modes above hearing, and is
    /// heard as its whole body jerked in a contact a tenth of a millisecond long, radiating as a dipole,
    /// p = rho V' (da/dt) / (c r), V' = 3V/(8 pi) for a sphere of its volume (Chadwick, James et al. 2012).
    /// </summary>
    internal sealed class AccelerationNoise
    {
        private readonly double scale, dt;
        private double last;
        public AccelerationNoise(double volume, double dt)
        {
            this.dt = dt;
            scale = Rho0 * 3 * volume / (8 * Math.PI) / C0 * 0.6;   // 0.6: cos of a typical bearing
        }
        public double Pressure(double acc)
        {
            double jerk = (acc - last) / dt; last = acc;
            return scale * jerk;
        }
    }

    /// <summary>A second-order Butterworth high-pass (RBJ), for splitting what a model covers from what a
    /// simpler law carries above it.</summary>
    internal sealed class HighPass
    {
        private readonly double b0, b1, b2, a1, a2;
        private double x1, x2, y1, y2;
        public HighPass(double hz, double rate)
        {
            double w = 2 * Math.PI * hz / rate, c = Math.Cos(w), alpha = Math.Sin(w) / (2 * Math.Sqrt(0.5));
            double a0 = 1 + alpha;
            b0 = (1 + c) / 2 / a0; b1 = -(1 + c) / a0; b2 = (1 + c) / 2 / a0;
            a1 = -2 * c / a0; a2 = (1 - alpha) / a0;
        }
        public double Next(double x)
        {
            double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }

    /// <summary>How far under its peak a model's sound falls before its render may end: the mixer's silence. A
    /// render cut sooner steps where the voice ends (docs/LISTEN_QUEUE.md; Cody, 2026-12-03).</summary>
    internal const double RingOutDb = 60;

    /// <summary>What the fall is judged over: two cycles of the lowest ring a door was found cut in (a knob
    /// door's 33 Hz frame), so a zero crossing is not read as silence.</summary>
    internal const double RingOutWindowSeconds = 0.06;

    /// <summary>The longest a model runs on past its script; one still sounding then ends there and says so.</summary>
    internal const double RingOutLongestSeconds = 10;

    /// <summary>
    /// Runs a model on after its script, by <paramref name="tick"/>, until the last <see cref="RingOutWindowSeconds"/>
    /// of what is heard (<paramref name="hi"/> through <see cref="Decimate"/>'s low-pass) is <see cref="RingOutDb"/>
    /// under the heard peak; judged at the internal rate, the ultrasound the low-pass takes out left tails 2 to 3 dB
    /// short. The script's samples are kept as they are; a render already that quiet gets none added. Returns the
    /// seconds added.
    /// </summary>
    internal static double RingOut(List<float> hi, int rate, Action tick, Action<string> log, int oversample = Oversample)
    {
        var h = LowPass(rate, oversample);
        int half = h.Length / 2;
        double peak = 0;
        for (int c = 0; c < hi.Count; c += oversample) peak = Math.Max(peak, Math.Abs(Heard(hi, h, c)));
        double quiet = peak * Math.Pow(10, -RingOutDb / 20);
        int window = (int)Math.Ceiling(RingOutWindowSeconds * rate), longest = (int)(RingOutLongestSeconds * rate);
        int start = hi.Count, ticks = 0;
        while (ticks < longest && Loudest() > quiet)
            for (int i = 0; i < window; i++, ticks++) tick();
        double added = (hi.Count - start) / (double)rate;
        if (added > 0)
            log(Loudest() > quiet
                ? $"rang on {added * 1000:F0} ms and still sounds {20 * Math.Log10(Loudest() / Math.Max(1e-12, peak)):F0} dB under its peak"
                : $"rang on {added * 1000:F0} ms to {RingOutDb:F0} dB under its peak");
        return added;

        // The last window whose every output sample has the whole filter inside the buffer.
        double Loudest()
        {
            double m = 0;
            int end = hi.Count - half;
            for (int c = Math.Max(0, end - window) / oversample * oversample; c < end; c += oversample)
                m = Math.Max(m, Math.Abs(Heard(hi, h, c)));
            return m;
        }
    }

    /// <summary>The 20 kHz windowed-sinc low-pass <see cref="Decimate"/> runs, at the internal rate.</summary>
    private static double[] LowPass(int rate, int oversample)
    {
        int taps = 96 * oversample + 1, half = taps / 2;
        var h = new double[taps];
        double fc = 20000.0 / rate, sum = 0;
        for (int i = 0; i < taps; i++)
        {
            double x = i - half;
            double sinc = x == 0 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x);
            double w = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / (taps - 1)) + 0.08 * Math.Cos(4 * Math.PI * i / (taps - 1));
            h[i] = sinc * w; sum += h[i];
        }
        for (int i = 0; i < taps; i++) h[i] /= sum;
        return h;
    }

    /// <summary>One heard sample, centred on internal sample <paramref name="c"/>; outside the buffer is silence.</summary>
    private static double Heard(List<float> hi, double[] h, int c)
    {
        int half = h.Length / 2;
        double acc = 0;
        for (int i = 0; i < h.Length; i++)
        {
            int idx = c + i - half;
            if (idx >= 0 && idx < hi.Count) acc += h[i] * hi[idx];
        }
        return acc;
    }

    /// <summary>Down from the internal rate to the output rate through a windowed-sinc low-pass at 20 kHz,
    /// in pascals divided by <paramref name="fullScale"/>. <paramref name="oversample"/> is how many internal
    /// steps make one output sample: the doors run at four, a car window, whose stiffest part is a rubber
    /// lip, at two.</summary>
    internal static float[] Decimate(List<float> hi, int rate, double fullScale, out double peak, int oversample = Oversample)
    {
        var h = LowPass(rate, oversample);
        int n = hi.Count / oversample;
        var y = new float[n];
        peak = 0;
        for (int j = 0; j < n; j++)
        {
            double acc = Heard(hi, h, j * oversample);
            peak = Math.Max(peak, Math.Abs(acc));
            y[j] = (float)(acc / fullScale);
        }
        return y;
    }
}
