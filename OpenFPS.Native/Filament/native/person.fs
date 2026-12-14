// What the rain does to a person (docs/GRAPHICS.md, stage 7, step 3), included by skin.mat and cloth.mat, whose models
// have no clear coat to lay water in (wet.fs's wetten reads one, and is left out of them). Wet skin and cloth darken as
// water fills what scatters the light, the same law as wet.fs's soaked colour; the dirt on the ground is not laid on a
// person.

// How wet this point of a person is (0..1): the rain on a surface that faces it, or water standing under it.
float wetShare(highp vec3 p, vec3 n) {
    vec2 wet = wetOf(openHere(p, n), n);
    return max(wet.x, wet.y > 0.01 ? 1.0 : 0.0);
}

// A colour under water: the texture's own reflectance with water filling its voids (wet.fs).
vec3 soakedBy(vec3 a, float fill) {
    float r = getMaterialGlobal2().y;
    return mix(a, a * (1.0 - r) / (1.0 - a * r), fill);
}
