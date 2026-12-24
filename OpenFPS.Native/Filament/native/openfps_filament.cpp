// A C face on Filament (docs/GRAPHICS.md section 3): Filament's API is C++ only, and the game reaches native code
// through P/Invoke. Every call comes from one thread, the renderer's, as Filament requires. Coordinates are
// Filament's (y up); the managed side turns the game's (x east, y north, z up) into them.

#include <cmath>
#include <cstdio>

#include <filament/Camera.h>
#include <filament/ColorGrading.h>
#include <filament/Engine.h>
#include <filament/IndexBuffer.h>
#include <filament/IndirectLight.h>
#include <filament/LightManager.h>
#include <filament/Material.h>
#include <filament/MaterialInstance.h>
#include <filament/Options.h>
#include <filament/RenderableManager.h>
#include <chrono>
#ifndef _WIN32
#include <unistd.h>
#endif
#include <filament/Renderer.h>
#include <filament/RenderTarget.h>
#include <filament/Scene.h>
#include <filament/Skybox.h>
#include <filament/ToneMapper.h>
#include <filament/SwapChain.h>
#include <filament/Texture.h>
#include <filament/TextureSampler.h>
#include <filament/TransformManager.h>
#include <filament/VertexBuffer.h>
#include <filament/View.h>
#include <filament/Viewport.h>
#include <filament-iblprefilter/IBLPrefilterContext.h>

#include <backend/PixelBufferDescriptor.h>
#include <geometry/SurfaceOrientation.h>
#include <ktxreader/Ktx2Reader.h>
#include <utils/EntityManager.h>

#include <math/mat3.h>
#include <math/mat4.h>
#include <math/vec3.h>

#include <algorithm>
#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <cstring>
#include <deque>
#include <exception>
#include <mutex>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

using namespace filament;
using namespace filament::math;
using utils::Entity;
using utils::EntityManager;

// The compiled materials, made from the .mat files beside this one by matc at build time (CMakeLists.txt), so the
// library and its materials always come from the same Filament.
extern "C" const unsigned char ofg_surface_material[];
extern "C" const unsigned long long ofg_surface_material_size;
extern "C" const unsigned char ofg_textured_material[];
extern "C" const unsigned long long ofg_textured_material_size;
extern "C" const unsigned char ofg_clear_material[];
extern "C" const unsigned long long ofg_clear_material_size;
extern "C" const unsigned char ofg_water_material[];
extern "C" const unsigned long long ofg_water_material_size;
extern "C" const unsigned char ofg_paint_material[];
extern "C" const unsigned long long ofg_paint_material_size;
extern "C" const unsigned char ofg_skin_material[];
extern "C" const unsigned long long ofg_skin_material_size;
#include "weave.h"

extern "C" const unsigned char ofg_cloth_material[];
extern "C" const unsigned long long ofg_cloth_material_size;
extern "C" const unsigned char ofg_rain_material[];
extern "C" const unsigned long long ofg_rain_material_size;
extern "C" const unsigned char ofg_marks_material[];
extern "C" const unsigned long long ofg_marks_material_size;
extern "C" const unsigned char ofg_flame_material[];
extern "C" const unsigned long long ofg_flame_material_size;
extern "C" const unsigned char ofg_lamp_material[];
extern "C" const unsigned long long ofg_lamp_material_size;
extern "C" const unsigned char ofg_field_material[];
extern "C" const unsigned long long ofg_field_material_size;
extern "C" const unsigned char ofg_aureole_material[];
extern "C" const unsigned long long ofg_aureole_material_size;
extern "C" const unsigned char ofg_adapt_material[];
extern "C" const unsigned long long ofg_adapt_material_size;
extern "C" const unsigned char ofg_smoke_material[];
extern "C" const unsigned long long ofg_smoke_material_size;

namespace {

thread_local std::string g_error;

// What a textured mesh is drawn with (textured.mat): its two textures and the figures that set the level.
struct Pattern {
    int32_t color = 0, normal = 0;
    float3 baseColor, meanColor;
    float roughness = 0.5f, metallic = 0.0f, meanRoughness = 0.5f;
    float2 repeat = {1.0f, 1.0f};
};

struct Mesh {
    Entity entity;
    VertexBuffer* vertices = nullptr;
    IndexBuffer* indices = nullptr;
    MaterialInstance* instance = nullptr;
    mat4f transform;
    // Asked for and not yet drawn, because a texture is still on its way; drawn once both have arrived.
    bool patternWanted = false, patterned = false;
    // Drawn as something light passes through, never patterned; water takes the wind's ripples.
    bool clear = false, water = false;
    // Drawn as paint under a clear coat, never patterned.
    bool painted = false;
    // Drawn as a lamp's face, which glows; never painted or patterned.
    bool lamp = false;
    // Drawn as a person's skin or clothes (skin.mat, cloth.mat); it reads the wet and sky maps, and is never patterned.
    bool person = false;
    // A surface or a textured one: lit by the sky as far as the sky map says it sees it. Paint, a clear sheet and water
    // have no sky map, so a mesh drawn as one gives it up.
    bool sky = false;
    Pattern pattern;
};

// A KTX2 texture on its way: made on the render thread, transcoded on the worker, its mips uploaded on the render
// thread once the worker is done. state: 0 waiting, 1 transcoded, 2 uploaded, -1 failed.
struct TextureLoad {
    ktxreader::Ktx2Reader::Async* async = nullptr;
    Texture* texture = nullptr;
    int state = 0;
};

struct Graphics {
    Engine* engine = nullptr;
    Renderer* renderer = nullptr;
    Scene* scene = nullptr;
    View* view = nullptr;
    Camera* camera = nullptr;
    Entity cameraEntity;
    SwapChain* swapChain = nullptr;
    Material* surface = nullptr;
    Skybox* skybox = nullptr;
    Texture* skyTexture = nullptr;
    IndirectLight* ambient = nullptr;
    // The sky prefiltered for glossy reflections, with the filter made the first time a sky cube is set.
    IBLPrefilterContext* prefilter = nullptr;
    IBLPrefilterContext::SpecularFilter* specular = nullptr;
    Texture* reflections = nullptr;
    Entity sun;
    bool hasSun = false;
    uint32_t width = 1, height = 1;
    std::unordered_map<int32_t, Mesh> meshes;
    int32_t nextMesh = 1;
    std::unordered_map<int32_t, Entity> spots;
    int32_t nextSpot = 1;
    Material* textured = nullptr;
    Material* clear = nullptr;
    Material* water = nullptr;
    Material* paint = nullptr;
    // A person's skin and clothes (skin.mat, cloth.mat).
    Material* skin = nullptr;
    Material* cloth = nullptr;
    // The cloth atlas (weave.h): four weaves in one texture array, made at start, which every garment reads.
    Texture* weaveMap = nullptr;
    Material* lamp = nullptr;
    // The eye's glare (setGlare): on unless the player turned it off.
    bool glare = true;
    // What is falling (rain.mat): one mesh at a time, among the meshes so it reads the wet map, 0 when none.
    Material* rain = nullptr;
    int32_t rainMesh = 0;
    // What rain.mat lights sky-facing drops with: the sky cube's upper hemisphere's irradiance SH (ground bounce left
    // out) and the full cube's, both already multiplied by Filament's radiance-to-irradiance coefficients. With no sky
    // cube the shader uses rainSkyColour (ofg_sky's linear colour).
    float3 rainSkyIrr[9] = {};
    float3 rainAmbIrr[9] = {};
    float3 rainSkyColour = {0.25f, 0.45f, 0.9f};
    // What rain.mat adds to drops' 165-degree view from lights inside it (ofg_rain_lights): the nearest lamps as
    // (position, candela), (axis, reach), (inner cosine, outer cosine), linear colour, and the lighting body's
    // direction and colour times lux.
    static constexpr uint32_t rainLampSlots = 8;
    float4 rainLampPos[rainLampSlots] = {};
    float4 rainLampAxis[rainLampSlots] = {};
    float4 rainLampCone[rainLampSlots] = {};
    float4 rainLampColor[rainLampSlots] = {};
    float rainLampCount = 0.0f;
    float3 rainToLight = {0.0f, 1.0f, 0.0f};
    float3 rainLightColourLux = {};
    // Tyre marks (marks.mat): one ring of quads, kept apart from the meshes because it reads no wet map.
    Material* marks = nullptr;
    Mesh marksMesh;
    uint32_t marksCapacity = 0;
    // Fires (flame.mat, smoke.mat): one ring of quads for the flames and one for the smoke, each quad turned to the eye
    // by its shader. [0] the flames, [1] the smoke.
    Material* flame = nullptr;
    Material* smoke = nullptr;
    Mesh fireMesh[2];
    uint32_t fireCapacity[2] = {0, 0};
    ktxreader::Ktx2Reader* ktx = nullptr;
    std::unordered_map<int32_t, TextureLoad> textures;
    int32_t nextTexture = 1;
    std::vector<int32_t> waitingMeshes;
    // Where the rain lands (wet.fs): every surface and textured instance reads it, so it always holds something, a
    // single open cell until the client sends a map.
    Texture* wetMap = nullptr;
    uint32_t wetSize = 0;
    // How much of the sky each place sees (sky.fs), for every surface and textured instance: a single open cell until
    // the client sends a map. skyFrame is cell (0, 0)'s corner east and north, its cell in metres and its cells a side.
    // skyColour is each cell's own colour of what the covered floors throw up and their covers back down.
    Texture* skyMap = nullptr;
    Texture* skyColour = nullptr;
    uint32_t skySize = 0;
    float4 skyFrame = float4(0.0f);
    // The undersides of the nearest bodies that stand clear of the ground (sky.fs): OccluderMax parallelograms of three
    // texels each, the centre and the two half-edges, then in the second row the count. One texture made once and bound
    // once, only its texels change a frame.
    Texture* occluders = nullptr;
    // The last frame's time on the CPU side, ms: textures pumped, beginFrame, render, endFrame (ofg_frame_timing).
    double frameMs[4] = {0, 0, 0, 0};
    // One worker transcodes the textures, one at a time, at the render thread's lowered priority: a city's sets
    // arrive in turn, and a 2K set is tens of milliseconds a map, far more than a frame.
    std::thread worker;
    std::mutex lock;
    std::condition_variable wake, done;
    std::deque<int32_t> toTranscode;
    int32_t transcoding = 0;
    bool stopping = false;
    // The picture's tone curve (ofg_tone_curve) and the eye's night adaptation (ofg_night_adaptation). The grading
    // on the post view (null is Filament's own default, ACES legacy) is built once per night step asked for.
    int32_t toneKind = 0;
    float toneGamma = 1.0f, toneMidPoint = 1.0f, nightAdaptation = 0.0f;
    struct CachedGrading { float Night; ColorGrading* Grading; };
    ColorGrading* grading = nullptr;
    std::vector<CachedGrading> gradings;
    // The picture is made in three views (see makeAdaptation): view draws the world's light into targetA with no
    // post-processing; fieldView reads it into targetL, the field the eye adapts to; post draws one triangle that lifts
    // or lowers each pixel by its field and then does everything a view's post-processing does (glare, tone curve,
    // anti-aliasing, scaling) into the window. Bloom, the tone curve and the render scale belong to post.
    View* post = nullptr;
    Scene* postScene = nullptr;
    Camera* postCamera = nullptr;
    Entity postCameraEntity;
    View* fieldView = nullptr;
    Scene* fieldScene = nullptr;
    Camera* fieldCamera = nullptr;
    Entity fieldCameraEntity;
    Material* fieldMaterial = nullptr;
    Material* adaptMaterial = nullptr;
    // The sun's aureole (aureole.mat): one triangle over the view, in the world scene while the sky has an aureole.
    Material* aureoleMaterial = nullptr;
    MaterialInstance* aureoleInstance = nullptr;
    VertexBuffer* aureoleVertices = nullptr;
    Entity aureoleTriangle;
    bool aureoleShown = false;
    MaterialInstance* fieldInstance = nullptr;
    MaterialInstance* adaptInstance = nullptr;
    VertexBuffer* triangleVertices = nullptr;
    IndexBuffer* triangleIndices = nullptr;
    Entity fieldTriangle, postTriangle;
    Texture* colourA = nullptr;
    Texture* depthA = nullptr;
    RenderTarget* targetA = nullptr;
    Texture* colourL = nullptr;
    RenderTarget* targetL = nullptr;
    uint32_t sizeA[2] = {0, 0}, sizeL[2] = {0, 0};
    float scale = 1.0f;
    float fov = 60.0f;
    bool adapting = true;
    uint8_t fieldLevels = 1;
    // Frames being read back as they are drawn (ofg_render_capture), by number: each filled by Filament when the GPU
    // has drawn it, frames later, and taken by ofg_capture_take.
    struct Capture {
        uint8_t* rgba = nullptr;
        size_t size = 0;
        uint32_t width = 0, height = 0;
        std::atomic<bool> ready{false};
    };
    std::unordered_map<int32_t, Capture*> captures;
    // The radiance of the town's hidden sky, cd/m2 for an albedo of 1, linear (sky.fs hiddenHere): zero until the client sets it (ofg_hidden_light).
    float3 hiddenLight = float3(0.0f);
};

void fail(const char* what) { g_error = what; }

// Copies held until Filament has uploaded them, then freed by its callback.
template <typename T>
T* copyOf(const T* src, size_t count) {
    T* p = new T[count];
    std::memcpy(p, src, count * sizeof(T));
    return p;
}

template <typename T>
void freeArray(void* buffer, size_t, void*) { delete[] static_cast<T*>(buffer); }

// The wet map's sampler: heights read by the cell, water and dirt blended between cells, nothing beyond the edge.
TextureSampler wetSampler() {
    return TextureSampler(TextureSampler::MinFilter::LINEAR, TextureSampler::MagFilter::LINEAR,
                          TextureSampler::WrapMode::CLAMP_TO_EDGE);
}

// Gives a rain instance the sky's irradiance SH (rainSkyIrr, ambIrr) or its fallback colour.
void bindRainSky(Graphics* g, MaterialInstance* instance, bool hasSky) {
    instance->setParameter("skyFallback", g->rainSkyColour);
    instance->setParameter("hasSky", hasSky ? 1.0f : 0.0f);
    instance->setParameter("skyIrr", g->rainSkyIrr, 9);
    instance->setParameter("ambIrr", g->rainAmbIrr, 9);
    instance->setParameter("lampPos", g->rainLampPos, Graphics::rainLampSlots);
    instance->setParameter("lampAxis", g->rainLampAxis, Graphics::rainLampSlots);
    instance->setParameter("lampCone", g->rainLampCone, Graphics::rainLampSlots);
    instance->setParameter("lampColor", g->rainLampColor, Graphics::rainLampSlots);
    instance->setParameter("lampCount", g->rainLampCount);
    instance->setParameter("toLight", g->rainToLight);
    instance->setParameter("lightColourLux", g->rainLightColourLux);
}

void bindRainSky(Graphics* g, bool hasSky) {
    auto it = g->meshes.find(g->rainMesh);
    if (it != g->meshes.end()) bindRainSky(g, it->second.instance, hasSky);
}

// Filament's radiance-to-irradiance factors (IndirectLightDetails, band 3): the drop shader evaluates the same sum.
constexpr double IrrA[9] = {
    0.282095, -0.325735, 0.325735, -0.325735, 0.273137, -0.273137, 0.078848, -0.273137, 0.136569
};

// Makes the rain's two irradiance SH sets: the upper hemisphere of the cube alone (y >= 0 in Filament's frame; the
// town's ground bounce is its lower hemisphere) and the whole cube's radiance harmonics as passed in.
void rainIrrFromCube(Graphics* g, const float* faces, uint32_t size, const float* sh) {
    double upper[27] = {};
    double texel = 4.0 / (double(size) * size);
    for (uint32_t face = 0; face < 6; face++) {
        for (uint32_t row = 0; row < size; row++) {
            double cy = 1.0 - 2.0 * (row + 0.5) / size;
            for (uint32_t col = 0; col < size; col++) {
                double cx = 2.0 * (col + 0.5) / size - 1.0;
                double x, y, z;
                switch (face) {
                    case 0: x = 1.0; y = cy; z = -cx; break;
                    case 1: x = -1.0; y = cy; z = cx; break;
                    case 2: x = cx; y = 1.0; z = -cy; break;
                    case 3: x = cx; y = -1.0; z = cy; break;
                    case 4: x = cx; y = cy; z = 1.0; break;
                    default: x = -cx; y = cy; z = -1.0; break;
                }
                double inv = 1.0 / std::sqrt(x * x + y * y + z * z);
                x *= inv; y *= inv; z *= inv;
                if (y < 0.0) continue;
                size_t at = ((size_t(face) * size + row) * size + col) * 4;
                double w = texel / std::pow(1.0 + cx * cx + cy * cy, 1.5);
                double b[9] = {
                    0.282095, -0.488603 * y, 0.488603 * z, -0.488603 * x,
                    1.092548 * x * y, -1.092548 * y * z, 0.315392 * (3.0 * z * z - 1.0),
                    -1.092548 * x * z, 0.546274 * (x * x - y * y)
                };
                for (int i = 0; i < 9; i++) {
                    double k = w * b[i];
                    upper[3 * i] += faces[at] * k;
                    upper[3 * i + 1] += faces[at + 1] * k;
                    upper[3 * i + 2] += faces[at + 2] * k;
                }
            }
        }
    }
    for (int i = 0; i < 9; i++) {
        double a = IrrA[i];
        g->rainSkyIrr[i] = float3(float(upper[3 * i] * a), float(upper[3 * i + 1] * a), float(upper[3 * i + 2] * a));
        g->rainAmbIrr[i] = float3(sh[3 * i] * float(a), sh[3 * i + 1] * float(a), sh[3 * i + 2] * float(a));
    }
}

// Whether a mesh's instance reads the wet map: a surface or a textured one, and a body of water for its rain rings.
bool readsWet(const Mesh& m) { return m.water || (!m.clear && !m.painted && !m.lamp); }

// Makes a wet map of size cells a side, four half floats a cell, and gives it to every instance that reads one.
void makeWetMap(Graphics* g, uint32_t size) {
    Texture* old = g->wetMap;
    g->wetMap = Texture::Builder()
        .width(size).height(size).levels(1)
        .sampler(Texture::Sampler::SAMPLER_2D)
        .format(Texture::InternalFormat::RGBA16F)
        .build(*g->engine);
    g->wetSize = size;
    for (auto& [id, m] : g->meshes)
        if (readsWet(m)) m.instance->setParameter("wetMap", g->wetMap, wetSampler());
    if (old) g->engine->destroy(old);
}

// How many undersides sky.fs reads (its OccluderMax), and the texels each takes.
constexpr uint32_t OccluderMax = 16;

// Gives an instance the sky map, each cell's colour of thrown light and where it lies.
void skyOf(Graphics* g, MaterialInstance* instance) {
    instance->setParameter("occluders", g->occluders, TextureSampler(TextureSampler::MinFilter::NEAREST, TextureSampler::MagFilter::NEAREST));
    instance->setParameter("skyMap", g->skyMap, wetSampler());
    instance->setParameter("skyColour", g->skyColour, wetSampler());
    instance->setParameter("skyFrame", g->skyFrame);
    instance->setParameter("hiddenLight", g->hiddenLight);
}

// Uploads a sky map: size * size cells, four half floats a cell (the sky seen on top, and under the cover, what the
// covered floor throws up, and what its cover throws back down), row by row northward, lying where frame says; and its
// cells' colours of thrown light, four half floats a cell (red, green, blue, 1), zeroed when cover is false; every
// instance that reads one is given it.
void uploadSkyMap(Graphics* g, const uint16_t* cells, const uint16_t* colours, uint32_t size, float4 frame, bool cover) {
    if (!g->skyMap || !g->skyColour || g->skySize != size) {
        Texture* old = g->skyMap;
        Texture* oldColour = g->skyColour;
        g->skyMap = Texture::Builder()
            .width(size).height(size).levels(1)
            .sampler(Texture::Sampler::SAMPLER_2D)
            .format(Texture::InternalFormat::RGBA16F)
            .build(*g->engine);
        g->skyColour = Texture::Builder()
            .width(size).height(size).levels(1)
            .sampler(Texture::Sampler::SAMPLER_2D)
            .format(Texture::InternalFormat::RGBA16F)
            .build(*g->engine);
        g->skySize = size;
        g->skyFrame = frame;
        for (auto& [id, m] : g->meshes)
            if (m.sky) skyOf(g, m.instance);
        // Only once no instance holds them: Filament rebinds an instance's textures whenever it changes, and one that
        // still named the freed map stopped the driver thread (12-09).
        if (old) g->engine->destroy(old);
        if (oldColour) g->engine->destroy(oldColour);
    }
    size_t texels = size_t(size) * size * 4;
    size_t bytes = texels * sizeof(uint16_t);
    g->skyMap->setImage(*g->engine, 0, Texture::PixelBufferDescriptor(
        copyOf(cells, texels), bytes, Texture::Format::RGBA, Texture::Type::HALF, freeArray<uint16_t>));
    const uint16_t* source = colours;
    uint16_t* zeros = nullptr;
    if (!cover || source == nullptr) {
        zeros = new uint16_t[texels]();
        source = zeros;
    }
    g->skyColour->setImage(*g->engine, 0, Texture::PixelBufferDescriptor(
        zeros ? zeros : copyOf(source, texels), bytes, Texture::Format::RGBA, Texture::Type::HALF, freeArray<uint16_t>));
    g->skyFrame = frame;
    for (auto& [id, m] : g->meshes)
        if (m.sky) skyOf(g, m.instance);
}

// Uploads a wet map: size * size cells, four half floats a cell (top, water, dirt under cover, dirt or wear on top),
// row by row northward.
void uploadWetMap(Graphics* g, const uint16_t* cells, uint32_t size) {
    if (!g->wetMap || g->wetSize != size) makeWetMap(g, size);
    size_t bytes = size_t(size) * size * 4 * sizeof(uint16_t);
    g->wetMap->setImage(*g->engine, 0, Texture::PixelBufferDescriptor(
        copyOf(cells, size_t(size) * size * 4), bytes, Texture::Format::RGBA, Texture::Type::HALF, freeArray<uint16_t>));
}

// A Filament panic thrown on the calling thread becomes a failed call: an exception unwinding into P/Invoke would
// take the whole game down. A panic on Filament's own driver thread cannot be caught here and still ends the
// process, so the managed side keeps out of the states that cause them (it never draws into a hidden window).
#define OFG_GUARD(failed, ...) \
    try { __VA_ARGS__ } \
    catch (const std::exception& e) { fail(e.what()); return failed; } \
    catch (...) { fail("the graphics engine failed"); return failed; }

void destroyMesh(Graphics* g, Mesh& m) {
    g->scene->remove(m.entity);
    g->engine->destroy(m.entity);
    g->engine->destroy(m.instance);
    g->engine->destroy(m.vertices);
    g->engine->destroy(m.indices);
    EntityManager::get().destroy(m.entity);
}

void destroyLight(Graphics* g, Entity e) {
    g->scene->remove(e);
    g->engine->destroy(e);
    EntityManager::get().destroy(e);
}

// Puts away whatever sky was set, so a new one can take its place.
void clearSky(Graphics* g) {
    if (g->skybox) { g->scene->setSkybox(nullptr); g->engine->destroy(g->skybox); g->skybox = nullptr; }
    if (g->ambient) { g->scene->setIndirectLight(nullptr); g->engine->destroy(g->ambient); g->ambient = nullptr; }
    if (g->reflections) { g->engine->destroy(g->reflections); g->reflections = nullptr; }
    if (g->skyTexture) { g->engine->destroy(g->skyTexture); g->skyTexture = nullptr; }
}

void transcodeLoop(Graphics* g) {
    std::unique_lock<std::mutex> hold(g->lock);
    while (true) {
        g->wake.wait(hold, [g] { return g->stopping || !g->toTranscode.empty(); });
        if (g->stopping) return;
        int32_t id = g->toTranscode.front();
        g->toTranscode.pop_front();
        g->transcoding = id;
        auto* async = g->textures[id].async;
        hold.unlock();
        bool ok = async->doTranscoding() == ktxreader::Ktx2Reader::Result::SUCCESS;
        hold.lock();
        g->textures[id].state = ok ? 1 : -1;
        g->transcoding = 0;
        g->done.notify_all();
    }
}

// The pattern's frame from the mesh's: the mesh's own coordinates, so a swinging door's grain swings with it.
void placePattern(Mesh& m) {
    mat3f r = m.transform.upperLeft();
    mat3f inverse = transpose(r);
    float3 t = m.transform[3].xyz;
    m.instance->setParameter("patternFromWorld", inverse);
    m.instance->setParameter("patternOffset", -(inverse * t));
}

// Draws a mesh with its pattern, in place of its flat colour.
void applyPattern(Graphics* g, Mesh& m) {
    const Pattern& p = m.pattern;
    TextureSampler sampler(TextureSampler::MinFilter::LINEAR_MIPMAP_LINEAR, TextureSampler::MagFilter::LINEAR,
                           TextureSampler::WrapMode::REPEAT);
    sampler.setAnisotropy(8.0f);
    MaterialInstance* instance = g->textured->createInstance();
    instance->setParameter("colorMap", g->textures[p.color].texture, sampler);
    instance->setParameter("normalMap", g->textures[p.normal].texture, sampler);
    instance->setParameter("baseColor", RgbType::LINEAR, p.baseColor);
    instance->setParameter("roughness", p.roughness);
    instance->setParameter("metallic", p.metallic);
    instance->setParameter("meanColor", p.meanColor);
    instance->setParameter("meanRoughness", p.meanRoughness);
    instance->setParameter("repeatMetres", p.repeat);
    instance->setParameter("wetMap", g->wetMap, wetSampler());
    skyOf(g, instance);
    auto& rm = g->engine->getRenderableManager();
    rm.setMaterialInstanceAt(rm.getInstance(m.entity), 0, instance);
    g->engine->destroy(m.instance);
    m.instance = instance;
    placePattern(m);
    m.patterned = true;
    m.patternWanted = false;
}

int textureState(Graphics* g, int32_t id) {
    auto it = g->textures.find(id);
    return it == g->textures.end() ? -1 : it->second.state;
}

// On the render thread: uploads what the worker has transcoded, then patterns the meshes whose textures are both in.
void pumpTextures(Graphics* g) {
    std::lock_guard<std::mutex> hold(g->lock);
    for (auto& [id, t] : g->textures) {
        if (t.state == 0 || !t.async) continue;
        if (t.state == 1) t.async->uploadImages();
        g->ktx->asyncDestroy(&t.async);
        if (t.state == 1) t.state = 2;
    }
    if (g->waitingMeshes.empty()) return;
    std::vector<int32_t> still;
    for (int32_t id : g->waitingMeshes) {
        auto it = g->meshes.find(id);
        if (it == g->meshes.end() || !it->second.patternWanted) continue;
        int c = textureState(g, it->second.pattern.color), n = textureState(g, it->second.pattern.normal);
        if (c == 2 && n == 2) applyPattern(g, it->second);
        else if (c >= 0 && n >= 0) still.push_back(id);
        else it->second.patternWanted = false;   // a texture failed: the flat colour stays
    }
    g->waitingMeshes.swap(still);
}

} // namespace

