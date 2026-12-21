using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// A box drawn on a body over its shell (docs/GRAPHICS.md 7.4, stage 6 steps 4 to 7): a lamp's face, a light bar's
/// lens, a door swung open and the opening it leaves. In the body's frame (x right, y up from the road, z forward):
/// <paramref name="At"/> is its centre and <paramref name="Turn"/> its turn about that centre.
/// </summary>
/// <param name="Key">The body's own name for it, which keeps its mesh from frame to frame.</param>
/// <param name="Size">Its full size along its own x, y and z.</param>
/// <param name="Colour">A flat part's colour, or a lamp's lens (linear); a door takes the body's door face instead.</param>
/// <param name="CastsShadow">False for a light's own fitting (diffuser, lens, frame): not drawn into the lamps' shadow passes.</param>
/// <param name="Glow">A lamp's colour, its luminance 1 (linear).</param>
/// <param name="Luminance">A lamp's luminance, cd/m²; nought is a lamp switched off, which is only its lens.</param>
public readonly record struct Part(int Key, PartKind Kind, Vector3 Size, Vector3 At, Quaternion Turn, Vector3 Colour,
                                   float Roughness, Vector3 Glow = default, float Luminance = 0f,
                                   bool CastsShadow = true, PartShape? Shape = null, byte Slot = 0);

/// <summary>A body part's small mesh, shared by body builds and compared by its content hash, so two systems'
/// frames of the same car are equal.</summary>
public sealed class PartShape(MeshAsset mesh) : IEquatable<PartShape>
{
    public readonly MeshAsset Mesh = mesh;

    public bool Equals(PartShape? other) => other is not null && other.Mesh.Hash == Mesh.Hash;
    public override bool Equals(object? obj) => Equals(obj as PartShape);
    public override int GetHashCode() => Mesh.Hash.GetHashCode();
}

/// <summary>A fitting drawn with a body: its triangles in the body's frame, its surface slot and the door it rides
/// when that door swings (-1 for the body).</summary>
public sealed record MountedPart(int Door, byte Slot, MeshAsset Shape);

/// <summary>How a <see cref="Part"/> is drawn.</summary>
public enum PartKind
{
    /// <summary>In a flat colour.</summary>
    Flat,
    /// <summary>As the body's doors are: in its paint if they are painted, else in their material.</summary>
    Door,
    /// <summary>As a lamp's face: its lens, glowing.</summary>
    Lamp,
    /// <summary>A body part's own mesh in its slot's paint (<see cref="Part.Shape"/>).</summary>
    Mounted,
}

/// <summary>
/// Where a body's lamps, light bar and doors are, from its shell's measures alone (docs/GRAPHICS.md 7.4): nothing here
/// knows what kind of vehicle it is, so a measured body fits them as a box shell does. A body that knows its own doors
/// gives them as <see cref="DoorPanel"/>s; anything else has them cut from its cabin's sides.
/// </summary>
public static class CarFittings
{
    /// <summary>
    /// A door in the body's frame: hinged on the vertical line at (<paramref name="HingeX"/>, <paramref name="HingeZ"/>),
    /// its front edge on the body's side (right for a positive x), <paramref name="Width"/> long behind that, from
    /// <paramref name="Bottom"/> to <paramref name="Top"/> above the road. It swings outward about its hinge.
    /// </summary>
    public readonly record struct DoorPanel(float HingeX, float HingeZ, float Width, float Bottom, float Top)
    {
        /// <summary>+1 for a door on the right, -1 on the left.</summary>
        public float Side => HingeX < 0f ? -1f : 1f;

        /// <summary>Where along the body the door's middle is.</summary>
        public float MiddleZ => HingeZ - Width / 2f;
    }

    /// <summary>What a lamp is for. An indicator is an amber direction indicator; a body without one at the back
    /// flashes its tail lamps instead, as American cars do.</summary>
    public enum LampKind { Head, Tail, Reverse, Indicator }

    /// <summary>A lamp's face: centred on <paramref name="At"/> on the body's front or back, <paramref name="Width"/>
    /// across and <paramref name="Height"/> high, on <paramref name="Side"/> (+1 right, -1 left). A
    /// <paramref name="Hidden"/> lamp is behind a cover that opens only while it is lit, so it is drawn only then.
    /// A <paramref name="Recessed"/> lamp has its own lens in the body's end and is drawn only while lit. A pop-up
    /// lamp stands <paramref name="Raised"/> metres above the bonnet under its face while lit, in a pod of the body's
    /// colour.</summary>
    public readonly record struct Lamp(LampKind Kind, float Side, Vector3 At, float Width, float Height,
                                       bool Hidden = false, bool Recessed = false, float Raised = 0f)
    {
        public float Area => Width * Height;
    }

    /// <summary>A light bar across the roof: the middle of its underside, and its size.</summary>
    public readonly record struct Bar(Vector3 Base, Vector3 Size)
    {
        /// <summary>Where its light comes from: the middle of the bar.</summary>
        public Vector3 Centre => Base + new Vector3(0f, Size.Y / 2f, 0f);
    }

