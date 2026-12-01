namespace OpenFPS.Physics;

/// <summary>
/// The shapes a wheel meets in a road (docs/VEHICLE_PARTS.md stage 1), each a height field in the wheel's own
/// frame: metres along its path from the feature's reference and across it, positive left. A road's features
/// add, so a crossing is its rail heads and flangeways summed.
/// </summary>
public abstract record RoadRelief : IRoadRelief
{
    public abstract float Height(float along, float across);

    /// <summary>Everything this feature's height can differ from flat within, metres along: what a wheel must
    /// be swept over to meet all of it.</summary>
    public abstract (float From, float To) Extent { get; }

    /// <summary>The road rising (or, negative, falling) by <paramref name="Rise"/> metres at <paramref name="At"/>
    /// and staying there: a kerb, a slab's settled edge, a patch's lip.</summary>
    public sealed record Step(float At, float Rise) : RoadRelief
    {
        public override float Height(float along, float across) => along >= At ? Rise : 0f;
        public override (float From, float To) Extent => (At, At);
    }

    /// <summary>A slot across the road, <paramref name="Width"/> wide and <paramref name="Depth"/> deep, its near
    /// edge at <paramref name="At"/>: an expansion joint, a slab joint, a rail's flangeway.</summary>
    public sealed record Groove(float At, float Width, float Depth) : RoadRelief
    {
        public override float Height(float along, float across) => along >= At && along < At + Width ? -Depth : 0f;
        public override (float From, float To) Extent => (At, At + Width);
    }

    /// <summary>A strip standing <paramref name="Rise"/> proud over <paramref name="Width"/>, flat on top with square
    /// edges, from <paramref name="At"/>: a rail head over its panels, a raised joint plate.</summary>
    public sealed record Ridge(float At, float Width, float Rise) : RoadRelief
    {
        public override float Height(float along, float across) => along >= At && along < At + Width ? Rise : 0f;
        public override (float From, float To) Extent => (At, At + Width);
    }

    /// <summary>A hump of <paramref name="Rise"/> over <paramref name="Length"/> from <paramref name="At"/>, a raised
    /// cosine: a speed hump, a frost heave, a root under the asphalt.</summary>
    public sealed record Hump(float At, float Length, float Rise) : RoadRelief
    {
        public override float Height(float along, float across)
        {
            float s = (along - At) / Length;
            return s <= 0f || s >= 1f ? 0f : Rise * 0.5f * (1f - MathF.Cos(MathF.Tau * s));
        }
        public override (float From, float To) Extent => (At, At + Length);
    }

    /// <summary>A round disc of <paramref name="Radius"/> whose surface sits <paramref name="Offset"/> from the road's
    /// (negative sunk, positive proud), centred <paramref name="Along"/> and <paramref name="Across"/>: a pothole
    /// with square sides, a manhole cover settled or standing proud. A <paramref name="Gap"/> round its rim is the
    /// slot between a cover and its frame, as deep as <paramref name="GapDepth"/>.</summary>
    public sealed record Disc(float Along, float Across, float Radius, float Offset, float Gap = 0f, float GapDepth = 0f) : RoadRelief
    {
        public override float Height(float along, float across)
        {
            float da = along - Along, dc = across - Across;
            float r = MathF.Sqrt(da * da + dc * dc);
            if (r < Radius) return Offset;
            if (r < Radius + Gap) return -GapDepth;
            return 0f;
        }
        public override (float From, float To) Extent => (Along - Radius - Gap, Along + Radius + Gap);
    }

    /// <summary><paramref name="Inner"/> met at an angle: its lines run <paramref name="Radians"/> off square to the
    /// wheel's path, so one side of the tread reaches them before the other.</summary>
    public sealed record Turned(RoadRelief Inner, float Radians) : RoadRelief
    {
        private readonly float _cos = MathF.Cos(Radians), _sin = MathF.Sin(Radians);
        public override float Height(float along, float across)
            => Inner.Height(along * _cos + across * _sin, across * _cos - along * _sin);
        public override (float From, float To) Extent
        {
            get
            {
                var (a, b) = Inner.Extent;
                float c = MathF.Max(0.2f, _cos);
                return (a / c, b / c);
            }
        }
    }

    /// <summary>Several features summed: what one stretch of road holds.</summary>
    public sealed record Sum(RoadRelief[] Parts) : RoadRelief
    {
        public override float Height(float along, float across)
        {
            float h = 0f;
            foreach (var p in Parts) h += p.Height(along, across);
            return h;
        }
        public override (float From, float To) Extent
        {
            get
            {
                float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                foreach (var p in Parts) { var (a, b) = p.Extent; lo = MathF.Min(lo, a); hi = MathF.Max(hi, b); }
                return (lo, hi);
            }
        }
    }
}
