using System.Numerics;
using System.Reflection;
using OpenFPS.Models;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Server.Repositories;

/// <summary>The problems found in one prefab file. Errors reject it; warnings are logged and it loads.</summary>
public sealed class PrefabValidationResult
{
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Checks a prefab at load against what the engine can do with it, and says what is wrong. One rule
/// throughout: a prefab must not describe something the engine will quietly ignore (an unknown key, a
/// mis-cased enum, emitter settings on a silent emitter), because by ear that sounds like an audio bug.
/// </summary>
public static class PrefabValidator
{
    private static readonly HashSet<string> KnownProperties = new(
        typeof(PrefabTemplate).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name),
        StringComparer.OrdinalIgnoreCase);

    private static readonly string[] FaceNames = { "north", "south", "east", "west", "top", "ceiling", "bottom", "floor" };

    /// <summary>Region face order, as read by the Sabine reverb math.</summary>
    public static readonly string[] RoomFaceOrder = { "Floor", "Ceiling", "North", "South", "East", "West" };

    public static bool IsKnownProperty(string name) => KnownProperties.Contains(name);

    public static PrefabValidationResult Validate(PrefabTemplate t, IEnumerable<string>? jsonPropertyNames = null)
    {
        var r = new PrefabValidationResult();
        string id = string.IsNullOrWhiteSpace(t.Id) ? "<no Id>" : t.Id;

        // --- The file itself ------------------------------------------------------------------------
        if (string.IsNullOrWhiteSpace(t.Id))
            r.Errors.Add("Id is missing. A prefab is referenced by Id from a map's PrefabId; without one it can never be spawned.");
        else if (t.Id.Any(char.IsWhiteSpace))
            r.Errors.Add($"Id '{t.Id}' contains whitespace. Use a plain lower-case identifier (letters, digits, underscore).");

        if (string.IsNullOrWhiteSpace(t.Name))
            r.Errors.Add("Name is missing. It is the only handle the player has on this entity — everything is spoken.");

        if (jsonPropertyNames != null)
        {
            var unknown = jsonPropertyNames.Where(n => !IsKnownProperty(n)).ToList();
            if (unknown.Count > 0)
                r.Errors.Add($"Unknown field(s) {string.Join(", ", unknown.Select(u => $"'{u}'"))}. " +
                             "The loader ignores what it does not recognise, so a typo here is a setting that never applies. " +
                             "See prefabs/prefab-schema.json for the full field list.");
        }

        // --- Material -------------------------------------------------------------------------------
        if (!string.IsNullOrEmpty(t.Material) && !AcousticRegistry.IsKnown(t.Material))
            r.Errors.Add($"Material '{t.Material}' is not a known material — it would silently fall back to 'Generic'. " +
                         $"Known: {string.Join(", ", AcousticRegistry.KnownMaterials())}.");

        // --- Glazing: how glass breaks is what kind of glass it is, which its name cannot say.
        bool glass = !string.IsNullOrEmpty(t.Material) && AcousticRegistry.IsKnown(t.Material)
                     && AcousticRegistry.GetProperties(t.Material).Family == "glass";
        if (glass && t.Glazing == null)
            r.Errors.Add($"Material '{t.Material}' is glass but Glazing is not set. Say what kind it is (Annealed, Tempered or " +
                         "Laminated): it decides whether a shot pane shatters, drills or holds.");
        else if (!glass && t.Glazing != null)
            r.Errors.Add($"Glazing is set but Material '{t.Material}' is not glass, so nothing reads it.");

        // --- Collider -------------------------------------------------------------------------------
        bool hasCollider = t.ColliderSize.HasValue;
        var shape = t.Shape ?? ColliderShape.Box;

        if (hasCollider)
        {
            var s = t.ColliderSize!.Value;
            if (s.X <= 0 || s.Y <= 0 || s.Z <= 0)
                r.Errors.Add($"ColliderSize {Fmt(s)} has a non-positive extent. A zero-sized collider occupies nothing, " +
                             "blocks nothing and reflects nothing — omit ColliderSize instead.");
        }
        else if (t.Shape.HasValue)
        {
            r.Errors.Add("Shape is set but ColliderSize is not, so no collider is attached at all and the shape is ignored.");
        }

        if (t.IsSolid == true && !hasCollider && t.Pushed == null)
            r.Errors.Add("IsSolid is true but there is no ColliderSize, so nothing is solid. Give it a ColliderSize or drop IsSolid.");

        if (t.Form != null)
        {
            if (!hasCollider) r.Errors.Add("Form is set but ColliderSize is not: a form fills the collider's box.");
            else if (shape != ColliderShape.Box) r.Errors.Add($"Form is set on a '{shape}' collider: a form fills a Box collider's box.");
            else if (OpenFPS.Geometry.Shapes.Problem(t.Form, t.ColliderSize!.Value, OpenFPS.Physics.BodyConstants.StepHeight) is { } problem)
                r.Errors.Add($"Form ({t.Form}) cannot be made at ColliderSize {Fmt(t.ColliderSize!.Value)}: {problem}.");
        }

        bool isSolid = hasCollider && (t.IsSolid ?? true);

        if (isSolid && shape != ColliderShape.Box)
            r.Warnings.Add($"Shape '{shape}' on a SOLID collider: movement collides against the bounding box whatever the shape, " +
                           "and Steam Audio's scene is built from box colliders only — this will be walked around but not heard " +
                           "as an obstruction. Use Box for anything that should occlude sound.");

        // --- Pushed ---------------------------------------------------------------------------------
        if (t.Pushed != null)
        {
            var build = OpenFPS.Sound.Core.PushedBuild.Named(t.Pushed);
            if (build == null)
                r.Errors.Add($"Pushed '{t.Pushed}' is not a pushed thing's parts list. Known: " +
                             $"{string.Join(", ", OpenFPS.Sound.Core.PushedBuild.All.Select(p => p.Key))}.");
            else if (t.ColliderSize is { } size && Vector3.Distance(size, build.ColliderSize) > 1e-3f)
                r.Errors.Add($"ColliderSize {Fmt(size)} is not the parts list's box {Fmt(build.ColliderSize)}. A pushed thing's " +
                             "box is its parts list's; drop ColliderSize.");
            if (t.HasEmitter)
                r.Errors.Add("Pushed and HasEmitter are both set. A pushed thing's emitter names its parts list; drop the emitter.");
            if (t.Type != EntityType.StaticObject)
                r.Errors.Add($"Pushed is set but Type is '{t.Type}'. A pushed thing is a StaticObject that moves.");
        }

        // --- Health / item --------------------------------------------------------------------------
        if (t.MaxHealth is <= 0)
            r.Errors.Add($"MaxHealth {t.MaxHealth} must be greater than 0 (omit it for something that cannot be damaged).");

        if (t.IsItem && t.Type != EntityType.Item)
            r.Errors.Add($"IsItem is true but Type is '{t.Type}'. Type must be 'Item' — the two disagree about what this is.");
        if (!t.IsItem && t.Type == EntityType.Item)
            r.Errors.Add("Type is 'Item' but IsItem is false. The two disagree about what this is.");
        if (t.ItemWeight.HasValue && !t.IsItem)
            r.Errors.Add("ItemWeight is set but IsItem is false, so the weight applies to nothing.");
        if (t.Premium && !t.IsItem)
            r.Errors.Add("Premium is true but IsItem is false. Only an item can be premium.");
        if (t.ItemWeight is <= 0)
            r.Errors.Add($"ItemWeight {t.ItemWeight} must be greater than 0.");

        if (t.ItemShape.HasValue && !t.IsItem)
            r.Errors.Add("ItemShape is set but IsItem is false, so no item carries the shape.");
        if (t.ItemShape.HasValue && !t.ItemSize.HasValue)
            r.Errors.Add($"ItemShape is {t.ItemShape} but ItemSize is not set: a shape needs its outer extents.");
        if (t.ItemSize.HasValue)
        {
            var s = t.ItemSize.Value;
            if (!t.ItemShape.HasValue) r.Errors.Add("ItemSize is set but ItemShape is not: say what shape those extents are.");
            if (s.X <= 0 || s.Y <= 0 || s.Z <= 0)
                r.Errors.Add($"ItemSize {Fmt(s)} has a non-positive extent.");
        }
        if (t.ItemWallMetres.HasValue)
        {
            if (t.ItemShape is not (OpenFPS.Acoustics.ItemShapeKind.Tube or OpenFPS.Acoustics.ItemShapeKind.Shell
                                     or OpenFPS.Acoustics.ItemShapeKind.Box))
                r.Errors.Add("ItemWallMetres is set on a shape with no wall: only Tube, Shell and Box have one.");
            else if (t.ItemWallMetres <= 0)
                r.Errors.Add($"ItemWallMetres {t.ItemWallMetres} must be greater than 0 (omit it to derive the wall from the mass).");
            else if (t.ItemSize is { } s && t.ItemWallMetres >= MathF.Min(s.X, MathF.Min(s.Y, s.Z)) / 2f)
                r.Errors.Add($"ItemWallMetres {t.ItemWallMetres} is not a thin wall in ItemSize {Fmt(s)}.");
        }

        if (t.ItemWorth is < 0)
            r.Errors.Add($"ItemWorth {t.ItemWorth} cannot be negative; it is whole cents.");
        if (t.ItemWorth.HasValue && !t.IsItem)
            r.Errors.Add("ItemWorth is set but IsItem is false, so it is worth something nobody can take.");

        if (t.FoodKcal is < 0)
            r.Errors.Add($"FoodKcal {t.FoodKcal} cannot be negative; a poison takes health (HealPoints), not energy.");
        if ((t.FoodKcal.HasValue || t.HealPoints.HasValue) && !t.IsItem)
            r.Errors.Add("FoodKcal or HealPoints is set but IsItem is false, so nobody can hold it to use it.");
        if (t.FoodNeedsCooking == true && !t.FoodKcal.HasValue)
            r.Errors.Add("FoodNeedsCooking is set without FoodKcal: only food is cooked.");
        if (t.FoodNeedsCooking == true && t.Cooking == null)
            r.Errors.Add("FoodNeedsCooking is set without a Cooking block: it could never be cooked.");

        if (t.Stock != null)
        {
            if (t.IsItem)
                r.Errors.Add("Stock is set on an item: a shelf is the thing that holds stock, not something carried.");
            if (t.Stock.Count == 0)
                r.Errors.Add("Stock is empty: a shelf with no products is a shelf with nothing to take.");
            foreach (var line in t.Stock)
            {
                if (string.IsNullOrWhiteSpace(line.Product))
                    r.Errors.Add("A Stock line names no Product.");
                if (line.Count <= 0)
                    r.Errors.Add($"Stock line '{line.Product}' has Count {line.Count}; a product on a shelf needs at least one.");
            }
        }

        if (t.Container != null)
        {
            if (t.Container.VolumeLitres <= 0f)
                r.Errors.Add($"Container VolumeLitres {t.Container.VolumeLitres} must be greater than 0.");
            if (t.Container.MassKg <= 0f)
                r.Errors.Add($"Container MassKg {t.Container.MassKg} must be greater than 0.");
            if (t.Container.VolumeLitres > 10000f || t.Container.MassKg > 10000f)
                r.Errors.Add("Container room over 10,000 litres or kilograms is not a cart, a basket or a bag.");
        }

        if (t.Cookware is { } ware)
        {
            if (!ware.IsLid && ware.DepthMetres is <= 0f or > 1f)
                r.Errors.Add($"Cookware DepthMetres {ware.DepthMetres} must be over 0 and at most 1 for a pan.");
            if (ware.Emissivity is < 0f or > 1f)
                r.Errors.Add($"Cookware Emissivity {ware.Emissivity} must be 0 to 1.");
            if (!ware.IsLid && t.ItemSize is not { X: > 0f })
                r.Errors.Add("A pan needs ItemSize: its X is the base's diameter.");
        }

        if (t.Cooking is { } food)
        {
            if (food.ThicknessMetres is <= 0f or > 0.5f)
                r.Errors.Add($"Cooking ThicknessMetres {food.ThicknessMetres} must be over 0 and at most 0.5.");
            if (food.Diffusivity <= 0f || food.SpecificHeat <= 0f)
                r.Errors.Add("Cooking Diffusivity and SpecificHeat must be greater than 0.");
            if (food.WaterLossShare is < 0f or >= 1f)
                r.Errors.Add($"Cooking WaterLossShare {food.WaterLossShare} must be 0 to under 1.");
            if (food.NeedsWater ? food.SimmerSeconds <= 0f : food.CoreCelsius <= 0f)
                r.Errors.Add("Cooking needs SimmerSeconds for a grain cooked in water, or CoreCelsius for anything else.");
        }

        // --- Acoustics ------------------------------------------------------------------------------
        Unit(r, "TransmissionLow", t.TransmissionLow);
        Unit(r, "TransmissionMid", t.TransmissionMid);
        Unit(r, "TransmissionHigh", t.TransmissionHigh);
        Unit(r, "Absorption", t.Absorption);
        Unit(r, "Scattering", t.Scattering);
        if (t.ShellThickness is < 0)
            r.Errors.Add($"ShellThickness {t.ShellThickness} cannot be negative.");
        if (t.LeafMetres is < 0)
            r.Errors.Add($"LeafMetres {t.LeafMetres} cannot be negative.");
        if (t.StudSpacingMetres is < 0)
            r.Errors.Add($"StudSpacingMetres {t.StudSpacingMetres} cannot be negative.");
        if (t.Assembly != null)
        {
            if (OpenFPS.Acoustics.Assemblies.Named(t.Assembly) == null)
                r.Errors.Add($"Assembly '{t.Assembly}' is not in the table (Assemblies): "
                             + string.Join(", ", OpenFPS.Acoustics.Assemblies.All.Select(a => a.Name)) + ".");
            if (t.LeafMetres.HasValue || t.StudSpacingMetres.HasValue)
                r.Errors.Add("Assembly and LeafMetres or StudSpacingMetres both set: an assembly's plies say how it is built. Keep one.");
        }

        if (t.FaceMask.HasValue && t.MissingFaces != null)
            r.Errors.Add("FaceMask and MissingFaces both set — they describe the same thing and MissingFaces silently wins. Keep one.");
        if (t.FaceMask is < 0 or > 63)
            r.Errors.Add($"FaceMask {t.FaceMask} is outside 0..63 (North 1, South 2, East 4, West 8, Top 16, Bottom 32).");
        if (t.MissingFaces != null)
        {
            foreach (var face in t.MissingFaces)
            {
                if (!FaceNames.Contains(face?.ToLowerInvariant()))
                    r.Errors.Add($"MissingFaces entry '{face}' is not a face name. Use North, South, East, West, Top/Ceiling, Bottom/Floor.");
            }
        }

        // --- Physics --------------------------------------------------------------------------------
        if (t.Mass is < 0) r.Errors.Add($"Mass {t.Mass} cannot be negative.");
        if (t.Friction is < 0) r.Errors.Add($"Friction {t.Friction} cannot be negative.");
        Unit(r, "Restitution", t.Restitution);
        if (t.Drag is < 0) r.Errors.Add($"Drag {t.Drag} cannot be negative.");

        // --- Sound emitter --------------------------------------------------------------------------
        var emitterFields = new List<string>();
        void Emitter(string name, bool set) { if (set) emitterFields.Add(name); }
        Emitter("SoundId", !string.IsNullOrEmpty(t.SoundId));
        Emitter("StartSoundId", !string.IsNullOrEmpty(t.StartSoundId));
        Emitter("StopSoundId", !string.IsNullOrEmpty(t.StopSoundId));
        Emitter("Volume", t.Volume.HasValue);
        Emitter("Range", t.Range.HasValue);
        Emitter("MinDistance", t.MinDistance.HasValue);
        Emitter("Mode", t.Mode.HasValue);
        Emitter("EmitterDirection", t.EmitterDirection.HasValue);
        Emitter("ConeInsideAngle", t.ConeInsideAngle.HasValue);
        Emitter("ConeOutsideAngle", t.ConeOutsideAngle.HasValue);
        Emitter("ConeOutsideVolume", t.ConeOutsideVolume.HasValue);
        Emitter("IsGranular", t.IsGranular == true);
        Emitter("IsSynth", t.IsSynth == true);
        Emitter("Loudspeaker", !string.IsNullOrEmpty(t.Loudspeaker));

        if (!t.HasEmitter && emitterFields.Count > 0)
            r.Errors.Add($"HasEmitter is false but {string.Join(", ", emitterFields)} " +
                         $"{(emitterFields.Count == 1 ? "is" : "are")} set. No SoundEmitterComponent is attached, so this entity " +
                         "is silent and those settings do nothing. Set HasEmitter to true, or remove them.");

        if (t.Type == EntityType.Beacon && !t.HasEmitter)
            r.Errors.Add("Type is 'Beacon' but HasEmitter is false. A beacon is exactly an entity whose sound emitter is " +
                         "switched on — a silent one is a landmark nobody can find.");

        if (t.HasEmitter)
        {
            bool synth = t.IsSynth == true;
            if (string.IsNullOrEmpty(t.SoundId) && !synth)
                r.Errors.Add("HasEmitter is true but SoundId is empty and IsSynth is false — there is nothing to play.");

            if (t.Volume is < 0) r.Errors.Add($"Volume {t.Volume} cannot be negative.");
            else if (t.Volume > 1f) r.Warnings.Add($"Volume {t.Volume} is above unity gain; the master limiter will pull it back.");

            if (t.Range is <= 0)
                r.Errors.Add($"Range {t.Range} must be greater than 0 — at 0 the emitter is never audible.");
            if (t.MinDistance is <= 0)
                r.Errors.Add($"MinDistance {t.MinDistance} must be greater than 0.");
            if (t.MinDistance.HasValue && t.Range.HasValue && t.MinDistance.Value >= t.Range.Value)
                r.Errors.Add($"MinDistance {t.MinDistance} is not less than Range {t.Range}; distance attenuation would be inverted.");

            Angle(r, "ConeInsideAngle", t.ConeInsideAngle);
            Angle(r, "ConeOutsideAngle", t.ConeOutsideAngle);
            Unit(r, "ConeOutsideVolume", t.ConeOutsideVolume);
            float inside = t.ConeInsideAngle ?? 360f, outside = t.ConeOutsideAngle ?? 360f;
            if (inside > outside)
                r.Errors.Add($"ConeInsideAngle {inside} is wider than ConeOutsideAngle {outside}; the cone is inside out.");

            if (t.EmitterDirection.HasValue)
            {
                if (t.EmitterDirection.Value.LengthSquared() <= 0f)
                    r.Errors.Add("EmitterDirection is the zero vector, which points nowhere. Omit it for the default forward (0,0,1).");
                else if (inside >= 360f && outside >= 360f && string.IsNullOrEmpty(t.Loudspeaker))
                    r.Warnings.Add("EmitterDirection is set on an omnidirectional emitter (both cone angles 360), so it is inaudible. " +
                                   "Narrow ConeInsideAngle/ConeOutsideAngle to make the direction matter.");
            }

            if (!string.IsNullOrEmpty(t.Loudspeaker))
            {
                // A loudspeaker's level and beam come from the model: a reference distance or a cone as
                // well would be a second, made-up answer to the same question.
                if (!ModelLibrary.Knows(ModelLibrary.Kinds.Loudspeaker, t.Loudspeaker))
                    r.Errors.Add($"Loudspeaker '{t.Loudspeaker}' is not a loudspeaker model. Known: " +
                                 string.Join(", ", ModelLibrary.Ids(ModelLibrary.Kinds.Loudspeaker)) + ".");
                if (synth || t.IsGranular == true)
                    r.Errors.Add("Loudspeaker plays a recording (SoundId); it cannot be on a synth or granular emitter.");
                if (t.MinDistance.HasValue)
                    r.Warnings.Add("MinDistance is ignored with a Loudspeaker: the speaker's own level places it.");
                if (t.ConeInsideAngle.HasValue || t.ConeOutsideAngle.HasValue || t.ConeOutsideVolume.HasValue)
                    r.Warnings.Add("The cone is ignored with a Loudspeaker: its mouth's directivity, band by band, replaces it.");
            }

            if (t.IsGranular == true)
            {
                if (synth) r.Errors.Add("IsGranular and IsSynth are both true; an emitter is one or the other.");
                if (string.IsNullOrEmpty(t.SoundId)) r.Errors.Add("IsGranular needs a SoundId — grains are cut from a sample.");
                Unit(r, "GranularPosition", t.GranularPosition);
                if (t.GranularGrainSize is <= 0 or > 1000)
                    r.Errors.Add($"GranularGrainSize {t.GranularGrainSize} must be within 1..1000 milliseconds.");
                if (t.GranularDensity is <= 0) r.Errors.Add($"GranularDensity {t.GranularDensity} must be greater than 0 grains/second.");
                if (t.GranularPitch is <= 0) r.Errors.Add($"GranularPitch {t.GranularPitch} must be greater than 0.");
                Unit(r, "GranularPosJitter", t.GranularPosJitter);
                if (t.GranularPitchJitter is < 0) r.Errors.Add($"GranularPitchJitter {t.GranularPitchJitter} cannot be negative.");
            }

            if (synth)
            {
                if (t.SynthWave is < 0 or > 4)
                    r.Errors.Add($"SynthWave {t.SynthWave} is outside 0..4 (0 Sine, 1 Square, 2 Triangle, 3 Saw, 4 Noise).");
                if (t.SynthFreq is <= 0 or > 20000)
                    r.Errors.Add($"SynthFreq {t.SynthFreq} must be within 1..20000 Hz.");
                if (t.SynthLfoRate is < 0) r.Errors.Add($"SynthLfoRate {t.SynthLfoRate} cannot be negative.");
                Unit(r, "SynthLfoDepth", t.SynthLfoDepth);
                if (t.SynthFilterCutoff is <= 0 or > 1)
                    r.Errors.Add($"SynthFilterCutoff {t.SynthFilterCutoff} must be within 0..1 (a fraction of Nyquist; 1 is open).");
                Unit(r, "SynthFilterResonance", t.SynthFilterResonance);
                if (t.SynthPulseWidth is <= 0 or >= 1)
                    r.Errors.Add($"SynthPulseWidth {t.SynthPulseWidth} must be strictly between 0 and 1.");
            }
            else if (t.SynthWave.HasValue || t.SynthFreq.HasValue || t.SynthLfoRate.HasValue || t.SynthLfoDepth.HasValue ||
                     t.SynthFilterCutoff.HasValue || t.SynthFilterResonance.HasValue || t.SynthPulseWidth.HasValue)
            {
                r.Errors.Add("Synth parameters are set but IsSynth is false, so they are ignored and a sample is played instead.");
            }
        }

        // --- Region ---------------------------------------------------------------------------------
        bool declaresRegion = t.IsIndoor.HasValue;

        if (declaresRegion)
        {
            if (isSolid)
                r.Errors.Add("This is an acoustic region AND a solid collider. A region is a volume the listener stands inside; " +
                             "solid geometry is a volume they cannot. Set IsSolid to false, or move the region fields to a " +
                             "separate 'acoustic_region' entity.");

            if (!t.ColliderSize.HasValue || t.ColliderSize.Value.X <= 0 || t.ColliderSize.Value.Y <= 0 || t.ColliderSize.Value.Z <= 0)
                r.Errors.Add($"A region needs a ColliderSize with three positive extents (got {(t.ColliderSize.HasValue ? Fmt(t.ColliderSize.Value) : "none")}): " +
                             "the box it is, where nothing floods (a yard, a street).");
        }

        // --- Portal ---------------------------------------------------------------------------------
        bool declaresPortal = t.RegionAId.HasValue || t.RegionBId.HasValue;

        bool isDoor = t.IsDoor == true;

        if (!isDoor && (t.DoorKind != null || t.Slides.HasValue || t.Powered.HasValue || t.SensorMetres.HasValue
                        || t.CloseAfterSeconds.HasValue || t.CloseSeconds.HasValue || t.KeyedSide.HasValue || t.PushSide.HasValue))
            r.Warnings.Add("Door behaviour (DoorKind, Slides, Powered, SensorMetres, CloseAfterSeconds, CloseSeconds, "
                         + "KeyedSide, PushSide) is set on something that is not a door (IsDoor); it is ignored.");

        if (declaresPortal || t.ApertureSize.HasValue || isDoor)
        {
            // A door is the one thing that is rightly both: its leaf blocks the opening until it swings aside.
            if (isSolid && !isDoor)
                r.Errors.Add("This is a portal AND a solid collider — a doorway that blocks the doorway. Set IsSolid to false.");
            if (isDoor && !hasCollider)
                r.Errors.Add("A door needs a collider: the leaf's own width is both what it blocks and the size "
                           + "of the hole it leaves when it swings aside.");
            if (isDoor && t.SwingSeconds is <= 0)
                r.Errors.Add($"SwingSeconds {t.SwingSeconds} must be positive; a door that opens in no time is a door "
                           + "nobody can hear open.");
            if (isDoor && t.DoorKind != null && !OpenFPS.Sound.DoorEvents.TryParseKind(t.DoorKind, out _))
                r.Errors.Add($"DoorKind '{t.DoorKind}' is not a door kind. Known: knob, pushbar, glass-pushbar, "
                           + "glass-pull, auto-slide, patio-slide, elevator.");
            if (declaresRegion)
                r.Errors.Add("The same entity declares both an acoustic REGION and a PORTAL. A portal joins two regions; " +
                             "it cannot be one of them. Split them into two entities.");
            if (t.ApertureSize is < 0)
                r.Errors.Add($"ApertureSize {t.ApertureSize} cannot be negative (0 means 'derive it from the collider at map load').");
            if (t.ApertureSize is 0 or null && !hasCollider)
                r.Warnings.Add("Portal has neither an ApertureSize nor a collider to derive one from; it will fall back to 1 m.");
            if (t.RegionAId.HasValue && t.RegionBId.HasValue &&
                t.RegionAId.Value == t.RegionBId.Value && t.RegionAId.Value >= 0)
                r.Errors.Add($"RegionAId and RegionBId are both {t.RegionAId}. A portal joins two DIFFERENT regions " +
                             "(-1 means the outside); one that links a region to itself is ignored.");
            if (!declaresPortal && t.ApertureSize.HasValue)
                r.Warnings.Add("ApertureSize is set but neither RegionAId nor RegionBId is, so no portal is declared here. " +
                               "That is normal for a reusable 'portal' prefab whose map entity names the pair.");
        }

        return r;
    }

    private static void Unit(PrefabValidationResult r, string name, float? value)
    {
        if (value is < 0 or > 1) r.Errors.Add($"{name} {value} is outside 0..1.");
    }

    private static void Angle(PrefabValidationResult r, string name, float? value)
    {
        if (value is < 0 or > 360) r.Errors.Add($"{name} {value} is outside 0..360 degrees.");
    }

    private static string Fmt(Vector3 v) => $"({v.X}, {v.Y}, {v.Z})";
}