    /// <summary>One lit surface of a passenger saloon, in the body's frame: a ceiling light strip, a liner panel
    /// (a side wall or the back wall) seen through the windows. Centre and full size.</summary>
    public readonly record struct SaloonPanel(Vector3 At, Vector3 Size, SaloonKind Kind);

    /// <summary>What a saloon panel is: a ceiling light strip, a wall liner (upper, lower), a seat back, a grab rail or pole.</summary>
    public enum SaloonKind { Strip, Liner, LinerLow, Seat, Rail }

    /// <summary>A passenger saloon's lit surfaces, with the floor they light: its width and length, m.</summary>
    public sealed record Saloon(IReadOnlyList<SaloonPanel> Panels, float Width, float Length);

    /// <summary>A body's fittings. <paramref name="Saloon"/> is a passenger saloon's lit surfaces (a bus's), null for a
    /// body that has none; <paramref name="Mounted"/> are the small body parts drawn over the shell.</summary>
    public sealed record Fit(IReadOnlyList<Lamp> Lamps, Bar Roof, IReadOnlyList<DoorPanel> Doors, Saloon? Saloon = null,
                             IReadOnlyList<MountedPart>? Mounted = null)
    {
        /// <summary>Whether it has amber indicators at the back; without, its tail lamps flash for a turn.</summary>
        public bool RearIndicators { get; } = Lamps.Any(l => l.Kind == LampKind.Indicator && l.At.Z < 0f);
    }

    // The faces' sizes: what a car's lamps measure, roughly. ESTIMATES, as are the heights below inside R48's limits.
    private const float HeadWidth = 0.28f, HeadHeight = 0.14f;
    private const float TailWidth = 0.25f, TailHeight = 0.12f;
    internal const float ReverseWidth = 0.10f, ReverseHeight = 0.08f;
    private const float IndicatorWidth = 0.12f, IndicatorHeight = 0.06f;
    // UN ECE R48's lowest mounting height for a direction indicator, m.
    private const float IndicatorLowest = 0.35f;
    // How far a face's outer edge sits in from the body's side, m: UN ECE R48 asks within 400 mm.
    private const float EdgeInset = 0.05f;
    // UN ECE R48's mounting heights above the road for a dipped beam, m.
    private const float HeadLowest = 0.5f, HeadHighest = 1.2f;
    // A roof bar's size, m: about what a patrol car's carries. ESTIMATE.
    private const float BarWidth = 1.2f, BarHeight = 0.12f, BarDepth = 0.3f;
    /// <summary>How thick a lamp's face is drawn, and how far it stands proud of the body's end, m.</summary>
    public const float FaceDepth = 0.03f;
    /// <summary>A cabin this long or longer has two doors a side, m: a front and a rear.</summary>
    public const float TwoDoorCabin = 1.8f;

    /// <summary>The fittings of a body built from <paramref name="spec"/>: its doors are <paramref name="doors"/> when it
    /// knows them, else cut from its cabin's sides.</summary>
    public static Fit Of(BodyShellSpec spec, IReadOnlyList<DoorPanel>? doors = null)
    {
        var s = spec.Sections;
        float half = spec.Width / 2f;
        var rear = s[0];
        var front = s[^1];
        var lamps = new List<Lamp>(8);
        // A face's height: a share of the way from the underside up to the waist or the end's top, whichever is lower.
        float headY = Math.Clamp(spec.Underside + 0.6f * (MathF.Min(front.Top, spec.Waist) - spec.Underside), HeadLowest, HeadHighest);
        headY = MathF.Min(headY, front.Top - HeadHeight / 2f);
        float tailY = MathF.Min(spec.Underside + 0.75f * (MathF.Min(rear.Top, spec.Waist) - spec.Underside), rear.Top - TailHeight / 2f);
        float frontZ = front.ToZ + FaceDepth / 2f - 0.01f, rearZ = rear.FromZ - FaceDepth / 2f + 0.01f;
        foreach (float side in new[] { -1f, 1f })
        {
            float headX = side * (half - EdgeInset - HeadWidth / 2f);
            lamps.Add(new Lamp(LampKind.Head, side, new Vector3(headX, headY, frontZ), HeadWidth, HeadHeight));
            // The front indicator under the head lamp's outer edge.
            float indicatorY = MathF.Max(headY - HeadHeight / 2f - 0.03f - IndicatorHeight / 2f, IndicatorLowest);
            float indicatorX = side * (half - EdgeInset - IndicatorWidth / 2f);
            lamps.Add(new Lamp(LampKind.Indicator, side, new Vector3(indicatorX, indicatorY, frontZ), IndicatorWidth, IndicatorHeight));
            float tailX = side * (half - EdgeInset - TailWidth / 2f);
            lamps.Add(new Lamp(LampKind.Tail, side, new Vector3(tailX, tailY, rearZ), TailWidth, TailHeight));
            float reverseX = side * (half - EdgeInset - TailWidth - EdgeInset - ReverseWidth / 2f);
            lamps.Add(new Lamp(LampKind.Reverse, side, new Vector3(reverseX, tailY, rearZ), ReverseWidth, ReverseHeight));
        }

        // The bar sits on the highest length's roof, across the middle of it.
        var roof = s[0];
        foreach (var section in s) if (section.Top > roof.Top) roof = section;
        var bar = BarOn(roof.Top, (roof.FromZ + roof.ToZ) / 2f, spec.Width, roof.ToZ - roof.FromZ);

        return new Fit(lamps, bar, doors ?? DoorsOf(spec));
    }