// The eye's local adaptation (docs/GRAPHICS.md, "Local adaptation"). The picture is drawn in three steps. The world
// is drawn into targetA, half floats, exposed but not yet toned. fieldView turns it into a quarter-size field of the
// mean logarithm of its luminance, and Filament builds that field's mips, each the log-mean over twice the angle.
// post draws one triangle that reads both: it raises a pixel where the field round it (about 2 to 10 degrees, where the
// eye's own adaptation reaches) is darker than the screen can show beside white, and lowers it where it is brighter,
// by a share of the distance outside the range, then Filament's post-processing glares, tones, anti-aliases and scales
// it as before.
//
// The range is seven stops below white. A screen shows about 1:100 between white and black in a lit room (the sRGB
// standard's 80 cd/m2 white over its 0.2 cd/m2 black is 1:400, 8.6 stops; a room's reflections take the dark end up
// to about 1:100), and the tone curve's toe lifts the lowest codes a little; seven stops, a choice between them. A
// field inside the range is not touched, so a day's shade and sun, which sit within it, leave the picture as it was; a
// street lamp's road beside a starry sky, ten stops apart, is.
// AdaptShare is the share of the excess taken. The threshold-versus-intensity curve of a dark-adapted eye rises with
// slope 0.5 (de Vries and Rose) before it reaches Weber's 1, and the cone's own response to its field is a power law
// of exponent 0.7 (Valeton and van Norren 1983); half the excess is the dim end's slope, which is where the field being
// lifted lies. Only the part of a pixel up to white moves (AdaptWhite), so a lamp keeps the energy its glare is made
// from. The mean is of the logarithm, as Reinhard and Devlin (2005) take the field, so a lamp does not swamp the sky
// beside it, and the field is read at three sizes, 2, 4.5 and 10 degrees, the range of the eye's local adaptation.
static constexpr float AdaptLowStops = -5.0f, AdaptHighStops = 0.0f, AdaptShare = 0.7f, AdaptWhite = 1.0f;
static constexpr float AdaptDegrees[3] = {2.0f, 5.0f, 10.0f};
// Durand and Dorsey (2002) filter the log-luminance with a range sigma of 0.4 in log10 (1.33 stops), so a sample
// counts for the pixel only if it lies within a stop or two of it; and weigh by distance with a Gaussian, here 5
// degrees, a quarter-way into the field's 2 to 10.
static constexpr float AdaptRangeStops = 0.4f * 3.3219281f, AdaptSpatialDegrees = 5.0f;
// The field's texel is this many pixels a side.
static constexpr uint32_t FieldPixels = 4;

// One triangle in clip space that covers the view, for a material of the device domain.
static void makeAdaptation(Graphics* g) {
    static const float corners[12] = {-1.0f, -1.0f, 0.5f, 1.0f, 3.0f, -1.0f, 0.5f, 1.0f, -1.0f, 3.0f, 0.5f, 1.0f};
    static const uint16_t order[3] = {0, 1, 2};
    g->triangleVertices = VertexBuffer::Builder()
        .vertexCount(3).bufferCount(1)
        .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT4)
        .build(*g->engine);
    g->triangleVertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        copyOf(corners, 12), sizeof(corners), freeArray<float>));
    g->triangleIndices = IndexBuffer::Builder().indexCount(3).bufferType(IndexBuffer::IndexType::USHORT).build(*g->engine);
    g->triangleIndices->setBuffer(*g->engine, IndexBuffer::BufferDescriptor(
        copyOf(order, 3), sizeof(order), freeArray<uint16_t>));
    g->fieldInstance = g->fieldMaterial->createInstance();
    g->adaptInstance = g->adaptMaterial->createInstance();
    g->adaptInstance->setParameter("whiteR", float4(1.0f, 0.0f, 0.0f, 0.0f));
    g->adaptInstance->setParameter("whiteG", float4(0.0f, 1.0f, 0.0f, 0.0f));
    g->adaptInstance->setParameter("whiteB", float4(0.0f, 0.0f, 1.0f, 0.0f));
    auto place = [&](Entity& e, Scene* scene, MaterialInstance* instance) {
        e = EntityManager::get().create();
        RenderableManager::Builder(1)
            .boundingBox({{0, 0, 0}, {1, 1, 1}})
            .material(0, instance)
            .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, g->triangleVertices, g->triangleIndices)
            .culling(false).castShadows(false).receiveShadows(false)
            .build(*g->engine, e);
        scene->addEntity(e);
    };
    place(g->fieldTriangle, g->fieldScene, g->fieldInstance);
    place(g->postTriangle, g->postScene, g->adaptInstance);

    // The aureole's triangle covers the view at the far plane, so the world's depth hides it. Not in the scene until a sky has one.
    static const float backCorners[12] = {-1.0f, -1.0f, 1.0f, 1.0f, 3.0f, -1.0f, 1.0f, 1.0f, -1.0f, 3.0f, 1.0f, 1.0f};
    g->aureoleVertices = VertexBuffer::Builder()
        .vertexCount(3).bufferCount(1)
        .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT4)
        .build(*g->engine);
    g->aureoleVertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        copyOf(backCorners, 12), sizeof(backCorners), freeArray<float>));
    g->aureoleInstance = g->aureoleMaterial->createInstance();
    g->aureoleTriangle = EntityManager::get().create();
    RenderableManager::Builder(1)
        .boundingBox({{0, 0, 0}, {1, 1, 1}})
        .material(0, g->aureoleInstance)
        .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, g->aureoleVertices, g->triangleIndices)
        .culling(false).castShadows(false).receiveShadows(false)
        .build(*g->engine, g->aureoleTriangle);
}

