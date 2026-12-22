using System.Numerics;
using OpenFPS.Geometry;
using static OpenFPS.Graphics.MeasuredBody;

namespace OpenFPS.Graphics;

/// <summary>
/// The 48 ft dry van's picture body (docs/TRAILER.md section 5, stage 8): a rectangular aluminium box on the
/// geometry's own figures, with corner posts, rails, side posts and roof bows at 24 in centres, fixed swing rear
/// doors, lamps and conspicuity tape, landing gear and a sliding tandem frame. It draws only; the collider, wire
/// and sound keep their own figures.
/// </summary>
public static class TrailerBody
{
    public const string Preset = "dry_van_48";

    /// <summary>Whether <paramref name="preset"/> names the dry van this picture body draws.</summary>
    public static bool Has(string? preset) => string.Equals(preset, Preset, StringComparison.OrdinalIgnoreCase);

    /// <summary>The figures the body takes from <see cref="OpenFPS.Physics.TrailerGeometry"/> (docs/TRAILER.md
    /// section 1): the picture never types them again.</summary>
    public readonly record struct Figures(
        float Length, float Width, float Height, float DeckHeight, float Underside,
        float NoseZ, float RearZ, float KingpinZ, float LandingGearZ,
        float TandemAxleForwardZ, float TandemAxleRearZ, float TandemCentreZ,
        float WheelTrack, float TyreRadius, float TyreWidth, float RimRadius, float FifthWheelHeight);

    public enum Kind
    {
        CornerPost, TopRail, BottomRail, SidePost, RoofRib,
        FrontMarker, SideMarker, Reflector, ConspicuityTape,
        DoorHinge, LockRod, LockKeeper, DoorHandle, DoorSeal, DoorRetainer,
        TailLamp, TurnLamp, ReverseLamp, UnderrideGuard, LandingGear, LandingGearFoot, LandingGearCrank,
        FrameRail, Crossmember, SliderRail, SpringHanger, LeafSpring, AxleTube, Shock,
        MudFlap, Plate, PlateFrame, DeckEdge, Kingpin,
    }

    /// <summary>One piece of the van's fittings in its own frame, one slot each, with the outward hint of each
    /// triangle for the winding test.</summary>
    public sealed record Piece(Kind Kind, Slot Slot, int Side, MeshAsset Shape, Vector3[] Outward);

    /// <summary>The built van: its shell mesh, materials, livery coats, grouped parts for the picture, rims and
    /// the logical pieces the tests read.</summary>
    public sealed record Built(MeshAsset Mesh, IReadOnlyList<string> Materials, IReadOnlyList<Coat> Coats,
                               IReadOnlyList<MountedPart> Mounted, IReadOnlyList<Rim> Rims,
                               IReadOnlyList<Piece> Parts, string LiveryName, uint PopularSlots = 0)
    {
        public int PartTriangles => Parts.Sum(p => p.Shape.TriangleCount);
        public int Triangles => Mesh.TriangleCount + PartTriangles;
    }

    /// <summary>The livery name trailer id <paramref name="id"/> wears (docs/TRAILER.md section 5).</summary>
    public static string LiveryNameFor(int id) => MeasuredBody.TrailerLiveryNameFor(Preset, id);

    // The dry van's picture figures beside the geometry's own: 24 in post and roof-bow spacing is the
    // docs/TRAILER.md section 1 baseline (period spacing to confirm); the rest are ESTIMATES from period vans.
    private const float PanelInset = 0.02f;      // the shell sits 2 cm inside the collider so posts, rails and tape reach its face
    private const float PostSpacing = 0.6096f;   // 24 in, docs/TRAILER.md section 1 side posts and roof bows, to confirm
    private const float RailDepth = 0.15f;       // top and bottom rail height (ESTIMATE)
    private const float CornerPost = 0.10f;      // corner post width and depth (ESTIMATE)
    private const float SidePostWidth = 0.04f;   // side post face width (ESTIMATE)
    private const float SidePostDepth = 0.04f;   // side post depth from the panel (ESTIMATE)
    private const float RoofCrown = 0.025f;      // shallow roof crown (ESTIMATE)
    private const float RoofRibHeight = 0.012f;  // roof-bow rib height (ESTIMATE)
    private const float RoofRibWidth = 0.04f;    // roof-bow rib width along the van (ESTIMATE)
    private const float StripeBottom = 1.45f, StripeTop = 1.75f; // side stripe band (ESTIMATE)
    private const float TapeWidth = 0.0508f;     // 2 in, FMVSS 108 S5.7.1.3 conspicuity tape width
    private const float TapeSegment = 0.30f;     // red and white alternating tape segment (ESTIMATE)
    private const float TapeGap = 0.004f;        // gap between tape segments (ESTIMATE)
    private const float DoorInset = 0.10f;       // corner-post and seal width beside the rear opening (ESTIMATE)
    private const float DoorHeader = 0.12f;      // rear header above the doors (ESTIMATE)
    private const float RecessHalfWidth = 0.55f; // fifth-wheel recess half width (ESTIMATE)
    private const float RecessHalfLength = 0.65f; // fifth-wheel recess half length (ESTIMATE)
    private const float SideEdge = 0.005f;       // rails and posts stop 5 mm short of the box face so tape sits proud

