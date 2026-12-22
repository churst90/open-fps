using System.IO.Compression;
using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// The car bodies imported from CC BY 4.0 models (docs/GRAPHICS.md, stage 6, imported bodies): five real cars' shapes
/// without their badges, plates, textures or wheels, baked by tools/vehicles/bake.py into Vehicles.bin.br, each
/// already sorted into <see cref="MeasuredBody.Slot"/>s. A vehicle whose row in MeasuredBodies.json names one is
/// drawn as it, warped to the vehicle's own length, width, height and axles, so the game's wheels stand in its arches.
///
/// <para>The file is read and the meshes made on a thread of their own, started by <see cref="Warm"/> at start up: a
/// car is forty thousand triangles, too many to make in a frame.</para>
/// </summary>
public static class ImportedBodies
{
    /// <summary>A baked lamp's lit face on the body's end: kind 0 head, 1 tail, 2 indicator; side -1 left, 1 right. A pop-up
    /// head lamp stands Raised metres over its closed bonnet.</summary>
    public readonly record struct BakedLamp(byte Kind, int Side, float X, float Y, float Z, float Width, float Height,
                                            float Raised);

    /// <summary>One baked car, as the file keeps it (x right, y up from the road, z forward, metres).</summary>
    public sealed record Car(string Name, float Length, float Width, float Height, float Wheelbase,
                             float FrontZ, float RearZ, float HubY, float TyreRadius, float TyreWidth, float Track,
                             float CabinFront, float CabinRear, float Waist, float Underside,
                             Vector3[] Positions, Vector3[] Normals, int[] Indices, byte[] Slots, IReadOnlyList<BakedLamp> Lamps);

    /// <summary>A car warped to a vehicle: its mesh, a normal at each vertex, and its fittings.</summary>
    public sealed record Fitted(MeshAsset Mesh, Vector3[] Normals, CarFittings.Fit Fittings);

    private static readonly Lazy<Task<IReadOnlyDictionary<string, Car>>> Loaded = new(() => Task.Run(Read));

    /// <summary>Starts reading the file on a thread of its own, if it is not started. Safe to call again.</summary>
    public static void Warm() => _ = Loaded.Value;

    /// <summary>The names of the baked cars.</summary>
    public static IEnumerable<string> Names => All.Keys;

    /// <summary>Every baked car by name; waits for the file if it is still being read.</summary>
    public static IReadOnlyDictionary<string, Car> All => Loaded.Value.GetAwaiter().GetResult();

    /// <summary>The baked car <paramref name="name"/>, or null.</summary>
    public static Car? Of(string name) => All.TryGetValue(name, out var c) ? c : null;