// Puts the sun's aureole in the world's scene (aureole: towards the sun in Filament's frame, the peak radiance, the half
// radius and the reach in radians, eight floats) or takes it out (null).
static void setAureole(Graphics* g, const float* aureole) {
    if (!aureole) {
        if (g->aureoleShown) { g->scene->remove(g->aureoleTriangle); g->aureoleShown = false; }
        return;
    }
    g->aureoleInstance->setParameter("sun", float3(aureole[0], aureole[1], aureole[2]));
    g->aureoleInstance->setParameter("peak", float3(aureole[3], aureole[4], aureole[5]));
    g->aureoleInstance->setParameter("law", float2(aureole[6], aureole[7]));
    if (!g->aureoleShown) { g->scene->addEntity(g->aureoleTriangle); g->aureoleShown = true; }
}

static void dropTargets(Graphics* g) {
    if (g->targetA) g->engine->destroy(g->targetA);
    if (g->targetL) g->engine->destroy(g->targetL);
    if (g->colourA) g->engine->destroy(g->colourA);
    if (g->depthA) g->engine->destroy(g->depthA);
    if (g->colourL) g->engine->destroy(g->colourL);
    g->targetA = g->targetL = nullptr;
    g->colourA = g->depthA = g->colourL = nullptr;
    g->sizeA[0] = g->sizeA[1] = g->sizeL[0] = g->sizeL[1] = 0;
}

// The law's numbers into the second pass; off, nothing lies outside the range.
static void setAdaptationLaw(Graphics* g) {
    float low = g->adapting ? AdaptLowStops : -1000.0f, high = g->adapting ? AdaptHighStops : 1000.0f;
    g->adaptInstance->setParameter("law", float4(low, high, AdaptShare, AdaptWhite));
}

// The targets at the size the world is drawn at: the window's, times the render scale.
static void ensureTargets(Graphics* g) {
    uint32_t w = std::max(1u, uint32_t(std::lround(g->width * g->scale)));
    uint32_t h = std::max(1u, uint32_t(std::lround(g->height * g->scale)));
    if (g->targetA && g->sizeA[0] == w && g->sizeA[1] == h) return;
    dropTargets(g);
    g->sizeA[0] = w; g->sizeA[1] = h;
    g->colourA = Texture::Builder().width(w).height(h).levels(1).sampler(Texture::Sampler::SAMPLER_2D)
        .format(Texture::InternalFormat::RGBA16F)
        .usage(Texture::Usage::COLOR_ATTACHMENT | Texture::Usage::SAMPLEABLE).build(*g->engine);
    g->depthA = Texture::Builder().width(w).height(h).levels(1).sampler(Texture::Sampler::SAMPLER_2D)
        .format(Texture::InternalFormat::DEPTH32F).usage(Texture::Usage::DEPTH_ATTACHMENT).build(*g->engine);
    g->targetA = RenderTarget::Builder()
        .texture(RenderTarget::AttachmentPoint::COLOR, g->colourA)
        .texture(RenderTarget::AttachmentPoint::DEPTH, g->depthA).build(*g->engine);
    uint32_t lw = (w + FieldPixels - 1) / FieldPixels, lh = (h + FieldPixels - 1) / FieldPixels;
    g->sizeL[0] = lw; g->sizeL[1] = lh;
    uint8_t levels = 1;
    for (uint32_t m = std::max(lw, lh); m > 1; m >>= 1) levels++;
    g->colourL = Texture::Builder().width(lw).height(lh).levels(levels).sampler(Texture::Sampler::SAMPLER_2D)
        .format(Texture::InternalFormat::RGBA16F)
        .usage(Texture::Usage::COLOR_ATTACHMENT | Texture::Usage::SAMPLEABLE | Texture::Usage::BLIT_SRC |
               Texture::Usage::BLIT_DST | Texture::Usage::GEN_MIPMAPPABLE).build(*g->engine);
    g->targetL = RenderTarget::Builder().texture(RenderTarget::AttachmentPoint::COLOR, g->colourL).build(*g->engine);
    g->view->setRenderTarget(g->targetA);
    g->view->setViewport({0, 0, w, h});
    g->fieldView->setRenderTarget(g->targetL);
    g->fieldView->setViewport({0, 0, lw, lh});
    TextureSampler smooth(TextureSampler::MinFilter::LINEAR, TextureSampler::MagFilter::LINEAR);
    TextureSampler chain(TextureSampler::MinFilter::LINEAR_MIPMAP_LINEAR, TextureSampler::MagFilter::LINEAR);
    smooth.setWrapModeS(TextureSampler::WrapMode::CLAMP_TO_EDGE);
    smooth.setWrapModeT(TextureSampler::WrapMode::CLAMP_TO_EDGE);
    chain.setWrapModeS(TextureSampler::WrapMode::CLAMP_TO_EDGE);
    chain.setWrapModeT(TextureSampler::WrapMode::CLAMP_TO_EDGE);
    g->fieldInstance->setParameter("scene", g->colourA, smooth);
    float flip = g->engine->getBackend() == Engine::Backend::VULKAN ? 1.0f : 0.0f;
    g->adaptInstance->setParameter("flip", flip);
    g->fieldInstance->setParameter("texel", float4(1.0f / float(w), 1.0f / float(h), 0.0f, 0.0f));
    g->adaptInstance->setParameter("scene", g->colourA, smooth);
    g->adaptInstance->setParameter("field", g->colourL, chain);
    g->fieldLevels = levels;
    setAdaptationLaw(g);
}

// Which mips of the field are about 2, 4.5 and 10 degrees across, at the field of view the camera has now.
static void setFieldLods(Graphics* g) {
    float pixelDegrees = g->fov / float(g->sizeA[1]);
    float top = float(g->fieldLevels - 1);
    float4 rings(0.0f), lods(0.0f), weights(0.0f);
    for (int i = 0; i < 3; i++) {
        rings[i] = AdaptDegrees[i] / pixelDegrees;
        // The mip whose texel is half the ring's radius, so the eight samples of a ring overlap.
        lods[i] = std::min(top, std::max(0.0f, std::log2(rings[i] / float(FieldPixels)) - 1.0f));
        float d = AdaptDegrees[i] / AdaptSpatialDegrees;
        weights[i] = std::exp(-0.5f * d * d);
    }
    weights[3] = AdaptRangeStops;
    g->adaptInstance->setParameter("rings", rings);
    g->adaptInstance->setParameter("lods", lods);
    g->adaptInstance->setParameter("weights", weights);
    g->adaptInstance->setParameter("texel", float4(1.0f / float(g->sizeA[0]), 1.0f / float(g->sizeA[1]), 0.0f, 0.0f));
}

// Everything the three views need set, which has to be done before Filament's frame begins: it commits a material
// instance's changes then, and a texture bound after is lost to the pass that first uses it.
static void prepareViews(Graphics* g) {
    ensureTargets(g);
    setFieldLods(g);
}

// Draws the three views: the world, its field, then the window's picture.
static void drawViews(Graphics* g) {
    g->renderer->render(g->view);
    g->renderer->render(g->fieldView);
    g->colourL->generateMipmaps(*g->engine);
    g->renderer->render(g->post);
}

