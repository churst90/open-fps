using System.Numerics;
using F = OpenFPS.Native.Filament.Filament;

namespace OpenFPS.Graphics;

/// <summary>The curve from the exposed light to the screen: Filament's default (ACES legacy), Khronos PBR Neutral or AgX.</summary>
public enum ToneMapper { Filament = 0, PbrNeutral = 1, Agx = 2, AgxPunchy = 3 }

/// <summary>
/// What Filament draws, in the game's axes and units: a camera, the sun, the sky and meshes. Every call must come
/// from the thread that created it (the render thread, or the caller of <see cref="Renderer.Picture"/>).
/// </summary>
public sealed class Scene : IDisposable
{
    private IntPtr _handle;

    private Scene(IntPtr handle) => _handle = handle;

    /// <summary>The backend Filament is using ("Vulkan", "OpenGL").</summary>
    public string Backend => F.BackendName(_handle);

    /// <summary>Whether OpenGL is asked to draw on the fast graphics card (NVIDIA's offload) instead of the integrated
    /// one, when the machine has both. Set before the first scene starts. Off here so the lab and the tests draw
    /// where they always did; the game turns it on from its setting.</summary>
    public static bool FastGpu { get; set; }

    internal static Scene? Create(int backend, out string error)
    {
        // An older library has no such call, and then OpenGL draws where the system puts it.
        int offload = 0;
        if (FastGpu) try { offload = F.ofg_prefer_fast_gpu(1); } catch (EntryPointNotFoundException) { }
        IntPtr handle = F.ofg_create(backend);
        // The fast card refused (a display its driver does not serve): draw where the system puts it instead.
        if (handle == IntPtr.Zero && offload != 0) { F.ofg_prefer_fast_gpu(0); handle = F.ofg_create(backend); }
        error = handle == IntPtr.Zero ? $"Graphics could not start: {F.Error()}." : "";
        if (handle == IntPtr.Zero) return null;
        var scene = new Scene(handle);
        scene.ToneMap(Tone);
        return scene;
    }

    /// <summary>
    /// The curve a new scene starts with: Khronos PBR Neutral, which keeps a surface's hue and saturation where Filament's
    /// ACES legacy per-channel shoulder took a clear sky's 0.56 (max - min over max, linear) to 0.09 on screen (12-12,
    /// docs/GRAPHICS.md, "The day's colour"). OPENFPS_TONEMAP (filament, neutral, agx or agx-punchy) chooses another for
    /// one run, to compare curves by their pixels.
    /// </summary>
    public static ToneMapper Tone { get; set; } = Environment.GetEnvironmentVariable("OPENFPS_TONEMAP")?.ToLowerInvariant() switch
    {
        "filament" => ToneMapper.Filament,
        "neutral" => ToneMapper.PbrNeutral,
        "agx" => ToneMapper.Agx,
        "agx-punchy" => ToneMapper.AgxPunchy,
        "aces" => ToneMapper.Filament,
        _ => ToneMapper.PbrNeutral,
    };

    /// <summary>
    /// Turns the exposed light into the screen's with <paramref name="kind"/>'s curve. False if the graphics library is
    /// older than this call (a Windows library not yet rebuilt): Filament's own curve then stays.
    /// </summary>
    public bool ToneMap(ToneMapper kind)
    {
        try { return F.ofg_tone_curve(_handle, (int)kind, ToeGamma, ToeMidPoint) != 0; }
        catch (EntryPointNotFoundException) { }
        try { return F.ofg_tone_mapper(_handle, (int)kind) != 0; }
        catch (EntryPointNotFoundException) { return false; }
    }

    // The night adaptation last sent, 0 at a scene's start, so a daylit scene sends nothing new.
    private float _night;

