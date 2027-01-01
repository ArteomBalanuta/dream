// actorSurface.glsl - material and light of a marked actor asset (uActorMaterial.x > 0).
// Included by enemyFragment.glsl only, after lighting.glsl, pointLights.glsl, clouds.glsl and
// surface.glsl and after ActorDirectScale (one level, no #include or #version here). Nothing here runs
// for an unmarked draw. tools/ui-assets/enginelook.py restates every line that carries a number.

// The albedo of one texel: the item's tint over the trim mask, under the albedo ceiling.
vec3 dreamActorAlbedo(vec3 base, float trim)
{
    return min(base * mix(uItemTintPrimary, uItemTintAccent, trim), vec3(0.42));
}

// The direct light of a marked asset: sun with shadow and clouds, moon and point lights, scaled for actors.
vec3 dreamActorDirect(vec3 n)
{
    return (dreamDirectShaded(n, fragPos) + dreamPointLights(n, fragPos)) * ActorDirectScale;
}

// The lit colour before exposure. a: albedo after tint and flash; maps: r occlusion, g roughness,
// b metal; direct: dreamActorDirect; mapV: the shadow map's visibility, which belongs to the dominant
// light.
vec3 dreamActorSurface(vec3 a, vec3 n, vec3 v, vec4 maps, vec3 direct, float mapV)
{
    float o = maps.r;
    float r = maps.g;
    float m = maps.b;

    float oD = mix(0.45, 1.0, o);
    vec3 light = dreamAmbient(n) * uLightingParams.z * o + direct * oD;
    vec3 body = a * (1.0 - 0.90 * m);
    vec3 lit = max(body * light, body * uLightingParams.y * o);

    // The soft light edge of cloth.
    // Stand-ins are drawn from both sides. Their back faces carry the front normal and count as seen from the front.
    float facing = gl_FrontFacing ? dot(n, v) : abs(dot(n, v));
    float edge = max(1.0 - max(facing, 0.0), 0.0);
    float cloth = smoothstep(0.84, 0.94, r) * (1.0 - m);
    lit += 0.60 * cloth * a * edge * edge * light;

    // What the surface mirrors: a ramp from ground to sky plus the light that falls on it.
    vec3 f0 = dreamSurfaceF0(a, m);
    float w = 0.12 + 0.90 * r;
    float up = smoothstep(-w, w, reflect(-v, n).y - 0.15);
    vec3 mirror = mix(uAmbientGround.rgb * 0.45, uAmbientSky.rgb * mix(0.80, 1.10, m), up) * uLightingParams.z * o + direct * 0.55 * oD;
    vec3 fres = f0 + (max(vec3(1.0 - r), f0) - f0) * pow(edge, 5.0);
    lit += mirror * fres / max(uLightingParams.x, 1.0);

    // The highlights of sun, moon and point lights.
    float shin = dreamSurfaceShininess(r);
    bool mapIsSun = dreamShadowMapIsSun();
    vec3 lobes = dreamEquipLobe(n, v, uSunDirection.xyz, shin, f0) * uSunDirection.w * uSunColor.rgb * (mapIsSun ? mapV : 1.0);
    lobes += dreamEquipLobe(n, v, uMoonDirection.xyz, shin, f0) * uMoonDirection.w * uMoonColor.rgb * (mapIsSun ? 1.0 : mapV);
    lobes += dreamPointSpecular(n, fragPos, v, shin, f0);
    lit += lobes * 0.30 * oD;

    // The sky caught on an edge, and the moon's rim by night.
    vec3 moon = uMoonColor.rgb * uMoonDirection.w;
    vec3 rimColour = uAmbientSky.rgb * mix(vec3(1.0), a * 2.4, m) * (0.06 + 0.70 * m * (1.0 - r));
    lit += (rimColour + uAmbientSky.rgb * uLightingParams.z * 0.10 + moon * 1.10) * edge * edge * edge * o;
    return lit;
}