extern "C" {
#ifndef OFG_API
#define OFG_API
#endif

// Why the last call failed, on this thread; empty if it did not.
OFG_API const char* ofg_error() { return g_error.c_str(); }

// backend: 0 Filament's choice, 1 OpenGL, 2 Vulkan. Null on failure, with ofg_error saying why.
// The eye's own scattered light: a lamp at night wears a halo and veils what is round it. Van den Berg's straylight
// for a young eye, s = 10 deg^2/sr (log s = 1.0; CIE 135/1999's glare equation is s / theta^2), scatters
// s 2 pi (pi/180)^2 ln 90 = 8.6% of the light beyond a degree. Filament's bloom sums six blur levels equally, an
// octave wider each, which is that law's equal light per octave of angle; at its 384 lines they run from a third of
// a degree to ten. The full 8.6% drew a thick fog round every lamp in the pictures, so the glare mixes in
// GlareShare, a third of it, a choice (2026-12-11): a lantern 17 m off on Main Street glows to about 7 degrees
// instead of 9. Mixed in, not added, so the light is moved and not made. No threshold: Filament's thresholded
// downsample drops a far lantern's lens, a pixel high, with the rest of its fireflies, and the street's far lamps
// went out. Spreading it to the law's full reach (the bloom a degree to a pixel) blocked the far lamps into squares
// and laid a brown veil over the whole sky.
static constexpr float GlareShare = 0.03f;
static void setGlare(Graphics* g) {
    BloomOptions bloom;
    bloom.enabled = g->glare;
    bloom.blendMode = BloomOptions::BlendMode::INTERPOLATE;
    bloom.strength = GlareShare;
    bloom.threshold = false;
    bloom.quality = QualityLevel::MEDIUM;
    g->post->setBloomOptions(bloom);
}

// The eye's chromatic adaptation (docs/GRAPHICS.md, "White balance"): nine floats, the rows of the 3x3 in linear sRGB that
// the post pass multiplies the exposed light by before anything else reads it. Identity leaves the picture as it was.
OFG_API void ofg_white_balance(Graphics* g, const float* rows) {
    if (!g->adaptInstance) return;
    g->adaptInstance->setParameter("whiteR", float4(rows[0], rows[1], rows[2], 0.0f));
    g->adaptInstance->setParameter("whiteG", float4(rows[3], rows[4], rows[5], 0.0f));
    g->adaptInstance->setParameter("whiteB", float4(rows[6], rows[7], rows[8], 0.0f));
}

// The eye's glare on or off (the player's /glare).
OFG_API void ofg_glare(Graphics* g, int on) {
    g->glare = on != 0;
    setGlare(g);
}

// The eye's local adaptation on or off (the picture is drawn through the same three views either way; off, the law
// takes nothing, so a picture can be compared with itself).
OFG_API void ofg_local_adaptation(Graphics* g, int on) {
    g->adapting = on != 0;
    if (g->adaptInstance) setAdaptationLaw(g);
}

// The grading table for the curve asked of toneCurve and one night-adaptation step: cached by step so returning from
// dark into light does not build the 64-node table again. Null is Filament's own default, ACES legacy, for the
// default curve with no toe and no rods, exactly the grading the scene had before night adaptation.
static ColorGrading* gradingFor(Graphics* g, float night) {
    if (g->toneKind == 0 && g->toneGamma == 1.0f && night <= 0.0f) return nullptr;
    for (auto const& e : g->gradings) if (e.Night == night) return e.Grading;
    ACESLegacyToneMapper aces;
    PBRNeutralToneMapper neutral;
    AgxToneMapper agx(AgxToneMapper::AgxLook::NONE);
    AgxToneMapper punchy(AgxToneMapper::AgxLook::PUNCHY);
    ToneMapper const* tones[] = { &aces, &neutral, &agx, &punchy };
    ColorGrading::Builder b;
    // The curve is a 3D table the picture is looked up in, 32 nodes to an axis by default, trilinear between them. The sun's
    // aureole falls through ten stops in a few degrees, and the table's straight pieces between nodes drew its tone as
    // rings a degree apart; the largest table Filament builds (64) halves them. It is made once, here, not per frame.
    b.dimensions(64);
    b.toneMapper(tones[g->toneKind]);
    bool toe = g->toneGamma != 1.0f;
    if (toe) b.curves(float3(g->toneGamma), float3(g->toneMidPoint), float3(1.0f));
    // Filament's night adaptation is baked into this table and looked up per pixel after exposure: a dark pixel gets
    // the blue shift and gain, a lamp-lit one keeps its colour (docs/GRAPHICS.md, "Night colour, as built (2026-12-15)").
    if (night > 0.0f) b.nightAdaptation(night);
    using Clock = std::chrono::steady_clock;
    auto t0 = Clock::now();
    ColorGrading* made = b.build(*g->engine);
    double ms = std::chrono::duration<double, std::milli>(Clock::now() - t0).count();
    std::fprintf(stderr, "openfps_filament: 64-node grading built in %.2f ms (night %.3f)\n", ms, night);
    if (made) g->gradings.push_back({night, made});
    return made;
}

static void setGrading(Graphics* g, ColorGrading* made) {
    if (made == g->grading) return;
    g->post->setColorGrading(made);
    g->grading = made;
}

// The curve that turns the exposed light into the screen's: 0 Filament's default (ACES legacy, which crushes the
// darks), 1 Khronos PBR Neutral, 2 AgX, 3 AgX with Filament's punchy look (more contrast and saturation). Below
// midPoint the exposed light is first raised to shadowGamma (Filament's curves, continuous at midPoint), which lifts
// the darks the eye still sees into; a gamma of 1 leaves the curve as it was. A new curve destroys the gradings cached
// for the old one; the view is moved off them first. Returns 1 if set.
static int32_t toneCurve(Graphics* g, int32_t kind, float shadowGamma, float midPoint) {
    if (kind < 0 || kind > 3) {
        g_error = "ofg_tone_mapper: unknown tone mapper";
        return 0;
    }
    if (kind != g->toneKind || shadowGamma != g->toneGamma || midPoint != g->toneMidPoint) {
        g->post->setColorGrading(nullptr);
        for (auto const& e : g->gradings) g->engine->destroy(e.Grading);
        g->gradings.clear();
        g->grading = nullptr;
        g->toneKind = kind; g->toneGamma = shadowGamma; g->toneMidPoint = midPoint;
    }
    setGrading(g, gradingFor(g, g->nightAdaptation));
    return 1;
}

OFG_API int32_t ofg_tone_mapper(Graphics* g, int32_t kind) {
    return toneCurve(g, kind, 1.0f, 1.0f);
}

// The tone curve kind with its darks lifted (toneCurve).
OFG_API int32_t ofg_tone_curve(Graphics* g, int32_t kind, float shadowGamma, float midPoint) {
    return toneCurve(g, kind, shadowGamma, midPoint);
}

// The eye's night adaptation, 0 to 1 (the quantised rod share, NightColour.Quantise): 0 is the grading exactly as
// built without it. A value already set, or already cached from an earlier visit, rebuilds nothing. The grading
// table is 64 nodes an axis; one build measured 7.0 to 9.2 ms pinned to 12 cores (median 7.5), under a 60 fps frame.
OFG_API void ofg_night_adaptation(Graphics* g, float adaptation) {
    if (!(adaptation > 0.0f)) adaptation = 0.0f;
    if (adaptation > 1.0f) adaptation = 1.0f;
    if (adaptation == g->nightAdaptation) return;
    g->nightAdaptation = adaptation;
    setGrading(g, gradingFor(g, adaptation));
}

// Asks the system's OpenGL to draw on the fast graphics card (NVIDIA's PRIME render offload) when there is one:
// on a laptop the default is the integrated chip, a quarter of the speed. Called before the engine starts, since the
// driver reads these when the first context is made. Returns 1 if the offload was asked for. Vulkan chooses its own
// device and is not touched. Off takes back only what on set, so a first context that fails on the fast card can be
// made again where the system puts it.
static bool g_offloadSet = false;
OFG_API int32_t ofg_prefer_fast_gpu(int32_t on) {
#ifdef _WIN32
    (void)on; return 0;
#else
    if (!on) {
        if (g_offloadSet) { unsetenv("__NV_PRIME_RENDER_OFFLOAD"); unsetenv("__GLX_VENDOR_LIBRARY_NAME"); g_offloadSet = false; }
        return 0;
    }
    if (access("/proc/driver/nvidia/version", R_OK) != 0) return 0;
    // A player's own choice in the environment stands.
    if (getenv("__NV_PRIME_RENDER_OFFLOAD") || getenv("__GLX_VENDOR_LIBRARY_NAME")) return 0;
    setenv("__NV_PRIME_RENDER_OFFLOAD", "1", 1);
    setenv("__GLX_VENDOR_LIBRARY_NAME", "nvidia", 1);
    g_offloadSet = true;
    return 1;
#endif
}

OFG_API Graphics* ofg_create(int32_t backend) {
    g_error.clear();
    OFG_GUARD(nullptr,
    Engine::Backend b = backend == 1 ? Engine::Backend::OPENGL
                      : backend == 2 ? Engine::Backend::VULKAN
                      : Engine::Backend::DEFAULT;
    // The city outgrows Filament's default arenas: on 12-09 the handle arena filled two minutes in (it then falls back
    // to the heap), and the per-frame arena, which holds the light grid and the frame's commands, is undefined behaviour
    // when it overflows in a release build. Each is several times its default; together about 100 MB.
    // The light grid and the frame's transforms are written into the command buffer itself (allocatePod) and uploaded
    // by a later command. A draw pass hands the buffer to the driver once it is half full, and since 1.81.1 (Filament
    // #10751) a released stretch is reused from its start, so a hand-over between the grid and its upload can let new
    // commands overwrite the grid before it is sent: tiles lit at random. A night frame of the city with parked cars
    // measured 1 to 2 MB, so the hand-over point sits at 8 MB, several frames' worth; untouched pages cost nothing.
    Engine::Config config;
    config.perRenderPassArenaSizeMB = 32;
    config.perFrameCommandsSizeMB = 16;
    config.driverHandleArenaSizeMB = 64;
    config.minCommandBufferSizeMB = 16;
    config.commandBufferSizeMB = 48;
    Engine* engine = Engine::Builder().backend(b).config(&config).build();
    if (!engine) { fail("the graphics engine could not start on this backend"); return nullptr; }

    auto* g = new Graphics();
    g->engine = engine;
    g->renderer = engine->createRenderer();
    g->scene = engine->createScene();
    g->view = engine->createView();
    g->cameraEntity = EntityManager::get().create();
    g->camera = engine->createCamera(g->cameraEntity);
    g->view->setScene(g->scene);
    g->view->setCamera(g->camera);
    g->view->setPostProcessingEnabled(false);
    g->postScene = engine->createScene();
    g->post = engine->createView();
    g->postCameraEntity = EntityManager::get().create();
    g->postCamera = engine->createCamera(g->postCameraEntity);
    g->post->setScene(g->postScene);
    g->post->setCamera(g->postCamera);
    g->fieldScene = engine->createScene();
    g->fieldView = engine->createView();
    g->fieldCameraEntity = EntityManager::get().create();
    g->fieldCamera = engine->createCamera(g->fieldCameraEntity);
    g->fieldView->setScene(g->fieldScene);
    g->fieldView->setCamera(g->fieldCamera);
    g->fieldView->setPostProcessingEnabled(false);
    setGlare(g);
    g->surface = Material::Builder().package(ofg_surface_material, ofg_surface_material_size).build(*engine);
    if (!g->surface) { fail("the surface material did not load"); }
    g->textured = Material::Builder().package(ofg_textured_material, ofg_textured_material_size).build(*engine);
    g->clear = Material::Builder().package(ofg_clear_material, ofg_clear_material_size).build(*engine);
    g->water = Material::Builder().package(ofg_water_material, ofg_water_material_size).build(*engine);
    g->paint = Material::Builder().package(ofg_paint_material, ofg_paint_material_size).build(*engine);
    g->skin = Material::Builder().package(ofg_skin_material, ofg_skin_material_size).build(*engine);
    g->cloth = Material::Builder().package(ofg_cloth_material, ofg_cloth_material_size).build(*engine);
    g->lamp = Material::Builder().package(ofg_lamp_material, ofg_lamp_material_size).build(*engine);
    g->fieldMaterial = Material::Builder().package(ofg_field_material, ofg_field_material_size).build(*engine);
    g->adaptMaterial = Material::Builder().package(ofg_adapt_material, ofg_adapt_material_size).build(*engine);
    g->aureoleMaterial = Material::Builder().package(ofg_aureole_material, ofg_aureole_material_size).build(*engine);
    makeAdaptation(g);
    g->rain = Material::Builder().package(ofg_rain_material, ofg_rain_material_size).build(*engine);
    g->marks = Material::Builder().package(ofg_marks_material, ofg_marks_material_size).build(*engine);
    g->flame = Material::Builder().package(ofg_flame_material, ofg_flame_material_size).build(*engine);
    g->smoke = Material::Builder().package(ofg_smoke_material, ofg_smoke_material_size).build(*engine);
    // One dry cell, which no shader reads until the globals give the map a cell size.
    const uint16_t dry[4] = {0, 0, 0, 0};
    uploadWetMap(g, dry, 1);
    g->occluders = Texture::Builder()
        .width(OccluderMax * 3).height(2).levels(1)
        .sampler(Texture::Sampler::SAMPLER_2D)
        .format(Texture::InternalFormat::RGBA32F)
        .build(*engine);
    {
        float none[OccluderMax * 3 * 2 * 4] = {};
        g->occluders->setImage(*engine, 0, Texture::PixelBufferDescriptor(
            copyOf(none, OccluderMax * 3 * 2 * 4), sizeof(none), Texture::Format::RGBA, Texture::Type::FLOAT, freeArray<float>));
    }
    // One cell open to the whole sky, which no shader reads until a frame gives the map a cell size.
    const uint16_t open[4] = {0x3C00, 0x3C00, 0, 0};
    const uint16_t white[4] = {0x3C00, 0x3C00, 0x3C00, 0x3C00};
    uploadSkyMap(g, open, white, 1, float4(0.0f), true);
    {
        g->weaveMap = Texture::Builder()
            .width(weave::Size).height(weave::Size).depth(weave::Layers).levels(weave::Levels)
            .sampler(Texture::Sampler::SAMPLER_2D_ARRAY)
            .format(Texture::InternalFormat::RGBA8)
            .build(*engine);
        auto levels = weave::make();
        for (int k = 0; k < weave::Levels; k++) {
            auto* bytes = new uint8_t[levels[k].size()];
            std::memcpy(bytes, levels[k].data(), levels[k].size());
            int s = weave::Size >> k;
            g->weaveMap->setImage(*engine, k, 0, 0, 0, s, s, weave::Layers, Texture::PixelBufferDescriptor(
                bytes, levels[k].size(), Texture::Format::RGBA, Texture::Type::UBYTE, freeArray<uint8_t>));
        }
    }
    g->ktx = new ktxreader::Ktx2Reader(*engine, true);
    // BC7 where the card has it (every desktop card since 2010), else uncompressed; each in sRGB for colour and
    // linear for normals, the reader choosing by the file's own transfer function.
    for (auto format : {Texture::InternalFormat::SRGB_ALPHA_BPTC_UNORM, Texture::InternalFormat::RGBA_BPTC_UNORM,
                        Texture::InternalFormat::SRGB8_A8, Texture::InternalFormat::RGBA8})
        g->ktx->requestFormat(format);
    g->worker = std::thread(transcodeLoop, g);
    Renderer::ClearOptions clear{};
    clear.clear = true;
    g->renderer->setClearOptions(clear);
    return g;
    )
}

OFG_API const char* ofg_backend_name(Graphics* g) {
    switch (g->engine->getBackend()) {
        case Engine::Backend::OPENGL: return "OpenGL";
        case Engine::Backend::VULKAN: return "Vulkan";
        case Engine::Backend::WEBGPU: return "WebGPU";
        default: return "other";
    }
}

// Draws into a native window: an X11 Window id on Linux, an HWND on Windows. readable lets ofg_read take a picture
// of it, at some cost on some drivers, so it is asked for only when a picture will be. 0 on failure.
OFG_API int32_t ofg_attach_window(Graphics* g, uint64_t window, uint32_t width, uint32_t height, int32_t readable) {
    g_error.clear();
    OFG_GUARD(0,
    if (g->swapChain) g->engine->destroy(g->swapChain);
    g->swapChain = g->engine->createSwapChain(reinterpret_cast<void*>(window),
                                              readable ? SwapChain::CONFIG_READABLE : 0);
    if (!g->swapChain) { fail("no swap chain for the window"); return 0; }
    g->width = width; g->height = height;
    g->post->setViewport({0, 0, width, height});
    return 1;
    )
}

// Draws off screen, to be read back (ofg_read). 0 on failure.
OFG_API int32_t ofg_attach_headless(Graphics* g, uint32_t width, uint32_t height) {
    g_error.clear();
    OFG_GUARD(0,
    if (g->swapChain) g->engine->destroy(g->swapChain);
    g->swapChain = g->engine->createSwapChain(width, height, SwapChain::CONFIG_READABLE);
    if (!g->swapChain) { fail("no headless swap chain"); return 0; }
    g->width = width; g->height = height;
    g->post->setViewport({0, 0, width, height});
    return 1;
    )
}

OFG_API void ofg_viewport(Graphics* g, uint32_t width, uint32_t height) {
    g->width = width ? width : 1; g->height = height ? height : 1;
    g->post->setViewport({0, 0, g->width, g->height});
}

// Draws the world at a share of the window's pixels in each direction and scales it up to the window: 1 draws every
// pixel. A fixed share, not Filament's own chasing of a frame time, so the picture never softens and sharpens as the
// load changes. Upscaled with Snapdragon Game Super Resolution, which keeps edges where a plain blit blurs them.
OFG_API void ofg_render_scale(Graphics* g, float scale) {
    g->scale = scale;
    DynamicResolutionOptions dr = g->post->getDynamicResolutionOptions();
    dr.enabled = scale < 0.999f;
    dr.minScale = dr.maxScale = {scale, scale};
    dr.quality = QualityLevel::MEDIUM;
    g->post->setDynamicResolutionOptions(dr);
}

// A perspective camera at eye looking at target; fov is vertical, in degrees; near and far in metres.
OFG_API void ofg_camera(Graphics* g, const float* eye, const float* target, const float* up,
                float fovDegrees, float nearMetres, float farMetres) {
    double aspect = double(g->width) / double(g->height);
    g->fov = fovDegrees;
    g->camera->setProjection(fovDegrees, aspect, nearMetres, farMetres, Camera::Fov::VERTICAL);
    g->camera->lookAt(double3(eye[0], eye[1], eye[2]), double3(target[0], target[1], target[2]),
                      double3(up[0], up[1], up[2]));
}

// The camera's exposure as a real camera's: f-stop, shutter in seconds, ISO.
OFG_API void ofg_exposure(Graphics* g, float aperture, float shutterSeconds, float iso) {
    g->camera->setExposure(aperture, shutterSeconds, iso);
}

// The camera's exposure from an exposure value at ISO 100, as the eye's meter gives it: f/1 at ISO 100 for
// 2^-EV100 seconds. Not Camera::setExposure(float): its argument is the inverse of the exposure it sets.
OFG_API void ofg_exposure_ev100(Graphics* g, float ev100) {
    g->camera->setExposure(1.0f, std::exp2(-ev100), 100.0f);
}

// The sun: the direction its light travels, its illuminance in lux, its colour (linear).
OFG_API void ofg_sun(Graphics* g, const float* direction, float lux, const float* color) {
    auto& lm = g->engine->getLightManager();
    if (!g->hasSun) {
        g->sun = EntityManager::get().create();
        LightManager::Builder(LightManager::Type::SUN)
            .direction({direction[0], direction[1], direction[2]})
            .intensity(lux)
            .color({color[0], color[1], color[2]})
            .castShadows(true)
            .build(*g->engine, g->sun);
        g->scene->addEntity(g->sun);
        g->hasSun = true;
        return;
    }
    auto li = lm.getInstance(g->sun);
    lm.setDirection(li, {direction[0], direction[1], direction[2]});
    lm.setIntensity(li, lux);
    lm.setColor(li, {color[0], color[1], color[2]});
}

// The sun's shadow map: its size, its cascades (1 to 4), how far shadows are drawn, and contact shadows.
OFG_API void ofg_sun_shadows(Graphics* g, uint32_t mapSize, uint32_t cascades, float farMetres, int32_t contactShadows) {
    if (!g->hasSun) return;
    auto& lm = g->engine->getLightManager();
    auto li = lm.getInstance(g->sun);
    LightManager::ShadowOptions options = lm.getShadowOptions(li);
    options.mapSize = mapSize;
    options.shadowCascades = uint8_t(cascades < 1 ? 1 : (cascades > 4 ? 4 : cascades));
    options.shadowFar = farMetres;
    options.screenSpaceContactShadows = contactShadows != 0;
    lm.setShadowOptions(li, options);
}

// The sun's shadow map as Filament's ShadowOptions take it, one value after another: constantBias (m), normalBias,
// polygonOffsetConstant, polygonOffsetSlope, shadowNearHint (m), shadowFarHint (m), the three cascade split
// positions, stable (0 or 1), lispsm (0 or 1). Added beside ofg_sun_shadows so an older library still loads.
OFG_API void ofg_sun_shadow_tuning(Graphics* g, const float* v) {
    if (!g->hasSun) return;
    auto& lm = g->engine->getLightManager();
    auto li = lm.getInstance(g->sun);
    LightManager::ShadowOptions options = lm.getShadowOptions(li);
    options.constantBias = v[0];
    options.normalBias = v[1];
    options.polygonOffsetConstant = v[2];
    options.polygonOffsetSlope = v[3];
    options.shadowNearHint = v[4];
    options.shadowFarHint = v[5];
    options.cascadeSplitPositions[0] = v[6];
    options.cascadeSplitPositions[1] = v[7];
    options.cascadeSplitPositions[2] = v[8];
    options.stable = v[9] != 0.0f;
    options.lispsm = v[10] != 0.0f;
    lm.setShadowOptions(li, options);
}

// A lamp as a spot light: where it is, the way its axis points, its intensity along the axis in candela, its cone
// (half-angles from the axis, radians), the distance its light is cut off at, its colour (linear), and whether it
// casts shadows. SPOT, not FOCUSED_SPOT, so the candela the caller worked out from the fitting's lumens is the
// intensity drawn whatever the cone. Id 0 makes a new one; the id is returned, 0 on failure.
OFG_API int32_t ofg_spot(Graphics* g, int32_t id, const float* position, const float* direction, float candela,
                         float inner, float outer, float falloff, const float* color, int32_t shadows) {
    g_error.clear();
    OFG_GUARD(0,
    auto& lm = g->engine->getLightManager();
    auto it = g->spots.find(id);
    if (it == g->spots.end()) {
        Entity e = EntityManager::get().create();
        LightManager::ShadowOptions options;
        options.mapSize = 512;
        LightManager::Builder(LightManager::Type::SPOT)
            .position({position[0], position[1], position[2]})
            .direction({direction[0], direction[1], direction[2]})
            .intensityCandela(candela)
            .spotLightCone(inner, outer)
            .falloff(falloff)
            .color({color[0], color[1], color[2]})
            .castShadows(shadows != 0)
            .shadowOptions(options)
            .build(*g->engine, e);
        g->scene->addEntity(e);
        int32_t made = g->nextSpot++;
        g->spots.emplace(made, e);
        return made;
    }
    auto li = lm.getInstance(it->second);
    lm.setPosition(li, {position[0], position[1], position[2]});
    lm.setDirection(li, {direction[0], direction[1], direction[2]});
    lm.setIntensityCandela(li, candela);
    lm.setSpotLightCone(li, inner, outer);
    lm.setFalloff(li, falloff);
    lm.setColor(li, {color[0], color[1], color[2]});
    lm.setShadowCaster(li, shadows != 0);
    return id;
    )
}

// A light that shines the same every way, as a fire: where it is, its intensity in candela, the distance its light is
// cut off at, and its colour (linear). Kept with the spots, so ofg_spot_remove takes it away. Id 0 makes a new one;
// the id is returned, 0 on failure.
OFG_API int32_t ofg_point(Graphics* g, int32_t id, const float* position, float candela, float falloff, const float* color) {
    g_error.clear();
    OFG_GUARD(0,
    auto& lm = g->engine->getLightManager();
    auto it = g->spots.find(id);
    if (it == g->spots.end()) {
        Entity e = EntityManager::get().create();
        LightManager::Builder(LightManager::Type::POINT)
            .position({position[0], position[1], position[2]})
            .intensityCandela(candela)
            .falloff(falloff)
            .color({color[0], color[1], color[2]})
            .castShadows(false)
            .build(*g->engine, e);
        g->scene->addEntity(e);
        int32_t made = g->nextSpot++;
        g->spots.emplace(made, e);
        return made;
    }
    auto li = lm.getInstance(it->second);
    lm.setPosition(li, {position[0], position[1], position[2]});
    lm.setIntensityCandela(li, candela);
    lm.setFalloff(li, falloff);
    lm.setColor(li, {color[0], color[1], color[2]});
    return id;
    )
}

OFG_API void ofg_spot_remove(Graphics* g, int32_t id) {
    auto it = g->spots.find(id);
    if (it == g->spots.end()) return;
    destroyLight(g, it->second);
    g->spots.erase(it);
}

// Screen-space ambient occlusion: on or off, its radius in metres, and its quality (0 low, 1 medium, 2 high).
OFG_API void ofg_ambient_occlusion(Graphics* g, int32_t enabled, float radiusMetres, uint32_t quality) {
    AmbientOcclusionOptions ao = g->view->getAmbientOcclusionOptions();
    ao.enabled = enabled != 0;
    ao.radius = radiusMetres;
    ao.quality = quality >= 2 ? QualityLevel::HIGH : (quality == 1 ? QualityLevel::MEDIUM : QualityLevel::LOW);
    ao.lowPassFilter = QualityLevel::MEDIUM;
    ao.upsampling = QualityLevel::MEDIUM;
    g->view->setAmbientOcclusionOptions(ao);
}

// The sky as one colour behind everything, and the light it sheds on what the sun does not reach, in lux.
OFG_API void ofg_sky(Graphics* g, const float* color, float ambientLux) {
    g_error.clear();
    clearSky(g);
    g->rainSkyColour = {color[0], color[1], color[2]};
    bindRainSky(g, false);
    setAureole(g, nullptr);
    g->skybox = Skybox::Builder().color({color[0], color[1], color[2], 1.0f}).build(*g->engine);
    g->scene->setSkybox(g->skybox);
    // One spherical-harmonics band: the same light from every direction, the sky's colour.
    float3 band0 = {color[0], color[1], color[2]};
    g->ambient = IndirectLight::Builder().irradiance(1, &band0).intensity(ambientLux).build(*g->engine);
    g->scene->setIndirectLight(g->ambient);
}

// The glossy reflections of a sky cube in absolute radiance: Filament's GGX filter over a mipmapped copy. Without
// them a metal has nothing to reflect but black, so a steel panel or a metallic paint drew nearly black wherever the
// sun did not reach. The filter works in half floats: the sky round the sun brighter than their largest value is
// clipped there (the sun's own disc is the SUN light's, not the cube's). The skybox takes the indirect light's
// intensity, so the radiance cannot be scaled down to fit instead.
constexpr float HalfMax = 65504.0f;

Texture* reflectionsOf(Graphics* g, const float* faces, uint32_t size) {
    if (!g->prefilter) {
        g->prefilter = new IBLPrefilterContext(*g->engine);
        g->specular = new IBLPrefilterContext::SpecularFilter(*g->prefilter);
    }
    uint8_t levels = 1;
    while ((size >> levels) > 0) levels++;
    Texture* mipped = Texture::Builder()
        .width(size).height(size).levels(levels)
        .sampler(Texture::Sampler::SAMPLER_CUBEMAP)
        .format(Texture::InternalFormat::RGBA16F)
        .build(*g->engine);
    // Each level is the one above averaged four texels to one, face by face.
    std::vector<float> above, level;
    for (uint32_t face = 0; face < 6; face++) {
        const float* src = faces + size_t(face) * size * size * 4;
        above.assign(src, src + size_t(size) * size * 4);
        for (float& v : above) v = std::min(v, HalfMax);
        uint32_t side = size;
        for (uint8_t l = 0; l < levels; l++) {
            if (l > 0) {
                uint32_t half = side / 2;
                level.assign(size_t(half) * half * 4, 0.0f);
                for (uint32_t y = 0; y < half; y++)
                    for (uint32_t x = 0; x < half; x++)
                        for (uint32_t c = 0; c < 4; c++)
                            level[(size_t(y) * half + x) * 4 + c] = 0.25f * (
                                above[(size_t(2 * y) * side + 2 * x) * 4 + c] + above[(size_t(2 * y) * side + 2 * x + 1) * 4 + c] +
                                above[(size_t(2 * y + 1) * side + 2 * x) * 4 + c] + above[(size_t(2 * y + 1) * side + 2 * x + 1) * 4 + c]);
                above.swap(level);
                side = half;
            }
            size_t count = size_t(side) * side * 4;
            mipped->setImage(*g->engine, l, 0, 0, face, side, side, 1,
                Texture::PixelBufferDescriptor(copyOf(above.data(), count), count * sizeof(float),
                    backend::PixelDataFormat::RGBA, backend::PixelDataType::FLOAT, freeArray<float>));
        }
    }
    IBLPrefilterContext::SpecularFilter::Options options;
    options.generateMipmap = false;
    // Absolute radiance is not compressed: the filter's own range is the half floats'.
    options.hdrLinear = HalfMax / 2;
    options.hdrMax = HalfMax;
    Texture* filtered = (*g->specular)(options, mipped);
    g->engine->destroy(mipped);
    return filtered;
}

// The sky as a cube map in absolute radiance (cd/m2), six faces in Filament's order (+x, -x, +y, -y, +z, -z),
// the first row of each the top; and the radiance spherical harmonics the indirect light takes, bands 1 or 3.
// showSun lets Filament draw the sun's disc from the SUN light. aureole, when not null, is the sun's aureole, drawn per
// pixel over the sky (aureole.mat): eight floats, towards the sun (Filament's frame), the radiance at its centre (linear
// cd/m2), its half radius and its reach in radians. It is in the picture only, not in the faces the reflections are
// filtered from: its light is the sun's own and would reach shade unshadowed through them. 0 on failure.
OFG_API int32_t ofg_sky_cube(Graphics* g, const float* faces, uint32_t size, const float* sh,
                             uint32_t bands, int32_t showSun, const float* aureole) {
    g_error.clear();
    if (!faces || !sh || size == 0) { fail("a sky cube with no faces"); return 0; }
    OFG_GUARD(0,
    clearSky(g);
    g->skyTexture = Texture::Builder()
        .width(size).height(size).levels(1)
        .sampler(Texture::Sampler::SAMPLER_CUBEMAP)
        .format(Texture::InternalFormat::RGBA32F)
        .build(*g->engine);
    if (!g->skyTexture) { fail("the sky cube texture did not load"); return 0; }
    for (uint32_t face = 0; face < 6; face++) {
        const float* src = faces + size_t(face) * size * size * 4;
        size_t count = size_t(size) * size * 4;
        g->skyTexture->setImage(*g->engine, 0, 0, 0, face, size, size, 1,
            Texture::PixelBufferDescriptor(copyOf(src, count), count * sizeof(float),
                backend::PixelDataFormat::RGBA, backend::PixelDataType::FLOAT, freeArray<float>));
    }
    g->skybox = Skybox::Builder().environment(g->skyTexture).showSun(showSun != 0).build(*g->engine);
    g->scene->setSkybox(g->skybox);
    uint8_t used = uint8_t(bands < 1 ? 1 : (bands > 3 ? 3 : bands));
    g->reflections = reflectionsOf(g, faces, size);
    setAureole(g, aureole);
    g->ambient = IndirectLight::Builder()
        .reflections(g->reflections)
        .radiance(used, reinterpret_cast<const float3*>(sh))
        .intensity(1.0f)
        .build(*g->engine);
    g->scene->setIndirectLight(g->ambient);
    rainIrrFromCube(g, faces, size, sh);
    bindRainSky(g, true);
    return 1;
    )
}

// Sets the rain the surfaces show (wet.fs): sixteen floats, the view's material globals 0 to 3 (Wetness.Globals).
OFG_API void ofg_wet(Graphics* g, const float* globals) {
    for (int i = 0; i < 4; i++)
        g->view->setMaterialGlobal(i, float4(globals[4 * i], globals[4 * i + 1], globals[4 * i + 2], globals[4 * i + 3]));
}

// Sets where the rain lands and the dirt lies (WetMap): size * size cells, four half floats a cell, the column's top,
// the water standing there, the dirt on covered ground and the dirt or wear on the top, row by row northward. 0 if it could not be made.
OFG_API int32_t ofg_wet_map(Graphics* g, const uint16_t* cells, uint32_t size) {
    g_error.clear();
    if (size == 0) { fail("an empty wet map"); return 0; }
    OFG_GUARD(0,
    uploadWetMap(g, cells, size);
    return 1;
    )
}

// The undersides of bodies standing clear of the ground, nearest first, as parallelograms in Filament's frame: nine
// floats each, the centre, the half-edge along one side and the half-edge along the other. Each darkens the sky's light
// on the surfaces beneath it by the share of the sky it hides (sky.fs). At most OccluderMax are kept; 0 clears them.
OFG_API void ofg_occluders(Graphics* g, const float* parallelograms, uint32_t count) {
    if (count > OccluderMax) count = OccluderMax;
    const uint32_t texels = OccluderMax * 3;
    float* data = new float[texels * 2 * 4]();
    for (uint32_t i = 0; i < count; i++)
        for (uint32_t k = 0; k < 9; k++)
            data[(i * 3 + k / 3) * 4 + k % 3] = parallelograms[i * 9 + k];
    data[texels * 4] = float(count);
    g->occluders->setImage(*g->engine, 0, Texture::PixelBufferDescriptor(
        data, size_t(texels) * 2 * 4 * sizeof(float), Texture::Format::RGBA, Texture::Type::FLOAT, freeArray<float>));
}

// Sets how much of the sky each place sees (SkyMap): size * size cells, four half floats a cell, the share seen on the
// column's top, the share seen under its cover, the lux its covered floor throws up and its cover back down; and each
// cell's colour of thrown light, four half floats a cell, red, green, blue with luminance 1 and alpha 1, both row by
// row northward from cell (0, 0), whose corner is east and north metres out, each cell cellMetres a side. cover false
// takes the thrown light out. 0 if it could not be made.
OFG_API int32_t ofg_sky_map(Graphics* g, const uint16_t* cells, const uint16_t* colours, uint32_t size, float east, float north,
                            float cellMetres, int32_t cover) {
    g_error.clear();
    if (size == 0 || cellMetres <= 0.0f) { fail("an empty sky map"); return 0; }
    OFG_GUARD(0,
    uploadSkyMap(g, cells, colours, size, float4(east, north, cellMetres, float(size)), cover != 0);
    return 1;
    )
}

// Sets the radiance of the sky the town hides, linear cd/m2 for an albedo of 1 (sky.fs hiddenHere): the lit facades and
// pavement an open face sees where buildings cover its sky. Every instance that reads the sky is given it.
OFG_API void ofg_hidden_light(Graphics* g, float red, float green, float blue) {
    g->hiddenLight = float3(red, green, blue);
    for (auto& [id, m] : g->meshes)
        if (m.sky) skyOf(g, m.instance);
}

// A triangle mesh with one surface: positions and normals (three floats a vertex), indices (three a triangle),
// a linear base colour, roughness and metalness. A light's own fitting (its diffuser, lens and frame) passes castShadows
// false: it is not drawn into the lamps' shadow passes, which would each draw it again. The mesh's handle, or 0 on failure.
OFG_API int32_t ofg_mesh_add(Graphics* g, const float* positions, const float* normals, uint32_t vertexCount,
                     const uint32_t* indices, uint32_t indexCount,
                     const float* baseColor, float roughness, float metallic, int32_t castShadows) {
    g_error.clear();
    if (!g->surface) { fail("no surface material"); return 0; }
    if (vertexCount == 0 || indexCount == 0 || indexCount % 3 != 0) { fail("an empty or broken mesh"); return 0; }

    OFG_GUARD(0,
    // Lit materials take each vertex's frame as a quaternion, worked out from its normal.
    auto* orientation = geometry::SurfaceOrientation::Builder()
        .vertexCount(vertexCount)
        .normals(reinterpret_cast<const float3*>(normals))
        .build();
    auto* quats = new short4[vertexCount];
    orientation->getQuats(quats, vertexCount);
    delete orientation;

    float3 lo(1e30f), hi(-1e30f);
    auto* pos = reinterpret_cast<const float3*>(positions);
    for (uint32_t i = 0; i < vertexCount; i++) { lo = min(lo, pos[i]); hi = max(hi, pos[i]); }

    Mesh m;
    m.vertices = VertexBuffer::Builder()
        .vertexCount(vertexCount)
        .bufferCount(2)
        .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT3)
        .attribute(VertexAttribute::TANGENTS, 1, VertexBuffer::AttributeType::SHORT4)
        .normalized(VertexAttribute::TANGENTS)
        .build(*g->engine);
    m.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        copyOf(positions, size_t(vertexCount) * 3), size_t(vertexCount) * 12, freeArray<float>));
    m.vertices->setBufferAt(*g->engine, 1, VertexBuffer::BufferDescriptor(
        quats, size_t(vertexCount) * sizeof(short4), freeArray<short4>));

    m.indices = IndexBuffer::Builder()
        .indexCount(indexCount)
        .bufferType(IndexBuffer::IndexType::UINT)
        .build(*g->engine);
    m.indices->setBuffer(*g->engine, IndexBuffer::BufferDescriptor(
        copyOf(indices, indexCount), size_t(indexCount) * 4, freeArray<uint32_t>));

    m.instance = g->surface->createInstance();
    m.instance->setParameter("baseColor", RgbType::LINEAR, float3(baseColor[0], baseColor[1], baseColor[2]));
    m.instance->setParameter("roughness", roughness);
    m.instance->setParameter("metallic", metallic);
    m.instance->setParameter("wetMap", g->wetMap, wetSampler());
    m.sky = true;
    skyOf(g, m.instance);

    m.entity = EntityManager::get().create();
    RenderableManager::Builder(1)
        .boundingBox({(lo + hi) * 0.5f, (hi - lo) * 0.5f})
        .material(0, m.instance)
        .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, m.vertices, m.indices)
        .castShadows(castShadows != 0)
        .receiveShadows(true)
        .build(*g->engine, m.entity);
    g->scene->addEntity(m.entity);

    int32_t id = g->nextMesh++;
    g->meshes.emplace(id, m);
    return id;
    )
}

