// The cloth atlas (docs/GRAPHICS.md, stage 7, step 3, step 2): four tileable weaves made here from a rule, none
// fetched or shipped, so nothing carries a licence and the package grows by no file. Each is a height field of the
// real yarn at its real pitch, turned into the things cloth.mat reads at a point of a garment:
//   R, G  the normal's slope along the tile's two axes (the height's gradient, negated, as a normal map stores it),
//   B     the roughness's offset from the garment's own (0.5 is none; the hollows between yarns are rougher),
//   A     the shade, stored as half of itself (so 0.5 is the garment's own dye); the gaps between yarns are darker,
//         and in denim the pale weft that shows between the indigo warp is lighter. Its mean is 1 in every layer, so
//         the dye keeps its colour.
// A layer's mips are the box average of the level above, so a normal's slope shrinks and the shade goes to 1 as the
// cloth shrinks in the picture: the weave vanishes by itself at a distance, without a shimmer.
//
// The layers (the pitches are typical counts of the cloths, estimates read from textile references, not measured
// from a sample here):
//   0 cotton jersey, a t-shirt knit: wales 1.0 mm apart, courses 0.67 mm; a tile is 16 mm.
//   1 denim, a 3/1 warp-faced twill: 0.33 mm between warp ends, 0.5 mm between picks; a tile is 16 mm.
//   2 plain weave (shirting, poplin): 0.25 mm between threads; a tile is 16 mm.
//   3 wool knit, a jumper's stocking stitch: wales 2.5 mm apart, courses 1.67 mm; a tile is 20 mm.
#pragma once
#include <cmath>
#include <cstdint>
#include <vector>

