// Rain on a surface (docs/GRAPHICS.md section 7.3, stage 5 step 1), included by surface.mat and textured.mat, whose
// wetMap sampler is the map of where rain lands (WetMap: each cell its column's top height and the water standing
// there, mm). The client sets the view's material globals (Wetness.Globals): 0 is the rain (how full a level open
// surface's texture is, the share a wall square to the wind takes, the direction the wind blows toward, x and z); 1
// the map (cell (0, 0)'s corner east and north, its cell in metres, 0 for no map, its cells a side); 2 the water (the
// height the map's tops are counted from, and water's internal diffuse reflectance).

// How full this point's texture is (0..1) and the water standing over it, mm.
vec2 wetHere(highp vec3 p, vec3 n) {
    vec4 rain = getMaterialGlobal0();
    highp vec4 map = getMaterialGlobal1();
    highp vec4 water = getMaterialGlobal2();
    float open = 1.0;
    float standing = 0.0;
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
            standing = texture(materialParams_wetMap, cell / map.w).g;
        }
    }
    // Rain falls on what faces up, and the wind drives it onto walls that face into it; nothing wets an underside.
    float level = smoothstep(0.0, 0.3, n.y);
    float driven = rain.y * max(0.0, -dot(n.xz, rain.zw));
    float fill = rain.x * open * max(level, driven);
    // Water stands only on what is level.
    return vec2(fill, standing * open * smoothstep(0.9, 0.98, n.y));
}

// Darkens the surface under the water in its texture (Wetness.Soaked) and lays the water over it as a clear coat:
// glossy while it sits in the texture's voids, a mirror once a millimetre stands over the peaks.
void wetten(inout MaterialInputs material, vec2 wet) {
    float fill = max(wet.x, wet.y > 0.01 ? 1.0 : 0.0);
    if (fill <= 0.0) return;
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