// Places a mesh: a column-major 4x4 matrix, sixteen floats.
OFG_API void ofg_mesh_transform(Graphics* g, int32_t id, const float* matrix) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end()) return;
    auto& tm = g->engine->getTransformManager();
    mat4f m;
    std::memcpy(&m, matrix, sizeof(float) * 16);
    tm.setTransform(tm.getInstance(it->second.entity), m);
    it->second.transform = m;
    if (it->second.patterned) placePattern(it->second);
}

// A triangle mesh skinned on the GPU (docs/GRAPHICS.md, stage 7 step 2): positions, normals and indices as
// ofg_mesh_add, four bone indices (unsigned, the skeleton's order) and four weights at each vertex, and boneCount
// bones. The bounding box is the standing skin's widened by the step a walk swings a limb through: culling reads it
// before the bones move the skin. ofg_skinned_mesh_bones sets the bones each frame. The mesh's handle, or 0.
// ofg_skinned_mesh_add_uv additionally carries a UV0 attribute for fitted garments (step 3 step 6); the plain add
// feeds zero UVs so the same cloth material can require the attribute.
static int32_t skinnedMeshAdd(Graphics* g, const float* positions, const float* normals, const float* uvs,
        const uint16_t* boneIndices, const float* boneWeights, uint32_t vertexCount,
        const uint32_t* indices, uint32_t indexCount, uint32_t boneCount,
        const float* baseColor, float roughness, float metallic) {
    g_error.clear();
    if (!g->surface) { fail("no surface material"); return 0; }
    if (vertexCount == 0 || indexCount == 0 || indexCount % 3 != 0) { fail("an empty or broken mesh"); return 0; }
    if (boneCount == 0 || boneCount > 255) { fail("a skinned mesh takes 1 to 255 bones"); return 0; }

    OFG_GUARD(0,
    auto* orientation = geometry::SurfaceOrientation::Builder()
        .vertexCount(vertexCount)
        .normals(reinterpret_cast<const float3*>(normals))
        .build();
    auto* quats = new short4[vertexCount];
    orientation->getQuats(quats, vertexCount);
    delete orientation;

    float3 lo(1e30f), hi(-1e30f);
    auto* pos = reinterpret_cast<const float3*>(positions);
    for (uint32_t i = 0; i < vertexCount; i++) { lo = min(lo, pos[i]); hi = max(hi, pos[i]); }
    // Half a long step each way, and a little up and down: the feet and hands leave the standing skin.
    const float3 swing(0.75f, 0.2f, 0.75f);
    lo -= swing; hi += swing;

    Mesh m;
    m.vertices = VertexBuffer::Builder()
        .vertexCount(vertexCount)
        .bufferCount(5)
        .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT3)
        .attribute(VertexAttribute::TANGENTS, 1, VertexBuffer::AttributeType::SHORT4)
        .normalized(VertexAttribute::TANGENTS)
        .attribute(VertexAttribute::BONE_INDICES, 2, VertexBuffer::AttributeType::USHORT4)
        .attribute(VertexAttribute::BONE_WEIGHTS, 3, VertexBuffer::AttributeType::FLOAT4)
        .attribute(VertexAttribute::UV0, 4, VertexBuffer::AttributeType::FLOAT2)
        .build(*g->engine);
    m.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        copyOf(positions, size_t(vertexCount) * 3), size_t(vertexCount) * 12, freeArray<float>));
    m.vertices->setBufferAt(*g->engine, 1, VertexBuffer::BufferDescriptor(
        quats, size_t(vertexCount) * sizeof(short4), freeArray<short4>));
    m.vertices->setBufferAt(*g->engine, 2, VertexBuffer::BufferDescriptor(
        copyOf(boneIndices, size_t(vertexCount) * 4), size_t(vertexCount) * 8, freeArray<uint16_t>));
    m.vertices->setBufferAt(*g->engine, 3, VertexBuffer::BufferDescriptor(
        copyOf(boneWeights, size_t(vertexCount) * 4), size_t(vertexCount) * sizeof(float4), freeArray<float>));
    float* uvCopy = uvs ? copyOf(uvs, size_t(vertexCount) * 2) : new float[size_t(vertexCount) * 2]();
    m.vertices->setBufferAt(*g->engine, 4, VertexBuffer::BufferDescriptor(
        uvCopy, size_t(vertexCount) * 8, freeArray<float>));

    m.indices = IndexBuffer::Builder()
        .indexCount(indexCount)
        .bufferType(IndexBuffer::IndexType::UINT)
        .build(*g->engine);
    m.indices->setBuffer(*g->engine, IndexBuffer::BufferDescriptor(
        copyOf(indices, indexCount), size_t(indexCount) * 4, freeArray<uint32_t>));

    m.instance = g->surface->createInstance();
    m.instance->setParameter("baseColor", RgbType::LINEAR, float3(baseColor[0], baseColor[1], baseColor[2]));
    m.instance->setParameter("roughness", roughness);
    m.instance->setParameter("metallic", metallic);
    m.instance->setParameter("wetMap", g->wetMap, wetSampler());
    m.sky = true;
    skyOf(g, m.instance);

    // The bind pose until a frame sets one.
    std::vector<mat4f> bind(size_t(boneCount), mat4f(1.0f));
    m.entity = EntityManager::get().create();
    RenderableManager::Builder(1)
        .boundingBox({(lo + hi) * 0.5f, (hi - lo) * 0.5f})
        .material(0, m.instance)
        .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, m.vertices, m.indices)
        .skinning(boneCount, bind.data())
        .castShadows(true)
        .receiveShadows(true)
        .build(*g->engine, m.entity);
    g->scene->addEntity(m.entity);

    int32_t id = g->nextMesh++;
    g->meshes.emplace(id, m);
    return id;
    )
}

