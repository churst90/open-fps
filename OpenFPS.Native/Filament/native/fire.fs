// What flame.mat and smoke.mat share: each quad turned about its own axis to face the eye, and the noise the flames'
// edges and the smoke's puffs are cut from.
//
// custom0: which side the corner is (-1 or 1), the half-width there (m), how far up the thing it is (m), and its value
// (a flame's luminance in cd/m², the smoke's optical depth across its middle). custom1: the quad's axis (unit,
// Filament's axes) and a phase of the thing's own. custom2: its rate (a flame's puffs a second, the smoke's rise in
// m/s), its length (a flame's mean height, the smoke's width), m, and the smoke's albedo.

// Dave Hoskins' hash without sine: a value in 0..1 for each lattice point.
float fireHash(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

// Value noise, 0..1 with a mean of a half.
float fireNoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(fireHash(i), fireHash(i + vec2(1.0, 0.0)), u.x),
               mix(fireHash(i + vec2(0.0, 1.0)), fireHash(i + vec2(1.0, 1.0)), u.x), u.y);
}