    private static IReadOnlyDictionary<string, Car> Read()
    {
        using var packed = typeof(ImportedBodies).Assembly.GetManifestResourceStream("Vehicles.bin.br")
            ?? throw new InvalidOperationException("Vehicles.bin.br is not in the assembly");
        using var stream = new BrotliStream(packed, CompressionMode.Decompress);
        using var r = new BinaryReader(stream);
        if (new string(r.ReadChars(4)) != "OFPV") throw new InvalidDataException("Vehicles.bin.br is not car data");
        if (r.ReadUInt32() != 2) throw new InvalidDataException("Vehicles.bin.br is of another version");
        var cars = new Dictionary<string, Car>(StringComparer.Ordinal);
        for (uint n = r.ReadUInt32(); n > 0; n--)
        {
            string name = new string(r.ReadChars(r.ReadByte()));
            float[] F(int count) { var f = new float[count]; for (int i = 0; i < count; i++) f[i] = r.ReadSingle(); return f; }
            var size = F(4); var axles = F(4); var tyre = F(2); var cabin = F(4);
            var origin = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float step = r.ReadSingle();
            var positions = new Vector3[r.ReadUInt32()];
            for (int i = 0; i < positions.Length; i++)
                positions[i] = origin + step * new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
            var normals = new Vector3[positions.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                var v = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte());
                normals[i] = v.LengthSquared() > 0f ? Vector3.Normalize(v) : Vector3.UnitY;
            }
            var indices = new int[r.ReadUInt32() * 3];
            for (int i = 0; i < indices.Length; i++) indices[i] = r.ReadUInt16();
            var slots = r.ReadBytes(indices.Length / 3);
            var lamps = new List<BakedLamp>();
            for (int l = r.ReadByte(); l > 0; l--)
                lamps.Add(new BakedLamp(r.ReadByte(), r.ReadSByte(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(),
                                        r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            cars[name] = new Car(name, size[0], size[1], size[2], size[3], axles[0], axles[1], axles[2], axles[3], tyre[0], tyre[1],
                                 cabin[0], cabin[1], cabin[2], cabin[3], positions, normals, indices, slots, lamps);
        }
        return cars;
    }

    /// <summary>
    /// <paramref name="car"/> warped to <paramref name="fit"/>: stretched along its length between its tips and axles so
    /// they land on the vehicle's, scaled across to its width, and in height so the hub and the roof land on its own.
    /// A wheel arch then rings the game's wheel, whatever the vehicle's proportions against the real car's; the
    /// normals follow the same stretch.
    /// </summary>
    public static Fitted Fit(Car car, MeasuredBody.Fit fit)
    {
        var z = new Warp(new[] { -car.Length / 2f, car.RearZ, car.FrontZ, car.Length / 2f },
                         new[] { -fit.Length / 2f, fit.Rear.Z, fit.Front.Z, fit.Length / 2f });
        float hub = (fit.Front.HubY + fit.Rear.HubY) / 2f;
        float height = fit.Height > 0f ? fit.Height : car.Height * hub / car.HubY;
        var y = new Warp(new[] { 0f, car.HubY, car.Height }, new[] { 0f, hub, height });
        float across = fit.Width / car.Width;

        var vertices = new Vector3[car.Positions.Length];
        var normals = new Vector3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = car.Positions[i];
            vertices[i] = new Vector3(p.X * across, y.At(p.Y), z.At(p.Z));
            var n = car.Normals[i];
            var bent = new Vector3(n.X / across, n.Y / y.Slope(p.Y), n.Z / z.Slope(p.Z));
            normals[i] = bent.LengthSquared() > 0f ? Vector3.Normalize(bent) : n;
        }
        // The game's tyres are its physics' own, not the model's: what is left of a wheel well inside one is taken out.
        var kept = new List<int>(car.Indices.Length);
        var slots = new List<byte>(car.Slots.Length);
        for (int t = 0; t < car.Slots.Length; t++)
        {
            var m = (vertices[car.Indices[3 * t]] + vertices[car.Indices[3 * t + 1]] + vertices[car.Indices[3 * t + 2]]) / 3f;
            if (InTyre(m, fit.Front) || InTyre(m, fit.Rear)) continue;
            kept.Add(car.Indices[3 * t]); kept.Add(car.Indices[3 * t + 1]); kept.Add(car.Indices[3 * t + 2]);
            slots.Add(car.Slots[t]);
        }
        var mesh = new MeshAsset(vertices, kept.ToArray(), slots.ToArray(), closed: false, convex: false);

        var lamps = new List<CarFittings.Lamp>();
        foreach (var l in car.Lamps)
        {
            bool front = l.Z > 0f;
            // The face as CarFittings puts one: a centimetre into the surface and the rest proud of it.
            float at = z.At(l.Z) + (front ? 1f : -1f) * (CarFittings.FaceDepth / 2f - 0.01f);
            // The model has its own lens and housing in the mesh, which a flat white or red box in front of it only hides,
            // and at a raked or curved corner the box stands out past the body: so the lit face is drawn only while it
            // is lit, like a pop-up lamp's, and by day the model's own lamp shows.
            var centre = new Vector3(l.X * across, y.At(l.Y), at);
            float width = l.Width * across, height2 = l.Height * y.Slope(l.Y);
            var kind = l.Kind switch { 0 => CarFittings.LampKind.Head, 1 => CarFittings.LampKind.Tail, _ => CarFittings.LampKind.Indicator };
            lamps.Add(new CarFittings.Lamp(kind, l.Side, centre, width, height2, Hidden: true, Raised: l.Raised * y.Slope(l.Y)));
            if (kind != CarFittings.LampKind.Tail) continue;
            float inner = MathF.Max(MathF.Abs(centre.X) - width / 2f - 0.02f - CarFittings.ReverseWidth / 2f,
                                    CarFittings.ReverseWidth / 2f + 0.005f);
            lamps.Add(new CarFittings.Lamp(CarFittings.LampKind.Reverse, l.Side, new Vector3(l.Side * inner, centre.Y, at),
                                           CarFittings.ReverseWidth, CarFittings.ReverseHeight, Hidden: true));
        }
        float cabinFront = z.At(car.CabinFront), cabinRear = z.At(car.CabinRear);
        var bar = CarFittings.BarOn(height, (cabinFront + cabinRear) / 2f, fit.Width, cabinFront - cabinRear);
        // An imported body has no door of its own to swing: its doors are part of its panels.
        return new Fitted(mesh, normals, new CarFittings.Fit(lamps, bar, Array.Empty<CarFittings.DoorPanel>()));
    }

    /// <summary>
    /// A loft outline for the same cabin parts on a baked car: its curves sampled from the fitted skin, its roof from
    /// the top of the side glass, its windscreen foot from the front-most glass and its rear window from the rear-most
    /// glass. Fitted to <paramref name="fit"/>, so <see cref="BodyParts.BuildCabin"/> puts the seats, wheel, mirror,
    /// carpet and headliner inside the baked shell.
    /// </summary>
    internal static MeasuredBody.Outline CabinOutline(Car car, Fitted fitted, MeasuredBody.Fit fit, string cabin,
                                                       int year, bool rhd)
    {
        var mesh = fitted.Mesh;
        var verts = mesh.Vertices;
        var idx = mesh.Indices;
        var slots = mesh.TriangleSurface;
        float halfW = fit.Width / 2f - 0.012f;
        var sideGlass = new List<Vector3>();
        var allGlass = new List<Vector3>();
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            if (slots[t] != (byte)MeasuredBody.Slot.Glass) continue;
            var a = verts[idx[3 * t]];
            var b = verts[idx[3 * t + 1]];
            var c = verts[idx[3 * t + 2]];
            allGlass.Add(a); allGlass.Add(b); allGlass.Add(c);
            var n = Vector3.Cross(b - a, c - a);
            float len = n.Length();
            if (len > 1e-8f && MathF.Abs(n.X) / len > 0.55f)
            {
                sideGlass.Add(a); sideGlass.Add(b); sideGlass.Add(c);
            }
        }
        float zMin = mesh.BoundsMin.Z, zMax = mesh.BoundsMax.Z;
        float sOfZ(float z) => z - fit.Rear.Z;
        float LinearZ(float carZ)
        {
            float wb = MathF.Max(car.FrontZ - car.RearZ, 1e-3f);
            if (carZ <= car.RearZ)
                return fit.Rear.Z + (carZ - car.RearZ) * (fit.Rear.Z + fit.Length / 2f) / MathF.Max(car.RearZ + car.Length / 2f, 1e-3f);
            if (carZ <= car.FrontZ)
                return fit.Rear.Z + (carZ - car.RearZ) * (fit.Front.Z - fit.Rear.Z) / wb;
            return fit.Front.Z + (carZ - car.FrontZ) * (fit.Length / 2f - fit.Front.Z) / MathF.Max(car.Length / 2f - car.FrontZ, 1e-3f);
        }
        float roofRearZ, roofFrontZ, waist;
        if (sideGlass.Count > 0)
        {
            float sy0 = sideGlass.Min(p => p.Y), sy1 = sideGlass.Max(p => p.Y);
            waist = sy0;
            float cut = sy0 + 0.70f * (sy1 - sy0);
            var high = sideGlass.Where(p => p.Y >= cut).ToList();
            roofRearZ = high.Min(p => p.Z);
            roofFrontZ = high.Max(p => p.Z);
        }
        else
        {
            roofRearZ = LinearZ(car.CabinRear);
            roofFrontZ = LinearZ(car.CabinFront) - 0.20f;
            waist = LinearZ(car.Waist);
        }
        if (roofFrontZ <= roofRearZ + 0.10f) roofFrontZ = MathF.Min(zMax - 0.10f, roofRearZ + 0.60f);
        float footZ = roofFrontZ + 0.35f;
        float baseZ = roofRearZ - 0.30f;
        if (allGlass.Count > 0)
        {
            footZ = MathF.Min(zMax - 0.04f, MathF.Max(allGlass.Max(p => p.Z), roofFrontZ + 0.10f));
            baseZ = MathF.Min(allGlass.Min(p => p.Z), roofRearZ - 0.05f);
        }
        if (footZ <= roofFrontZ + 0.08f) footZ = MathF.Min(zMax - 0.04f, roofFrontZ + 0.30f);
        float hubFit = (fit.Front.HubY + fit.Rear.HubY) / 2f;
        float heightFit = fit.Height > 0f ? fit.Height : car.Height * hubFit / MathF.Max(car.HubY, 1e-3f);
        float MapY(float y) => y <= car.HubY
            ? y * hubFit / MathF.Max(car.HubY, 1e-3f)
            : hubFit + (y - car.HubY) * (heightFit - hubFit) / MathF.Max(car.Height - car.HubY, 1e-3f);
        float underside = MapY(car.Underside);
        float floorBase = MathF.Max(0.06f, MathF.Min(underside + 0.005f, waist - 0.10f));

        float VerticalAt(float z, float x, bool highest, List<int> tris)
        {
            float best = highest ? float.NegativeInfinity : float.PositiveInfinity;
            foreach (int t in tris)
            {
                var a = verts[idx[3 * t]];
                var b = verts[idx[3 * t + 1]];
                var c = verts[idx[3 * t + 2]];
                float det = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
                if (MathF.Abs(det) < 1e-8f) continue;
                float dx = x - a.X, dz = z - a.Z;
                float u = (dx * (c.Z - a.Z) - dz * (c.X - a.X)) / det;
                float v = ((b.X - a.X) * dz - (b.Z - a.Z) * dx) / det;
                if (u < -1e-5f || v < -1e-5f || u + v > 1f + 1e-5f) continue;
                float y = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
                if (highest ? y > best : y < best) best = y;
            }
            return best;
        }
        float TopAt(float z, List<int> tris)
        {
            float best = float.NegativeInfinity;
            foreach (float x in new[] { 0f, 0.12f, -0.12f })
            {
                float y = VerticalAt(z, x, true, tris);
                if (!float.IsNegativeInfinity(y) && y > best) best = y;
            }
            return float.IsNegativeInfinity(best) ? fit.Height : best;
        }
        float LowAt(float z, List<int> tris)
        {
            float best = float.PositiveInfinity;
            void Edge(Vector3 p, Vector3 q)
            {
                if (MathF.Abs(p.Z - q.Z) < 1e-8f)
                {
                    if (MathF.Abs(p.Z - z) < 1e-4f) { best = MathF.Min(best, MathF.Min(p.Y, q.Y)); }
                    return;
                }
                if ((p.Z - z) * (q.Z - z) > 1e-10f) return;
                float t = (z - p.Z) / (q.Z - p.Z);
                if (t < -1e-4f || t > 1f + 1e-4f) return;
                float y = p.Y + (q.Y - p.Y) * t;
                if (y < best) best = y;
            }
            foreach (int t in tris)
            {
                var a = verts[idx[3 * t]];
                var b = verts[idx[3 * t + 1]];
                var c = verts[idx[3 * t + 2]];
                Edge(a, b); Edge(b, c); Edge(c, a);
            }
            return float.IsPositiveInfinity(best) ? floorBase : best;
        }
        float SideAtZ(float z, List<int> tris)
        {
            float best = 0f;
            foreach (float f in new[] { 0.35f, 0.65f, 0.95f })
            {
                float y = floorBase + (waist - floorBase) * f;
                foreach (int t in tris)
                {
                    var a = verts[idx[3 * t]];
                    var b = verts[idx[3 * t + 1]];
                    var c = verts[idx[3 * t + 2]];
                    if (y < MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) || y > MathF.Max(a.Y, MathF.Max(b.Y, c.Y))) continue;
                    float det = (b.Y - a.Y) * (c.Z - a.Z) - (b.Z - a.Z) * (c.Y - a.Y);
                    if (MathF.Abs(det) < 1e-8f) continue;
                    float dy = y - a.Y, dz = z - a.Z;
                    float u = (dy * (c.Z - a.Z) - dz * (c.Y - a.Y)) / det;
                    float v = ((b.Y - a.Y) * dz - (b.Z - a.Z) * dy) / det;
                    if (u < -1e-5f || v < -1e-5f || u + v > 1f + 1e-5f) continue;
                    float x = a.X + u * (b.X - a.X) + v * (c.X - a.X);
                    if (x > best) best = x;
                }
            }
            return Math.Clamp(best > 0.05f ? best : halfW, 0.28f, halfW);
        }
        var zStations = new List<float>();
        for (int i = 0; i < 18; i++) zStations.Add(zMin + (zMax - zMin) * (i + 0.5f) / 18f);
        foreach (float special in new[] { roofRearZ, roofFrontZ, footZ, baseZ })
            zStations.Add(Math.Clamp(special, zMin + 0.01f, zMax - 0.01f));
        zStations.Sort();
        for (int i = zStations.Count - 1; i > 0; i--)
            if (zStations[i] - zStations[i - 1] < 0.025f) zStations.RemoveAt(i);
        int count = zStations.Count;
        var near = new List<int>[count];
        for (int i = 0; i < count; i++) near[i] = new List<int>();
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            var a = verts[idx[3 * t]];
            var b = verts[idx[3 * t + 1]];
            var c = verts[idx[3 * t + 2]];
            float z0 = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - 1e-4f;
            float z1 = MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) + 1e-4f;
            for (int i = 0; i < count; i++)
                if (zStations[i] >= z0 && zStations[i] <= z1) near[i].Add(t);
        }
        var top = new Vector2[count];
        var belt = new Vector2[count];
        var sideHalf = new Vector2[count];
        var beltHalf = new Vector2[count];
        var topHalf = new Vector2[count];
        var sill = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float z = zStations[i];
            float s = sOfZ(z);
            top[i] = new Vector2(s, MathF.Max(TopAt(z, near[i]), floorBase + 0.22f));
            float topY = top[i].Y;
            belt[i] = new Vector2(s, MathF.Max(floorBase + 0.06f, MathF.Min(waist, topY - 0.04f)));
            float w = SideAtZ(z, near[i]);
            sideHalf[i] = new Vector2(s, w);
            beltHalf[i] = new Vector2(s, w * 0.93f);
            topHalf[i] = new Vector2(s, w * 0.70f);
            float floor = z < fit.Rear.Z - 0.02f
                ? MathF.Max(floorBase, LowAt(z, near[i]) + 0.03f)
                : floorBase;
            floor = MathF.Min(floor, belt[i].Y - 0.12f);
            sill[i] = new Vector2(s, floor);
        }
        float wb = fit.Front.Z - fit.Rear.Z;
        float rearTip = -fit.Length / 2f - fit.Rear.Z;
        float frontTip = fit.Length / 2f - fit.Rear.Z;
        var windscreen = new Vector2(sOfZ(roofFrontZ), sOfZ(footZ));
        var backWindow = new Vector2(sOfZ(baseZ), sOfZ(roofRearZ));
        var roof = new Vector2(sOfZ(roofRearZ), sOfZ(roofFrontZ));
        return new MeasuredBody.Outline(wb, rearTip, frontTip, fit.Width,
            fit.Height > 0f ? fit.Height : mesh.BoundsMax.Y,
            top, belt, sill, sideHalf, beltHalf, topHalf, 0.05f, 0.04f, windscreen, backWindow, roof,
            Array.Empty<Vector2[]>(), Array.Empty<Vector2[]>(), Array.Empty<MeasuredBody.Fitting>(),
            Bed: null, FitHeight: false, Year: year, Parts: null, SideStripe: null, Coats: null, Painted: null,
            Class: "", Cabin: cabin, Rhd: rhd, Baked: true);
    }

    // Whether a point is inside either tyre of an axle: its hub's height is the tyre's unloaded radius.
    private static bool InTyre(Vector3 p, MeasuredBody.Axle axle)
    {
        float dy = p.Y - axle.HubY, dz = p.Z - axle.Z;
        return dy * dy + dz * dz < 0.95f * 0.95f * axle.HubY * axle.HubY && MathF.Abs(MathF.Abs(p.X) - axle.Track / 2f) < 0.95f * axle.TyreWidth / 2f;
    }

    // A piecewise-linear map of one axis: the knots as baked and where each goes; held straight past the ends.
    private sealed class Warp(float[] from, float[] to)
    {
        public float At(float v)
        {
            int s = Segment(v);
            return to[s] + (v - from[s]) * Rate(s);
        }

        public float Slope(float v) => Rate(Segment(v));

        private int Segment(float v)
        {
            int s = 0;
            while (s < from.Length - 2 && v > from[s + 1]) s++;
            return s;
        }

        private float Rate(int s) => MathF.Max((to[s + 1] - to[s]) / MathF.Max(from[s + 1] - from[s], 1e-4f), 1e-3f);
    }
}
