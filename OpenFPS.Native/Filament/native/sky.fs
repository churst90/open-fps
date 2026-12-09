// How much of the sky a surface sees (docs/GRAPHICS.md section 7.3), included by surface.mat and textured.mat, whose
// skyMap sampler is SkyMap: two shares a cell, the sky seen from the column's top and the sky seen under its cover,
// and whose skyFrame says where it lies (cell (0, 0)'s corner east and north, its cell in metres, 0 for no map, its
// cells a side). Whether a face is under cover is read from the wet map's tops. The share scales the sky's light on
// the surface as Filament's ambient occlusion does, so a street seen from a room keeps its sky and the room has only
// what comes in by its door and windows.

// Whether a face is on its column's top, from the wet map (wet.fs): as openHere decides it, but only a face looking up
// takes the slope's allowance, which lit a wall's top metre under a roof as if it were the roof. A face looking down
// sees the space under it, never the sky: a thin roof's underside is within the map's reach of its top.
bool skyOpen(highp vec3 p, vec3 n) {
    highp vec4 map = getMaterialGlobal1();
    if (map.z <= 0.0 || n.y <= -0.5) return n.y > -0.5;
    highp vec2 cell = (vec2(p.x, -p.z) + vec2(n.x, -n.z) * map.z - map.xy) / map.z;
    if (cell.x < 0.0 || cell.y < 0.0 || cell.x >= map.w || cell.y >= map.w) return true;
    highp float top = texelFetch(materialParams_wetMap, ivec2(cell), 0).r + getMaterialGlobal2().x;
    float rise = n.y > 0.2 ? map.z * min(length(n.xz) / n.y, 1.0) : 0.0;
    return p.y >= top - 0.1 - rise;
}

float skyHere(highp vec3 p, vec3 n) {
    highp vec4 frame = materialParams.skyFrame;
    if (frame.z <= 0.0) return 1.0;
    // East and north are x and -z here. A face reads half a cell in front of it, so a wall reads the air it faces.
    highp vec2 at = vec2(p.x, -p.z) + vec2(n.x, -n.z) * (0.5 * frame.z);
    // Past the map's edge its edge cells carry on (the sampler clamps): a street goes on as the street it was, where
    // taking the whole sky lit a band across the road at the edge.
    highp vec2 uv = (at - frame.xy) / (frame.z * frame.w);
    vec2 seen = texture(materialParams_skyMap, uv).rg;
    return skyOpen(p, n) ? seen.x : seen.y;
}