OFG_API int32_t ofg_skinned_mesh_add(Graphics* g, const float* positions, const float* normals,
        const uint16_t* boneIndices, const float* boneWeights, uint32_t vertexCount,
        const uint32_t* indices, uint32_t indexCount, uint32_t boneCount,
        const float* baseColor, float roughness, float metallic) {
    return skinnedMeshAdd(g, positions, normals, nullptr, boneIndices, boneWeights, vertexCount,
                          indices, indexCount, boneCount, baseColor, roughness, metallic);
}

OFG_API int32_t ofg_skinned_mesh_add_uv(Graphics* g, const float* positions, const float* normals, const float* uvs,
        const uint16_t* boneIndices, const float* boneWeights, uint32_t vertexCount,
        const uint32_t* indices, uint32_t indexCount, uint32_t boneCount,
        const float* baseColor, float roughness, float metallic) {
    return skinnedMeshAdd(g, positions, normals, uvs, boneIndices, boneWeights, vertexCount,
                          indices, indexCount, boneCount, baseColor, roughness, metallic);
}

// Moves a skinned mesh's bones: boneCount 4x4 matrices, each taking the bind skin to the pose in the body's own frame.
// The matrices are copied during the call, so the caller may reuse its array.
OFG_API void ofg_skinned_mesh_bones(Graphics* g, int32_t id, const float* matrices, uint32_t boneCount) {
    g_error.clear();
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || boneCount == 0) return;
    if (boneCount > 255) { fail("a skin takes no more than 255 bones"); return; }
    OFG_GUARD((void)0,
    mat4f bones[255];
    std::memcpy(bones, matrices, sizeof(float) * 16 * boneCount);
    auto& rm = g->engine->getRenderableManager();
    rm.setBones(rm.getInstance(it->second.entity), bones, boneCount, 0);
    )
}

// Starts loading a KTX2 texture (srgb for colour, else linear, as the file says): the bytes are copied, and the
// texture is transcoded off this thread and uploaded by a later frame. Its handle, or 0 if it cannot be read.
OFG_API int32_t ofg_texture_add(Graphics* g, const uint8_t* data, uint64_t size, int32_t srgb) {
    g_error.clear();
    if (!g->ktx || !g->textured) { fail("no textured material"); return 0; }
    OFG_GUARD(0,
    auto* async = g->ktx->asyncCreate(data, size_t(size), srgb ? ktxreader::Ktx2Reader::TransferFunction::sRGB
                                                               : ktxreader::Ktx2Reader::TransferFunction::LINEAR);
    if (!async) { fail("the texture is not a KTX2 file this card can draw"); return 0; }
    int32_t id = g->nextTexture++;
    {
        std::lock_guard<std::mutex> hold(g->lock);
        TextureLoad& t = g->textures[id];
        t.async = async;
        t.texture = async->getTexture();
        g->toTranscode.push_back(id);
    }
    g->wake.notify_one();
    return id;
    )
}

// 0 while a texture is on its way, 1 once it is drawn with, -1 if it failed or is unknown.
OFG_API int32_t ofg_texture_state(Graphics* g, int32_t id) {
    std::lock_guard<std::mutex> hold(g->lock);
    int s = textureState(g, id);
    return s == 2 ? 1 : (s < 0 ? -1 : 0);
}

// Waits until every texture asked for is transcoded, and uploads them: a picture taken at once has them all.
OFG_API void ofg_textures_wait(Graphics* g) {
    {
        std::unique_lock<std::mutex> hold(g->lock);
        g->done.wait(hold, [g] { return g->toTranscode.empty() && g->transcoding == 0; });
    }
    pumpTextures(g);
}

// Draws a mesh with a texture set in place of its flat colour, once both textures have arrived: colour (sRGB, with
// roughness in alpha) and normals, the set's linear mean colour and roughness, which the card's figures replace,
// and the size of one repeat in metres (width, height). The pattern is laid in the mesh's own frame.
OFG_API void ofg_mesh_pattern(Graphics* g, int32_t id, int32_t color, int32_t normal, const float* baseColor,
                              float roughness, float metallic, const float* meanColor, float meanRoughness,
                              float repeatWidth, float repeatHeight) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || it->second.patterned || it->second.clear || it->second.painted || it->second.lamp || it->second.person
        || !g->textured) return;
    Pattern& p = it->second.pattern;
    p.color = color; p.normal = normal;
    p.baseColor = {baseColor[0], baseColor[1], baseColor[2]};
    p.meanColor = {meanColor[0], meanColor[1], meanColor[2]};
    p.roughness = roughness; p.metallic = metallic; p.meanRoughness = meanRoughness;
    p.repeat = {repeatWidth, repeatHeight};
    if (!it->second.patternWanted) g->waitingMeshes.push_back(id);
    it->second.patternWanted = true;
    pumpTextures(g);
}

// Draws a mesh as paint in place of its flat colour: a base of baseColor (linear), roughness and metallic (a metallic or
// pearl paint's flakes) under a clear coat of clearCoatRoughness. It still casts its shadow.
OFG_API void ofg_mesh_paint(Graphics* g, int32_t id, const float* baseColor, float roughness, float metallic,
                            float clearCoatRoughness) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || it->second.clear || it->second.painted || it->second.lamp || it->second.person || !g->paint) return;
    Mesh& m = it->second;
    MaterialInstance* instance = g->paint->createInstance();
    instance->setParameter("baseColor", RgbType::LINEAR, float3(baseColor[0], baseColor[1], baseColor[2]));
    instance->setParameter("roughness", roughness);
    instance->setParameter("metallic", metallic);
    instance->setParameter("clearCoatRoughness", clearCoatRoughness);
    auto& rm = g->engine->getRenderableManager();
    rm.setMaterialInstanceAt(rm.getInstance(m.entity), 0, instance);
    g->engine->destroy(m.instance);
    m.instance = instance;
    m.painted = true;
    m.sky = false;
    m.patternWanted = false;
}

// Draws a mesh as a person's skin or clothes in place of its flat colour (docs/GRAPHICS.md, stage 7, step 3). kind 0 is
// skin (skin.mat, Filament's subsurface model): baseColor is its albedo, tint the colour of the light that has passed
// through it, amount its thickness (0 thin, 1 opaque), and roughness. kind 1 is cloth (cloth.mat): baseColor the
// garment's, tint its sheen's colour, amount the wrap of light round its terminator (0..1, a grey subsurface colour).
// It still casts its shadow, reads the wet and sky maps as a surface does, and is never patterned or painted. 1 when
// done, 0 for no such mesh, a mesh that is something else already, or a library without the material.
OFG_API int32_t ofg_mesh_person(Graphics* g, int32_t id, int32_t kind, const float* baseColor, float roughness,
                                const float* tint, float amount) {
    auto it = g->meshes.find(id);
    Material* material = kind == 0 ? g->skin : g->cloth;
    if (it == g->meshes.end() || it->second.clear || it->second.painted || it->second.lamp || it->second.person
        || it->second.patterned || !material) return 0;
    Mesh& m = it->second;
    MaterialInstance* instance = material->createInstance();
    instance->setParameter("baseColor", RgbType::LINEAR, float3(baseColor[0], baseColor[1], baseColor[2]));
    instance->setParameter("roughness", roughness);
    if (kind == 0) {
        instance->setParameter("thickness", amount);
        instance->setParameter("subsurfaceColor", RgbType::LINEAR, float3(tint[0], tint[1], tint[2]));
    } else {
        instance->setParameter("sheenColor", RgbType::LINEAR, float3(tint[0], tint[1], tint[2]));
        instance->setParameter("subsurfaceColor", RgbType::LINEAR, float3(amount));
        TextureSampler weaveSampler(TextureSampler::MinFilter::LINEAR_MIPMAP_LINEAR, TextureSampler::MagFilter::LINEAR,
                                    TextureSampler::WrapMode::REPEAT);
        weaveSampler.setAnisotropy(8.0f);
        instance->setParameter("weaveMap", g->weaveMap, weaveSampler);
        instance->setParameter("weave", float4(0.0f, 1.0f / weave::TileMetres[0], 0.0f, 0.0f));
        instance->setParameter("shell", 0.0f);
    }
    instance->setParameter("wetMap", g->wetMap, wetSampler());
    skyOf(g, instance);
    auto& rm = g->engine->getRenderableManager();
    rm.setMaterialInstanceAt(rm.getInstance(m.entity), 0, instance);
    g->engine->destroy(m.instance);
    m.instance = instance;
    m.person = true;
    m.sky = true;
    m.patternWanted = false;
    return 1;
}

// Lays a weave on a garment (a cloth mesh made by ofg_mesh_person): layer 0 cotton jersey, 1 denim twill, 2 plain weave,
// 3 wool knit (weave.h), its normal and shade at strength (0 none, 1 full), and the cloth's thickness in metres, by
// which the garment stands out from the skin. 1 when done, 0 for no such cloth mesh.
OFG_API int32_t ofg_mesh_weave(Graphics* g, int32_t id, int32_t layer, float strength, float thicknessMetres) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || !it->second.person || !g->weaveMap || layer < 0 || layer >= weave::Layers) return 0;
    MaterialInstance* instance = it->second.instance;
    if (instance->getMaterial() != g->cloth) return 0;
    instance->setParameter("weave", float4(float(layer), 1.0f / weave::TileMetres[layer], strength, 0.0f));
    instance->setParameter("shell", thicknessMetres);
    return 1;
}

// Lays a weave on a fitted garment from its own UVs (stage 7, step 3, step 6): as ofg_mesh_weave, with uvMetres the
// metres one UV unit spans in the item's .obj, so the atlas keeps its real pitch and the warp follows the seam.
OFG_API int32_t ofg_mesh_weave_uv(Graphics* g, int32_t id, int32_t layer, float strength, float thicknessMetres,
                                  float uvMetres) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || !it->second.person || !g->weaveMap || layer < 0 || layer >= weave::Layers) return 0;
    MaterialInstance* instance = it->second.instance;
    if (instance->getMaterial() != g->cloth) return 0;
    instance->setParameter("weave", float4(float(layer), 1.0f / weave::TileMetres[layer], strength, uvMetres));
    instance->setParameter("shell", thicknessMetres);
    return 1;
}

// Makes a mesh a body's shadow alone: culled on both faces in the view and drawn as before into the shadow passes, so
// a body of many surfaces, each made with castShadows false, casts in one draw a pass. 1 when done, 0 for no such mesh.
OFG_API int32_t ofg_mesh_shadow_only(Graphics* g, int32_t id) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end()) return 0;
    Mesh& m = it->second;
    m.instance->setCullingMode(MaterialInstance::CullingMode::FRONT_AND_BACK, MaterialInstance::CullingMode::BACK);
    auto& rm = g->engine->getRenderableManager();
    rm.setReceiveShadows(rm.getInstance(m.entity), false);
    return 1;
}

// Whether a mesh is drawn into the shadow passes: a skinned surface, made casting, stops when its body's joined shadow
// casts for it.
OFG_API void ofg_mesh_casts(Graphics* g, int32_t id, int32_t casts) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end()) return;
    auto& rm = g->engine->getRenderableManager();
    rm.setCastShadows(rm.getInstance(it->second.entity), casts != 0);
}