    /// <summary>
    /// Builds the dry van at <paramref name="figures"/> in the livery trailer id <paramref name="id"/> picks
    /// (docs/TRAILER.md section 5).
    /// </summary>
    public static Built Build(Figures figures, int id = 0, string preset = Preset)
    {
        var livery = MeasuredBody.TrailerLiveryFor(preset, id);
        float halfW = figures.Width * 0.5f;
        float nose = figures.NoseZ, rear = figures.RearZ;
        float underside = figures.Underside, deck = figures.DeckHeight, top = figures.Height;
        float skin = halfW - PanelInset;
        float noseFace = nose - PanelInset;
        float rearFace = rear + 0.03f;
        float doorHalf = halfW - DoorInset;
        float doorTop = top - DoorHeader;
        float RoofY(float x) => top - RoofRibHeight - RoofCrown * (x / halfW) * (x / halfW);

        var shell = new ShellBuilder();
        // The box shell: thin aluminium sides with the stripe band, front wall, crowned roof, underside with the
        // fifth-wheel recess and the fixed rear doors closing the box.
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * skin;
            var n = new Vector3(side, 0f, 0f);
            shell.Quad(new(x, underside, rearFace), new(x, underside, noseFace), new(x, StripeBottom, noseFace),
                       new(x, StripeBottom, rearFace), n, Slot.Panel);
            shell.Quad(new(x, StripeBottom, rearFace), new(x, StripeBottom, noseFace), new(x, StripeTop, noseFace),
                       new(x, StripeTop, rearFace), n, Slot.Stripe);
            shell.Quad(new(x, StripeTop, rearFace), new(x, StripeTop, noseFace), new(x, top, noseFace),
                       new(x, top, rearFace), n, Slot.Panel);
        }
        shell.Quad(new(-skin, underside, noseFace), new(skin, underside, noseFace), new(skin, top, noseFace),
                   new(-skin, top, noseFace), Vector3.UnitZ, Slot.Panel);

        // The underside is dark steel, with an upward recess round the kingpin where the tractor's 47 in fifth
        // wheel (docs/TRAILER.md section 1) touches it rather than passing through the box.
        float rx = RecessHalfWidth, rz0 = figures.KingpinZ - RecessHalfLength, rz1 = figures.KingpinZ + RecessHalfLength;
        float recessY = figures.FifthWheelHeight;
        var down = -Vector3.UnitY;
        shell.Quad(new(-skin, underside, rearFace), new(-skin, underside, noseFace), new(-rx, underside, noseFace),
                   new(-rx, underside, rearFace), down, Slot.Trim);
        shell.Quad(new(rx, underside, rearFace), new(rx, underside, noseFace), new(skin, underside, noseFace),
                   new(skin, underside, rearFace), down, Slot.Trim);
        shell.Quad(new(-rx, underside, rz1), new(rx, underside, rz1), new(rx, underside, noseFace),
                   new(-rx, underside, noseFace), down, Slot.Trim);
        shell.Quad(new(-rx, underside, rearFace), new(rx, underside, rearFace), new(rx, underside, rz0),
                   new(-rx, underside, rz0), down, Slot.Trim);
        shell.Quad(new(-rx, recessY, rz0), new(-rx, recessY, rz1), new(rx, recessY, rz1), new(rx, recessY, rz0),
                   down, Slot.Trim);
        shell.Quad(new(-rx, underside, rz0), new(-rx, underside, rz1), new(-rx, recessY, rz1), new(-rx, recessY, rz0),
                   Vector3.UnitX, Slot.Trim);
        shell.Quad(new(rx, underside, rz0), new(rx, underside, rz1), new(rx, recessY, rz1), new(rx, recessY, rz0),
                   -Vector3.UnitX, Slot.Trim);
        shell.Quad(new(-rx, underside, rz0), new(rx, underside, rz0), new(rx, recessY, rz0), new(-rx, recessY, rz0),
                   Vector3.UnitZ, Slot.Trim);
        shell.Quad(new(-rx, underside, rz1), new(rx, underside, rz1), new(rx, recessY, rz1), new(-rx, recessY, rz1),
                   -Vector3.UnitZ, Slot.Trim);

