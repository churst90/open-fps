// Rain and dirt on a surface (docs/GRAPHICS.md section 7.3, stage 5 steps 1, 2 and 6), included by surface.mat,
// textured.mat, water.mat and rain.mat, whose wetMap sampler is the map of where rain lands (WetMap: each cell its
// column's top height, the water standing there, mm, the dirt on covered ground out of doors, and the dirt settling
// on the top, or, negative, how worn bare its grass is). The client sets the view's material globals (Wetness.Globals): 0 is the rain (how full a
// level open surface's texture is, the share a wall square to the wind takes, the direction the wind blows toward, x
// and z); 1 the map (cell (0, 0)'s corner east and north, its cell in metres, 0 for no map, its cells a side); 2 the
// water (the height the map's tops are counted from, water's internal diffuse reflectance, the rain rings' crest speed
// and their steepest slope); 3 the rain rings (the chance a ring is drawn in each place each time round, their
// visible radius, their wavenumber and their life, from the client's RainRings).

// The dirt (Soiling), all estimates for Cody's sighted helpers to judge. What settles thins up a wall as it does up
// from the road (Soiling.TrafficHeightMetres, kept in step by a test). The rain washes most of it off an open face
// looking up and half of it off an open wall, and splashes some of what lies in front onto a wall's foot. Settled dirt is mostly soot,
// a dark grey-brown; worn grass shows the soil under it (LightCards "Dirt", kept in step by a test).
const float grimeHeight = 10.0;
const float groundKeeps = 0.15;
const float wallKeeps = 0.5;
const float splash = 0.2;
const float splashHeight = 0.3;
const vec3 grimeColor = vec3(0.05, 0.045, 0.04);
const vec3 soilColor = vec3(0.21, 0.16, 0.11);

// Whether the rain reaches this point (0 or 1), the water standing over it, mm, the dirt on it (0..1) and how worn
// bare it is (0..1).
vec4 openHere(highp vec3 p, vec3 n) {
    highp vec4 map = getMaterialGlobal1();
    highp vec4 water = getMaterialGlobal2();
    float open = 1.0;
    float standing = 0.0;
    float grime = 0.0;
    float worn = 0.0;
    if (map.z > 0.0) {
        // East and north are x and -z here. A face reads the column a cell in front of it, so a wall reads the open
        // street it faces, or the eave over it.
        highp vec2 at = vec2(p.x, -p.z) + vec2(n.x, -n.z) * map.z;
        highp vec2 cell = (at - map.xy) / map.z;
        if (cell.x >= 0.0 && cell.y >= 0.0 && cell.x < map.w && cell.y < map.w) {
            highp float top = texelFetch(materialParams_wetMap, ivec2(cell), 0).r + water.x;
            // A slope rises across its own cell, by up to a cell's width.
            float rise = map.z * min(length(n.xz) / max(n.y, 1e-3), 1.0);
            open = p.y >= top - 0.1 - rise ? 1.0 : 0.0;
            // A face that stands is under cover only where the cover reaches out from it: a window air conditioner's
            // column is a cover too, and made the wall under its box a box-wide band of covered ground's dirt, down
            // to the pavement. Three cells out (1.5 m) a porch's roof or a room's ceiling is still over the air, a
            // box on the wall is not; the face then takes the open street's column there. Same rule as skyOpen.
            if (open == 0.0 && n.y <= 0.2) {
                highp vec2 far = cell + vec2(n.x, -n.z) * 2.0;
                if (far.x >= 0.0 && far.y >= 0.0 && far.x < map.w && far.y < map.w) {
                    highp float farTop = texelFetch(materialParams_wetMap, ivec2(far), 0).r + water.x;
                    if (p.y >= farTop - 0.1) { open = 1.0; cell = far; top = farTop; }
                }
            }
            vec3 blended = texture(materialParams_wetMap, cell / map.w).gba;
            standing = blended.x;
            if (open > 0.0) {
                float above = max(float(p.y - top), 0.0);
                float level = smoothstep(0.0, 0.3, n.y);
                float settles = max(blended.z, 0.0);
                grime = settles * exp(-above / grimeHeight) * mix(wallKeeps, groundKeeps, level)
                      + (settles > 0.0 ? splash * (1.0 - level) * (1.0 - smoothstep(0.0, splashHeight, above)) : 0.0);
                worn = max(-blended.z, 0.0) * smoothstep(0.9, 0.98, n.y);
            } else {
                grime = blended.y;
            }
        }
    }
    return vec4(open, standing, grime, worn);
}

// How full this point's texture is (0..1) and the water standing over it, mm, from what the map says of it.
vec2 wetOf(vec4 here, vec3 n) {
    vec4 rain = getMaterialGlobal0();
    float open = here.x;
    float standing = here.y;
    // Rain falls on what faces up, and the wind drives it onto walls that face into it; nothing wets an underside.
    float level = smoothstep(0.0, 0.3, n.y);
    float driven = rain.y * max(0.0, -dot(n.xz, rain.zw));
    float fill = rain.x * open * max(level, driven);
    // Water stands only on what is level.
    return vec2(fill, standing * open * smoothstep(0.9, 0.98, n.y));
}

vec2 wetHere(highp vec3 p, vec3 n) { return wetOf(openHere(p, n), n); }

