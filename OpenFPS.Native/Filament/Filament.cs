using System.Runtime.InteropServices;

namespace OpenFPS.Native.Filament;

/// <summary>
/// The C face on Filament (native/openfps_filament.cpp, docs/GRAPHICS.md section 3), built into
/// libopenfps_filament.so by tools/build-filament.sh. Every call must come from the one thread that created the
/// handle. Coordinates are Filament's: y up, x right, z toward the viewer.
/// </summary>
internal static class Filament
{
    private const string Lib = "openfps_filament";
    private const CallingConvention CC = CallingConvention.Cdecl;

    /// <summary>Platform file name of the library, for the missing-library check.</summary>
    public static string FileName => RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
        ? "openfps_filament.dll" : "libopenfps_filament.so";

    public const int BackendDefault = 0, BackendOpenGL = 1, BackendVulkan = 2;

    [DllImport(Lib, CallingConvention = CC)] private static extern IntPtr ofg_error();
    /// <summary>Why the last call on this thread failed; empty if it did not.</summary>
    public static string Error() => Marshal.PtrToStringUTF8(ofg_error()) ?? "";

    [DllImport(Lib, CallingConvention = CC)] public static extern IntPtr ofg_create(int backend);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_prefer_fast_gpu(int on);
    [DllImport(Lib, CallingConvention = CC)] private static extern IntPtr ofg_backend_name(IntPtr g);
    public static string BackendName(IntPtr g) => Marshal.PtrToStringUTF8(ofg_backend_name(g)) ?? "";

    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_attach_window(IntPtr g, ulong window, uint width, uint height, int readable);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_attach_headless(IntPtr g, uint width, uint height);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_viewport(IntPtr g, uint width, uint height);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_render_scale(IntPtr g, float scale);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_glare(IntPtr g, int on);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_white_balance(IntPtr g, float[] rows9);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_local_adaptation(IntPtr g, int on);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_hidden_light(IntPtr g, float red, float green, float blue);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_tone_mapper(IntPtr g, int kind);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_tone_curve(IntPtr g, int kind, float shadowGamma, float midPoint);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_night_adaptation(IntPtr g, float adaptation);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_frame_timing(IntPtr g, double[] out6);

    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_camera(IntPtr g, float[] eye, float[] target, float[] up, float fovDegrees, float nearMetres, float farMetres);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_exposure(IntPtr g, float aperture, float shutterSeconds, float iso);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_exposure_ev100(IntPtr g, float ev100);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_sun(IntPtr g, float[] direction, float lux, float[] color);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_sun_shadows(IntPtr g, uint mapSize, uint cascades, float farMetres, int contactShadows);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_occluders(IntPtr g, float[] parallelograms, uint count);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_sun_shadow_tuning(IntPtr g, float[] values);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_ambient_occlusion(IntPtr g, int enabled, float radiusMetres, uint quality);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_sky(IntPtr g, float[] color, float ambientLux);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_sky_cube(IntPtr g, float[] faces, uint size, float[] sh, uint bands, int showSun, float[]? aureole);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_spot(IntPtr g, int id, float[] position, float[] direction, float candela, float inner,
                                      float outer, float falloff, float[] color, int shadows);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_spot_remove(IntPtr g, int id);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_point(IntPtr g, int id, float[] position, float candela, float falloff, float[] color);

    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_mesh_add(IntPtr g, float[] positions, float[] normals, uint vertexCount,
                                          uint[] indices, uint indexCount, float[] baseColor, float roughness, float metallic,
                                          int castShadows);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_skinned_mesh_add(IntPtr g, float[] positions, float[] normals, ushort[] boneIndices,
                                                  float[] boneWeights, uint vertexCount, uint[] indices, uint indexCount,
                                                  uint boneCount, float[] baseColor, float roughness, float metallic);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_skinned_mesh_add_uv(IntPtr g, float[] positions, float[] normals, float[] uvs,
                                                     ushort[] boneIndices, float[] boneWeights, uint vertexCount,
                                                     uint[] indices, uint indexCount, uint boneCount, float[] baseColor,
                                                     float roughness, float metallic);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_skinned_mesh_bones(IntPtr g, int id, ref System.Numerics.Matrix4x4 bones, uint count);
    // The sixteen floats of a System.Numerics matrix as they lie in memory (copied during the call): no array per mesh
    // per frame.
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_mesh_transform(IntPtr g, int id, in System.Numerics.Matrix4x4 matrix);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_mesh_remove(IntPtr g, int id);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_mesh_pattern(IntPtr g, int id, int color, int normal, float[] baseColor, float roughness,
                                               float metallic, float[] meanColor, float meanRoughness, float repeatWidth, float repeatHeight);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_mesh_shadow_only(IntPtr g, int id);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_mesh_casts(IntPtr g, int id, int casts);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_mesh_paint(IntPtr g, int id, float[] baseColor, float roughness, float metallic,
                                             float clearCoatRoughness);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_mesh_person(IntPtr g, int id, int kind, float[] baseColor, float roughness, float[] tint,
                                             float amount);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_mesh_weave(IntPtr g, int id, int layer, float strength, float thicknessMetres);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_mesh_weave_uv(IntPtr g, int id, int layer, float strength, float thicknessMetres, float uvMetres);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_mesh_lamp(IntPtr g, int id, float[] lens, float roughness, float[] colour, float luminance);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_mesh_clear(IntPtr g, int id, float[] baseColor, float roughness, float transmission, float ior);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern void ofg_mesh_water(IntPtr g, int id, float[] absorption, float thickness, float roughness,
                                             float transmission, float ior);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_mesh_waves(IntPtr g, int id, float[] waves, int count);

    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_rain(IntPtr g, float[] starts, float[] drops, uint count, float brightness, float facing);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_rain_motion(IntPtr g, float seconds, float integration, float[] drift, float windEast, float windNorth, float pupil);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_rain_lights(IntPtr g, float[] lamps, uint count, float[] toLight, float[] lightColourLux);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_rain_clear(IntPtr g);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_marks(IntPtr g, uint capacity, float[] rubber, float roughness);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_marks_put(IntPtr g, float[] positions, float[] custom, uint first, uint count);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_marks_wear(IntPtr g, float now, float halfLife);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_marks_clear(IntPtr g);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_fire(IntPtr g, uint flames, uint smoke);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_fire_put(IntPtr g, int which, float[] positions, float[] custom, uint first, uint count);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_fire_look(IntPtr g, float clock, float[] colour);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_fire_clear(IntPtr g);

    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_wet(IntPtr g, float[] globals);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_wet_map(IntPtr g, ushort[] cells, uint size);
    [DllImport(Lib, CallingConvention = CC)]
    public static extern int ofg_sky_map(IntPtr g, ushort[] cells, uint size, float east, float north, float cellMetres,
                                         float red, float green, float blue);

    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_texture_add(IntPtr g, byte[] data, ulong size, int srgb);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_texture_state(IntPtr g, int id);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_textures_wait(IntPtr g);

    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_render(IntPtr g);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_read(IntPtr g, byte[] rgba, uint width, uint height);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_render_capture(IntPtr g, int slot);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_capture_ready(IntPtr g, int slot, out uint width, out uint height);
    [DllImport(Lib, CallingConvention = CC)] public static extern int ofg_capture_take(IntPtr g, int slot, byte[] rgba, uint width, uint height);
    [DllImport(Lib, CallingConvention = CC)] public static extern void ofg_destroy(IntPtr g);
}