        const int roofSegments = 4;
        for (int i = 0; i < roofSegments; i++)
        {
            float x0 = -skin + 2f * skin * i / roofSegments, x1 = -skin + 2f * skin * (i + 1) / roofSegments;
            float y0 = RoofY(x0), y1 = RoofY(x1);
            shell.Quad(new(x0, y0, rearFace), new(x0, y0, noseFace), new(x1, y1, noseFace), new(x1, y1, rearFace),
                       Vector3.UnitY, Slot.Roof);
        }

        var rearward = -Vector3.UnitZ;
        foreach (int side in new[] { -1, 1 })
        {
            float x0 = side < 0 ? -skin : doorHalf, x1 = side < 0 ? -doorHalf : skin;
            shell.Quad(new(x0, underside, rearFace), new(x1, underside, rearFace), new(x1, top, rearFace),
                       new(x0, top, rearFace), rearward, Slot.Panel);
        }
        shell.Quad(new(-doorHalf, underside, rearFace), new(doorHalf, underside, rearFace), new(doorHalf, deck, rearFace),
                   new(-doorHalf, deck, rearFace), rearward, Slot.Trim);
        shell.Quad(new(-doorHalf, doorTop, rearFace), new(doorHalf, doorTop, rearFace), new(doorHalf, top, rearFace),
                   new(-doorHalf, top, rearFace), rearward, Slot.Panel);
        shell.Quad(new(-doorHalf, deck, rearFace), new(-0.005f, deck, rearFace), new(-0.005f, doorTop, rearFace),
                   new(-doorHalf, doorTop, rearFace), rearward, Slot.Door);
        shell.Quad(new(0.005f, deck, rearFace), new(doorHalf, deck, rearFace), new(doorHalf, doorTop, rearFace),
                   new(0.005f, doorTop, rearFace), rearward, Slot.Door);
        shell.Quad(new(-0.005f, deck, rearFace), new(0.005f, deck, rearFace), new(0.005f, doorTop, rearFace),
                   new(-0.005f, doorTop, rearFace), rearward, Slot.Trim);

        var parts = new List<Piece>();
        float edge = halfW - SideEdge;
        int bays = (int)MathF.Round((nose - rear) / PostSpacing);
        float station0 = rear + 0.5f * ((nose - rear) - bays * PostSpacing);

        // Corner posts and top and bottom rails (ESTIMATE sizes from period dry vans).
        foreach (int side in new[] { -1, 1 })
        {
            var cpFront = new PartBuilder();
            cpFront.Box(new(side > 0 ? halfW - CornerPost : -halfW, underside, nose - CornerPost),
                        new(side > 0 ? halfW : -halfW + CornerPost, top, nose));
            Emit(parts, Kind.CornerPost, Slot.Panel, side, cpFront);
            var cpRear = new PartBuilder();
            cpRear.Box(new(side > 0 ? halfW - CornerPost : -halfW, underside, rear),
                       new(side > 0 ? halfW : -halfW + CornerPost, top, rear + CornerPost));
            Emit(parts, Kind.CornerPost, Slot.Panel, side, cpRear);

            var topRail = new PartBuilder();
            topRail.Box(new(side > 0 ? halfW - 0.06f : -edge, top - RailDepth, rear + CornerPost),
                        new(side > 0 ? edge : -halfW + 0.06f, top, nose - CornerPost));
            Emit(parts, Kind.TopRail, Slot.Panel, side, topRail);
            var bottomRail = new PartBuilder();
            bottomRail.Box(new(side > 0 ? halfW - 0.06f : -edge, underside, rear + CornerPost),
                           new(side > 0 ? edge : -halfW + 0.06f, underside + RailDepth, nose - CornerPost));
            Emit(parts, Kind.BottomRail, Slot.Panel, side, bottomRail);

            for (int k = 1; k < bays; k++)
            {
                float z = station0 + k * PostSpacing;
                var post = new PartBuilder();
                post.Box(new(side > 0 ? halfW - SidePostDepth : -edge, underside + RailDepth, z - 0.5f * SidePostWidth),
                         new(side > 0 ? edge : -halfW + SidePostDepth, top - RailDepth, z + 0.5f * SidePostWidth));
                Emit(parts, Kind.SidePost, Slot.Panel, side, post);
            }
        }