// Draws a mesh as a lamp's face (lamp.mat): a lens of lens (linear) and roughness, glowing in colour (linear) at
// luminance, cd/m². The first call gives the mesh its lamp; later calls change only its glow, as a lamp is switched.
OFG_API void ofg_mesh_lamp(Graphics* g, int32_t id, const float* lens, float roughness, const float* colour,
                           float luminance) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || it->second.clear || it->second.painted || it->second.person || !g->lamp) return;
    Mesh& m = it->second;
    if (!m.lamp) {
        MaterialInstance* instance = g->lamp->createInstance();
        auto& rm = g->engine->getRenderableManager();
        rm.setMaterialInstanceAt(rm.getInstance(m.entity), 0, instance);
        g->engine->destroy(m.instance);
        m.instance = instance;
        m.lamp = true;
        m.sky = false;
        m.patternWanted = false;
    }
    m.instance->setParameter("baseColor", RgbType::LINEAR, float3(lens[0], lens[1], lens[2]));
    m.instance->setParameter("roughness", roughness);
    m.instance->setParameter("colour", RgbType::LINEAR, float3(colour[0], colour[1], colour[2]));
    m.instance->setParameter("luminance", luminance);
}

// Draws a mesh as a clear sheet in place of its flat colour: what is behind it shows through, tinted by its colour, and
// its face reflects at its index. It casts no shadow: a pane passes nine tenths of the sun.
OFG_API void ofg_mesh_clear(Graphics* g, int32_t id, const float* baseColor, float roughness, float transmission,
                            float ior) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || it->second.clear || !g->clear) return;
    Mesh& m = it->second;
    MaterialInstance* instance = g->clear->createInstance();
    instance->setParameter("baseColor", RgbType::LINEAR, float3(baseColor[0], baseColor[1], baseColor[2]));
    instance->setParameter("roughness", roughness);
    instance->setParameter("transmission", transmission);
    instance->setParameter("ior", ior);
    auto& rm = g->engine->getRenderableManager();
    auto r = rm.getInstance(m.entity);
    rm.setMaterialInstanceAt(r, 0, instance);
    rm.setCastShadows(r, false);
    g->engine->destroy(m.instance);
    m.instance = instance;
    m.clear = true;
    m.sky = false;
    m.patternWanted = false;
}

// Draws a mesh as a body of water (or ice) in place of its flat colour: what is under and beyond it shows through, bent
// at its index and dimmed over thickness metres by absorption (per metre, linear red, green, blue). Its top is still
// until ofg_mesh_waves raises ripples. It casts no shadow: the sun lights a pool's floor.
OFG_API void ofg_mesh_water(Graphics* g, int32_t id, const float* absorption, float thickness, float roughness,
                            float transmission, float ior) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || it->second.clear || !g->water) return;
    Mesh& m = it->second;
    MaterialInstance* instance = g->water->createInstance();
    instance->setParameter("absorption", float3(absorption[0], absorption[1], absorption[2]));
    instance->setParameter("thickness", thickness);
    instance->setParameter("roughness", roughness);
    instance->setParameter("transmission", transmission);
    instance->setParameter("ior", ior);
    float4 still[32] = {};
    instance->setParameter("waves", still, 32);
    instance->setParameter("wetMap", g->wetMap, wetSampler());
    auto& rm = g->engine->getRenderableManager();
    auto r = rm.getInstance(m.entity);
    rm.setMaterialInstanceAt(r, 0, instance);
    rm.setCastShadows(r, false);
    g->engine->destroy(m.instance);
    m.instance = instance;
    m.clear = true;
    m.water = true;
    m.sky = false;
    m.patternWanted = false;
}

// Sets a water mesh's ripples: count trains (at most 32), each four floats, its wavevector east and north (rad/m), its
// amplitude (m) and its angular frequency (rad/s). The rest are still.
OFG_API void ofg_mesh_waves(Graphics* g, int32_t id, const float* waves, int32_t count) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end() || !it->second.water) return;
    float4 trains[32] = {};
    for (int32_t i = 0; i < count && i < 32; i++)
        trains[i] = float4(waves[4 * i], waves[4 * i + 1], waves[4 * i + 2], waves[4 * i + 3]);
    it->second.instance->setParameter("waves", trains, 32);
}

// Takes away what is falling, if anything is.
OFG_API void ofg_rain_clear(Graphics* g) {
    auto it = g->meshes.find(g->rainMesh);
    if (it != g->meshes.end()) { destroyMesh(g, it->second); g->meshes.erase(it); }
    g->rainMesh = 0;
}

// Sets what is falling in place of whatever was: count particles, each three floats of where it starts in its box (0..1
// east, up and south) and three of its size (m), fall speed (m/s) and its box's side (m) (RainFall). brightness is the
// share of the light it passes on; facing 1 lights it from behind (a drop, which refracts), -1 from the eye's side (a
// flake, which scatters). 1 if it was made, 0 on failure. rain.mat moves it; ofg_rain_motion says how far.
OFG_API int32_t ofg_rain(Graphics* g, const float* starts, const float* drops, uint32_t count, float brightness,
                         float facing) {
    g_error.clear();
    if (!g->rain) { fail("no rain material"); return 0; }
    if (count == 0) { fail("no particles"); return 0; }
    OFG_GUARD(0,
    ofg_rain_clear(g);
    uint32_t vertexCount = count * 4;
    auto* positions = new float[size_t(vertexCount) * 3];
    auto* custom = new float[size_t(vertexCount) * 4];
    // Every corner the same frame; the shader sets the normal it needs.
    auto* quats = new short4[vertexCount];
    auto* indices = new uint32_t[size_t(count) * 6];
    for (uint32_t i = 0; i < count; i++) {
        for (uint32_t c = 0; c < 4; c++) {
            uint32_t v = i * 4 + c;
            std::memcpy(positions + size_t(v) * 3, starts + size_t(i) * 3, 12);
            std::memcpy(custom + size_t(v) * 4, drops + size_t(i) * 3, 12);
            custom[size_t(v) * 4 + 3] = float(c);
            quats[v] = short4(0, 0, 0, 32767);
        }
        uint32_t* q = indices + size_t(i) * 6;
        q[0] = i * 4; q[1] = i * 4 + 1; q[2] = i * 4 + 2;
        q[3] = i * 4 + 2; q[4] = i * 4 + 1; q[5] = i * 4 + 3;
    }

    Mesh m;
    m.vertices = VertexBuffer::Builder()
        .vertexCount(vertexCount)
        .bufferCount(3)
        .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT3)
        .attribute(VertexAttribute::TANGENTS, 1, VertexBuffer::AttributeType::SHORT4)
        .normalized(VertexAttribute::TANGENTS)
        .attribute(VertexAttribute::CUSTOM0, 2, VertexBuffer::AttributeType::FLOAT4)
        .build(*g->engine);
    m.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        positions, size_t(vertexCount) * 12, freeArray<float>));
    m.vertices->setBufferAt(*g->engine, 1, VertexBuffer::BufferDescriptor(
        quats, size_t(vertexCount) * sizeof(short4), freeArray<short4>));
    m.vertices->setBufferAt(*g->engine, 2, VertexBuffer::BufferDescriptor(
        custom, size_t(vertexCount) * 16, freeArray<float>));
    m.indices = IndexBuffer::Builder()
        .indexCount(count * 6)
        .bufferType(IndexBuffer::IndexType::UINT)
        .build(*g->engine);
    m.indices->setBuffer(*g->engine, IndexBuffer::BufferDescriptor(
        indices, size_t(count) * 24, freeArray<uint32_t>));

    m.instance = g->rain->createInstance();
    m.instance->setParameter("brightness", brightness);
    m.instance->setParameter("facing", facing);
    m.instance->setParameter("motion", float4(0.0f, 0.025f, 0.0f, 0.0f));
    m.instance->setParameter("drift", float3(0.0f));
    m.instance->setParameter("wetMap", g->wetMap, wetSampler());
    bindRainSky(g, m.instance, g->skyTexture != nullptr);

    // The shader puts it round the eye wherever the eye is, so it is never culled by where it was built.
    m.entity = EntityManager::get().create();
    RenderableManager::Builder(1)
        .boundingBox({float3(0.0f), float3(1.0f)})
        .culling(false)
        .material(0, m.instance)
        .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, m.vertices, m.indices)
        .castShadows(false)
        .receiveShadows(true)
        .build(*g->engine, m.entity);
    g->scene->addEntity(m.entity);

    int32_t id = g->nextMesh++;
    g->meshes.emplace(id, m);
    g->rainMesh = id;
    return 1;
    )
}

// Moves what is falling: the seconds it has fallen, the eye's integration time (s), how far the wind has carried it (m,
// three floats in Filament's axes), the wind now (m/s east and north), which slants each streak, and the eye's pupil
// (m), the width a near drop is blurred across.
OFG_API void ofg_rain_motion(Graphics* g, float seconds, float integration, const float* drift, float windEast,
                             float windNorth, float pupil) {
    auto it = g->meshes.find(g->rainMesh);
    if (it == g->meshes.end()) return;
    it->second.instance->setParameter("motion", float4(seconds, integration, windEast, windNorth));
    it->second.instance->setParameter("drift", float3(drift[0], drift[1], drift[2]));
    it->second.instance->setParameter("pupil", pupil);
}

// Sets the lights rain.mat uses for drops (ofg_rain*): up to eight nearest lamps packed sixteen floats each,
// (position, candela), (axis, reach), (inner cosine, outer cosine, 0, 0), (linear colour, 0), the direction towards
// the lighting body, and its colour times lux. Drops take only those inside their 165-degree view, at illuminance
// over the view's solid angle, outside Filament's lit pass.
OFG_API void ofg_rain_lights(Graphics* g, const float* lamps, uint32_t count, const float* toLight,
                             const float* lightColourLux) {
    count = count < Graphics::rainLampSlots ? count : Graphics::rainLampSlots;
    for (uint32_t i = 0; i < Graphics::rainLampSlots; i++) {
        if (i < count) {
            const float* p = lamps + size_t(i) * 16;
            g->rainLampPos[i] = float4(p[0], p[1], p[2], p[3]);
            g->rainLampAxis[i] = float4(p[4], p[5], p[6], p[7]);
            g->rainLampCone[i] = float4(p[8], p[9], 0.0f, 0.0f);
            g->rainLampColor[i] = float4(p[12], p[13], p[14], 0.0f);
        } else {
            g->rainLampPos[i] = float4(0.0f);
            g->rainLampAxis[i] = float4(0.0f);
            g->rainLampCone[i] = float4(0.0f);
            g->rainLampColor[i] = float4(0.0f);
        }
    }
    g->rainLampCount = float(count);
    g->rainToLight = float3(toLight[0], toLight[1], toLight[2]);
    g->rainLightColourLux = float3(lightColourLux[0], lightColourLux[1], lightColourLux[2]);
    auto it = g->meshes.find(g->rainMesh);
    if (it != g->meshes.end()) bindRainSky(g, it->second.instance, g->skyTexture != nullptr);
}

// Takes away the tyre marks, if any are drawn.
OFG_API void ofg_marks_clear(Graphics* g) {
    if (!g->marksCapacity) return;
    destroyMesh(g, g->marksMesh);
    g->marksMesh = Mesh();
    g->marksCapacity = 0;
}

// Makes room for capacity tyre-mark quads in place of any drawn, all empty, in rubber of the colour (linear, three
// floats) and roughness given. 1 if it was made, 0 on failure. ofg_marks_put lays quads in it.
OFG_API int32_t ofg_marks(Graphics* g, uint32_t capacity, const float* rubber, float roughness) {
    g_error.clear();
    if (!g->marks) { fail("no marks material"); return 0; }
    if (capacity == 0) { fail("no room"); return 0; }
    OFG_GUARD(0,
    ofg_marks_clear(g);
    uint32_t vertexCount = capacity * 4;
    // Empty quads have every corner at the origin, so they cover nothing.
    auto* positions = new float[size_t(vertexCount) * 3]();
    auto* custom = new float[size_t(vertexCount) * 2]();
    // Every corner faces up: the tangent frame turned a quarter about x, so its normal is Filament's +y.
    auto* quats = new short4[vertexCount];
    auto* indices = new uint32_t[size_t(capacity) * 6];
    for (uint32_t v = 0; v < vertexCount; v++) quats[v] = short4(-23170, 0, 0, 23170);
    for (uint32_t i = 0; i < capacity; i++) {
        uint32_t* q = indices + size_t(i) * 6;
        q[0] = i * 4; q[1] = i * 4 + 1; q[2] = i * 4 + 2;
        q[3] = i * 4 + 2; q[4] = i * 4 + 1; q[5] = i * 4 + 3;
    }
    Mesh m;
    m.vertices = VertexBuffer::Builder()
        .vertexCount(vertexCount)
        .bufferCount(3)
        .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT3)
        .attribute(VertexAttribute::TANGENTS, 1, VertexBuffer::AttributeType::SHORT4)
        .normalized(VertexAttribute::TANGENTS)
        .attribute(VertexAttribute::CUSTOM0, 2, VertexBuffer::AttributeType::FLOAT2)
        .build(*g->engine);
    m.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        positions, size_t(vertexCount) * 12, freeArray<float>));
    m.vertices->setBufferAt(*g->engine, 1, VertexBuffer::BufferDescriptor(
        quats, size_t(vertexCount) * sizeof(short4), freeArray<short4>));
    m.vertices->setBufferAt(*g->engine, 2, VertexBuffer::BufferDescriptor(
        custom, size_t(vertexCount) * 8, freeArray<float>));
    m.indices = IndexBuffer::Builder()
        .indexCount(capacity * 6)
        .bufferType(IndexBuffer::IndexType::UINT)
        .build(*g->engine);
    m.indices->setBuffer(*g->engine, IndexBuffer::BufferDescriptor(
        indices, size_t(capacity) * 24, freeArray<uint32_t>));
    m.instance = g->marks->createInstance();
    m.instance->setParameter("rubber", float3(rubber[0], rubber[1], rubber[2]));
    m.instance->setParameter("roughness", roughness);
    m.instance->setParameter("wear", float2(0.0f, 1.0f));
    // Marks lie wherever wheels have slid, so the ring is never culled by where it was made.
    m.entity = EntityManager::get().create();
    RenderableManager::Builder(1)
        .boundingBox({float3(0.0f), float3(1.0f)})
        .culling(false)
        .material(0, m.instance)
        .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, m.vertices, m.indices)
        .castShadows(false)
        .receiveShadows(true)
        .build(*g->engine, m.entity);
    g->scene->addEntity(m.entity);
    g->marksMesh = m;
    g->marksCapacity = capacity;
    return 1;
    )
}

// Lays count quads from quad first on: four corners each, three floats of where (Filament's axes) and two of the cover
// its rubber gives and the wear clock it was laid at. Quads past the room are refused. 1 if laid, 0 on failure.
OFG_API int32_t ofg_marks_put(Graphics* g, const float* positions, const float* custom, uint32_t first, uint32_t count) {
    g_error.clear();
    if (!g->marksCapacity) { fail("no room made for marks"); return 0; }
    if (count == 0) return 1;
    if (first >= g->marksCapacity || count > g->marksCapacity - first) { fail("past the marks' room"); return 0; }
    OFG_GUARD(0,
    size_t corners = size_t(count) * 4;
    g->marksMesh.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        copyOf(positions, corners * 3), corners * 12, freeArray<float>), uint32_t(size_t(first) * 4 * 12));
    g->marksMesh.vertices->setBufferAt(*g->engine, 2, VertexBuffer::BufferDescriptor(
        copyOf(custom, corners * 2), corners * 8, freeArray<float>), uint32_t(size_t(first) * 4 * 8));
    return 1;
    )
}

// Sets the wear clock now and its half-life, both in worn days (TyreMarks).
OFG_API void ofg_marks_wear(Graphics* g, float now, float halfLife) {
    if (!g->marksCapacity) return;
    g->marksMesh.instance->setParameter("wear", float2(now, halfLife));
}

// Takes away the fires' flames and smoke, if any are drawn.
OFG_API void ofg_fire_clear(Graphics* g) {
    for (int k = 0; k < 2; k++) {
        if (!g->fireCapacity[k]) continue;
        destroyMesh(g, g->fireMesh[k]);
        g->fireMesh[k] = Mesh();
        g->fireCapacity[k] = 0;
    }
}

