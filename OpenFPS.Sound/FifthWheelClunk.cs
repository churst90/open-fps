using System.Collections.Generic;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;

namespace OpenFPS.Sound;

/// <summary>
/// The fifth-wheel take-up's short metallic contact (docs/TRAILER.md section 4 and stage 6): the tractor's
/// fifth wheel and the trailer's kingpin meet at the fifth-wheel point, with the level from the take-up speed
/// and the two masses by the same ImpactAcoustics law vehicle contacts already use.
/// </summary>
public static class FifthWheelClunk
{
    /// <summary>The fifth wheel in the tractor's frame: on its plate, 47 in up and 2.627 m behind the origin.</summary>
    public static readonly Vector3 TractorLocal = new(0f, TrailerGeometry.FifthWheelHeightMetres, TrailerGeometry.TractorKingpinZ);
    /// <summary>The cast steel fifth-wheel plate's estimated face (docs/TRAILER.md section 1 and BodyParts.Truck).</summary>
    public const float PlateWidthMetres = 1.00f;
    public const float PlateHeightMetres = 1.16f;
    public const float PlateThicknessMetres = 0.0488f;
    /// <summary>Take-up speeds are small compared with a collision; the contact law's vehicle floor is too high.</summary>
    public const float MinimumTakeUpSpeed = 0.01f;

    /// <summary>Where the fifth wheel is in the world for a tractor pose.</summary>
    public static Vector3 At(in TractorPose tractor)
        => tractor.Position + Vector3.Transform(TractorLocal, Quaternion.CreateFromYawPitchRoll(tractor.Heading, 0f, 0f));

    /// <summary>
    /// The clunk of one take-up at the fifth wheel, pitched and rounded by the struck plate and the impact's
    /// reduced mass: the knock and the plate's ring, both riding with the tractor at its fifth wheel.
    /// </summary>
    public static List<TransientSound> At(in TractorPose tractor, float takeUpSpeed,
                                         float tractorMassKg, float trailerMassKg)
        => At(At(tractor), takeUpSpeed, tractorMassKg, trailerMassKg);

    /// <summary>The clunk at a known fifth-wheel point, for a caller that already has it in world space.</summary>
    public static List<TransientSound> At(Vector3 where, float takeUpSpeed,
                                         float tractorMassKg, float trailerMassKg)
    {
        var steel = AcousticRegistry.GetProperties("Metal");
        var sounds = ImpactAcoustics.Between(
            steel, steel, where, takeUpSpeed, tractorMassKg, trailerMassKg,
            PlateWidthMetres, PlateHeightMetres, PlateThicknessMetres,
            struckIsFixed: true, minimumSpeed: MinimumTakeUpSpeed);
        for (int i = 0; i < sounds.Count; i++)
        {
            var s = sounds[i];
            s.OnBody = true;
            s.BodyOffset = TractorLocal;
            sounds[i] = s;
        }
        return sounds;
    }
}
