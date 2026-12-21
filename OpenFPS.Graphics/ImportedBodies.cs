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
