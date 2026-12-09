using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// One corner of a flame's or the smoke's quad (<see cref="Scene.PutFires"/>), which its shader turns about the
/// quad's axis to face the eye.
/// </summary>
/// <param name="At">Where on the axis the corner's row is, game coordinates.</param>
/// <param name="Side">Which side the corner is, -1 or 1.</param>
/// <param name="HalfWidth">How far the quad reaches to that side, m.</param>
/// <param name="Up">How far up the flame or the plume the row is, m.</param>
/// <param name="Value">A flame's luminance (cd/m²), the smoke's optical depth across its middle.</param>
/// <param name="Axis">The way the quad runs there, a unit vector in game coordinates.</param>
/// <param name="Phase">A phase of the flame's or the plume's own, 0..1, so no two puff together.</param>
/// <param name="Rate">A flame's puffs a second, the smoke's rise in m/s.</param>
/// <param name="Length">A flame's mean height, the smoke's width there, m.</param>
/// <param name="Albedo">The share of the light on it the smoke scatters back; a flame's is unread.</param>
public readonly record struct FireCorner(Vector3 At, float Side, float HalfWidth, float Up, float Value, Vector3 Axis,
                                         float Phase, float Rate, float Length, float Albedo = 0f);