namespace weave {

constexpr int Size = 256;
constexpr int Layers = 4;
constexpr int Levels = 9;   // 256 down to 1
constexpr float TileMetres[Layers] = {0.016f, 0.016f, 0.016f, 0.020f};
// How far a layer's height field rises, in millimetres, so its slopes are the cloth's: a yarn's own depth.
constexpr float ReliefMm[Layers] = {0.30f, 0.25f, 0.12f, 0.9f};

inline float fract(float x) { return x - std::floor(x); }
inline float round01(float t) { float c = 2.0f * t - 1.0f; return std::sqrt(std::fmax(0.0f, 1.0f - c * c)); }   // a round yarn's section

// A value of 0..1 from a cell.
inline float hash(int x, int y, int salt) {
    uint32_t h = uint32_t(x) * 374761393u + uint32_t(y) * 668265263u + uint32_t(salt) * 2246822519u;
    h = (h ^ (h >> 13)) * 1274126177u;
    return float((h ^ (h >> 16)) & 0xFFFFu) / 65535.0f;
}
// Value noise that repeats every `period` cells: the fibres' fuzz.
inline float fuzz(float u, float v, int period, int salt) {
    float x = u * period, y = v * period;
    int i = int(std::floor(x)), j = int(std::floor(y));
    float fx = x - i, fy = y - j;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
    auto at = [&](int a, int b) { return hash(((a % period) + period) % period, ((b % period) + period) % period, salt); };
    return (at(i, j) * (1 - fx) + at(i + 1, j) * fx) * (1 - fy) + (at(i, j + 1) * (1 - fx) + at(i + 1, j + 1) * fx) * fy;
}

struct Sample { float height, shade; };   // height 0..1; shade before the layer's mean is taken out

// A stocking-stitch knit: n wales across, m courses down, each stitch two leaning legs that meet at the bottom.
inline Sample knit(float u, float v, int n, int m, float legHalf) {
    float x = u * n, y = v * m;
    int i = int(std::floor(x));
    float fx = x - i, fy = fract(y);
    float cl = 0.12f + 0.30f * fy, cr = 0.88f - 0.30f * fy;       // the legs' centre lines, leaning together downward
    float hl = std::fabs(fx - cl) < legHalf ? round01((fx - cl) / (2 * legHalf) + 0.5f) : 0.0f;
    float hr = std::fabs(fx - cr) < legHalf ? round01((fx - cr) / (2 * legHalf) + 0.5f) : 0.0f;
    float taper = 0.55f + 0.45f * std::sin(3.14159265f * fy);     // a loop goes under the course beside it at its ends
    float h = std::fmax(hl, hr) * taper;
    return {h, 0.55f + 0.45f * h};
}

inline Sample sampleAt(int layer, float u, float v) {
    const float pi = 3.14159265f;
    switch (layer) {
    case 0: return knit(u, v, 16, 24, 0.17f);
    case 3: {
        Sample s = knit(u, v, 8, 12, 0.21f);
        // Wool is plied and twisted: fine diagonal ridges along each leg, and fibres standing off it.
        float twist = 0.5f + 0.5f * std::sin(2 * pi * (v * 12 * 6.0f + u * 8 * 1.5f));
        float f = fuzz(u, v, 64, 3);
        s.height = s.height * (0.8f + 0.2f * twist) + 0.08f * f * s.height;
        s.shade *= 0.9f + 0.2f * f;
        return s;
    }
    case 2: {
        const int n = 64;
        float x = u * n, y = v * n;
        int i = int(std::floor(x)), j = int(std::floor(y));
        float fx = x - i, fy = y - j;
        bool warpOver = ((i + j) & 1) == 0;
        float h = warpOver ? 0.35f + 0.65f * round01(fx) * (0.7f + 0.3f * std::sin(pi * fy))
                           : 0.35f + 0.65f * round01(fy) * (0.7f + 0.3f * std::sin(pi * fx));
        return {h, 0.6f + 0.4f * h};
    }
    default: {   // 1, denim: warp ends run down the tile, 3/1 twill (a warp end floats over three picks, under one)
        const int n = 48, m = 32;
        float x = u * n, y = v * m;
        int i = int(std::floor(x)), j = int(std::floor(y));
        float fx = x - i, fy = y - j;
        bool warpOver = (((i - j) % 4) + 4) % 4 != 0;
        float h = warpOver ? 0.4f + 0.6f * round01(fx) * (0.8f + 0.2f * std::sin(pi * (fy + 0.5f)))
                           : 0.3f + 0.5f * round01(fy) * (0.8f + 0.2f * std::sin(pi * fx));
        // Indigo warp on the face, the pale undyed weft where it passes over.
        return {h, warpOver ? 0.78f * (0.6f + 0.4f * h) : 1.9f * (0.6f + 0.4f * h)};
    }
    }
}

// All layers, all mips, RGBA8, level by level, each level's layers one after the other.
inline std::vector<std::vector<uint8_t>> make() {
    std::vector<std::vector<float>> mip(Levels);
    mip[0].resize(size_t(Size) * Size * Layers * 4);
    for (int l = 0; l < Layers; l++) {
        std::vector<float> height(size_t(Size) * Size), shade(size_t(Size) * Size);
        double mean = 0;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++) {
                // Sampled 2 by 2 inside the texel so the yarns' edges are not stairs.
                float h = 0, s = 0;
                for (int sy = 0; sy < 2; sy++)
                    for (int sx = 0; sx < 2; sx++) {
                        Sample a = sampleAt(l, (x + 0.25f + 0.5f * sx) / Size, (y + 0.25f + 0.5f * sy) / Size);
                        h += a.height * 0.25f; s += a.shade * 0.25f;
                    }
                height[size_t(y) * Size + x] = h; shade[size_t(y) * Size + x] = s; mean += s;
            }
        mean /= double(Size) * Size;
        float texelMm = TileMetres[l] * 1000.0f / Size;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++) {
                auto H = [&](int a, int b) { return height[size_t((b + Size) % Size) * Size + (a + Size) % Size]; };
                float dx = (H(x + 1, y) - H(x - 1, y)) * 0.5f * ReliefMm[l] / texelMm;
                float dy = (H(x, y + 1) - H(x, y - 1)) * 0.5f * ReliefMm[l] / texelMm;
                float k = 1.0f / std::fmax(1.0f, std::sqrt(dx * dx + dy * dy) / 0.9f);   // a slope of 0.9 is steepest
                size_t at = ((size_t(l) * Size + y) * Size + x) * 4;
                mip[0][at + 0] = 0.5f - 0.5f * dx * k;
                mip[0][at + 1] = 0.5f - 0.5f * dy * k;
                mip[0][at + 2] = 0.5f + 0.35f * (0.5f - H(x, y));   // the hollows are the rougher
                mip[0][at + 3] = float(shade[size_t(y) * Size + x] / mean) * 0.5f;
            }
    }
    for (int k = 1; k < Levels; k++) {
        int s = Size >> k, p = Size >> (k - 1);
        mip[k].resize(size_t(s) * s * Layers * 4);
        for (int l = 0; l < Layers; l++)
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    for (int c = 0; c < 4; c++) {
                        auto at = [&](int a, int b) { return mip[k - 1][((size_t(l) * p + b) * p + a) * 4 + c]; };
                        mip[k][((size_t(l) * s + y) * s + x) * 4 + c] =
                            0.25f * (at(2 * x, 2 * y) + at(2 * x + 1, 2 * y) + at(2 * x, 2 * y + 1) + at(2 * x + 1, 2 * y + 1));
                    }
    }
    std::vector<std::vector<uint8_t>> out(Levels);
    for (int k = 0; k < Levels; k++) {
        out[k].resize(mip[k].size());
        for (size_t i = 0; i < mip[k].size(); i++) {
            float v = mip[k][i] < 0 ? 0 : mip[k][i] > 1 ? 1 : mip[k][i];
            out[k][i] = uint8_t(v * 255.0f + 0.5f);
        }
    }
    return out;
}

} // namespace weave