// Water itself (water.mat) has no clear coat to lay, and cloth (cloth.mat) has no metallic or reflectance to wet.
#if defined(MATERIAL_HAS_CLEAR_COAT) && !defined(SHADING_MODEL_CLOTH)
// Darkens the surface under the water in its texture (Wetness.Soaked) and lays the water over it as a clear coat:
// glossy while it sits in the texture's voids, a mirror once a millimetre stands over the peaks.
void wetten(inout MaterialInputs material, vec2 wet) {
    float fill = max(wet.x, wet.y > 0.01 ? 1.0 : 0.0);
    // Dry, no coat: Filament starts every material with a perfect clear coat (clearCoat 1, roughness 0), which would
    // throw each light's mirror image as a bright speck off concrete and plaster.
    if (fill <= 0.0) { material.clearCoat = 0.0; return; }
    float r = getMaterialGlobal2().y;
    vec3 a = material.baseColor.rgb;
    vec3 soaked = a * (1.0 - r) / (1.0 - a * r);
    // A metal is not scattered under the water; only its reflection changes.
    material.baseColor.rgb = mix(a, soaked, fill * (1.0 - material.metallic));
    // Under water the surface's own reflection is a weak index step, about 0.004 against 0.04 in air.
    material.reflectance = mix(material.reflectance, 0.15, fill);
    // Estimates, for the eye to judge: water pocketed in the voids is as rough as a satin finish, a film is still but
    // for the rain on it, and a millimetre covers a road's peaks (Gallaway's films are tenths of one to a few).
    float sheet = smoothstep(0.0, 1.0, wet.y);
    material.clearCoat = fill;
    material.clearCoatRoughness = mix(0.3, 0.05, sheet);
}

// Lays the dirt over the surface's own colour: settled dirt is matte and hides a metal, worn grass is the soil's.
void dirty(inout MaterialInputs material, vec4 here) {
    float grime = clamp(here.z, 0.0, 1.0);
    float worn = clamp(here.w, 0.0, 1.0);
    if (grime <= 0.0 && worn <= 0.0) return;
    material.baseColor.rgb = mix(mix(material.baseColor.rgb, soilColor, worn), grimeColor, grime);
    material.roughness = mix(material.roughness, 0.95, max(grime, worn));
    material.metallic *= 1.0 - grime;
}
#endif

// A ring's draw: a well-mixed hash of a cell, a place in it and a time round (Jarzynski and Olano's 2020 survey,
// the "lowbias32" finaliser), and its top 24 bits as a number in 0..1.
uint ringHash(ivec2 cell, uint place, uint turn) {
    uint h = uint(cell.x) * 0x8da6b343u ^ uint(cell.y) * 0xd8163841u ^ place * 0xcb1ab31fu ^ turn * 0x165667b1u;
    h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
    return h;
}
float unitOf(uint h) { return float(h >> 8u) * (1.0 / 16777216.0); }

// The slope the rain rings put on open water at p (Filament's x and z): each cell of the grid a ring's visible radius
// across holds up to four places, each its own clock, and each time round a place draws a ring at a hashed point in
// its cell with the chance the drop flux gives. A ring is still water inside its edge, which grows at the slowest
// group speed; just outside it its crests run outward at their phase speed and fade over a few wavelengths, spreading
// as one over the square root of the radius and dying away as the ring reaches its visible radius. The edge and the
// crests are RainRings' law; the packet's shape is an estimate, for the eye to judge. A ring too fine for the pixel
// it lands in fades out rather than flicker.
vec2 rainRings(highp vec3 p) {
    highp vec4 rings = getMaterialGlobal3();
    if (rings.x <= 0.0) return vec2(0.0);
    float radius = rings.y, k = rings.z, life = rings.w;
    vec4 water = getMaterialGlobal2();
    float crestSpeed = water.z, steepest = water.w;
    float edgeSpeed = radius / life;
    float wavelength = 6.2831853 / k;
    highp float pixel = max(length(dFdx(p)), length(dFdy(p)));
    float keep = clamp(2.0 - k * pixel / 1.5707963, 0.0, 1.0);
    if (keep <= 0.0) return vec2(0.0);

    // A whole number of lives, so every place's clock runs on across the wrap.
    highp float t = getUserTimeMod(life * 4096.0) / life;
    ivec2 home = ivec2(floor(p.xz / radius));
    vec2 slope = vec2(0.0);
    for (uint place = 0u; place < 4u; place++) {
        for (int dz = -1; dz <= 1; dz++) {
            for (int dx = -1; dx <= 1; dx++) {
                ivec2 cell = home + ivec2(dx, dz);
                highp float clock = t + unitOf(ringHash(cell, place, 0xffffffffu));
                highp float turn = floor(clock);
                uint h = ringHash(cell, place, uint(turn));
                if (unitOf(h) >= rings.x) continue;
                vec2 centre = (vec2(cell) + vec2(unitOf(ringHash(cell, place + 4u, h)),
                                                 unitOf(ringHash(cell, place + 8u, h)))) * radius;
                float age = float(clock - turn);
                vec2 d = vec2(p.xz - centre);
                float r = length(d);
                float beyond = r - edgeSpeed * age * life;
                if (beyond < -0.5 * wavelength || beyond > 3.0 * wavelength || r < 1e-4) continue;
                float packet = smoothstep(-0.5 * wavelength, 0.25 * wavelength, beyond) * exp(-beyond / wavelength);
                float fade = (1.0 - age) * inversesqrt(max(r * k, 1.0));
                float crest = sin(k * (r - crestSpeed * age * life));
                slope += steepest * crest * packet * fade * (d / r);
            }
        }
    }
    return keep * slope;
}

// The normal, in the tangent frame Filament shades in, of a level face of water rippled by the rain rings, as much as
// weight (0..1) of the way from its plane.
vec3 ringedNormal(highp vec3 p, vec3 n, float weight) {
    vec2 slope = weight * rainRings(p);
    vec3 world = normalize(n + vec3(-slope.x, 0.0, -slope.y));
    return normalize(world * getWorldTangentFrame());
}