        // Roof bows: visible ribs at the same 24 in stations, following the shallow crown.
        for (int k = 1; k < bays; k++)
        {
            float z = station0 + k * PostSpacing;
            var rib = new PartBuilder();
            for (int seg = 0; seg < 2; seg++)
            {
                float x0 = seg == 0 ? -skin : 0f, x1 = seg == 0 ? 0f : skin;
                float b0 = RoofY(x0), b1 = RoofY(x1), t0 = b0 + RoofRibHeight, t1 = b1 + RoofRibHeight;
                float za = z - 0.5f * RoofRibWidth, zb = z + 0.5f * RoofRibWidth;
                rib.Quad(new(x0, t0, za), new(x1, t1, za), new(x1, t1, zb), new(x0, t0, zb), Vector3.UnitY);
                rib.Quad(new(x0, b0, za), new(x1, b1, za), new(x1, t1, za), new(x0, t0, za), -Vector3.UnitZ);
                rib.Quad(new(x0, b0, zb), new(x1, b1, zb), new(x1, t1, zb), new(x0, t0, zb), Vector3.UnitZ);
            }
            Emit(parts, Kind.RoofRib, Slot.Roof, 0, rib);
        }

        // FMVSS 108 S5.1.3 front identification and clearance lamps: three amber identification lamps at 0.24 m
        // (9.4 in) spacing and two amber clearance lamps near the roof edges, 76 x 40 mm lenses (ESTIMATE).
        foreach (float x in new[] { -0.24f, 0f, 0.24f, -(halfW - 0.20f), halfW - 0.20f })
        {
            var lamp = new PartBuilder();
            lamp.Box(new(x - 0.038f, top - 0.26f, noseFace), new(x + 0.038f, top - 0.22f, nose));
            Emit(parts, Kind.FrontMarker, Slot.Indicator, 0, lamp);
        }

        // FMVSS 108 side marker lamps and reflectors: amber near the front and at mid-length, red near the rear on a
        // 48 ft trailer (over 30 ft); heights are ESTIMATES.
        foreach (int side in new[] { -1, 1 })
        {
            float x0 = side > 0 ? skin : -halfW, x1 = side > 0 ? halfW : -skin;
            foreach (var (z, amber) in new[] { (nose - 0.80f, true), (0f, true), (rear + 0.80f, false) })
            {
                var marker = new PartBuilder();
                marker.Box(new(x0, 1.29f, z - 0.07f), new(x1, 1.37f, z + 0.07f));
                Emit(parts, Kind.SideMarker, amber ? Slot.Indicator : Slot.TailLamp, side, marker);
            }
            foreach (var (z, amber) in new[] { (nose - 1.40f, true), (rear + 1.40f, false) })
            {
                var reflector = new PartBuilder();
                reflector.Box(new(x0, 1.31f, z - 0.04f), new(x1, 1.35f, z + 0.04f));
                Emit(parts, Kind.Reflector, amber ? Slot.Indicator : Slot.TailLamp, side, reflector);
            }
        }

        // FMVSS 108 S5.7.1.3 conspicuity tape: 2 in red and white alternating strips along each side and across the
        // rear; the segment length and mounting height are ESTIMATES.
        float tapeY0 = underside + 0.07f, tapeY1 = tapeY0 + TapeWidth;
        float tapeStart = rear + CornerPost + 0.05f, tapeEnd = nose - CornerPost - 0.05f;
        int tapeSegments = Math.Max(1, (int)MathF.Floor((tapeEnd - tapeStart) / TapeSegment));
        foreach (int side in new[] { -1, 1 })
        {
            var red = new PartBuilder();
            var white = new PartBuilder();
            float x = side * halfW;
            for (int k = 0; k < tapeSegments; k++)
            {
                float z0 = tapeStart + k * TapeSegment + 0.5f * TapeGap;
                float z1 = tapeStart + (k + 1) * TapeSegment - 0.5f * TapeGap;
                var b = k % 2 == 0 ? red : white;
                b.Quad(new(x, tapeY0, z0), new(x, tapeY1, z0), new(x, tapeY1, z1), new(x, tapeY0, z1),
                       new Vector3(side, 0f, 0f));
            }
            Emit(parts, Kind.ConspicuityTape, Slot.TailLamp, side, red);
            Emit(parts, Kind.ConspicuityTape, Slot.Plate, side, white);
        }
        {
            var red = new PartBuilder();
            var white = new PartBuilder();
            int rearSegments = Math.Max(1, (int)MathF.Floor(2f * doorHalf / TapeSegment));
            float span = 2f * doorHalf / rearSegments;
            for (int k = 0; k < rearSegments; k++)
            {
                float x0 = -doorHalf + k * span + 0.5f * TapeGap, x1 = -doorHalf + (k + 1) * span - 0.5f * TapeGap;
                var b = k % 2 == 0 ? red : white;
                b.Quad(new(x0, tapeY0, rear), new(x0, tapeY1, rear), new(x1, tapeY1, rear), new(x1, tapeY0, rear),
                       rearward);
            }
            Emit(parts, Kind.ConspicuityTape, Slot.TailLamp, 0, red);
            Emit(parts, Kind.ConspicuityTape, Slot.Plate, 0, white);
        }

