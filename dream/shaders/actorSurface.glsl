// actorSurface.glsl - material and light of a marked actor asset (uActorMaterial.x > 0).
// Included by enemyFragment.glsl only, after lighting.glsl, pointLights.glsl, clouds.glsl and
// surface.glsl and after ActorDirectScale (one level, no #include or #version here). Nothing here runs
// for an unmarked draw. tools/ui-assets/enginelook.py restates every line that carries a number.

vec3 dreamActorAlbedo(vec3 base, float trim)
{
    return base;
}

vec3 dreamActorSurface(vec3 a, vec3 n, vec3 v, vec4 maps, vec3 direct, float mapV)
{
    return a;
}