    /// <summary>A light bar across a roof whose top is <paramref name="top"/> above the road, its middle
    /// <paramref name="middleZ"/> along the body, on a body <paramref name="width"/> wide with a roof
    /// <paramref name="roofLength"/> long.</summary>
    public static Bar BarOn(float top, float middleZ, float width, float roofLength)
        => new(new Vector3(0f, top, middleZ),
               new Vector3(MathF.Min(BarWidth, width - 0.2f), BarHeight, MathF.Min(BarDepth, roofLength - 0.1f)));

    /// <summary>
    /// A box shell's doors: each cabin's side below its waist, the shell's own door face, cut into a front and a rear
    /// door when the cabin is long enough to seat two rows.
    /// </summary>
    public static IReadOnlyList<DoorPanel> DoorsOf(BodyShellSpec spec)
    {
        var doors = new List<DoorPanel>();
        foreach (var c in spec.Sections)
        {
            if (!c.Cabin) continue;
            float length = c.ToZ - c.FromZ;
            int count = length >= TwoDoorCabin ? 2 : 1;
            float width = length / count;
            foreach (float side in new[] { -1f, 1f })
                for (int i = 0; i < count; i++)
                    doors.Add(new DoorPanel(side * spec.Width / 2f, c.ToZ - i * width, width, spec.Underside, spec.Waist));
        }
        return doors;
    }

    /// <summary>The door a door sound came from: on its latch's side, the one whose middle is nearest the door's
    /// middle, which is <paramref name="toMiddle"/> forward of the latch. -1 when the body has no door on that side.</summary>
    public static int DoorAt(IReadOnlyList<DoorPanel> doors, Vector3 latch, float toMiddle)
    {
        float side = latch.X < 0f ? -1f : 1f;
        int best = -1;
        float bestGap = float.MaxValue;
        for (int i = 0; i < doors.Count; i++)
        {
            if (doors[i].Side != side) continue;
            float gap = MathF.Abs(doors[i].MiddleZ - (latch.Z + toMiddle));
            if (gap < bestGap) { bestGap = gap; best = i; }
        }
        return best;
    }

    /// <summary>How thick a door is drawn, m.</summary>
    public const float DoorThickness = 0.04f;

    /// <summary>Where a body-frame part at rest goes when its <paramref name="door"/> is swung <paramref name="radians"/>
    /// open: the turn and the translation that carry a body-frame point about the hinge line.</summary>
    public static (Vector3 At, Quaternion Turn) Swing(DoorPanel door, float radians)
    {
        if (radians <= 0f) return (Vector3.Zero, Quaternion.Identity);
        // An outward swing: on the right the rear edge (-z) goes to +x, which is a turn of -radians about +y.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -door.Side * radians);
        var hinge = new Vector3(door.HingeX, 0f, door.HingeZ);
        return (hinge - Vector3.Transform(hinge, turn), turn);
    }

    /// <summary>
    /// A door swung <paramref name="radians"/> open about its hinge, as a part, and the dark opening it leaves in the
    /// side as a second; nothing for a shut door, which the shell's own door face draws. The rear edge swings out.
    /// </summary>
    public static void Swung(DoorPanel door, float radians, int key, Vector3 opening, List<Part> into)
    {
        if (radians <= 0f) return;
        float height = door.Top - door.Bottom, midY = (door.Bottom + door.Top) / 2f;
        // An outward swing: on the right the rear edge (-z) goes to +x, which is a turn of -radians about +y.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -door.Side * radians);
        float sideX = door.HingeX;
        var hinge = new Vector3(sideX, midY, door.HingeZ);
        var centre = hinge + Vector3.Transform(new Vector3(door.Side * DoorThickness / 2f, 0f, -door.Width / 2f), turn);
        into.Add(new Part(key, PartKind.Door, new Vector3(DoorThickness, height, door.Width), centre, turn, default, 0f));
        // The opening: flat on the side where the door was, just proud of the shell's door face.
        into.Add(new Part(key + 1, PartKind.Flat, new Vector3(0.01f, height, door.Width),
                          new Vector3(sideX + door.Side * 0.005f, midY, door.MiddleZ), Quaternion.Identity, opening, 0.9f));
    }
}
