// pointLights.glsl - `#include "pointLights.glsl"` after lighting.glsl and fireShadows.glsl (one level, no #version).
// Mirrors Rendering/Lighting/LightList.cs (std140, 528 B, binding LightList.BindingPoint = 1).
// World range: world-space positions. View-model range: eye-space positions (view model draws with view = identity).
layout(std140) uniform LightList {
    ivec4 uPointLightCount;               // x = active lights, 0..16
    vec4 uPointLightPositionRadius[16];
    vec4 uPointLightColor[16];
};

// The falloff window shared by the diffuse and the specular loop below (a highlight dies where its pool does).
// s = d^2 / r^2. f(s) = PointPeak * (1 - s^2)^2 / (1 + PointCore * s): an inverse-square-like core (1/s once s > 1/PointCore)
// with a smooth window that is exactly 0, with zero slope, at s = 1. It replaces (1 - s)^2 / (1 + 1.5 s). PointPeak is chosen so
// the integral over the floor disc (int f ds, 0..1) equals the old curve's: 0.25239 old, 0.2527 new (the exact match is 1.267),
// so the scene's overall brightness does not jump; the core is brighter (f(0) = 1.27, which the HDR target can hold) and the
// middle thinner.
const float PointPeak = 1.27;
const float PointCore = 8.0;
float dreamPointWindow(float s) {
    float w = clamp(1.0 - s * s, 0.0, 1.0);
    return PointPeak * w * w / (1.0 + PointCore * s);
}

// The light a figure gets of its own by day (Rendering/Look/FigureLight): AnimatedModel sets it for the draw of a
// posed figure and zero for everything else, ActorPass sets zero for the new figure; no other program ever sets it.
// It falls mostly from above (n in the world), and uLightingParams.w is its share by hour.
uniform vec3 uFigureLight;
const float FigureLightFloor = 0.1; // FigureLight.FloorShare
const float FigureLightPower = 3.0; // FigureLight.AbovePower

vec3 dreamPointLights(vec3 n, vec3 fragPos) {
    vec3 sum = uFigureLight * (uLightingParams.w * mix(FigureLightFloor, 1.0, pow(max(n.y, 0.0), FigureLightPower)));
    int count = min(uPointLightCount.x, 16); // never index past the array, whatever the buffer says
    for (int i = 0; i < count; ++i) {
        vec3 toLight = uPointLightPositionRadius[i].xyz - fragPos;
        float r = uPointLightPositionRadius[i].w;
        float d2 = dot(toLight, toLight);
        float s = d2 / (r * r);
        float f = dreamPointWindow(s); // windowed to 0 at r: a bright tight core and a long falloff, so a pool punches
        float lambert = max(dot(n, toLight * inversesqrt(max(d2, 1e-4))), 0.0);
        // The fire shadow multiplies the lit term of a casting light (fireShadows.glsl); 1.0, with no fetch, for every other
        // light and whenever no fire casts, so a build with shadows off sums exactly what it summed before.
        float visibility = f > 0.0 ? dreamFireVisibility(i, fragPos, n) : 1.0;
        sum += uPointLightColor[i].rgb * (f * (0.25 + 0.75 * lambert)) * visibility; // 0.25 wrap keeps faces readable
    }
    return sum;
}

// The same lights, the same window and the same fire shadow as dreamPointLights above, with a
// Blinn-Phong lobe instead of the lambert term: a torch or a brazier glinting off a pauldron.
// Only the equipment path in enemyFragment.glsl calls it (gated on uEquipSurface, zero everywhere
// else); it is dead code in every other program that includes this file, and it reads nothing but
// the LightList block and dreamFireVisibility, which both of them already have.
//   n         unit surface normal
//   viewDir   unit vector from the fragment TOWARD the eye
//   shininess Blinn-Phong exponent, from roughness
//   f0        normal-incidence reflectance (4% for a dielectric, the albedo for metal)
vec3 dreamPointSpecular(vec3 n, vec3 fragPos, vec3 viewDir, float shininess, vec3 f0) {
    vec3 sum = vec3(0.0);
    int count = min(uPointLightCount.x, 16); // never index past the array, whatever the buffer says
    for (int i = 0; i < count; ++i) {
        vec3 toLight = uPointLightPositionRadius[i].xyz - fragPos;
        float r = uPointLightPositionRadius[i].w;
        float d2 = dot(toLight, toLight);
        float sd = d2 / (r * r);
        float f = dreamPointWindow(sd); // the same window as the diffuse loop, so a highlight dies where its pool does
        if (f <= 0.0) { continue; }
        vec3 l = toLight * inversesqrt(max(d2, 1e-4));
        float ndl = max(dot(n, l), 0.0);
        if (ndl <= 0.0) { continue; } // a light behind the surface makes no highlight
        vec3 h = normalize(l + viewDir);
        // Normalised exactly as the directional lobe in enemyFragment.glsl: the energy under the
        // lobe stays constant as roughness widens it, so a rough piece gets a dim sheen from a
        // torch and a polished one a tight glint, instead of both getting a second diffuse light.
        float spec = pow(max(dot(n, h), 0.0), shininess) * ((shininess + 8.0) / (8.0 * 3.14159265));
        vec3 fresnel = f0 + (vec3(1.0) - f0) * pow(1.0 - max(dot(h, viewDir), 0.0), 5.0);
        sum += uPointLightColor[i].rgb * fresnel * (f * ndl * spec) * dreamFireVisibility(i, fragPos, n);
    }
    return sum;
}