        // Rear swing doors, fixed shut (Cody's choice, docs/TRAILER.md section 7 decision 3): hinges on the outer
        // edges, two vertical lock rods with handles and keepers a door, rubber seals and retainers.
        foreach (int side in new[] { -1, 1 })
        {
            float outer = side * (doorHalf - 0.02f);
            for (int h = 0; h < 4; h++)
            {
                float y = deck + 0.25f + h * ((doorTop - deck - 0.50f) / 3f);
                var hinge = new PartBuilder();
                hinge.Cylinder(new(outer, y - 0.06f, rear + 0.02f), new(outer, y + 0.06f, rear + 0.02f), 0.020f, 6);
                Emit(parts, Kind.DoorHinge, Slot.Chrome, side, hinge);
            }
            foreach (float rx0 in new[] { side * 0.12f, side * (doorHalf - 0.12f) })
            {
                var rod = new PartBuilder();
                rod.Cylinder(new(rx0, deck + 0.06f, rear + 0.02f), new(rx0, doorTop - 0.06f, rear + 0.02f), 0.012f, 6);
                Emit(parts, Kind.LockRod, Slot.Chrome, side, rod);
                foreach (float y in new[] { deck + 0.05f, doorTop - 0.05f })
                {
                    var keeper = new PartBuilder();
                    keeper.Box(new(rx0 - 0.05f, y - 0.025f, rear + 0.005f), new(rx0 + 0.05f, y + 0.025f, rear + 0.03f));
                    Emit(parts, Kind.LockKeeper, Slot.Chrome, side, keeper);
                }
                var handle = new PartBuilder();
                handle.Box(new(rx0 - 0.08f, 1.46f, rear + 0.005f), new(rx0 + 0.08f, 1.50f, rear + 0.025f));
                Emit(parts, Kind.DoorHandle, Slot.Chrome, side, handle);
            }
            var seal = new PartBuilder();
            float sealX = side * doorHalf;
            seal.Box(new(sealX - 0.015f, deck, rear + 0.005f), new(sealX + 0.015f, doorTop, rear + 0.03f));
            Emit(parts, Kind.DoorSeal, Slot.Rubber, side, seal);
            var centreSeal = new PartBuilder();
            centreSeal.Box(new(side * 0.015f - 0.015f, deck, rear + 0.005f), new(side * 0.015f + 0.015f, doorTop, rear + 0.03f));
            Emit(parts, Kind.DoorSeal, Slot.Rubber, side, centreSeal);
            foreach (float y in new[] { deck + 0.02f, doorTop - 0.04f })
            {
                var retainer = new PartBuilder();
                float x = side * (doorHalf - 0.05f);
                retainer.Box(new(x - 0.03f, y, rear + 0.005f), new(x + 0.03f, y + 0.03f, rear + 0.03f));
                Emit(parts, Kind.DoorRetainer, Slot.Trim, side, retainer);
            }
        }
        {
            var topSeal = new PartBuilder();
            topSeal.Box(new(-doorHalf, doorTop - 0.02f, rear + 0.005f), new(doorHalf, doorTop, rear + 0.03f));
            Emit(parts, Kind.DoorSeal, Slot.Rubber, 0, topSeal);
            var bottomSeal = new PartBuilder();
            bottomSeal.Box(new(-doorHalf, deck, rear + 0.005f), new(doorHalf, deck + 0.02f, rear + 0.03f));
            Emit(parts, Kind.DoorSeal, Slot.Rubber, 0, bottomSeal);
        }

