// How much of the sky a surface sees (docs/GRAPHICS.md section 7.3), included by surface.mat and textured.mat, whose
// skyMap sampler is SkyMap: two shares a cell, the sky seen from the column's top and the sky seen under its cover,
// then the lux its covered floor throws up and its cover throws back down, and whose skyColour sampler is each cell's
// colour of what it throws, and whose skyFrame says where it lies (cell (0, 0)'s corner east and north, its cell in
// metres, 0 for no map, its cells a side). Whether a face is under cover is read from the wet map's tops. The share
// scales the sky's light on the surface as Filament's ambient occlusion does, so a street seen from a room keeps its
// sky and the room has only what comes in by its door and windows.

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
    if (p.y >= top - 0.1 - rise || n.y > 0.2) return p.y >= top - 0.1 - rise;
    // A face that stands is under cover only where the cover reaches out from it: a window air conditioner's cell
    // is a cover too, and took the wall's town light and its sky from the box down to the ground. Three cells out
    // (1.5 m) a porch's roof or a room's ceiling is still over the air, a box on the wall is not.
    highp vec2 far = (vec2(p.x, -p.z) + vec2(n.x, -n.z) * (3.0 * map.z) - map.xy) / map.z;
    if (far.x < 0.0 || far.y < 0.0 || far.x >= map.w || far.y >= map.w) return true;
    return p.y >= texelFetch(materialParams_wetMap, ivec2(far), 0).r + getMaterialGlobal2().x - 0.1;
}

// Where a face reads the sky map: east and north are x and -z here, half a cell in front of it so a wall reads the air
// it faces. Past the map's edge its edge cells carry on (the sampler clamps): a street goes on as the street it was,
// where taking the whole sky lit a band across the road at the edge.
highp vec2 skyUv(highp vec3 p, vec3 n) {
    highp vec4 frame = materialParams.skyFrame;
    highp vec2 at = vec2(p.x, -p.z) + vec2(n.x, -n.z) * (0.5 * frame.z);
    return (at - frame.xy) / (frame.z * frame.w);
}

// The sky map's cell for a face: its open and covered shares, what its covered floor throws up and its cover back down.
vec4 skyCell(highp vec3 p, vec3 n) {
    return texture(materialParams_skyMap, skyUv(p, n));
}

// The share of the sky left by the undersides of bodies standing clear of the ground (ofg_occluders): each a
// parallelogram, and the share it hides from a face is its view factor from there, Lambert's formula for a polygon
// (the sum over its edges of the angle each makes at the point times the cosine of the face's normal with the edge's
// plane's normal, over 2 pi), exact for a face looking at one entirely in front of its horizon. A face beneath an
// underside, with all four corners in front of it, takes it; a roof, a wall and the body's own panels do not.
float bodiesOver(highp vec3 p, vec3 n) {
    int count = int(texelFetch(materialParams_occluders, ivec2(0, 1), 0).x);
    float hidden = 0.0;
    for (int i = 0; i < 16; i++) {
        if (i >= count) break;
        highp vec3 c = texelFetch(materialParams_occluders, ivec2(3 * i, 0), 0).xyz;
        highp vec3 u = texelFetch(materialParams_occluders, ivec2(3 * i + 1, 0), 0).xyz;
        highp vec3 w = texelFetch(materialParams_occluders, ivec2(3 * i + 2, 0), 0).xyz;
        highp vec3 down = normalize(cross(u, w));
        if (down.y > 0.0) down = -down;
        // Past two and a half metres of the edge a clearance of a few decimetres hides under a hundredth of the sky.
        if (dot(down, p - c) < 0.01 || length(p.xz - c.xz) > length(u.xz) + length(w.xz) + 2.5) continue;
        highp vec3 a = c - u - w - p, b = c + u - w - p, d = c + u + w - p, e = c - u + w - p;
        if (min(min(dot(a, n), dot(b, n)), min(dot(d, n), dot(e, n))) <= 0.0) continue;
        a = normalize(a); b = normalize(b); d = normalize(d); e = normalize(e);
        float sum = acos(clamp(dot(a, b), -1.0, 1.0)) * dot(normalize(cross(a, b)), n)
                  + acos(clamp(dot(b, d), -1.0, 1.0)) * dot(normalize(cross(b, d)), n)
                  + acos(clamp(dot(d, e), -1.0, 1.0)) * dot(normalize(cross(d, e)), n)
                  + acos(clamp(dot(e, a), -1.0, 1.0)) * dot(normalize(cross(e, a)), n);
        hidden += abs(sum) * 0.15915494;
    }
    return 1.0 - clamp(hidden, 0.0, 1.0);
}

float skyHere(highp vec3 p, vec3 n) {
    float under = bodiesOver(p, n);
    if (materialParams.skyFrame.z <= 0.0) return under;
    vec4 seen = skyCell(p, n);
    return (skyOpen(p, n) ? seen.x : seen.y) * under;
}

// The light a covered face takes from the floor under it and the cover over it, cd/m2 for an albedo of 1: each one's
// thrown lux seen as a plane without end is seen, the floor's view factor (1 - n.y) / 2 and the cover's (1 + n.y) / 2,
// then sent back off a matt face (1 / pi). A ceiling takes the floor's all, a wall half of each, the floor the cover's.
vec3 bounceHere(highp vec3 p, vec3 n) {
    if (materialParams.skyFrame.z <= 0.0 || skyOpen(p, n)) return vec3(0.0);
    vec4 cell = skyCell(p, n);
    vec3 colour = texture(materialParams_skyColour, skyUv(p, n)).rgb;
    return colour * ((cell.z * (1.0 - n.y) + cell.w * (1.0 + n.y)) * 0.5 * 0.31830989);
}

// The light an open face takes from the part of its sky the town hides: the town's lit facades and pavement, of the
// radiance hiddenLight (cd/m2 for an albedo of 1, the daylight's reflection off a lambertian town), by the share the
// sky map says is hidden. Not the undersides of bodies (bodiesOver): the belly of a car is dark, not lit town.
vec3 hiddenHere(highp vec3 p, vec3 n) {
    if (materialParams.skyFrame.z <= 0.0 || !skyOpen(p, n)) return vec3(0.0);
    return materialParams.hiddenLight * (1.0 - skyCell(p, n).x);
}