    /// <summary>
    /// The eye's night adaptation, 0 to 1, for Filament's grading table (docs/GRAPHICS.md, "Night colour, as built
    /// (2026-12-15)"): the rods' share, quantised to steps of 1/16 by <see cref="NightColour.Quantise(double)"/>.
    /// False if the graphics library is older than this call: the picture is then as it was.
    /// </summary>
    public bool NightAdaptation(float adaptation)
    {
        if (adaptation == _night) return true;
        try { F.ofg_night_adaptation(_handle, adaptation); _night = adaptation; return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// The power the exposed light below <see cref="ToeMidPoint"/> is raised to before the curve: under 1 it lifts the
    /// darks, as the eye sees into a doorway off a sunlit street that a camera shows black. OPENFPS_TOE ("gamma,mid")
    /// sets both for one run, to bracket them by their pixels. The figures were chosen from pictures, not a source: they
    /// are the lift under which PBR Neutral, whose darks are linear, draws the picture's darks where Filament's ACES
    /// curve with a gamma of 0.75 at 0.18 drew them (12-11, approved): a parking deck seen from a winter-noon street,
    /// darkest quarter luma 14 against 13, a shaded street's median 91 against 97, a lamp-lit street at 22:00 its
    /// darkest quarter 1 against 1 (docs/GRAPHICS.md, "The toe" and "The day's colour").
    /// </summary>
    public static float ToeGamma { get; set; } = Toe(0, 0.6f);

    /// <summary>The exposed light where the lifted darks rejoin the curve, a quarter: a little above the meter's
    /// mid-grey of 0.18, because Neutral's straight darks need a wider lift than ACES's own toe.</summary>
    public static float ToeMidPoint { get; set; } = Toe(1, 0.25f);

    private static float Toe(int part, float otherwise)
    {
        var parts = Environment.GetEnvironmentVariable("OPENFPS_TOE")?.Split(',');
        return parts is { Length: 2 } && float.TryParse(parts[part], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : otherwise;
    }

    internal bool AttachWindow(ulong window, uint width, uint height, bool readable, out string error)
    {
        bool ok = F.ofg_attach_window(_handle, window, width, height, readable ? 1 : 0) != 0;
        if (ok) { Width = width; Height = height; }
        error = ok ? "" : $"Graphics could not start: {F.Error()}.";
        return ok;
    }

    internal bool AttachHeadless(uint width, uint height, out string error)
    {
        bool ok = F.ofg_attach_headless(_handle, width, height) != 0;
        if (ok) { Width = width; Height = height; }
        error = ok ? "" : $"Graphics could not start: {F.Error()}.";
        return ok;
    }

    internal void Viewport(uint width, uint height) { Width = width; Height = height; F.ofg_viewport(_handle, width, height); }

    /// <summary>The smallest share of the window's pixels <see cref="RenderScale"/> draws: below a quarter each way a
    /// lamp post is a pixel wide.</summary>
    public const float LowestRenderScale = 0.25f;

    /// <summary>
    /// Draws the world at <paramref name="scale"/> of the window's pixels each way, from <see cref="LowestRenderScale"/>
    /// to 1, and scales it up to fill the window. False if the graphics library is older than this call (a Windows
    /// library not yet rebuilt): the picture is then drawn at every pixel, as before.
    /// </summary>
    public bool RenderScale(float scale)
    {
        try { F.ofg_render_scale(_handle, Math.Clamp(scale, LowestRenderScale, 1f)); return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// The eye's glare round bright lights on or off (docs/GRAPHICS.md, the eye's own glare). False if the graphics
    /// library is older than this call: the glare then stays on.
    /// </summary>
    public bool Glare(bool on)
    {
        try { F.ofg_glare(_handle, on ? 1 : 0); return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// The eye's local adaptation on or off (docs/GRAPHICS.md, "Local adaptation"): a dark sky beside a lit road is
    /// lifted, a bright field is lowered, by a share of how far its surround lies outside the range the screen shows.
    /// False if the graphics library is older than this call: the picture is then as it was without it.
    /// </summary>
    public bool LocalAdaptation(bool on)
    {
        try { F.ofg_local_adaptation(_handle, on ? 1 : 0); return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// The eye's chromatic adaptation (<see cref="WhiteBalance"/>): the nine floats of the 3x3, row by row, that the post pass
    /// puts the exposed light through. False if the graphics library is older than this call: the picture is then as it was.
    /// </summary>
    public bool ChromaticAdaptation(float[] rows)
    {
        try { F.ofg_white_balance(_handle, rows); return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// The radiance of the sky the town hides, linear cd/m2 for an albedo of 1 (<see cref="ClearSky.TownLight"/>): what an
    /// open face takes where buildings cover its sky. False if the graphics library is older than this call: the hidden
    /// sky is then dark, as it was.
    /// </summary>
    public bool HiddenLight(Vector3 radiance)
    {
        try { F.ofg_hidden_light(_handle, radiance.X, radiance.Y, radiance.Z); return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// How long the last frame <see cref="Render"/> drew took, ms: on the CPU the textures pumped, beginFrame, render and
    /// endFrame, then the GPU's own time for the newest frame it has timed (-1 if the driver gives none). Null if the
    /// graphics library is older than this call.
    /// </summary>
    public (double Pump, double Begin, double Render, double End, double Gpu)? FrameTiming()
    {
        var t = new double[6];
        return FrameTiming(t) ? (t[0], t[1], t[2], t[3], t[4]) : null;
    }

    /// <summary>As <see cref="FrameTiming()"/>, into a six-number array the caller keeps, so a frame makes no garbage.</summary>
    public bool FrameTiming(double[] into)
    {
        try { F.ofg_frame_timing(_handle, into); }
        catch (EntryPointNotFoundException) { return false; }
        return true;
    }

    /// <summary>The picture's size in pixels.</summary>
    public uint Width { get; private set; }
    public uint Height { get; private set; }

    /// <summary>Draws a frame: true if drawn, false if Filament skipped it. Throws if the engine failed.</summary>
    public bool Render()
    {
        int drawn = F.ofg_render(_handle);
        if (drawn < 0) throw new InvalidOperationException(F.Error());
        return drawn != 0;
    }

    /// <summary>
    /// Draws a frame as <see cref="Render"/> does and has it read back into capture <paramref name="slot"/> when the
    /// GPU has drawn it, without waiting. True if drawn; false if skipped, and the slot is not used.
    /// </summary>
    internal bool RenderCapture(int slot)
    {
        int drawn = F.ofg_render_capture(_handle, slot);
        if (drawn < 0) throw new InvalidOperationException(F.Error());
        return drawn != 0;
    }

    /// <summary>A captured frame as RGBA bytes, the top row first, with its size, once read back; null until then,
    /// or if there is no such slot. The slot is free again after.</summary>
    internal byte[]? TakeCapture(int slot, out uint width, out uint height)
    {
        if (F.ofg_capture_ready(_handle, slot, out width, out height) != 1) return null;
        var rgba = new byte[width * height * 4];
        return F.ofg_capture_take(_handle, slot, rgba, width, height) == 1 ? rgba : null;
    }

    /// <summary>Draws a frame and reads it back as RGBA bytes, the top row first; null on failure, with the reason.
    /// In a window it works only if the window was attached readable.</summary>
    public byte[]? Read(out string error) => Read(Width, Height, out error);

    internal byte[]? Read(uint width, uint height, out string error)
    {
        var rgba = new byte[width * height * 4];
        bool ok = F.ofg_read(_handle, rgba, width, height) != 0;
        error = ok ? "" : F.Error();
        return ok ? rgba : null;
    }

    /// <summary>How near the camera draws, m: anything closer is cut away.</summary>
    public const float NearMetres = 0.05f;

    /// <summary>A camera at an eye position looking at a point, both in game coordinates; field of view vertical,
    /// in degrees.</summary>
    public void Camera(Vector3 eye, Vector3 target, float fovDegrees = 60f, float nearMetres = NearMetres, float farMetres = 2000f)
    {
        Eye = eye;
        F.ofg_camera(_handle, Axes.Array(Axes.ToFilament(eye)), Axes.Array(Axes.ToFilament(target)),
                        Axes.Array(Axes.ToFilament(Vector3.UnitY)), fovDegrees, nearMetres, farMetres);
    }

    /// <summary>Where the camera was last put, game coordinates: what is nearest it is drawn with the most care.</summary>
    public Vector3 Eye { get; private set; }

    /// <summary>The camera's exposure as a real camera's. The default is the sunny-16 rule: f/16, 1/125 s, ISO 100.</summary>
    public void Exposure(float aperture = 16f, float shutterSeconds = 1f / 125f, float iso = 100f)
        => F.ofg_exposure(_handle, aperture, shutterSeconds, iso);

    /// <summary>The camera's exposure from an exposure value at ISO 100, as the eye's incident meter gives it.</summary>
    public void ExposureEv100(float ev100) => F.ofg_exposure_ev100(_handle, ev100);

    /// <summary>The sun: the direction its light travels (game coordinates), illuminance in lux, linear colour.</summary>
    public void Sun(Vector3 travel, float lux, Vector3 color)
        => F.ofg_sun(_handle, Axes.Array(Axes.ToFilament(Vector3.Normalize(travel))), lux, Axes.Array(color));

    /// <summary>The sun's shadow map: texels a side, cascades (1 to 4), how far shadows are drawn, contact shadows.</summary>
    public void SunShadows(uint mapSize = 2048, uint cascades = 4, float farMetres = 80f, bool contactShadows = false)
        => F.ofg_sun_shadows(_handle, mapSize, cascades, farMetres, contactShadows ? 1 : 0);

    /// <summary>
    /// The undersides of the bodies standing clear of the ground, each nine floats in the engine's frame: its centre and
    /// the half-edges along its two sides. They darken the sky's light on whatever lies beneath them by the share of the
    /// sky they hide (sky.fs), at most 16 of them. False if the library is older than this call.
    /// </summary>
    public bool Occluders(float[] parallelograms, int count)
    {
        var filament = new float[count * 9];
        for (int i = 0; i < count * 3; i++)
        {
            var v = Axes.ToFilament(new Vector3(parallelograms[3 * i], parallelograms[3 * i + 1], parallelograms[3 * i + 2]));
            filament[3 * i] = v.X; filament[3 * i + 1] = v.Y; filament[3 * i + 2] = v.Z;
        }
        try { F.ofg_occluders(_handle, filament, (uint)count); return true; }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>
    /// The sun's shadow map's biases, near and far hints, cascade splits and its two switches, as Filament's
    /// ShadowOptions take them (see the C face). False if the library is older than this call.
    /// </summary>
    public bool SunShadowTuning(float constantBias, float normalBias, float polygonOffsetConstant, float polygonOffsetSlope,
                                float nearHint, float farHint, float split0, float split1, float split2, bool stable, bool lispsm)
    {
        try
        {
            F.ofg_sun_shadow_tuning(_handle, new[] { constantBias, normalBias, polygonOffsetConstant, polygonOffsetSlope, nearHint,
                                                     farHint, split0, split1, split2, stable ? 1f : 0f, lispsm ? 1f : 0f });
            return true;
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Screen-space ambient occlusion: its radius in metres and quality (0 low, 1 medium, 2 high).</summary>
    public void AmbientOcclusion(bool enabled = true, float radiusMetres = 0.5f, uint quality = 1)
        => F.ofg_ambient_occlusion(_handle, enabled ? 1 : 0, radiusMetres, quality);

    /// <summary>The sky behind everything, in one linear colour, and the light it sheds into shade, in lux.</summary>
    public void Sky(Vector3 color, float ambientLux) => F.ofg_sky(_handle, Axes.Array(color), ambientLux);

    /// <summary>
    /// The sky as a cube map in absolute radiance (cd/m2): six faces in Filament's order (+x, -x, +y, -y, +z,
    /// -z), RGBA floats, the first row the top of the face, and its radiance spherical harmonics (index
    /// l(l+1)+m). Filament draws the sun's disc from the SUN light when <paramref name="showSun"/>. The sun's aureole
    /// (<see cref="ClearSky.Cube.Aureole"/>, eight floats) is drawn per pixel over the sky; the glossy reflections are filtered
    /// from the faces, which have none.
    /// </summary>
    public void SkyCube(int size, float[] faces, float[] radianceSh, bool showSun = true, float[]? aureole = null)
        => F.ofg_sky_cube(_handle, faces, (uint)size, radianceSh, 3, showSun ? 1 : 0, aureole);

    /// <summary>
    /// A spot light, made with <paramref name="id"/> 0 or changed in place: where it is and the way its axis points in
    /// game coordinates, its intensity along the axis in candela, its cone as half-angles from the axis in radians,
    /// the distance its light is cut off at, its linear colour and whether it casts shadows. Returns its id, 0 if
    /// Filament refused it.
    /// </summary>
    public int Spot(int id, Vector3 at, Vector3 axis, float candela, float innerRadians, float outerRadians,
                    float falloffMetres, Vector3 color, bool shadows = true)
    {
        int made = F.ofg_spot(_handle, id, Axes.Array(Axes.ToFilament(at)), Axes.Array(Axes.ToFilament(Vector3.Normalize(axis))),
                              candela, innerRadians, outerRadians, falloffMetres, Axes.Array(color), shadows ? 1 : 0);
        if (made != 0) Census?.Spotted(made, at, axis, outerRadians, falloffMetres, shadows, CensusKind);
        return made;
    }

    /// <summary>What the lab counts the scene by (docs/GRAPHICS.md stage 9): null in the game.</summary>
    public MeshCensus? Census { get; set; }

    /// <summary>The kind the next meshes and spots are counted as, set on the render thread; only read when <see cref="Census"/> is set.</summary>
    public string? CensusKind { get; set; }

    /// <summary>Takes a spot light out of the scene.</summary>
    public void RemoveSpot(int id) { F.ofg_spot_remove(_handle, id); Census?.SpotRemoved(id); }

    /// <summary>
    /// A light shining the same every way, as a fire's, made with <paramref name="id"/> 0 or changed in place: where it
    /// is in game coordinates, its intensity in candela, the distance its light is cut off at and its linear colour.
    /// It casts no shadows. Returns its id, 0 if Filament refused it.
    /// </summary>
    public int Point(int id, Vector3 at, float candela, float falloffMetres, Vector3 color)
        => F.ofg_point(_handle, id, Axes.Array(Axes.ToFilament(at)), candela, falloffMetres, Axes.Array(color));

    /// <summary>Takes a light made by <see cref="Point"/> out of the scene.</summary>
    public void RemovePoint(int id) => F.ofg_spot_remove(_handle, id);

    /// <summary>
    /// A mesh in game coordinates: positions, normals pointing out of the surface, three indices a triangle, and one
    /// surface. Each triangle is wound for Filament from its normals, so a mesh wound either way draws its outside.
    /// A light's own fitting (its diffuser, lens and frame) passes <paramref name="castsShadow"/> false: it is not drawn
    /// into the lamps' shadow passes, which would each draw it again. Returns its handle, or 0 if Filament refused it.
    /// </summary>
    public int Mesh(Vector3[] positions, Vector3[] normals, int[] indices, Vector3 baseColor, float roughness, float metallic,
                    bool castsShadow = true)
    {
        var p = new float[positions.Length * 3];
        var n = new float[normals.Length * 3];
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 a = Axes.ToFilament(positions[i]), b = Axes.ToFilament(normals[i]);
            p[i * 3] = a.X; p[i * 3 + 1] = a.Y; p[i * 3 + 2] = a.Z;
            n[i * 3] = b.X; n[i * 3 + 1] = b.Y; n[i * 3 + 2] = b.Z;
        }
        var idx = new uint[indices.Length];
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            // Filament culls the side its triangles wind clockwise on: the face's own normal must agree with the
            // normals given, in Filament's frame.
            Vector3 face = Vector3.Cross(Get(p, b) - Get(p, a), Get(p, c) - Get(p, a));
            bool outward = Vector3.Dot(face, Get(n, a) + Get(n, b) + Get(n, c)) >= 0;
            idx[i] = (uint)a; idx[i + 1] = (uint)(outward ? b : c); idx[i + 2] = (uint)(outward ? c : b);
        }
        int made = F.ofg_mesh_add(_handle, p, n, (uint)positions.Length, idx, (uint)idx.Length,
                                  Axes.Array(baseColor), roughness, metallic, castsShadow ? 1 : 0);
        if (made != 0) Census?.Added(made, positions, indices.Length, castsShadow, false, CensusKind);
        return made;
    }

    private static Vector3 Get(float[] xyz, int i) => new(xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2]);

    /// <summary>
    /// Whether the library can make a mesh a shadow alone (<see cref="ShadowOnly"/>), asked once: an older library has
    /// each surface cast its own shadow.
    /// </summary>
    internal bool ShadowsApart
    {
        get
        {
            if (_shadowsApart is { } known) return known;
            try { F.ofg_mesh_shadow_only(_handle, 0); F.ofg_mesh_casts(_handle, 0, 1); _shadowsApart = true; }
            catch (EntryPointNotFoundException) { _shadowsApart = false; }
            return _shadowsApart.Value;
        }
    }
    private bool? _shadowsApart;

    /// <summary>Makes <paramref name="mesh"/> a body's shadow alone: unseen, and cast as it was.</summary>
    public void ShadowOnly(int mesh)
    {
        if (!ShadowsApart) return;
        F.ofg_mesh_shadow_only(_handle, mesh);
        Census?.ShadowOnly(mesh);
    }

    /// <summary>Puts <paramref name="mesh"/> back into the shadow passes: no joined shadow casts for it now.</summary>
    public void Casts(int mesh, bool casts = true)
    {
        if (!ShadowsApart) return;
        F.ofg_mesh_casts(_handle, mesh, casts ? 1 : 0);
        Census?.Casts(mesh, casts);
    }

    /// <summary>Takes <paramref name="mesh"/> out of the shadow passes: its body's joined shadow casts for it.</summary>
    public void CastsNone(int mesh) => Casts(mesh, false);

    /// <summary>Set once the graphics library is found without a call the graphics library does not have is met: an older library keeps standing bodies.</summary>
    internal bool SkinningMissing { get; private set; }

    /// <summary>Set once the graphics library is found without a skinned mesh's UV attribute: it keeps the triplanar weave.</summary>
    internal bool SkinningUvMissing { get; private set; }

    /// <summary>
    /// A mesh skinned on the GPU (stage 7, step 2): the same positions, normals and indices as <see cref="Mesh"/>, with
    /// four bone indices and weights at each vertex and <paramref name="boneCount"/> bones, in the skeleton's order.
    /// With <paramref name="uvs"/>, each vertex also carries its garment UV (stage 7, step 3, step 6), for the woven
    /// thread to follow the item's own .obj; without it, the body's shells keep the triplanar weave. Returns 0 if
    /// Filament refused it, or if the graphics library is older than the call; the caller then draws the standing mesh.
    /// <see cref="Bones"/> moves the bones each frame.
    /// </summary>
    public int SkinnedMesh(Vector3[] positions, Vector3[] normals, int[] boneIndices, float[] boneWeights,
                           int[] indices, int boneCount, Vector3 baseColor, float roughness, float metallic,
                           Vector2[]? uvs = null)
    {
        var p = new float[positions.Length * 3];
        var n = new float[normals.Length * 3];
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 a = Axes.ToFilament(positions[i]), b = Axes.ToFilament(normals[i]);
            p[i * 3] = a.X; p[i * 3 + 1] = a.Y; p[i * 3 + 2] = a.Z;
            n[i * 3] = b.X; n[i * 3 + 1] = b.Y; n[i * 3 + 2] = b.Z;
        }
        var idx = new uint[indices.Length];
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            Vector3 face = Vector3.Cross(Get(p, b) - Get(p, a), Get(p, c) - Get(p, a));
            bool outward = Vector3.Dot(face, Get(n, a) + Get(n, b) + Get(n, c)) >= 0;
            idx[i] = (uint)a; idx[i + 1] = (uint)(outward ? b : c); idx[i + 2] = (uint)(outward ? c : b);
        }
        var bones = new ushort[boneIndices.Length];
        for (int i = 0; i < bones.Length; i++) bones[i] = (ushort)boneIndices[i];
        float[]? uv = null;
        if (uvs != null && uvs.Length == positions.Length)
        {
            uv = new float[uvs.Length * 2];
            for (int i = 0; i < uvs.Length; i++) { uv[i * 2] = uvs[i].X; uv[i * 2 + 1] = uvs[i].Y; }
        }
        if (uv != null && !SkinningUvMissing)
        {
            try
            {
                int made = F.ofg_skinned_mesh_add_uv(_handle, p, n, uv, bones, boneWeights, (uint)positions.Length, idx,
                                                     (uint)idx.Length, (uint)boneCount, Axes.Array(baseColor), roughness, metallic);
                if (made != 0) { Census?.Added(made, positions, indices.Length, true, true, CensusKind); return made; }
            }
            catch (EntryPointNotFoundException) { SkinningUvMissing = true; }
        }
        try
        {
            int made = F.ofg_skinned_mesh_add(_handle, p, n, bones, boneWeights, (uint)positions.Length, idx, (uint)idx.Length,
                                              (uint)boneCount, Axes.Array(baseColor), roughness, metallic);
            if (made != 0) Census?.Added(made, positions, indices.Length, true, true, CensusKind);
            return made;
        }
        catch (EntryPointNotFoundException) { SkinningMissing = true; return 0; }
    }

    /// <summary>
    /// Moves a skinned mesh's bones: one matrix a bone, in the skeleton's order, each taking the bind skin to the pose
    /// in the body's own frame. The matrices are copied during the call. False if the graphics library lacks skinning.
    /// </summary>
    public bool Bones(int mesh, ref Matrix4x4 bones, int count)
    {
        if (SkinningMissing) return false;
        try { F.ofg_skinned_mesh_bones(_handle, mesh, ref bones, (uint)count); return true; }
        catch (EntryPointNotFoundException) { SkinningMissing = true; return false; }
    }

    /// <summary>Moves a mesh to a position (game coordinates), turned by a rotation in the game's frame.</summary>
    public void Place(int mesh, Vector3 position, Quaternion rotation)
    {
        // The game's rotation, seen in Filament's frame: conjugated by the change of axes.
        var axes = Matrix4x4.CreateScale(1, 1, -1);
        Matrix4x4 m = axes * Matrix4x4.CreateFromQuaternion(rotation) * axes;
        Vector3 t = Axes.ToFilament(position);
        m.M41 = t.X; m.M42 = t.Y; m.M43 = t.Z;
        // System.Numerics is row-vector, so its rows are Filament's columns: the floats go across as they lie.
        F.ofg_mesh_transform(_handle, mesh, in m);
        Census?.Placed(mesh, position, rotation);
    }

    /// <summary>Where a parked mesh sits, m: past Filament's far plane from anything, so no view or shadow pass reaches it.</summary>
    public static readonly Vector3 ParkedAt = new(1e5f, 1e5f, 1e5f);

    /// <summary>Takes <paramref name="mesh"/> out of every view and shadow pass without freeing it; <see cref="Place"/> brings it back.</summary>
    public void Park(int mesh) => Place(mesh, ParkedAt, Quaternion.Identity);

    public void Remove(int mesh) { F.ofg_mesh_remove(_handle, mesh); Census?.Removed(mesh); }

    /// <summary>
    /// Starts loading a KTX2 texture, sRGB colour or linear (normals) as the file says: it is transcoded off this
    /// thread and uploaded by a later frame. Its handle, or 0 if it cannot be read, with the reason.
    /// </summary>
    public int Texture(byte[] ktx2, bool srgb, out string error)
    {
        int id = F.ofg_texture_add(_handle, ktx2, (ulong)ktx2.Length, srgb ? 1 : 0);
        error = id == 0 ? F.Error() : "";
        return id;
    }

    /// <summary>0 while a texture is on its way, 1 once it is drawn with, -1 if it failed.</summary>
    public int TextureState(int texture) => F.ofg_texture_state(_handle, texture);

    /// <summary>Waits until every texture asked for is uploaded: a picture taken next has them all.</summary>
    public void WaitForTextures() => F.ofg_textures_wait(_handle);

    /// <summary>
    /// Draws a mesh with a texture set instead of its flat colour, once both its textures are in (stage 4): the
    /// card's colour, roughness and metalness set the level, the set's linear means are divided out, and one repeat
    /// of the set is <paramref name="repeatMetres"/> wide and high, laid in the mesh's own frame.
    /// </summary>
    public void Pattern(int mesh, int color, int normal, Vector3 baseColor, float roughness, float metallic,
                        Vector3 meanColor, float meanRoughness, Vector2 repeatMetres)
        => F.ofg_mesh_pattern(_handle, mesh, color, normal, Axes.Array(baseColor), roughness, metallic,
                              Axes.Array(meanColor), meanRoughness, repeatMetres.X, repeatMetres.Y);

    /// <summary>
    /// Draws a mesh as a clear sheet instead of its flat colour (stage 4): what is behind it shows through,
    /// <paramref name="transmission"/> of it tinted by <paramref name="baseColor"/>, and its face reflects by Fresnel's
    /// law at <paramref name="ior"/>. It casts no shadow.
    /// </summary>
    public void ClearSheet(int mesh, Vector3 baseColor, float roughness, float transmission, float ior)
        => F.ofg_mesh_clear(_handle, mesh, Axes.Array(baseColor), roughness, transmission, ior);

    /// <summary>
    /// Draws a mesh as paint instead of its flat colour (stage 4): a base of <paramref name="baseColor"/> (linear),
    /// <paramref name="roughness"/> and <paramref name="metallic"/> under a clear coat of
    /// <paramref name="clearCoatRoughness"/>. It still casts its shadow, and is never patterned.
    /// </summary>
    public void Paint(int mesh, Vector3 baseColor, float roughness, float metallic, float clearCoatRoughness)
        => F.ofg_mesh_paint(_handle, mesh, Axes.Array(baseColor), roughness, metallic, clearCoatRoughness);

    /// <summary>Set once the graphics library is found without <see cref="Person"/>: its people keep the flat colours of their cards.</summary>
    internal bool PersonMissing { get; private set; }

    /// <summary>
    /// Draws a mesh as a person's skin or clothes instead of its flat colour (stage 7, step 3). Skin
    /// (<paramref name="cloth"/> false) is Filament's subsurface model: <paramref name="baseColor"/> its albedo, <paramref name="tint"/>
    /// the colour of the light that has come through it, <paramref name="amount"/> its thickness (0 thin, 1 opaque).
    /// Cloth is the cloth model: <paramref name="baseColor"/> the garment's, <paramref name="tint"/> its sheen's colour,
    /// <paramref name="amount"/> the wrap of light round its terminator. It still casts its shadow. False if the library
    /// is older than the call or has no such material; the mesh then keeps its flat colour.
    /// </summary>
    public bool Person(int mesh, bool cloth, Vector3 baseColor, float roughness, Vector3 tint, float amount)
    {
        if (PersonMissing) return false;
        try { return F.ofg_mesh_person(_handle, mesh, cloth ? 1 : 0, Axes.Array(baseColor), roughness, Axes.Array(tint), amount) != 0; }
        catch (EntryPointNotFoundException) { PersonMissing = true; return false; }
    }

    /// <summary>Set once the graphics library is found without <see cref="Weave"/>: its cloth stays smooth, flush with the skin.</summary>
    internal bool WeaveMissing { get; private set; }

    /// <summary>
    /// Lays a weave on a garment drawn by <see cref="Person"/> (stage 7, step 3, step 2): <paramref name="layer"/> of
    /// the cloth atlas (<see cref="ClothWeave"/>) at <paramref name="strength"/> (0 none, 1 full), and the cloth's
    /// thickness, metres, by which it stands out from the skin. False if the library is older than the call.
    /// </summary>
    public bool Weave(int mesh, int layer, float strength, float thicknessMetres)
    {
        if (WeaveMissing) return false;
        try { return F.ofg_mesh_weave(_handle, mesh, layer, strength, thicknessMetres) != 0; }
        catch (EntryPointNotFoundException) { WeaveMissing = true; return false; }
    }

    /// <summary>Set once the graphics library is found without <see cref="WeaveUv"/>: the triplanar weave stands in.</summary>
    internal bool WeaveUvMissing { get; private set; }

    /// <summary>
    /// Lays the weave on a garment from its own UVs (stage 7, step 3, step 6): <paramref name="uvMetres"/> is how many
    /// metres one UV unit spans in the item's .obj, so the atlas keeps its real thread pitch. On an older library the
    /// garment falls back to <see cref="Weave"/>'s triplanar projection.
    /// </summary>
    public bool WeaveUv(int mesh, int layer, float strength, float thicknessMetres, float uvMetres)
    {
        if (WeaveUvMissing) return Weave(mesh, layer, strength, thicknessMetres);
        try { return F.ofg_mesh_weave_uv(_handle, mesh, layer, strength, thicknessMetres, uvMetres) != 0; }
        catch (EntryPointNotFoundException) { WeaveUvMissing = true; return Weave(mesh, layer, strength, thicknessMetres); }
    }

    /// <summary>
    /// Draws a mesh as a lamp's face instead of its flat colour (stage 6): a lens of <paramref name="lens"/> (linear)
    /// and <paramref name="roughness"/>, glowing in <paramref name="colour"/> (linear) at <paramref name="luminance"/>,
    /// cd/m²; zero is an unlit lamp. Called again, it changes only the glow, so a lamp switches without a new mesh.
    /// </summary>
    public void Lamp(int mesh, Vector3 lens, float roughness, Vector3 colour, float luminance)
        => F.ofg_mesh_lamp(_handle, mesh, Axes.Array(lens), roughness, Axes.Array(colour), luminance);

    /// <summary>
    /// Draws a mesh as a body of water or ice instead of its flat colour (stage 4): what is under and beyond it shows
    /// through, bent at <paramref name="ior"/> and dimmed by Beer's law, <paramref name="absorptionPerMetre"/> (linear
    /// red, green, blue) over <paramref name="thicknessMetres"/>. Its top is still until <see cref="Waves"/>. It casts
    /// no shadow.
    /// </summary>
    public void Water(int mesh, Vector3 absorptionPerMetre, float thicknessMetres, float roughness, float transmission, float ior)
        => F.ofg_mesh_water(_handle, mesh, Axes.Array(absorptionPerMetre), thicknessMetres, roughness, transmission, ior);

    /// <summary>Sets the rain the surfaces show (native/wet.fs): how wet, the wind's driving, the wet map's place and the rings on standing water.</summary>
    public void Wet(Wetness.Globals globals)
        => F.ofg_wet(_handle, new[] { globals.Rain.X, globals.Rain.Y, globals.Rain.Z, globals.Rain.W,
                                      globals.Map.X, globals.Map.Y, globals.Map.Z, globals.Map.W,
                                      globals.Water.X, globals.Water.Y, globals.Water.Z, globals.Water.W,
                                      globals.Rings.X, globals.Rings.Y, globals.Rings.Z, globals.Rings.W });

    /// <summary>
    /// Sets where the rain lands and the dirt lies: a map's cells as <see cref="WetMap.Halves"/> gives them, four halves
    /// a cell. False if refused.
    /// </summary>
    public bool WetCells(ushort[] halves, int size)
        => size > 0 && halves.Length == size * size * 4 && F.ofg_wet_map(_handle, halves, (uint)size) != 0;

    /// <summary>
    /// Sets how much of the sky each place sees, which scales the sky's light on every surface, and what the covered
    /// floors throw up onto what faces them: a map's cells as <see cref="SkyMap.Halves"/> gives them, four halves a cell,
    /// and each cell's thrown colour as <see cref="SkyMap.ColourHalves"/> gives it, four halves a cell. False if refused.
    /// </summary>
    public bool SkyCells(SkyMap map, ushort[] halves) => SkyCells(map, halves, map.ColourHalves(), cover: true);

    /// <summary>As <see cref="SkyCells(SkyMap, ushort[])"/>, with the cells' colours already made for the niced thread;
    /// <paramref name="cover"/> false takes the cover light out, as the client's /lights does.</summary>
    public bool SkyCells(SkyMap map, ushort[] halves, ushort[] colours, bool cover = true)
        => halves.Length == map.Size * map.Size * 4 && colours.Length == halves.Length
           && F.ofg_sky_map(_handle, halves, colours, (uint)map.Size, map.Origin.X, map.Origin.Y, map.CellMetres,
                            cover ? 1 : 0) != 0;

    /// <summary>
    /// Sets what is falling in place of whatever was: <paramref name="count"/> particles, each three floats of its start
    /// in its box (0 to 1 on each axis) and three of its size (m), fall speed (m/s) and its box's side (m).
    /// <paramref name="brightness"/> is the share of the light it passes on; <paramref name="refracts"/> lights it from
    /// behind, as a drop, else from the eye's side, as a flake. Nothing falls when the count is 0. False if refused,
    /// with <paramref name="error"/> saying why.
    /// </summary>
    public bool Rain(float[] starts, float[] drops, int count, float brightness, bool refracts, out string error)
    {
        error = "";
        if (count <= 0) { F.ofg_rain_clear(_handle); return true; }
        if (starts.Length < 3 * count || drops.Length < 3 * count) { error = "fewer particles than the count"; return false; }
        bool ok = F.ofg_rain(_handle, starts, drops, (uint)count, brightness, refracts ? 1f : -1f) != 0;
        if (!ok) error = F.Error();
        return ok;
    }

    /// <summary>
    /// Moves what is falling: the seconds it has fallen, the eye's integration time (s), how far the wind has carried
    /// it (m, the engine's axes), the wind now (m/s east and north), which slants each streak, and the eye's pupil (m),
    /// which blurs the near ones.
    /// </summary>
    public void RainMotion(float seconds, float integration, Vector3 drift, Vector2 wind, float pupil)
        => F.ofg_rain_motion(_handle, seconds, integration, Axes.Array(Axes.ToFilament(drift)), wind.X, wind.Y, pupil);

    /// <summary>
    /// How many lamps rain.mat takes as uniforms: the nearest to the eye from the scene's drawn lamps. Eight, because
    /// the field's boxes stop at 3 f D and a street lamp's landed reach is at most about 33 m; lamps farther than the
    /// eighth drawn one are past its reach for the drops in sight. Each lamp is a spot: where it is and its candela,
    /// the way it faces and its reach, its inner and outer cone cosines, and its linear colour. <paramref name="toLight"/>
    /// is the direction towards the sun or moon (any direction when <paramref name="lightColourLux"/> is zero), and
    /// <paramref name="lightColourLux"/> its colour times its direct normal illuminance in lux.
    /// </summary>
    public const int MaxRainLamps = 8;

    /// <summary>
    /// Hands rain.mat the lights inside drops' 165-degree view: up to <see cref="MaxRainLamps"/> lamps nearest
    /// <paramref name="eye"/> (or none when <paramref name="lamps"/> is null) and the lighting body's direction and
    /// light. False if the graphics library is older than this call.
    /// </summary>
    public bool RainLights(IReadOnlyList<Lamp>? lamps, Vector3 eye, Vector3 toLight, Vector3 lightColourLux, out string error)
    {
        error = "";
        int count = lamps == null ? 0 : Math.Min(MaxRainLamps, lamps.Count);
        if (count > 0 && lamps!.Count > count)
        {
            var nearest = new List<Lamp>(lamps.Count);
            nearest.AddRange(lamps);
            nearest.Sort((a, b) => Vector3.DistanceSquared(a.At, eye).CompareTo(Vector3.DistanceSquared(b.At, eye)));
            lamps = nearest;
        }
        var packed = new float[16 * count];
        for (int i = 0; i < count; i++)
        {
            var lamp = lamps![i];
            Vector3 at = Axes.ToFilament(lamp.At);
            Vector3 axis = lamp.Axis.LengthSquared() > 0f ? Vector3.Normalize(Axes.ToFilament(lamp.Axis)) : Vector3.Zero;
            Vector3 colour = ColourTemperature.Linear(lamp.Fitting.Kelvin);
            int k = 16 * i;
            packed[k] = at.X; packed[k + 1] = at.Y; packed[k + 2] = at.Z; packed[k + 3] = (float)lamp.Fitting.Candela;
            packed[k + 4] = axis.X; packed[k + 5] = axis.Y; packed[k + 6] = axis.Z; packed[k + 7] = (float)lamp.FalloffMetres;
            packed[k + 8] = (float)Math.Cos(lamp.Fitting.InnerDegrees * Math.PI / 180.0);
            packed[k + 9] = (float)Math.Cos(lamp.Fitting.OuterDegrees * Math.PI / 180.0);
            packed[k + 12] = colour.X; packed[k + 13] = colour.Y; packed[k + 14] = colour.Z;
        }
        Vector3 direction = toLight.LengthSquared() > 1e-12f ? Axes.ToFilament(Vector3.Normalize(toLight)) : Axes.ToFilament(Vector3.UnitY);
        try
        {
            F.ofg_rain_lights(_handle, packed, (uint)count, Axes.Array(direction), Axes.Array(lightColourLux));
            return true;
        }
        catch (EntryPointNotFoundException) { error = "the graphics library is older than the rain lights"; return false; }
    }

    /// <summary>
    /// Makes room for <paramref name="capacity"/> tyre-mark quads in place of any drawn, all empty, in rubber of
    /// <paramref name="rubber"/> (linear) and <paramref name="roughness"/>; none when the capacity is 0. False if
    /// refused, with <paramref name="error"/> saying why.
    /// </summary>
    public bool Marks(int capacity, Vector3 rubber, float roughness, out string error)
    {
        error = "";
        if (capacity <= 0) { F.ofg_marks_clear(_handle); return true; }
        bool ok = F.ofg_marks(_handle, (uint)capacity, new[] { rubber.X, rubber.Y, rubber.Z }, roughness) != 0;
        if (!ok) error = F.Error();
        return ok;
    }

    /// <summary>
    /// Lays <paramref name="count"/> quads from quad <paramref name="first"/> on, each four corners in the order a
    /// strip takes them (the start's two sides, then the end's): the corners where they lie (the engine's frame) and
    /// each corner's cover and the wear clock it was laid at. False if refused.
    /// </summary>
    public bool PutMarks(ReadOnlySpan<Vector3> corners, ReadOnlySpan<Vector2> laid, int first, int count, out string error)
    {
        error = "";
        if (count <= 0) return true;
        if (corners.Length < 4 * count || laid.Length < 4 * count) { error = "fewer corners than the count"; return false; }
        var positions = new float[12 * count];
        var custom = new float[8 * count];
        for (int i = 0; i < 4 * count; i++)
        {
            var p = Axes.ToFilament(corners[i]);
            positions[3 * i] = p.X; positions[3 * i + 1] = p.Y; positions[3 * i + 2] = p.Z;
            custom[2 * i] = laid[i].X; custom[2 * i + 1] = laid[i].Y;
        }
        bool ok = F.ofg_marks_put(_handle, positions, custom, (uint)first, (uint)count) != 0;
        if (!ok) error = F.Error();
        return ok;
    }

    /// <summary>Sets the marks' wear clock now and its half-life, both in worn days.</summary>
    public void MarksWear(float now, float halfLife) => F.ofg_marks_wear(_handle, now, halfLife);

    /// <summary>
    /// Makes room for <paramref name="flames"/> flame quads and <paramref name="smoke"/> smoke quads in place of any
    /// drawn, all empty; none when either is 0. False if refused, with <paramref name="error"/> saying why.
    /// </summary>
    public bool Fires(int flames, int smoke, out string error)
    {
        error = "";
        if (flames <= 0 || smoke <= 0) { F.ofg_fire_clear(_handle); return true; }
        bool ok = F.ofg_fire(_handle, (uint)flames, (uint)smoke) != 0;
        if (!ok) error = F.Error();
        return ok;
    }

    /// <summary>
    /// Fills <paramref name="count"/> quads of the flames, or of the smoke, from quad <paramref name="first"/> on, four
    /// corners each: the two at its foot, then the two at its head. False if refused.
    /// </summary>
    public bool PutFires(bool smoke, ReadOnlySpan<FireCorner> corners, int first, int count, out string error)
    {
        error = "";
        if (count <= 0) return true;
        if (corners.Length < 4 * count) { error = "fewer corners than the count"; return false; }
        var positions = new float[12 * count];
        var custom = new float[48 * count];
        for (int i = 0; i < 4 * count; i++)
        {
            var c = corners[i];
            var p = Axes.ToFilament(c.At);
            var a = Axes.ToFilament(c.Axis);
            positions[3 * i] = p.X; positions[3 * i + 1] = p.Y; positions[3 * i + 2] = p.Z;
            int k = 12 * i;
            custom[k] = c.Side; custom[k + 1] = c.HalfWidth; custom[k + 2] = c.Up; custom[k + 3] = c.Value;
            custom[k + 4] = a.X; custom[k + 5] = a.Y; custom[k + 6] = a.Z; custom[k + 7] = c.Phase;
            custom[k + 8] = c.Rate; custom[k + 9] = c.Length; custom[k + 10] = c.Albedo;
        }
        bool ok = F.ofg_fire_put(_handle, smoke ? 1 : 0, positions, custom, (uint)first, (uint)count) != 0;
        if (!ok) error = F.Error();
        return ok;
    }

    /// <summary>
    /// The fires' clock in seconds, which moves the flames' puffs and the smoke's rise, and the flames' linear colour
    /// (each quad's luminance scales it).
    /// </summary>
    public void FiresLook(float clock, Vector3 colour) => F.ofg_fire_look(_handle, clock, Axes.Array(colour));

    /// <summary>The most trains of ripples one water mesh draws.</summary>
    public const int MaxWaves = 32;

    /// <summary>
    /// Sets a water mesh's ripples, at most <see cref="MaxWaves"/> trains: each its wavevector in the engine's ground
    /// plane (x and z, rad/m), its amplitude (m, in Z) and its angular frequency (rad/s, in W). Trains not given are
    /// still.
    /// </summary>
    public void Waves(int mesh, ReadOnlySpan<Vector4> waves)
    {
        int n = Math.Min(waves.Length, MaxWaves);
        var flat = new float[4 * n];
        for (int i = 0; i < n; i++)
        {
            flat[4 * i] = waves[i].X; flat[4 * i + 1] = waves[i].Y; flat[4 * i + 2] = waves[i].Z; flat[4 * i + 3] = waves[i].W;
        }
        F.ofg_mesh_waves(_handle, mesh, flat, n);
    }

    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        F.ofg_destroy(_handle);
        _handle = IntPtr.Zero;
    }
}