        // Rear lamps as static lenses: red tail/stop lamps, amber turn lamps and white reverse lamps on the rear
        // sill, red identification and clearance lamps along the header, and red reflectors.
        foreach (int side in new[] { -1, 1 })
        {
            float xRed = side * (halfW - 0.18f), xPair = side * (halfW - 0.34f);
            var tail = new PartBuilder();
            tail.Box(new(xRed - 0.05f, 1.08f, rear), new(xRed + 0.05f, 1.24f, rear + 0.03f));
            Emit(parts, Kind.TailLamp, Slot.TailLamp, side, tail);
            var turn = new PartBuilder();
            turn.Box(new(xPair - 0.05f, 1.16f, rear), new(xPair + 0.05f, 1.23f, rear + 0.03f));
            Emit(parts, Kind.TurnLamp, Slot.Indicator, side, turn);
            var reverse = new PartBuilder();
            reverse.Box(new(xPair - 0.05f, 1.09f, rear), new(xPair + 0.05f, 1.15f, rear + 0.03f));
            Emit(parts, Kind.ReverseLamp, Slot.HeadLamp, side, reverse);
            var reflector = new PartBuilder();
            reflector.Box(new(side * (halfW - 0.52f) - 0.04f, 0.97f, rear), new(side * (halfW - 0.52f) + 0.04f, 1.01f, rear + 0.03f));
            Emit(parts, Kind.Reflector, Slot.TailLamp, side, reflector);
        }
        foreach (float x in new[] { -0.24f, 0f, 0.24f, -(halfW - 0.20f), halfW - 0.20f })
        {
            var lamp = new PartBuilder();
            lamp.Box(new(x - 0.038f, top - 0.26f, rear), new(x + 0.038f, top - 0.22f, rear + 0.03f));
            Emit(parts, Kind.TailLamp, Slot.TailLamp, 0, lamp);
        }