// Makes room for flames quads of flame and smoke quads of smoke in place of any drawn, all empty. 1 if made, 0 on
// failure. ofg_fire_put fills them.
OFG_API int32_t ofg_fire(Graphics* g, uint32_t flames, uint32_t smoke) {
    g_error.clear();
    if (!g->flame || !g->smoke) { fail("no fire materials"); return 0; }
    if (flames == 0 || smoke == 0) { fail("no room"); return 0; }
    OFG_GUARD(0,
    ofg_fire_clear(g);
    for (int k = 0; k < 2; k++) {
        uint32_t capacity = k == 0 ? flames : smoke;
        uint32_t vertexCount = capacity * 4;
        // Empty quads have every corner at the origin and no width, so they cover nothing.
        auto* positions = new float[size_t(vertexCount) * 3]();
        auto* quats = new short4[vertexCount];
        for (uint32_t v = 0; v < vertexCount; v++) quats[v] = short4(0, 0, 0, 32767);
        auto* indices = new uint32_t[size_t(capacity) * 6];
        for (uint32_t i = 0; i < capacity; i++) {
            uint32_t* q = indices + size_t(i) * 6;
            q[0] = i * 4; q[1] = i * 4 + 1; q[2] = i * 4 + 2;
            q[3] = i * 4 + 2; q[4] = i * 4 + 1; q[5] = i * 4 + 3;
        }
        Mesh m;
        m.vertices = VertexBuffer::Builder()
            .vertexCount(vertexCount)
            .bufferCount(5)
            .attribute(VertexAttribute::POSITION, 0, VertexBuffer::AttributeType::FLOAT3)
            .attribute(VertexAttribute::TANGENTS, 1, VertexBuffer::AttributeType::SHORT4)
            .normalized(VertexAttribute::TANGENTS)
            .attribute(VertexAttribute::CUSTOM0, 2, VertexBuffer::AttributeType::FLOAT4)
            .attribute(VertexAttribute::CUSTOM1, 3, VertexBuffer::AttributeType::FLOAT4)
            .attribute(VertexAttribute::CUSTOM2, 4, VertexBuffer::AttributeType::FLOAT4)
            .build(*g->engine);
        m.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
            positions, size_t(vertexCount) * 12, freeArray<float>));
        m.vertices->setBufferAt(*g->engine, 1, VertexBuffer::BufferDescriptor(
            quats, size_t(vertexCount) * sizeof(short4), freeArray<short4>));
        for (uint8_t b = 2; b < 5; b++)
            m.vertices->setBufferAt(*g->engine, b, VertexBuffer::BufferDescriptor(
                new float[size_t(vertexCount) * 4](), size_t(vertexCount) * 16, freeArray<float>));
        m.indices = IndexBuffer::Builder()
            .indexCount(capacity * 6)
            .bufferType(IndexBuffer::IndexType::UINT)
            .build(*g->engine);
        m.indices->setBuffer(*g->engine, IndexBuffer::BufferDescriptor(
            indices, size_t(capacity) * 24, freeArray<uint32_t>));
        m.instance = (k == 0 ? g->flame : g->smoke)->createInstance();
        m.instance->setParameter("clock", 0.0f);
        if (k == 0) m.instance->setParameter("colour", float3(1.0f));
        // Fires burn wherever the map has them, so neither ring is culled by where it was made.
        m.entity = EntityManager::get().create();
        RenderableManager::Builder(1)
            .boundingBox({float3(0.0f), float3(1.0f)})
            .culling(false)
            .material(0, m.instance)
            .geometry(0, RenderableManager::PrimitiveType::TRIANGLES, m.vertices, m.indices)
            .castShadows(false)
            .receiveShadows(k == 1)
            .build(*g->engine, m.entity);
        g->scene->addEntity(m.entity);
        g->fireMesh[k] = m;
        g->fireCapacity[k] = capacity;
    }
    return 1;
    )
}

// Fills count quads of the flames (which 0) or the smoke (1) from quad first on: four corners each, the two at the
// quad's foot then the two at its head, each three floats of where on its axis it is (Filament's axes) and twelve of
// custom0, custom1 and custom2 in turn (fire.fs). Quads past the room are refused. 1 if filled, 0 on failure.
OFG_API int32_t ofg_fire_put(Graphics* g, int32_t which, const float* positions, const float* custom, uint32_t first,
                             uint32_t count) {
    g_error.clear();
    if (which != 0 && which != 1) { fail("no such part of a fire"); return 0; }
    uint32_t capacity = g->fireCapacity[which];
    if (!capacity) { fail("no room made for fires"); return 0; }
    if (count == 0) return 1;
    if (first >= capacity || count > capacity - first) { fail("past the fires' room"); return 0; }
    OFG_GUARD(0,
    size_t corners = size_t(count) * 4;
    Mesh& m = g->fireMesh[which];
    m.vertices->setBufferAt(*g->engine, 0, VertexBuffer::BufferDescriptor(
        copyOf(positions, corners * 3), corners * 12, freeArray<float>), uint32_t(size_t(first) * 4 * 12));
    for (uint8_t b = 0; b < 3; b++) {
        auto* part = new float[corners * 4];
        for (size_t c = 0; c < corners; c++)
            for (int j = 0; j < 4; j++) part[c * 4 + j] = custom[c * 12 + b * 4 + j];
        m.vertices->setBufferAt(*g->engine, uint8_t(2 + b), VertexBuffer::BufferDescriptor(
            part, corners * 16, freeArray<float>), uint32_t(size_t(first) * 4 * 16));
    }
    return 1;
    )
}

// The fires' clock (s), which moves the flames' puffs and the smoke's rise, and the flames' colour (linear, three
// floats, scaled by each quad's luminance).
OFG_API void ofg_fire_look(Graphics* g, float clock, const float* colour) {
    if (g->fireCapacity[0]) {
        g->fireMesh[0].instance->setParameter("clock", clock);
        g->fireMesh[0].instance->setParameter("colour", float3(colour[0], colour[1], colour[2]));
    }
    if (g->fireCapacity[1]) g->fireMesh[1].instance->setParameter("clock", clock);
}

OFG_API void ofg_mesh_remove(Graphics* g, int32_t id) {
    auto it = g->meshes.find(id);
    if (it == g->meshes.end()) return;
    destroyMesh(g, it->second);
    g->meshes.erase(it);
}

// Draws one frame. 1 if it was drawn, 0 if Filament skipped it to keep pace with the display, -1 on a fault.
OFG_API int32_t ofg_render(Graphics* g) {
    g_error.clear();
    if (!g->swapChain) return 0;
    OFG_GUARD(-1,
    using Clock = std::chrono::steady_clock;
    auto ms = [](Clock::time_point a, Clock::time_point b) { return std::chrono::duration<double, std::milli>(b - a).count(); };
    auto t0 = Clock::now();
    pumpTextures(g);
    prepareViews(g);
    auto t1 = Clock::now();
    if (!g->renderer->beginFrame(g->swapChain)) return 0;
    auto t2 = Clock::now();
    drawViews(g);
    auto t3 = Clock::now();
    g->renderer->endFrame();
    auto t4 = Clock::now();
    g->frameMs[0] = ms(t0, t1); g->frameMs[1] = ms(t1, t2); g->frameMs[2] = ms(t2, t3); g->frameMs[3] = ms(t3, t4);
    return 1;
    )
}

// How long the last frame ofg_render drew took, to find what limits the frame rate: out[0..3] are the CPU milliseconds
// of pumping textures, beginFrame, render and endFrame; out[4] is the GPU's own time for the newest frame it has timed
// (Filament's FrameInfo history), -1 if the driver gives none; out[5] is that frame's number. The CPU part is calls on
// the render thread only: the GPU and Filament's backend thread work on after endFrame returns.
OFG_API void ofg_frame_timing(Graphics* g, double* out) {
    for (int i = 0; i < 4; i++) out[i] = g->frameMs[i];
    out[4] = -1; out[5] = 0;
    if (!g->renderer) return;
    auto history = g->renderer->getFrameInfoHistory(g->renderer->getMaxFrameHistorySize());
    for (auto const& f : history) {
        if (f.gpuFrameDuration > 0 && f.frameId >= out[5]) { out[4] = double(f.gpuFrameDuration) / 1.0e6; out[5] = f.frameId; }
    }
}

// Draws one frame off screen and reads it into rgba (width * height * 4 bytes, the top row first). 0 on failure.
OFG_API int32_t ofg_read(Graphics* g, uint8_t* rgba, uint32_t width, uint32_t height) {
    g_error.clear();
    if (!g->swapChain || width != g->width || height != g->height) { fail("not attached at this size"); return 0; }
    size_t size = size_t(width) * height * 4;
    OFG_GUARD(0,
    pumpTextures(g);
    prepareViews(g);
    auto* buffer = new uint8_t[size];
    bool drawn = false;
    for (int tries = 0; tries < 100 && !drawn; tries++) {
        if (!g->renderer->beginFrame(g->swapChain)) { g->engine->flushAndWait(); continue; }
        drawViews(g);
        g->renderer->readPixels(0, 0, width, height,
            backend::PixelBufferDescriptor(buffer, size, backend::PixelDataFormat::RGBA,
                                           backend::PixelDataType::UBYTE));
        g->renderer->endFrame();
        drawn = true;
    }
    g->engine->flushAndWait();
    if (!drawn) { delete[] buffer; fail("no frame was drawn"); return 0; }
    std::memcpy(rgba, buffer, size);
    delete[] buffer;
    return 1;
    )
}

// Draws one frame as ofg_render does and asks for it to be read back into capture slot, without waiting: the frames go
// on being drawn as they are on screen, so what shows only in the pipelined frames is caught too. 1 if drawn, 0 if
// skipped (the slot is not used), -1 on a fault.
OFG_API int32_t ofg_render_capture(Graphics* g, int32_t slot) {
    g_error.clear();
    if (!g->swapChain) return 0;
    if (g->captures.count(slot)) { fail("that capture slot is in use"); return -1; }
    OFG_GUARD(-1,
    pumpTextures(g);
    prepareViews(g);
    if (!g->renderer->beginFrame(g->swapChain)) return 0;
    drawViews(g);
    auto* c = new Graphics::Capture;
    c->width = g->width; c->height = g->height;
    c->size = size_t(c->width) * c->height * 4;
    c->rgba = new uint8_t[c->size];
    g->captures[slot] = c;
    g->renderer->readPixels(0, 0, c->width, c->height,
        backend::PixelBufferDescriptor(c->rgba, c->size, backend::PixelDataFormat::RGBA, backend::PixelDataType::UBYTE,
            [](void*, size_t, void* user) { static_cast<Graphics::Capture*>(user)->ready = true; }, c));
    g->renderer->endFrame();
    return 1;
    )
}

// Copies a captured frame into rgba (its width * height * 4 bytes, the top row first) and frees the slot. 1 if it was
// there, 0 if not read back yet, -1 if there is no such slot or the size is not the frame's.
OFG_API int32_t ofg_capture_take(Graphics* g, int32_t slot, uint8_t* rgba, uint32_t width, uint32_t height) {
    auto it = g->captures.find(slot);
    if (it == g->captures.end()) return -1;
    Graphics::Capture* c = it->second;
    if (!c->ready) return 0;
    if (width != c->width || height != c->height) return -1;
    std::memcpy(rgba, c->rgba, c->size);
    delete[] c->rgba;
    delete c;
    g->captures.erase(it);
    return 1;
}

// Whether a captured frame has been read back: 1 with its width and height, 0 if not yet, -1 if there is no such slot.
OFG_API int32_t ofg_capture_ready(Graphics* g, int32_t slot, uint32_t* width, uint32_t* height) {
    auto it = g->captures.find(slot);
    if (it == g->captures.end()) return -1;
    Graphics::Capture* c = it->second;
    if (!c->ready) g->engine->pumpMessageQueues();
    if (!c->ready) return 0;
    *width = c->width; *height = c->height;
    return 1;
}

OFG_API void ofg_destroy(Graphics* g) {
    if (!g) return;
    {
        std::lock_guard<std::mutex> hold(g->lock);
        g->stopping = true;
    }
    g->wake.notify_all();
    if (g->worker.joinable()) g->worker.join();
    for (auto& [id, m] : g->meshes) destroyMesh(g, m);
    g->meshes.clear();
    ofg_marks_clear(g);
    ofg_fire_clear(g);
    for (auto& [id, t] : g->textures) {
        if (t.async) g->ktx->asyncDestroy(&t.async);
        if (t.texture) g->engine->destroy(t.texture);
    }
    g->textures.clear();
    if (g->wetMap) g->engine->destroy(g->wetMap);
    if (g->skyMap) g->engine->destroy(g->skyMap);
    if (g->skyColour) g->engine->destroy(g->skyColour);
    if (g->occluders) g->engine->destroy(g->occluders);
    delete g->ktx;
    if (g->textured) g->engine->destroy(g->textured);
    if (g->clear) g->engine->destroy(g->clear);
    if (g->water) g->engine->destroy(g->water);
    if (g->paint) g->engine->destroy(g->paint);
    if (g->skin) g->engine->destroy(g->skin);
    if (g->cloth) g->engine->destroy(g->cloth);
    if (g->weaveMap) g->engine->destroy(g->weaveMap);
    if (g->lamp) g->engine->destroy(g->lamp);
    if (g->rain) g->engine->destroy(g->rain);
    if (g->marks) g->engine->destroy(g->marks);
    if (g->flame) g->engine->destroy(g->flame);
    if (g->smoke) g->engine->destroy(g->smoke);
    for (auto& [id, e] : g->spots) destroyLight(g, e);
    g->spots.clear();
    if (g->hasSun) { g->scene->remove(g->sun); g->engine->destroy(g->sun); EntityManager::get().destroy(g->sun); }
    clearSky(g);
    delete g->specular;
    delete g->prefilter;
    if (g->surface) g->engine->destroy(g->surface);
    if (g->swapChain) g->engine->destroy(g->swapChain);
    g->engine->destroyCameraComponent(g->cameraEntity);
    EntityManager::get().destroy(g->cameraEntity);
    g->post->setColorGrading(nullptr);
    for (auto const& e : g->gradings) g->engine->destroy(e.Grading);
    g->gradings.clear();
    g->grading = nullptr;
    for (Entity e : {g->fieldTriangle, g->postTriangle}) {
        (e == g->fieldTriangle ? g->fieldScene : g->postScene)->remove(e);
        g->engine->destroy(e);
        EntityManager::get().destroy(e);
    }
    g->engine->destroy(g->fieldInstance);
    g->engine->destroy(g->adaptInstance);
    if (g->aureoleShown) g->scene->remove(g->aureoleTriangle);
    g->engine->destroy(g->aureoleTriangle);
    EntityManager::get().destroy(g->aureoleTriangle);
    g->engine->destroy(g->aureoleInstance);
    g->engine->destroy(g->aureoleMaterial);
    g->engine->destroy(g->aureoleVertices);
    g->engine->destroy(g->fieldMaterial);
    g->engine->destroy(g->adaptMaterial);
    g->engine->destroy(g->triangleVertices);
    g->engine->destroy(g->triangleIndices);
    dropTargets(g);
    g->engine->destroy(g->post);
    g->engine->destroy(g->fieldView);
    g->engine->destroy(g->postScene);
    g->engine->destroy(g->fieldScene);
    g->engine->destroyCameraComponent(g->postCameraEntity);
    g->engine->destroyCameraComponent(g->fieldCameraEntity);
    EntityManager::get().destroy(g->postCameraEntity);
    EntityManager::get().destroy(g->fieldCameraEntity);
    g->engine->destroy(g->view);
    g->engine->destroy(g->scene);
    g->engine->destroy(g->renderer);
    Engine::destroy(&g->engine);
    // Read backs still waiting were called back or dropped when the engine went.
    for (auto& [slot, c] : g->captures) { delete[] c->rgba; delete c; }
    delete g;
}

} // extern "C"