        // ICC underride guard: a steel beam and two supports under the rear sill (sizes and height are ESTIMATES
        // from 1980s US dry vans; 49 CFR 393.86).
        {
            var guard = new PartBuilder();
            guard.Box(new(-1.05f, 0.45f, rear + 0.02f), new(1.05f, 0.62f, rear + 0.12f));
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 0.75f;
                guard.Box(new(x - 0.05f, 0.62f, rear + 0.04f), new(x + 0.05f, underside, rear + 0.10f));
                guard.Box(new(x - 0.05f, 0.50f, rear + 0.12f), new(x + 0.05f, 0.56f, rear + 0.22f));
            }
            Emit(parts, Kind.UnderrideGuard, Slot.Chrome, 0, guard);
        }

        // Landing gear: two raised legs at the geometry's 102 in behind the kingpin, feet clear of the road while
        // hitched, with a cross shaft and crank; the lateral spacing and leg sizes are ESTIMATES.
        {
            const float legX = 0.45f;
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * legX;
                var leg = new PartBuilder();
                leg.Box(new(x - 0.06f, 0.94f, figures.LandingGearZ - 0.06f),
                        new(x + 0.06f, underside + 0.02f, figures.LandingGearZ + 0.06f));
                Emit(parts, Kind.LandingGear, Slot.Chrome, side, leg);
                var foot = new PartBuilder();
                foot.Box(new(x - 0.12f, 0.90f, figures.LandingGearZ - 0.14f),
                         new(x + 0.12f, 0.94f, figures.LandingGearZ + 0.14f));
                Emit(parts, Kind.LandingGearFoot, Slot.Chrome, side, foot);
            }
            var shaft = new PartBuilder();
            shaft.Cylinder(new(-legX, 1.00f, figures.LandingGearZ), new(legX, 1.00f, figures.LandingGearZ), 0.025f, 6);
            shaft.Box(new(legX, 0.98f, figures.LandingGearZ - 0.03f),
                      new(legX + 0.22f, 1.02f, figures.LandingGearZ + 0.03f));
            Emit(parts, Kind.LandingGearCrank, Slot.Chrome, 1, shaft);
        }

        // Sliding tandem frame: two frame rails, crossmembers, the slider rails, spring hangers, leaf springs,
        // axle tubes and shocks, and mud flaps behind the rear tandem.
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * 0.43f;
            var rail = new PartBuilder();
            rail.Box(new(x - 0.05f, underside - 0.10f, rear + 0.20f),
                     new(x + 0.05f, underside, nose - 0.60f));
            Emit(parts, Kind.FrameRail, Slot.Trim, side, rail);
            var slider = new PartBuilder();
            slider.Box(new(side * 0.45f - 0.04f, underside - 0.16f, figures.TandemAxleRearZ - 0.90f),
                       new(side * 0.45f + 0.04f, underside - 0.10f, figures.TandemAxleForwardZ + 0.90f));
            Emit(parts, Kind.SliderRail, Slot.Trim, side, slider);
        }
        for (float z = rear + 0.60f; z < nose - 0.90f; z += 1.35f)
        {
            var member = new PartBuilder();
            member.Box(new(-0.43f, underside - 0.08f, z - 0.04f), new(0.43f, underside, z + 0.04f));
            Emit(parts, Kind.Crossmember, Slot.Trim, 0, member);
        }
        foreach (float axleZ in new[] { figures.TandemAxleForwardZ, figures.TandemAxleRearZ })
        {
            var tube = new PartBuilder();
            tube.Cylinder(new(-0.80f, figures.TyreRadius, axleZ), new(0.80f, figures.TyreRadius, axleZ), 0.055f, 8);
            Emit(parts, Kind.AxleTube, Slot.Trim, 0, tube);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 0.45f;
                var spring = new PartBuilder();
                spring.Box(new(x - 0.03f, 0.64f, axleZ - 0.50f), new(x + 0.03f, 0.69f, axleZ + 0.50f));
                Emit(parts, Kind.LeafSpring, Slot.Trim, side, spring);
                foreach (float dz in new[] { -0.45f, 0.45f })
                {
                    var hanger = new PartBuilder();
                    hanger.Box(new(x - 0.03f, 0.65f, axleZ + dz - 0.04f),
                               new(x + 0.03f, underside - 0.16f, axleZ + dz + 0.04f));
                    Emit(parts, Kind.SpringHanger, Slot.Trim, side, hanger);
                }
                var shock = new PartBuilder();
                shock.Cylinder(new(side * 0.55f, underside - 0.16f, axleZ + 0.15f),
                               new(side * 0.55f, 0.56f, axleZ - 0.15f), 0.025f, 6);
                Emit(parts, Kind.Shock, Slot.Trim, side, shock);
            }
        }
        foreach (int side in new[] { -1, 1 })
        {
            float cx = side * 0.5f * figures.WheelTrack;
            var flap = new PartBuilder();
            float z = figures.TandemAxleRearZ - figures.TyreRadius - 0.03f;
            flap.Box(new(cx - 0.30f, 0.22f, z - 0.006f), new(cx + 0.30f, 1.04f, z + 0.006f));
            Emit(parts, Kind.MudFlap, Slot.Rubber, side, flap);
        }

        // Plate recess and generic US plate (12 x 6 in = 0.3048 x 0.1524 m) on the rear sill, the oak deck edge
        // showing above it and the kingpin under the fifth-wheel recess.
        {
            var frame = new PartBuilder();
            frame.Box(new(-0.35f - 0.1644f, 1.08f, rear + 0.015f), new(-0.35f + 0.1644f, 1.08f + 0.1764f, rear + 0.03f));
            Emit(parts, Kind.PlateFrame, Slot.Trim, 0, frame);
            var plate = new PartBuilder();
            plate.Box(new(-0.35f - 0.1524f, 1.08f + 0.012f, rear), new(-0.35f + 0.1524f, 1.08f + 0.012f + 0.1524f, rear + 0.02f));
            Emit(parts, Kind.Plate, Slot.Plate, 0, plate);
        }
        {
            var deckEdge = new PartBuilder();
            deckEdge.Box(new(-doorHalf, deck - 0.04f, rear), new(doorHalf, deck, rear + 0.02f));
            Emit(parts, Kind.DeckEdge, Slot.Floor, 0, deckEdge);
            var kingpin = new PartBuilder();
            kingpin.Cylinder(new(0f, figures.FifthWheelHeight - 0.10f, figures.KingpinZ),
                             new(0f, figures.FifthWheelHeight, figures.KingpinZ), 0.05f, 8);
            Emit(parts, Kind.Kingpin, Slot.Chrome, 0, kingpin);
        }

        var mesh = shell.Build();
        return new Built(mesh, livery.Materials, livery.Coats, Group(parts), livery.Rims, parts, livery.Name,
                         livery.PopularSlots);
    }

    private static void Emit(List<Piece> parts, Kind kind, Slot slot, int side, PartBuilder b)
    {
        if (b.I.Count == 0) return;
        parts.Add(new Piece(kind, slot, side,
            new MeshAsset(b.V.ToArray(), b.I.ToArray(), new byte[b.I.Count / 3], closed: false, convex: false),
            b.Out.ToArray()));
    }

    private static List<MountedPart> Group(IReadOnlyList<Piece> pieces)
    {
        var order = new List<Slot>();
        var groups = new Dictionary<Slot, List<Piece>>();
        foreach (var p in pieces)
        {
            if (!groups.TryGetValue(p.Slot, out var list)) { groups[p.Slot] = list = new(); order.Add(p.Slot); }
            list.Add(p);
        }
        var mounted = new List<MountedPart>(order.Count);
        foreach (var slot in order)
        {
            var v = new List<Vector3>();
            var i = new List<int>();
            foreach (var p in groups[slot])
            {
                int at = v.Count;
                v.AddRange(p.Shape.Vertices);
                foreach (int n in p.Shape.Indices) i.Add(at + n);
            }
            mounted.Add(new MountedPart(-1, (byte)slot,
                new MeshAsset(v.ToArray(), i.ToArray(), new byte[i.Count / 3], closed: false, convex: false)));
        }
        return mounted;
    }

    // A shell mesh being built with a slot per triangle; each triangle's winding is turned to agree with the
    // outward hint.
    private sealed class ShellBuilder
    {
        public readonly List<Vector3> V = new();
        public readonly List<int> I = new();
        public readonly List<byte> S = new();
        public int Add(Vector3 p) { V.Add(p); return V.Count - 1; }

        public void Tri(int a, int b, int c, Vector3 outward, Slot slot)
        {
            var n = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
            if (n.LengthSquared() < 1e-14f) return;
            if (Vector3.Dot(n, outward) < 0f) (b, c) = (c, b);
            I.Add(a); I.Add(b); I.Add(c);
            S.Add((byte)slot);
        }

        private void QuadIndices(int a, int b, int c, int d, Vector3 outward, Slot slot)
        {
            Tri(a, b, c, outward, slot);
            Tri(a, c, d, outward, slot);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Slot slot)
            => QuadIndices(Add(a), Add(b), Add(c), Add(d), outward, slot);

        public MeshAsset Build() => new(V.ToArray(), I.ToArray(), S.ToArray(), closed: false, convex: false);
    }

    // A part mesh being built: boxes, tubes and flat strips, each triangle's winding turned to agree with the
    // outward hint.
    private sealed class PartBuilder
    {
        public readonly List<Vector3> V = new();
        public readonly List<int> I = new();
        public readonly List<Vector3> Out = new();
        public int Add(Vector3 p) { V.Add(p); return V.Count - 1; }

        public void Tri(int a, int b, int c, Vector3 outward)
        {
            var n = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
            if (n.LengthSquared() < 1e-14f) return;
            if (outward.LengthSquared() < 1e-12f) outward = n;
            if (Vector3.Dot(n, outward) < 0f) (b, c) = (c, b);
            I.Add(a); I.Add(b); I.Add(c);
            Out.Add(Vector3.Normalize(outward));
        }

        private void QuadIndices(int a, int b, int c, int d, Vector3 outward)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            => QuadIndices(Add(a), Add(b), Add(c), Add(d), outward);

        public void Box(Vector3 min, Vector3 max)
        {
            int v000 = Add(new(min.X, min.Y, min.Z)), v100 = Add(new(max.X, min.Y, min.Z));
            int v010 = Add(new(min.X, max.Y, min.Z)), v110 = Add(new(max.X, max.Y, min.Z));
            int v001 = Add(new(min.X, min.Y, max.Z)), v101 = Add(new(max.X, min.Y, max.Z));
            int v011 = Add(new(min.X, max.Y, max.Z)), v111 = Add(new(max.X, max.Y, max.Z));
            QuadIndices(v001, v101, v111, v011, Vector3.UnitZ);
            QuadIndices(v000, v010, v110, v100, -Vector3.UnitZ);
            QuadIndices(v100, v110, v111, v101, Vector3.UnitX);
            QuadIndices(v000, v001, v011, v010, -Vector3.UnitX);
            QuadIndices(v010, v011, v111, v110, Vector3.UnitY);
            QuadIndices(v000, v100, v101, v001, -Vector3.UnitY);
        }

        public void Cylinder(Vector3 a, Vector3 c, float radius, int sides = 8)
        {
            var axis = c - a;
            if (axis.LengthSquared() < 1e-10f) return;
            var dir = Vector3.Normalize(axis);
            var u = MathF.Abs(dir.Y) > 0.9f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
            var v = Vector3.Cross(dir, u);
            var ra = new int[sides];
            var rc = new int[sides];
            for (int k = 0; k < sides; k++)
            {
                float ang = k * 2f * MathF.PI / sides;
                var radial = u * MathF.Cos(ang) + v * MathF.Sin(ang);
                ra[k] = Add(a + radial * radius);
                rc[k] = Add(c + radial * radius);
            }
            for (int k = 0; k < sides; k++)
            {
                int n = (k + 1) % sides;
                float mid = (k + 0.5f) * 2f * MathF.PI / sides;
                var hint = u * MathF.Cos(mid) + v * MathF.Sin(mid);
                QuadIndices(ra[k], ra[n], rc[n], rc[k], hint);
            }
            int ca = Add(a), cc = Add(c);
            for (int k = 0; k < sides; k++)
            {
                int n = (k + 1) % sides;
                Tri(ca, ra[k], ra[n], -dir);
                Tri(cc, rc[k], rc[n], dir);
            }
        }
    }
}
