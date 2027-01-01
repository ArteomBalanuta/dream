"""The engine's actor transfer function, offline, plus a silhouette rasteriser over a generator's primitives.

    python tools/ui-assets/enginelook.py          # self-test: the stated formula against hand-worked numbers

Spec: docs/superpowers/specs/2026-11-04-models-and-rigs/00-acceptance.md, contract C4 and criterion M3.

Post pass, stated so the sentence below is not misread: the engine's post resolve (postResolveFragment.glsl)
preserves the MAX CHANNEL of every pixel exactly (bit for bit; see postTone.glsl dreamToneNeutraliseShadows), so the
A3/M3 value measurements are unaffected by it. What it does change is chroma below 0.08, which it neutralises in
post; that moves saturation and nothing this module measures.

Why this exists. A3 (and M3) measure the SPREAD of the actor's rendered value, and the engine's actor path is
strictly linear in albedo with no tonemap and no gamma encode (the byte IS this value, in the max channel), so what moves the spread is the distribution of
N.L over the figure's surface, not the texels. That distribution is a property of the geometry, so it can be
measured here, in the generator, without starting the game. This module is the measuring instrument; it is
deliberately a pure function of its inputs.

Contract C4, restated here identically to the spec and VERIFIED against the shaders. The citations are symbol
names, not line numbers, because line numbers rot (they already did once: the actor path moved to
dreamDirectShaded and every number here went stale). `python enginelook.py` re-reads the shaders and FAILS if
any line of this block stops matching them (check_contract_against_shaders), and so does
FireShadowSamplingMirrorTests / ShadowDisabledIsIdentityTests on the C# side:

    G    = ambient(n)*ambientScale + (directShaded(n,p) + points(n,p)) * 0.75   enemyFragment.glsl main
    out  = clamp(max(albedo*G, albedo*floor) * exposure + emissive, 0, 1)       enemyFragment.glsl main
    ambient(n) = mix(ambientGround, ambientSky, n.y*0.5 + 0.5)                  lighting.glsl dreamAmbient
    direct(n)  = max(dot(n,sunDir),0)*sunI*sunCol
               + max(dot(n,moonDir),0)*moonI*moonCol                            lighting.glsl dreamDirect
    directShaded(n,p) = max(dot(n,sunDir),0)*sunI*sunCol*sunMask*sunV
               + max(dot(n,moonDir),0)*moonI*moonCol*moonV                      clouds.glsl dreamDirectShaded
    points: s = d^2/r^2 ; f = 1.27 * clamp(1-s^2,0,1)^2 / (1 + 8*s)
            contribution = colour * f * (0.25 + 0.75*max(dot(n,l),0)) * lightV  pointLights.glsl dreamPointLights
    albedo = texel/255 * baseColorFactor        # the texture bytes ARE linear albedo

sunMask = 1 - cloudShadowStrength*cover(sun ray at the cloud plane); the shadow map's visibility v =
dreamSunVisibility(p,n) belongs to the DOMINANT light, the one the map was rendered from (dreamShadowMapIsSun):
sunV = v and moonV = 1 when the sun dominates, sunV = 1 and moonV = v when the moon does. lightV =
dreamFireVisibility, the fire atlas's visibility for that light. Each is 1.0 when nothing is modelled, and the
engine applies them to the dominant directional term and to each point light. direct(n) (dreamDirect) is
directShaded with sunMask = sunV = 1 and stays the contract of the callers that have no fragment position
(boundaryMist, warMist).

What this instrument does NOT model, stated plainly. It has no scene geometry and no cloud sheet, so it measures
the UNOCCLUDED case (sunMask = sunV = moonV = lightV = 1 unless a caller passes otherwise via Directional.shade
and PointLight.visibility). With no geometry moonV is 1, so the instrument is exact for the unoccluded case: the
A3/M3 figure is measured at night (night_env, hours 20:00-04:00), where the sun intensity is exactly 0 and so the
cloud mask multiplies nothing. Once figures shadow themselves the moon map can dim the moon term too, which, like
the fire, can only widen the measured spread. For the fire it is a LOWER BOUND: with real fire shadows the figure
self-shadows (an arm across the torso, a head over the shoulders), which can only widen the measured value spread,
never narrow it, so a figure that meets A3 here meets it in the game. At a DAY hour the engine would dim the sun by
the cloud shadow (coverage 0.30-0.45 all day) and by the sun map; night_env refuses day hours rather than quietly
disagreeing with the engine.

One deliberate deviation from the spec's prose: the spec writes the point window as (1-s)^2, the shader writes
clamp(1-s,0,1)^2. They differ only past the radius, where the shader is 0 and the prose is positive; the shader
is the engine, so the shader wins. Everything else is character for character.

The night constants are not pasted: they are recomputed here from the same C# constants (SkyModelKeyframes,
SkyModelSettings, FrameLighting.ReferenceNoon), so the derived moon intensity and actor floor are DERIVED rather
than copied, and the self-test checks them against the spec's stated values.

Units. Positions are in the engine's world units, the unit the point-light radii are in (brazier radius 10).
The engine has no metre: the spec's derived table reads a world unit as a metre, so METRE = 1.0 here, stated
once, and every distance argument is a world unit.

Marked actor assets. The second half of this module is the contract `contracts.actor_look`: the branch of
enemyFragment.glsl behind uActorMaterial.x (actorSurface.glsl), followed by the post pass as far as it moves a
pixel by itself (the highlight shoulder and the shadow neutralisation of postTone.glsl), so that `shade` gives what
the screen shows. Its positions are rig units, and so are the radii of its point lights. Not in the picture:
received shadows (unless handed in), clouds, fog, mist, bloom and MSAA. Everything above this paragraph describes
the unmarked path, and its callers keep their results.
"""
from __future__ import annotations

import math
from dataclasses import dataclass

import numpy as np

from contracts import actor_look as look

F64 = np.float64

# --------------------------------------------------------------------------- engine constants (C#, VERIFIED)

NOON_SUN_ELEVATION_DEG = 50.0                       # SkyModelKeyframes.NoonSunElevationDegrees
NOON_SUN_AZIMUTH_DEG = 15.0                         # SkyModelKeyframes.NoonSunAzimuthDegrees, from +X towards +Z
MOON_AZIMUTH_TURN_DEG = 60.0                        # SkyModelKeyframes.MoonAzimuthTurnDegrees, from +X towards +Z
DAY_SUN_COLOUR = (1.00, 0.98, 0.94)                 # SkyModelKeyframes.DaySunColor
DAY_SUN_INTENSITY = 0.93
DAY_EXPOSURE = 1.45                                 # SkyModelKeyframes.DayExposure; 1 at night
DAY_AMBIENT_SKY = (0.20, 0.22, 0.26)
NIGHT_AMBIENT_SKY = (0.016, 0.024, 0.048)
NIGHT_AMBIENT_GROUND = (0.006, 0.007, 0.013)
MOON_TINT = (0.60, 0.70, 1.00)
NIGHT_ACTOR_AMBIENT_SCALE = 1.5                     # SkyModelKeyframes.NightActorAmbientScale
DAY_ACTOR_FLOOR = 0.35                              # SkyModelKeyframes.DayActorFloor, reused by Night()
DEFAULT_NIGHT_BRIGHTNESS = 0.07                     # SkyModelSettings.DefaultNightBrightness
LIGHT_FADE_BELOW, LIGHT_FADE_ABOVE = -0.04, 0.06    # SkyModel.LightFade*
ACTOR_DIRECT_SCALE = 0.75                           # enemyFragment.glsl ActorDirectScale
LUMA = (0.2126, 0.7152, 0.0722)                     # SkyModelKeyframes.Luminance

BRAZIER_COLOUR = (1.0 * 3.0, 0.72 * 3.0, 0.46 * 3.0)   # PlacedLightIndex.BrazierColor
BRAZIER_RADIUS = 10.0                                  # PlacedLightIndex.BrazierRadius
TORCH_COLOUR_BASE = (1.0, 0.62, 0.32)                  # HeldLightCatalog.TorchColor, before the intensity
TORCH_INTENSITY = 2.1                                  # HeldLightCatalog.TorchIntensity
TORCH_RADIUS = 8.0                                     # HeldLightCatalog.TorchRadius

METRE = 1.0           # see the module docstring: a world unit, the unit the radii above live in
PLAYER_WORLD_HEIGHT = 1.2   # PlayerModelAssetDefinition normalises an actor to this many world units

# The fixed play camera, Client/Presentation/IsometricView: pitch 50, yaw 45, looking at the focus point.
ISO_PITCH_DEG, ISO_YAW_DEG = 50.0, 45.0


def _v(x) -> np.ndarray:
    return np.asarray(x, dtype=F64)


def _unit(x) -> np.ndarray:
    a = _v(x)
    return a / max(float(np.linalg.norm(a)), 1e-12)


def _smoothstep(e0: float, e1: float, x: float) -> float:
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3.0 - 2.0 * t)


# --------------------------------------------------------------------------- the environment


@dataclass(frozen=True)
class Directional:
    direction: tuple        # unit, towards the light (the shader dots the normal with it directly)
    colour: tuple           # already multiplied by its intensity
    shade: float = 1.0      # the multiplier on this light's term: sunMask*sunV for the sun, moonV (the map's visibility when the moon dominates, else 1.0) for the moon


@dataclass(frozen=True)
class PointLight:
    position: tuple         # world units
    radius: float
    colour: tuple           # already multiplied by its intensity
    visibility: float = 1.0  # dreamFireVisibility: 0 fully shadowed .. 1 lit; 1.0 when no fire casts or none is modelled


@dataclass(frozen=True)
class Env:
    ambient_sky: tuple
    ambient_ground: tuple
    ambient_scale: float
    floor: float
    exposure: float
    directionals: tuple = ()
    points: tuple = ()

    def with_points(self, *points: PointLight) -> "Env":
        return Env(self.ambient_sky, self.ambient_ground, self.ambient_scale, self.floor, self.exposure,
                   self.directionals, tuple(points))


def noon_sun_direction() -> np.ndarray:
    """SkyModelKeyframes.ComputeNoonSunDirection."""
    a, e = math.radians(NOON_SUN_AZIMUTH_DEG), math.radians(NOON_SUN_ELEVATION_DEG)
    return _unit((math.cos(e) * math.cos(a), math.sin(e), math.cos(e) * math.sin(a)))


def sun_direction_at(hour: float) -> np.ndarray:
    """SkyModel.SunDirectionAt: the noon sun swung about the east axis, noon at 12:00."""
    noon = noon_sun_direction()
    east = _unit((-noon[2], 0.0, noon[0]))
    phi = math.tau * ((hour / 24.0) % 1.0 - 0.5)
    return noon * math.cos(phi) - east * math.sin(phi)


def moon_direction_for(sun: np.ndarray) -> np.ndarray:
    """SkyModel.MoonDirectionFor: the point opposite the sun, turned about the vertical."""
    turn = math.radians(MOON_AZIMUTH_TURN_DEG)
    c, s = math.cos(turn), math.sin(turn)
    return -np.array([sun[0] * c - sun[2] * s, sun[1], sun[0] * s + sun[2] * c])


def night_moon_intensity() -> float:
    """SkyModelKeyframes.ComputeNightMoonIntensity. DERIVED; the self-test checks it against 0.0749."""
    noon = noon_sun_direction()
    up_facing = _v(DAY_AMBIENT_SKY) + _v(DAY_SUN_COLOUR) * (noon[1] * DAY_SUN_INTENSITY)
    target = DEFAULT_NIGHT_BRIGHTNESS * float(_v(LUMA) @ up_facing)
    return (target - float(_v(LUMA) @ _v(NIGHT_AMBIENT_SKY))) / (noon[1] * float(_v(LUMA) @ _v(MOON_TINT)))


def night_env(hour: float = 22.0) -> Env:
    """The frame lighting an actor sees at `hour`, which must fall in the pure Night keyframe band (20:00-04:00;
    SkyModelKeyframes.BuildTable has Night(20) and Night(0) with no twilight between). The sun is below the
    horizon there, so its intensity fades to 0 and only the moon and the ambient remain."""
    if not (hour >= 20.0 or hour <= 4.0):
        raise ValueError(f"hour {hour} is not inside the Night keyframe band (20:00-04:00)")
    sun = sun_direction_at(hour)
    moon = moon_direction_for(sun)
    moon_i = night_moon_intensity() * _smoothstep(LIGHT_FADE_BELOW, LIGHT_FADE_ABOVE, float(moon[1]))
    dirs = (Directional(tuple(moon), tuple(_v(MOON_TINT) * moon_i)),)
    return Env(NIGHT_AMBIENT_SKY, NIGHT_AMBIENT_GROUND, NIGHT_ACTOR_AMBIENT_SCALE,
               DAY_ACTOR_FLOOR * DEFAULT_NIGHT_BRIGHTNESS, 1.0, dirs, ())


def sun_shade(cloud_cover: float = 0.0, cloud_strength: float = 0.0, visibility: float = 1.0) -> float:
    """clouds.glsl dreamDirectShaded's multiplier on the sun term: sunMask * sunV, with
    sunMask = 1 - cloudShadowStrength * cover (the cover where the sun ray crosses the cloud plane)."""
    return (1.0 - cloud_strength * cloud_cover) * visibility


def brazier(position) -> PointLight:
    return PointLight(tuple(_v(position)), BRAZIER_RADIUS, BRAZIER_COLOUR)


def torch(position, intensity: float = TORCH_INTENSITY) -> PointLight:
    return PointLight(tuple(_v(position)), TORCH_RADIUS, tuple(_v(TORCH_COLOUR_BASE) * intensity))


# --------------------------------------------------------------------------- the transfer function (C4)


def ambient_term(n: np.ndarray, env: Env) -> np.ndarray:
    t = (n[:, 1:2] * 0.5 + 0.5)
    return _v(env.ambient_ground)[None, :] * (1.0 - t) + _v(env.ambient_sky)[None, :] * t


def direct_term(n: np.ndarray, env: Env) -> np.ndarray:
    out = np.zeros((len(n), 3), dtype=F64)
    for d in env.directionals:
        lam = np.maximum(n @ _unit(d.direction), 0.0)
        out += lam[:, None] * (_v(d.colour) * d.shade)[None, :]
    return out


POINT_PEAK = 1.27     # pointLights.glsl PointPeak: the floor-disc integral of the window equals the old (1-s)^2/(1+1.5s)'s
POINT_CORE = 8.0      # pointLights.glsl PointCore


def point_term(n: np.ndarray, p: np.ndarray, env: Env) -> np.ndarray:
    out = np.zeros((len(n), 3), dtype=F64)
    for L in env.points:
        to = _v(L.position)[None, :] - p
        d2 = (to * to).sum(1)
        s = d2 / (L.radius * L.radius)
        w = np.clip(1.0 - s * s, 0.0, 1.0)
        f = POINT_PEAK * w * w / (1.0 + POINT_CORE * s)
        lam = np.maximum((n * (to / np.sqrt(np.maximum(d2, 1e-4))[:, None])).sum(1), 0.0)
        out += _v(L.colour)[None, :] * (f * (0.25 + 0.75 * lam) * L.visibility)[:, None]
    return out


def gain(n: np.ndarray, p: np.ndarray, env: Env) -> np.ndarray:
    """G of C4: the multiplier the shader puts on the albedo, per fragment, before the floor and the clamp."""
    return (ambient_term(n, env) * env.ambient_scale
            + (direct_term(n, env) + point_term(n, p, env)) * ACTOR_DIRECT_SCALE)   # direct_term is dreamDirectShaded


def actor_rgb(albedo: np.ndarray, n: np.ndarray, p: np.ndarray, env: Env, emissive=None) -> np.ndarray:
    """C4 end to end. albedo, n, p are (N,3); emissive is (N,3) or None. Returns the clamped linear RGB the
    engine writes to the framebuffer - with no tonemap and no gamma encode, that byte IS this value."""
    a = _v(albedo)
    lit = np.maximum(a * gain(n, p, env), a * env.floor) * env.exposure
    if emissive is not None:
        lit = lit + _v(emissive)
    return np.clip(lit, 0.0, 1.0)


def value(rgb: np.ndarray) -> np.ndarray:
    """HSV value, the quantity check_look.py's A3 takes percentiles of: max(r,g,b)."""
    return _v(rgb).max(axis=1)


# --------------------------------------------------------------------------- the silhouette rasteriser


def camera_basis(pitch_deg: float = ISO_PITCH_DEG, yaw_deg: float = ISO_YAW_DEG):
    """(right, up, towards_camera) for the fixed play camera. The play camera is perspective at 18 units with a
    35 degree field of view; this projects orthographically along the same axis, which at that distance moves a
    figure's silhouette by well under a pixel and keeps the measurement independent of the framing."""
    pitch, yaw = math.radians(pitch_deg), math.radians(yaw_deg)
    w = _unit((math.cos(pitch) * math.cos(yaw), math.sin(pitch), math.cos(pitch) * math.sin(yaw)))
    right = _unit(np.cross(_v((0.0, 1.0, 0.0)), w))
    return right, _unit(np.cross(w, right)), w


@dataclass
class Surface:
    """One drawable batch in world units, glTF axes (Y up): triangle soup plus what shading needs."""
    positions: np.ndarray    # (V,3)
    normals: np.ndarray      # (V,3)
    albedo: np.ndarray       # (V,3) linear albedo per vertex
    indices: np.ndarray      # (T,3)
    emissive: tuple | None = None    # linear emissive colour of the whole batch, or None


def _texel_albedo(uvs: np.ndarray, texture: np.ndarray, factor) -> np.ndarray:
    """Nearest-texel lookup. The engine filters linearly, but a texel is about a pixel at this framing and the
    percentiles of a 50k-pixel silhouette do not move on the difference (checked: under 0.002)."""
    h, w = texture.shape[:2]
    u = np.clip((np.asarray(uvs, dtype=F64)[:, 0] * w).astype(np.int64), 0, w - 1)
    v = np.clip((np.asarray(uvs, dtype=F64)[:, 1] * h).astype(np.int64), 0, h - 1)
    return texture[v, u, :3].astype(F64) / 255.0 * _v(factor)[None, :3]


def rasterise(surfaces, env: Env, height_px: int = 256, pad_px: int = 6,
              basis=None) -> dict:
    """Shade `surfaces` with C4 through an orthographic iso camera and report the silhouette's value statistics.

    Returns p10 / p50 / p90 / spread of the HSV value over the covered pixels - the same statistic
    check_look.py's A3 takes from a real capture - plus the coverage, the lambert histogram that drives it and
    the value image itself (for an eyeball or a preview)."""
    right, up, toward = basis if basis is not None else camera_basis()
    P = np.vstack([s.positions for s in surfaces])
    sx, sy = P @ right, P @ up
    lo_x, hi_x, lo_y, hi_y = sx.min(), sx.max(), sy.min(), sy.max()
    span = max(hi_y - lo_y, 1e-6)
    scale = (height_px - 2 * pad_px) / span
    width_px = int(math.ceil((hi_x - lo_x) * scale)) + 2 * pad_px
    depth = np.full((height_px, width_px), -np.inf)
    val = np.zeros((height_px, width_px))
    lam = np.full((height_px, width_px), np.nan)
    cov = np.zeros((height_px, width_px), dtype=bool)
    ids = np.full((height_px, width_px), -1, dtype=np.int64)

    for si, s in enumerate(surfaces):
        v = np.asarray(s.positions, dtype=F64)
        X = (v @ right - lo_x) * scale + pad_px
        Y = (height_px - pad_px) - (v @ up - lo_y) * scale
        Z = v @ toward
        tris = np.asarray(s.indices, dtype=np.int64).reshape(-1, 3)
        for t in tris:
            x0, x1, x2 = X[t]
            y0, y1, y2 = Y[t]
            den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
            if abs(den) < 1e-12:
                continue
            gx = np.arange(max(int(math.floor(min(x0, x1, x2))), 0),
                           min(int(math.ceil(max(x0, x1, x2))) + 1, width_px))
            gy = np.arange(max(int(math.floor(min(y0, y1, y2))), 0),
                           min(int(math.ceil(max(y0, y1, y2))) + 1, height_px))
            if not len(gx) or not len(gy):
                continue
            GX, GY = np.meshgrid(gx + 0.5, gy + 0.5)
            l0 = ((y1 - y2) * (GX - x2) + (x2 - x1) * (GY - y2)) / den
            l1 = ((y2 - y0) * (GX - x2) + (x0 - x2) * (GY - y2)) / den
            l2 = 1.0 - l0 - l1
            ok = (l0 >= 0) & (l1 >= 0) & (l2 >= 0)
            if not ok.any():
                continue
            py, px = GY[ok].astype(np.int64), GX[ok].astype(np.int64)
            b = np.stack((l0[ok], l1[ok], l2[ok]), 1)
            z = b @ Z[t]
            front = z > depth[py, px]
            if not front.any():
                continue
            py, px, b = py[front], px[front], b[front]
            pos = b @ v[t]
            nrm = b @ np.asarray(s.normals, dtype=F64)[t]
            nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-12)
            alb = b @ np.asarray(s.albedo, dtype=F64)[t]
            emi = None if s.emissive is None else np.tile(_v(s.emissive), (len(pos), 1))
            rgb = actor_rgb(alb, nrm, pos, env, emi)
            depth[py, px] = b @ Z[t]
            val[py, px] = value(rgb)
            cov[py, px] = True
            ids[py, px] = si
            if env.points:
                L = env.points[0]
                to = _v(L.position)[None, :] - pos
                to /= np.maximum(np.linalg.norm(to, axis=1, keepdims=True), 1e-12)
                lam[py, px] = np.maximum((nrm * to).sum(1), 0.0)

    av = val[cov]
    if not len(av):
        raise ValueError("nothing was rasterised")
    p10, p50, p90 = (float(np.percentile(av, q)) for q in (10, 50, 90))
    live = lam[cov & np.isfinite(lam)]
    hist = np.histogram(live, bins=10, range=(0.0, 1.0))[0] / max(len(live), 1) if len(live) else None
    return dict(p10=p10, p50=p50, p90=p90, spread=p90 - p10, mean=float(av.mean()),
                pixels=int(cov.sum()), width_px=width_px, height_px=height_px,
                lambert_hist=None if hist is None else [round(float(x), 4) for x in hist],
                lambert_mid_share=None if hist is None else float(hist[3:7].sum()),
                bright_share=float((av > 0.60).mean()),   # check_look.py's BRIGHT_V, over the figure alone
                black_share=float((av < 0.10).mean()),    # its BLACK_V
                value=val, covered=cov, surface=ids)


# --------------------------------------------------------------------------- assets -> surfaces


def _quat_matrix(q) -> np.ndarray:
    x, y, z, w = (float(c) for c in q)
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]], dtype=F64)


def node_worlds(nodes, clip=None, key: int = 0) -> dict:
    """Forward kinematics over a node hierarchy, bind pose or one key of one clip.

    An animation channel REPLACES the node's own TRS; it is not a delta on top of it. That distinction is
    invisible on the player, whose root node sits at translation (0, 0, 0) so the two readings coincide, and it
    is a 1.02-unit error on the hound, whose root carries the hip height. MEASURED: reading it as a delta put
    every frame of the hound's `walk` and `die` exactly one root offset away from the CPU skinning they were
    authored from."""
    rot = {i: np.array([0.0, 0.0, 0.0, 1.0]) for i in range(len(nodes))}
    trs = {i: _v(n.translation) for i, n in enumerate(nodes)}
    if clip is not None:
        for i, (_, q) in clip.rotations.items():
            rot[i] = _v(q[key])
        for i, (_, t) in clip.translations.items():
            trs[i] = _v(t[key])
    world = {}
    for i, n in enumerate(nodes):
        M = np.eye(4)
        M[:3, :3] = _quat_matrix(rot[i])
        M[:3, 3] = trs[i]
        world[i] = M if n.parent is None else world[n.parent] @ M
    return world


def asset_surfaces(asset: dict, textures, clip=None, key: int = 0,
                   world_height: float = PLAYER_WORLD_HEIGHT, ground: tuple = (0.0, 0.0, 0.0)):
    """A generator's build_asset() output -> Surfaces in world units, standing with its feet at `ground`.

    `textures` is one decoded RGBA array per material (the generator's "encoded" atlas) or None for a material
    with no texture, in which case the baseColorFactor alone is the albedo.

    A primitive with `node = None` is a SKINNED mesh: gltfwrite hangs it off its own extra root node, whose own
    transform the engine cancels out (ComposeSkinJointMatrix divides by meshWorld), so its vertices are already
    in model space and take no node transform here. That is the bind pose, which is what M3 measures - the
    deformation is checked separately, against CPU skinning."""
    nodes, prims, mats = asset["nodes"], asset["primitives"], asset["materials"]
    world = node_worlds(nodes, clip, key)
    raw, out = [], []
    for p in prims:
        M = np.eye(4) if p.node is None else world[p.node]
        v = np.asarray(p.positions, dtype=F64) @ M[:3, :3].T + M[:3, 3]
        n = np.asarray(p.normals, dtype=F64) @ M[:3, :3].T
        raw.append((p, v, n))
    ymin = min(float(v[:, 1].min()) for _, v, _ in raw)
    ymax = max(float(v[:, 1].max()) for _, v, _ in raw)
    k = world_height / max(ymax - ymin, 1e-9)
    base = _v(ground) - _v((0.0, ymin * k, 0.0))
    for p, v, n in raw:
        m = mats[p.material]
        tex = textures[p.material] if textures is not None else None
        factor = m.get("base_color_factor", (1, 1, 1, 1))
        alb = (_texel_albedo(p.uvs, tex, factor) if tex is not None
               else np.tile(_v(factor[:3]), (len(v), 1)))
        n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        out.append(Surface(v * k + base, n, alb, np.asarray(p.indices, dtype=np.int64).reshape(-1, 3),
                           m.get("emissive_factor")))
    return out


M3_DISTANCE = 1.5 * METRE          # the spec's "a brazier 1.5 m away"
M3_AZIMUTH_DEG = 35.0              # the key light's angle in the screen plane, measured from screen right
M3_TOWARD = 0.5                    # how much of the light's offset is towards the camera
M3_AZIMUTHS = (35.0, 145.0)        # the key from the upper right and its mirror; M3 gates on the WORSE of the two


def m3_light(distance: float = M3_DISTANCE, azimuth_deg: float = M3_AZIMUTH_DEG, toward: float = M3_TOWARD,
             figure_height: float = PLAYER_WORLD_HEIGHT) -> PointLight:
    """M3's brazier, placed in the CAMERA's frame rather than the figure's.

    Why the camera's frame. In play the figure turns and the brazier does not, so a light fixed to the figure's
    own front measures that one bearing only. What the measurement is after is whether the geometry splits the
    light into lit facets and unlit ones, and that is a screen-space question: a facet contributes a bright
    pixel only if it faces both the camera and the light. `azimuth_deg` is the light's angle in the screen plane
    from screen right (so 35 degrees is up and to the right, a key light), `toward` how far it also sits in
    front of the figure towards the camera. A light straight behind the camera (toward -> large) flattens every
    figure equally and the gate would stop measuring geometry; 0.5 keeps it raking."""
    right, up, tow = camera_basis()
    a = math.radians(azimuth_deg)
    d = _unit(right * math.cos(a) + up * math.sin(a) + tow * toward)
    centre = _v((0.0, figure_height * 0.55, 0.0))
    return brazier(centre + d * distance)


def m3_env(distance: float = M3_DISTANCE, azimuth_deg: float = M3_AZIMUTH_DEG, hour: float = 22.0,
           toward: float = M3_TOWARD, figure_height: float = PLAYER_WORLD_HEIGHT) -> Env:
    """Night at `hour` plus M3's brazier. Nothing else: no second light, no bounce, no shadowing. The engine DOES
    shadow the fire now (fireShadows.glsl), but only by occlusion from other geometry, which this instrument
    does not have; unoccluded, a dark pixel on an actor is a pixel whose normal is turned away, which is exactly
    the property the geometry controls, and self-shadowing can only add more dark (see the module docstring)."""
    return night_env(hour).with_points(m3_light(distance, azimuth_deg, toward, figure_height))


def m3_measure(surfaces, azimuths=M3_AZIMUTHS, height_px: int = 256, **kw) -> dict:
    """M3 over every azimuth in `azimuths`. `spread` is the WORST of them: a figure must not pass by being
    plated on one side only. Per-azimuth numbers come back under `per_azimuth`."""
    per = {}
    for a in azimuths:
        r = rasterise(surfaces, m3_env(azimuth_deg=a, **kw), height_px=height_px)
        per[a] = {k: v for k, v in r.items() if k not in ("value", "covered")}
    worst = min(per, key=lambda a: per[a]["spread"])
    return dict(spread=per[worst]["spread"], worst_azimuth=worst, per_azimuth=per)


# --------------------------------------------------------------------------- marked actor assets (contracts.actor_look)

RIG_PER_WORLD = 2.2337                   # rig units in one world unit: the figure's height in the two
ACTOR_EXPOSURE_NEUTRAL = 1.6
ALBEDO_CEILING = 0.42                    # albedoCeiling of actor_asset.json, EquipmentTint.MaxAlbedoChannel
MIN_ROUGHNESS, MAX_SHININESS = 0.18, 512.0   # surface.glsl
FLASH_OFFSET = (0.9, -0.55, -0.55)       # ActorFlash.Offset at full strength
HOVER_RIM_POWER = 2.0                    # enemyFragment.glsl ActorRimPower
TONE_KNEE = 0.80                         # postTone.glsl DreamToneKnee
NEUTRALISE_EDGE = 0.08                   # postTone.glsl DreamShadowNeutraliseEdge
NEUTRALISE_STRENGTH = 0.80               # PostSettings.DefaultShadowNeutraliseStrength
DAY_AMBIENT_GROUND = (0.17, 0.16, 0.14)  # SkyModelKeyframes.DayAmbientGround
DAY_ACTOR_AMBIENT_SCALE = 3.25           # SkyModelKeyframes.DayActorAmbientScale
NEUTRAL_ACTOR_FLOOR = 0.35
# The sun of `neutral`: the noon sun's height and strength, turned 60 degrees from the game camera, so it lights the
# figure from screen left. Written out, because `neutral` does not follow the game's daylight.
NEUTRAL_SUN = (-0.12940952, 0.86602540, 0.48296291)
NEUTRAL_SUN_COLOUR = (0.82, 0.8036, 0.7708)
# The torch and the brazier stand 1.1 world units to screen left of the figure, 1.3 above the ground.
LAMP_POSITION = (-1.74, 2.90, 1.74)
GROUND_ALBEDO = (0.20, 0.19, 0.15)


def _finite(value, what: str) -> np.ndarray:
    try:
        a = np.asarray(value, dtype=F64)
    except (TypeError, ValueError):
        raise ValueError(f"{what}: not numbers") from None
    if not np.isfinite(a).all():
        raise ValueError(f"{what}: not finite")
    return a


def _shaped(value, shape: tuple, what: str) -> np.ndarray:
    a = _finite(value, what)
    if a.shape != shape:
        raise ValueError(f"{what}: shape {a.shape}, {shape} wanted")
    return a


def _asset_contract() -> dict:
    from contracts import artkit
    return artkit.contract("actor_asset")


def lights() -> dict:
    """"neutral", "day", "night", "torch", "brazier". `day` is the game's noon; `neutral` is fixed for good."""
    def tup(a) -> tuple:
        return tuple(float(x) for x in a)

    none = (0.0, 0.0, 0.0)
    sun = noon_sun_direction()
    night = night_env(22.0)
    moon = night.directionals[0]
    neutral = look.Light("neutral", ACTOR_EXPOSURE_NEUTRAL, (0.20, 0.22, 0.26), (0.17, 0.16, 0.14),
                         DAY_ACTOR_AMBIENT_SCALE, NEUTRAL_ACTOR_FLOOR, NEUTRAL_SUN, NEUTRAL_SUN_COLOUR,
                         (0.0, 1.0, 0.0), none, ())
    day = look.Light("day", DAY_EXPOSURE, DAY_AMBIENT_SKY, DAY_AMBIENT_GROUND, DAY_ACTOR_AMBIENT_SCALE, DAY_ACTOR_FLOOR,
                     tup(sun), tup(_v(DAY_SUN_COLOUR) * DAY_SUN_INTENSITY), tup(moon_direction_for(sun)), none, ())
    dark = look.Light("night", 1.0, night.ambient_sky, night.ambient_ground, night.ambient_scale, night.floor,
                      tup(sun_direction_at(22.0)), none, tup(moon.direction), tup(moon.colour), ())

    def lamp(name: str, source: PointLight):
        point = look.PointLight(LAMP_POSITION, source.colour, source.radius * RIG_PER_WORLD)
        return dark._replace(name=name, points=(point,))

    return {light.name: light for light in
            (neutral, day, dark, lamp("torch", torch((0.0, 0.0, 0.0))), lamp("brazier", brazier((0.0, 0.0, 0.0))))}


def material(kind: str):
    """The row of the material table in actor_asset.json."""
    rows = _asset_contract()["materials"]
    if not isinstance(kind, str) or kind not in rows:
        raise ValueError(f"unknown material: {kind!r}")
    row = rows[kind]
    albedo = None if row["albedo"] is None else tuple(float(x) for x in row["albedo"])
    low, high = row["roughnessRange"] or (row["roughness"], row["roughness"])
    return look.Material(kind, albedo, float(row["metal"]), float(row["roughness"]), (float(low), float(high)),
                         float(row["trim"]))


def tint(tier: str | None):
    """The row under `tints`; None = NEUTRAL (body, villagers, drops)."""
    if tier is None:
        return look.NEUTRAL
    rows = _asset_contract()["tints"]
    if not isinstance(tier, str) or tier not in rows:
        raise ValueError(f"unknown tier: {tier!r}")
    return look.Tint(*(tuple(float(x) for x in rows[tier][part]) for part in ("primary", "accent")))


def tinted(albedo, trim, tint) -> np.ndarray:
    """The albedo with the tint and its ceiling (actorSurface.glsl dreamActorAlbedo)."""
    base = _finite(albedo, "albedo")
    if base.ndim != 2 or base.shape[1] != 3:
        raise ValueError(f"albedo: shape {base.shape}, (N, 3) wanted")
    share = _shaped(trim, (len(base),), "trim")[:, None]
    primary, accent = _shaped(tint.primary, (3,), "tint"), _shaped(tint.accent, (3,), "tint")
    return np.minimum(base * (primary * (1.0 - share) + accent * share), ALBEDO_CEILING)


def _dot(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    return (a * b).sum(-1, keepdims=True)


def _normalised(a: np.ndarray) -> np.ndarray:
    return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-12)


def _ramp(e0, e1, x: np.ndarray) -> np.ndarray:
    """GLSL smoothstep, over arrays."""
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _lobe(n, v, to_light, shininess, f0) -> np.ndarray:
    """surface.glsl dreamEquipLobe; the light's colour is not in it."""
    ndl = np.maximum(_dot(n, to_light), 0.0)
    half = to_light + v
    h = _normalised(half)
    spec = np.maximum(_dot(n, h), 0.0) ** shininess * ((shininess + 8.0) / (8.0 * 3.14159265))
    fresnel = f0 + (1.0 - f0) * (1.0 - np.maximum(_dot(h, v), 0.0)) ** 5.0
    return np.where((ndl > 0.0) & (_dot(half, half) >= 1e-8), fresnel * (ndl * spec), 0.0)


def _points(light, n, v, position, shininess, f0) -> tuple[np.ndarray, np.ndarray]:
    """pointLights.glsl: the diffuse sum of dreamPointLights and the highlights of dreamPointSpecular."""
    diffuse, spec = np.zeros_like(n), np.zeros_like(n)
    for point in light.points:
        colour = _shaped(point.colour, (3,), "point colour")
        to = _shaped(point.position, (3,), "point position")[None, :] - position
        d2 = _dot(to, to)
        s = d2 / (float(point.radius) ** 2)
        w = np.clip(1.0 - s * s, 0.0, 1.0)
        f = POINT_PEAK * w * w / (1.0 + POINT_CORE * s)
        towards = to / np.sqrt(np.maximum(d2, 1e-4))
        ndl = np.maximum(_dot(n, towards), 0.0)
        diffuse += colour * (f * (0.25 + 0.75 * ndl))
        h = _normalised(towards + v)
        lobe = np.maximum(_dot(n, h), 0.0) ** shininess * ((shininess + 8.0) / (8.0 * 3.14159265))
        fresnel = f0 + (1.0 - f0) * (1.0 - np.maximum(_dot(h, v), 0.0)) ** 5.0
        spec += np.where((f > 0.0) & (ndl > 0.0), colour * fresnel * (f * ndl * lobe), 0.0)
    return diffuse, spec


def _screen(colour: np.ndarray) -> np.ndarray:
    """postTone.glsl: the shoulder on the max channel, then the neutralisation of the darkest pixels."""
    top = colour.max(-1, keepdims=True)
    over = np.maximum(top - TONE_KNEE, 0.0)
    head = 1.0 - TONE_KNEE
    mapped = TONE_KNEE + head * (over / (over + head))
    colour = np.where(top > TONE_KNEE, colour * (mapped / np.maximum(top, TONE_KNEE)), colour)
    top = colour.max(-1, keepdims=True)
    weight = (1.0 - _ramp(0.0, NEUTRALISE_EDGE, top)) * NEUTRALISE_STRENGTH
    return np.clip(colour + (top - colour) * weight, 0.0, 1.0)


def shade(surface, view, light, *, tint=look.NEUTRAL, flash: float = 0.0, rim=(0, 0, 0), sun_visibility=1.0):
    """(N,3), what the screen shows, 0..1. `view` points from the surface to the eye, (3,) or (N,3). Pure;
    ValueError for shapes that do not match, numbers that are not finite and a light that is none."""
    if not isinstance(light, look.Light):
        raise ValueError(f"unknown light: {light!r}")
    albedo = _finite(surface.albedo, "albedo")
    if albedo.ndim != 2 or albedo.shape[1] != 3:
        raise ValueError(f"albedo: shape {albedo.shape}, (N, 3) wanted")
    count = len(albedo)
    n = _normalised(_shaped(surface.normal, (count, 3), "normal"))
    position = _shaped(surface.position, (count, 3), "position")
    o, r, m = (_shaped(getattr(surface, name), (count,), name)[:, None]
               for name in ("occlusion", "roughness", "metal"))
    glow = 0.0 if surface.glow is None else _shaped(surface.glow, (count, 3), "glow")
    v = _finite(view, "view")
    v = _normalised(_shaped(np.broadcast_to(v, (count, 3)) if v.shape == (3,) else v, (count, 3), "view"))
    visible = _finite(sun_visibility, "sun_visibility")
    visible = np.broadcast_to(visible, (count,)) if visible.ndim == 0 else _shaped(visible, (count,), "sun_visibility")
    visible = visible[:, None]
    flash = float(_shaped(flash, (), "flash"))
    hover = _shaped(rim, (3,), "rim")

    a = tinted(albedo, surface.trim, tint) * np.maximum(1.0 + flash * _v(FLASH_OFFSET), 0.0)

    sky, ground_light = _v(light.ambient_sky), _v(light.ambient_ground)
    sun_to, moon_to = _v(light.sun_direction)[None, :], _v(light.moon_direction)[None, :]
    sun, moon = _v(light.sun_colour), _v(light.moon_colour)
    map_is_sun = float(_v(LUMA) @ sun) >= float(_v(LUMA) @ moon)
    sun_share, moon_share = (visible, 1.0) if map_is_sun else (1.0, visible)

    shininess = np.clip(2.0 / np.maximum(r, MIN_ROUGHNESS) ** 4 - 2.0, 2.0, MAX_SHININESS)
    f0 = 0.04 + (a * 2.2 - 0.04) * m
    point_diffuse, point_spec = _points(light, n, v, position, shininess, f0)
    direct = (np.maximum(_dot(n, sun_to), 0.0) * sun * sun_share
              + np.maximum(_dot(n, moon_to), 0.0) * moon * moon_share + point_diffuse) * ACTOR_DIRECT_SCALE

    ambient = ground_light + (sky - ground_light) * (n[:, 1:2] * 0.5 + 0.5)
    occluded = 0.45 + 0.55 * o
    falling = ambient * light.ambient_scale * o + direct * occluded
    body = a * (1.0 - 0.90 * m)
    lit = np.maximum(body * falling, body * light.floor * o)

    facing = _dot(n, v)
    edge = np.maximum(1.0 - np.maximum(facing, 0.0), 0.0)
    cloth = _ramp(0.84, 0.94, r) * (1.0 - m)
    lit = lit + 0.60 * cloth * a * edge * edge * falling

    width = 0.12 + 0.90 * r
    reflected = 2.0 * facing * n - v
    up = _ramp(-width, width, reflected[:, 1:2] - 0.15)
    mirror = ((ground_light * 0.45 * (1.0 - up) + sky * (0.80 + (1.10 - 0.80) * m) * up) * light.ambient_scale * o
              + direct * 0.55 * occluded)
    fresnel = f0 + (np.maximum(1.0 - r, f0) - f0) * edge ** 5.0
    lit = lit + mirror * fresnel / max(light.exposure, 1.0)

    lobes = (_lobe(n, v, sun_to, shininess, f0) * sun * sun_share
             + _lobe(n, v, moon_to, shininess, f0) * moon * moon_share + point_spec)
    lit = lit + lobes * 0.30 * occluded

    rim_colour = sky * (1.0 + (a * 2.4 - 1.0) * m) * (0.06 + 0.70 * m * (1.0 - r))
    lit = lit + (rim_colour + sky * light.ambient_scale * 0.10 + moon * 1.10) * edge * edge * edge * o

    if hover.sum() > 0.0:
        hovered = hover * (1.0 - np.clip(facing, 0.0, 1.0)) ** HOVER_RIM_POWER * (facing > 0.0)
        room = np.maximum(1.0 / max(light.exposure, 0.01) - lit.max(-1, keepdims=True), 0.0)
        peak = hovered.max(-1, keepdims=True)
        lit = lit + hovered * np.where(peak > room, room / np.maximum(peak, 1e-12), 1.0)

    return _screen(lit * light.exposure + glow)


def ground(light, albedo=GROUND_ALBEDO) -> tuple:
    """The terrain under the figure's feet as the screen shows it: up-facing, without the actors' scale and floor."""
    a = _shaped(albedo, (3,), "albedo")
    up = np.array([[0.0, 1.0, 0.0]])
    falling = _v(light.ambient_sky)[None, :] + np.zeros((1, 3))
    for towards, colour in ((light.sun_direction, light.sun_colour), (light.moon_direction, light.moon_colour)):
        falling = falling + max(float(_v(towards)[1]), 0.0) * _v(colour)
    falling = falling + _points(light, up, up, np.zeros((1, 3)), 2.0, 0.04)[0]
    return tuple(float(x) for x in _screen(falling * a * light.exposure)[0])


LAB_WHITE = (0.95047, 1.0, 1.08883)
REPORT_KINDS = ("steel", "iron", "gold", "leather", "cloth", "wood", "bone", "lacquer")
METAL_SLACK, ROUGHNESS_SLACK = 0.1, 0.02    # painting moves metalness a little and keeps roughness in the range
CREASE_OCCLUSION, OPEN_OCCLUSION = 0.70, 0.90


def _lab(rgb) -> np.ndarray:
    """CIE Lab (D65) of a colour the screen shows, read as sRGB."""
    c = np.clip(_v(rgb), 0.0, 1.0)
    linear = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    xyz = _v(((0.4124, 0.3576, 0.1805), (0.2126, 0.7152, 0.0722), (0.0193, 0.1192, 0.9505))) @ linear / _v(LAB_WHITE)
    f = np.where(xyz > (6 / 29) ** 3, np.cbrt(xyz), xyz / (3 * (6 / 29) ** 2) + 4 / 29)
    return _v((116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])))


def _kinds(albedo: np.ndarray, metal: np.ndarray, roughness: np.ndarray) -> np.ndarray:
    """(N,) number in REPORT_KINDS, -1 for none: the row whose metalness, roughness and albedo fit, of several the
    one with the nearest albedo."""
    contract = _asset_contract()
    tolerance = contract["limits"]["plateAlbedoMeanTolerance"]
    luma = albedo @ _v(LUMA)
    away = np.full((len(REPORT_KINDS), len(albedo)), np.inf)
    for i, kind in enumerate(REPORT_KINDS):
        row = material(kind)
        low, high = row.roughness_range
        fits = ((np.abs(metal - row.metal) <= METAL_SLACK)
                & (roughness >= low - ROUGHNESS_SLACK) & (roughness <= high + ROUGHNESS_SLACK))
        if row.albedo is None:
            away[i] = np.where(fits, 1.0, np.inf)    # a row with its own albedo wins over one that takes any
        else:
            own = float(_v(LUMA) @ _v(row.albedo))
            fits &= np.abs(luma - own) <= tolerance * own
            away[i] = np.where(fits, np.linalg.norm(albedo - _v(row.albedo), axis=1), np.inf)
    return np.where(np.isfinite(away.min(axis=0)), away.argmin(axis=0), -1)


def material_report(surface, rgb, *, ground, edge) -> dict:
    """The numbers of rendering 5 for one picture, under the names of `look` in actor_asset.json. A number that the
    picture has nothing to measure for is left out.

    setKinds       the smallest Lab distance between the median colours of two kinds in the picture
    steelContrast  the upper over the lower percentile of the steel's brightness
    glare          the share of the pixels brighter than the glare limit
    crease         the median brightness of the occluded pixels over that of the open ones
    outline        the share of the edge pixels that stand off the ground, brighter or darker, by the ratio
    """
    albedo = _finite(surface.albedo, "albedo")
    if albedo.ndim != 2 or albedo.shape[1] != 3:
        raise ValueError(f"albedo: shape {albedo.shape}, (N, 3) wanted")
    count = len(albedo)
    colour = _shaped(rgb, (count, 3), "rgb")
    occlusion, roughness, metal = (_shaped(getattr(surface, name), (count,), name)
                                   for name in ("occlusion", "roughness", "metal"))
    floor_luma = float(_v(LUMA) @ _shaped(ground, (3,), "ground"))
    touches = np.asarray(edge)
    if touches.shape != (count,) or touches.dtype != bool:
        raise ValueError(f"edge: ({count},) of bool wanted")

    limits = _asset_contract()["look"]
    luma = colour @ _v(LUMA)
    kinds = _kinds(albedo, metal, roughness)
    report = {}
    medians = [_lab(np.median(colour[kinds == i], axis=0)) for i in range(len(REPORT_KINDS)) if (kinds == i).any()]
    if len(medians) > 1:
        report["setKinds"] = min(float(np.linalg.norm(a - b)) for i, a in enumerate(medians) for b in medians[i + 1:])
    steel = luma[kinds == REPORT_KINDS.index("steel")]
    if len(steel):
        high, low = np.percentile(steel, limits["steelContrast"]["percentiles"])
        report["steelContrast"] = float(high / max(low, 1e-6))
    if count:
        report["glare"] = float(np.mean(luma > limits["glare"]["above"]))
    folds, open_ = luma[occlusion <= CREASE_OCCLUSION], luma[occlusion >= OPEN_OCCLUSION]
    if len(folds) and len(open_):
        report["crease"] = float(np.median(folds) / max(float(np.median(open_)), 1e-6))
    if touches.any():
        seen = luma[touches]
        ratio = np.maximum(seen, floor_luma) / np.maximum(np.minimum(seen, floor_luma), 1e-6)
        report["outline"] = float(np.mean(ratio >= limits["outline"]["ratio"]))
    return report


# --------------------------------------------------------------------------- the contract check

# Every line the header restates, with the shader it must appear in. Each is checked three ways by
# check_contract_against_shaders: it is in the shader, it is in this module's docstring (with the shader's own
# spelling of the expression), so the header, this table and the shaders cannot drift apart silently.
CONTRACT = (
    ("enemyFragment.glsl",
     "vec3 lit = (dreamAmbient(n) * uLightingParams.z + (dreamDirectShaded(n, fragPos) + dreamPointLights(n, fragPos)) "
     "* ActorDirectScale) * baseColor.rgb;"),
    ("enemyFragment.glsl", "lit = max(lit, baseColor.rgb * uLightingParams.y);"),
    ("enemyFragment.glsl", "const float ActorDirectScale = 0.75;"),
    ("lighting.glsl", "vec3 dreamAmbient(vec3 n) { return mix(uAmbientGround.rgb, uAmbientSky.rgb, n.y * 0.5 + 0.5); }"),
    ("lighting.glsl", "return max(dot(n, uSunDirection.xyz), 0.0) * uSunDirection.w * uSunColor.rgb"),
    ("lighting.glsl", "+ max(dot(n, uMoonDirection.xyz), 0.0) * uMoonDirection.w * uMoonColor.rgb;"),
    ("clouds.glsl",
     "return max(dot(n, uSunDirection.xyz), 0.0) * uSunDirection.w * uSunColor.rgb * sunMask * (sunMap ? v : 1.0)"),
    ("clouds.glsl", "float v = dreamSunVisibility(fragPos, n);"),
    ("clouds.glsl", "bool sunMap = dreamShadowMapIsSun();"),
    ("clouds.glsl",
     "+ max(dot(n, uMoonDirection.xyz), 0.0) * uMoonDirection.w * uMoonColor.rgb * (sunMap ? 1.0 : v);"),
    ("clouds.glsl", "sunMask = 1.0 - uCloudParams.z * dreamCloudCover(onPlane.xz);"),
    ("pointLights.glsl", "float s = d2 / (r * r);"),
    ("pointLights.glsl", "float f = dreamPointWindow(s);"),
    ("pointLights.glsl", "float w = clamp(1.0 - s * s, 0.0, 1.0);"),
    ("pointLights.glsl", "return PointPeak * w * w / (1.0 + PointCore * s);"),
    ("pointLights.glsl", "const float PointPeak = 1.27;"),
    ("pointLights.glsl", "const float PointCore = 8.0;"),
    ("pointLights.glsl", "sum += uPointLightColor[i].rgb * (f * (0.25 + 0.75 * lambert)) * visibility;"),
    ("actorSurface.glsl", 'return min(base * mix(uItemTintPrimary, uItemTintAccent, trim), vec3(0.42));'),
    ("actorSurface.glsl", 'float oD = mix(0.45, 1.0, o);'),
    ("actorSurface.glsl", 'vec3 body = a * (1.0 - 0.90 * m);'),
    ("actorSurface.glsl", 'float edge = max(1.0 - max(facing, 0.0), 0.0);'),
    ("actorSurface.glsl", 'float cloth = smoothstep(0.84, 0.94, r) * (1.0 - m);'),
    ("actorSurface.glsl", 'lit += 0.60 * cloth * a * edge * edge * light;'),
    ("actorSurface.glsl", 'float w = 0.12 + 0.90 * r;'),
    ("actorSurface.glsl", 'float up = smoothstep(-w, w, reflect(-v, n).y - 0.15);'),
    ("actorSurface.glsl", 'vec3 mirror = mix(uAmbientGround.rgb * 0.45, uAmbientSky.rgb * mix(0.80, 1.10, m), up) * uLightingParams.z * o + direct * 0.55 * oD;'),
    ("actorSurface.glsl", 'vec3 fres = f0 + (max(vec3(1.0 - r), f0) - f0) * pow(edge, 5.0);'),
    ("actorSurface.glsl", 'lit += mirror * fres / max(uLightingParams.x, 1.0);'),
    ("actorSurface.glsl", 'vec3 lobes = dreamEquipLobe(n, v, uSunDirection.xyz, shin, f0) * uSunDirection.w * uSunColor.rgb * (mapIsSun ? mapV : 1.0);'),
    ("actorSurface.glsl", 'lobes += dreamEquipLobe(n, v, uMoonDirection.xyz, shin, f0) * uMoonDirection.w * uMoonColor.rgb * (mapIsSun ? 1.0 : mapV);'),
    ("actorSurface.glsl", 'lit += lobes * 0.30 * oD;'),
    ("actorSurface.glsl", 'vec3 rimColour = uAmbientSky.rgb * mix(vec3(1.0), a * 2.4, m) * (0.06 + 0.70 * m * (1.0 - r));'),
    ("actorSurface.glsl", 'lit += (rimColour + uAmbientSky.rgb * uLightingParams.z * 0.10 + moon * 1.10) * edge * edge * edge * o;'),
    ("postTone.glsl", "const float DreamToneKnee = 0.80;"),
    ("postTone.glsl", "float mapped = DreamToneKnee + (DreamToneHead * (t / (t + DreamToneHead)));"),
    ("postTone.glsl", "const float DreamShadowNeutraliseEdge = 0.08;"),
    ("postTone.glsl", "float w = (1.0 - smoothstep(0.0, DreamShadowNeutraliseEdge, m)) * clamp(strength, 0.0, 1.0);"),
    ("surface.glsl", "const float EquipMinRoughness = 0.18;"),
    ("surface.glsl", "const float EquipMaxShininess = 512.0;"),
    ("surface.glsl", "float spec = pow(max(dot(n, h), 0.0), shininess) * ((shininess + 8.0) * EquipLobeNormalisation);"),
    ("surface.glsl", "return clamp(2.0 / (a * a * a * a) - 2.0, 2.0, EquipMaxShininess);"),
    ("surface.glsl", "return mix(vec3(0.04), albedo * 2.2, metallic);"),
    ("pointLights.glsl", "float lambert = max(dot(n, toLight * inversesqrt(max(d2, 1e-4))), 0.0);"),
    ("enemyFragment.glsl", "const float ActorRimPower = 2.0;"),
)

# The header's own spelling of the same contract, as it appears in the docstring above (math notation, not GLSL).
HEADER_FRAGMENTS = (
    "G    = ambient(n)*ambientScale + (directShaded(n,p) + points(n,p)) * 0.75",
    "out  = clamp(max(albedo*G, albedo*floor) * exposure + emissive, 0, 1)",
    "ambient(n) = mix(ambientGround, ambientSky, n.y*0.5 + 0.5)",
    "directShaded(n,p) = max(dot(n,sunDir),0)*sunI*sunCol*sunMask*sunV",
    "+ max(dot(n,moonDir),0)*moonI*moonCol*moonV",
    "s = d^2/r^2 ; f = 1.27 * clamp(1-s^2,0,1)^2 / (1 + 8*s)",
    "contribution = colour * f * (0.25 + 0.75*max(dot(n,l),0)) * lightV",
)


def _shader_dir():
    import pathlib
    return pathlib.Path(__file__).resolve().parents[2] / "dream" / "shaders"


def check_contract_against_shaders(shader_dir=None, doc: str | None = None) -> int:
    """FAILS (AssertionError, listing every divergence) when the shaders and this header disagree. Returns the
    number of contract lines checked. `shader_dir` and `doc` are injectable so the self-test can prove it fails."""
    root = shader_dir if shader_dir is not None else _shader_dir()
    doc = __doc__ if doc is None else doc
    problems = []
    cache = {}

    def source(name):
        if name not in cache:
            cache[name] = " ".join((root / name).read_text(encoding="utf-8").replace("\r", "").split())
        return cache[name]

    for name, line in CONTRACT:
        if " ".join(line.split()) not in source(name):
            problems.append(f"{name}: the contract line is no longer in the shader: {line}")
    for fragment in HEADER_FRAGMENTS:
        if " ".join(fragment.split()) not in " ".join(doc.split()):
            problems.append(f"the header no longer states: {fragment}")

    # The constants this module restates by value.
    scale = float(next(l for n, l in CONTRACT if "ActorDirectScale = " in l).split("=")[1].strip(" ;"))
    if scale != ACTOR_DIRECT_SCALE:
        problems.append(f"ACTOR_DIRECT_SCALE {ACTOR_DIRECT_SCALE} != the shader's {scale}")
    # The moon term carries the map visibility when the moon dominates: exactly one moon term, with the (sunMap ? 1.0 : v)
    # select and no bare moon term left, and the sun term carries the opposite select.
    shaded = source("clouds.glsl")
    bare_moon = "uMoonColor.rgb;"
    moon_term = "uMoonColor.rgb * (sunMap ? 1.0 : v);"
    if shaded.count(moon_term) != 1 or shaded.count(bare_moon) != 0:
        problems.append("clouds.glsl: the moon term of dreamDirectShaded no longer carries the map visibility (dreamSunVisibility)")
    if shaded.count("sunMask * (sunMap ? v : 1.0)") != 1:
        problems.append("clouds.glsl: the sun term of dreamDirectShaded no longer carries the map visibility (dreamSunVisibility)")
    if problems:
        raise AssertionError("enginelook.py has diverged from the shaders:\n  " + "\n  ".join(problems))
    return len(CONTRACT) + len(HEADER_FRAGMENTS)


# --------------------------------------------------------------------------- self-test


def _selftest() -> None:
    env = night_env(22.0)
    moon = env.directionals[0]
    assert abs(night_moon_intensity() - 0.0749) < 5e-4, night_moon_intensity()
    assert abs(env.floor - 0.0245) < 1e-9, env.floor
    assert env.ambient_scale == 1.5 and env.exposure == 1.0
    print(f"night 22:00  moon dir {tuple(round(float(x), 4) for x in moon.direction)} "
          f"intensity {night_moon_intensity():.4f} (expected 0.0749)  floor {env.floor:.4f} (spec 0.0245)")

    # ambient endpoints: a straight-up normal gets the sky, a straight-down one the ground
    n = np.array([[0.0, 1.0, 0.0], [0.0, -1.0, 0.0], [1.0, 0.0, 0.0]])
    amb = ambient_term(n, env)
    assert np.allclose(amb[0], NIGHT_AMBIENT_SKY) and np.allclose(amb[1], NIGHT_AMBIENT_GROUND)
    assert np.allclose(amb[2], 0.5 * (_v(NIGHT_AMBIENT_SKY) + _v(NIGHT_AMBIENT_GROUND)))

    # the point window: 1 at the centre, 0 at and past the radius, and the hand-worked value at d = 1.5
    p = np.zeros((1, 3))
    for d in (0.5, 2.0, BRAZIER_RADIUS, BRAZIER_RADIUS * 2):
        sd = (d / BRAZIER_RADIUS) ** 2
        want = POINT_PEAK * max(1.0 - sd * sd, 0.0) ** 2 / (1.0 + POINT_CORE * sd)   # lambert 1: the whole window, no wrap term
        e = env.with_points(PointLight((0.0, 0.0, d), BRAZIER_RADIUS, (1.0, 1.0, 1.0)))
        got = float(point_term(np.array([[0.0, 0.0, 1.0]]), p, e)[0, 0])
        assert abs(got - want) < 1e-9, (d, got, want)
        assert (d < BRAZIER_RADIUS) == (want > 0.0)
    s = (1.5 / BRAZIER_RADIUS) ** 2
    f = POINT_PEAK * (1 - s * s) ** 2 / (1 + POINT_CORE * s)
    e = env.with_points(brazier((0.0, 0.0, 1.5)))
    facing = float(point_term(np.array([[0.0, 0.0, 1.0]]), p, e)[0, 0])
    away = float(point_term(np.array([[0.0, 0.0, -1.0]]), p, e)[0, 0])
    assert abs(facing - BRAZIER_COLOUR[0] * f) < 1e-9
    assert abs(away - BRAZIER_COLOUR[0] * f * 0.25) < 1e-9
    print(f"brazier at 1.5 units: window f {f:.4f}, red gain facing {facing * ACTOR_DIRECT_SCALE:.4f} "
          f"vs away {away * ACTOR_DIRECT_SCALE:.4f} -> {facing / away:.2f}x on N.L alone")

    # the floor really is a floor, and emissive bypasses nothing but the gain
    dark = Env((0.0,) * 3, (0.0,) * 3, 1.0, 0.0245, 1.0)
    a = np.array([[0.4, 0.4, 0.4]])
    assert np.allclose(actor_rgb(a, n[:1], p, dark), a * 0.0245)
    assert np.allclose(actor_rgb(a, n[:1], p, dark, np.array([[0.1, 0.0, 0.0]])),
                       a * 0.0245 + np.array([[0.1, 0.0, 0.0]]))
    toward_light = np.array([[0.0, 0.0, 1.0]])
    assert float(gain(toward_light, p, e)[0, 0]) > 2.0, "the brazier at 1.5 units should overdrive a pale texel"
    assert float(actor_rgb(np.array([[1.0, 1.0, 1.0]]), toward_light, p, e)[0, 0]) == 1.0, "no clamp at 1"
    print("transfer function: ambient endpoints, point window, floor, emissive and the clamp all exact")

    # the rasteriser on two plates, one facing the light and one away: a bimodal value histogram by construction
    def plate(c, nrm):
        q = np.array([[-0.3, 0.0, 0.0], [0.3, 0.0, 0.0], [0.3, 0.6, 0.0], [-0.3, 0.6, 0.0]]) + _v(c)
        return Surface(q, np.tile(_unit(nrm), (4, 1)), np.tile(np.array([0.5, 0.5, 0.5]), (4, 1)),
                       np.array([[0, 1, 2], [0, 2, 3]]))
    right, up, toward = camera_basis()
    lit = m3_env()
    one = rasterise([plate((-0.35, 0.0, 0.0), right + toward)], lit)
    two = rasterise([plate((-0.35, 0.0, 0.0), right + toward), plate((0.35, 0.0, 0.0), -right + toward)], lit)
    assert two["spread"] > one["spread"] * 3, (one["spread"], two["spread"])
    print(f"rasteriser: one lit plate spreads {one['spread']:.4f}; adding a plate turned away from the light "
          f"spreads {two['spread']:.4f} over {two['pixels']} px")
    again = rasterise([plate((-0.35, 0.0, 0.0), right + toward), plate((0.35, 0.0, 0.0), -right + toward)], lit)
    assert again["spread"] == two["spread"], "rasteriser is not deterministic"

    # the visibility multiplicands: a point light's term scales EXACTLY by its visibility, and the sun's by its shade;
    # the dominant light's term carries the map visibility: sunMask*sunV on the sun, moonV on the moon
    pt = np.zeros((1, 3))
    up = np.array([[0.0, 1.0, 0.0]])
    lit_light = PointLight((0.0, 1.0, 2.0), BRAZIER_RADIUS, (1.0, 0.7, 0.4))
    shadowed = PointLight(lit_light.position, lit_light.radius, lit_light.colour, 0.25)
    base = point_term(up, pt, Env((0,) * 3, (0,) * 3, 1.0, 0.0, 1.0, (), (lit_light,)))
    quarter = point_term(up, pt, Env((0,) * 3, (0,) * 3, 1.0, 0.0, 1.0, (), (shadowed,)))
    assert np.allclose(quarter, base * 0.25) and float(base[0, 0]) > 0.0
    dark = point_term(up, pt, Env((0,) * 3, (0,) * 3, 1.0, 0.0, 1.0, (), (PointLight(lit_light.position, lit_light.radius, lit_light.colour, 0.0),)))
    assert np.allclose(dark, 0.0), "a fully shadowed light must contribute nothing"
    sun = Directional((0.0, 1.0, 0.0), (1.0, 1.0, 1.0), sun_shade(cloud_cover=0.5, cloud_strength=0.6, visibility=0.5))
    moon = Directional((0.0, 1.0, 0.0), (0.2, 0.3, 0.5))
    assert abs(sun.shade - 0.7 * 0.5) < 1e-12
    both = direct_term(up, Env((0,) * 3, (0,) * 3, 1.0, 0.0, 1.0, (sun, moon), ()))
    assert np.allclose(both[0], np.array([1.0, 1.0, 1.0]) * 0.35 + np.array([0.2, 0.3, 0.5])), both
    assert np.allclose(direct_term(up, Env((0,) * 3, (0,) * 3, 1.0, 0.0, 1.0, (Directional(sun.direction, sun.colour),), ())),
                       [[1.0, 1.0, 1.0]]), "shade defaults to 1.0: the engine contract"
    print("visibility: point lights scale exactly by lightV, the sun by sunMask*sunV, the moon by moonV")

    # the header, this module and the shaders agree - and the check really fails when they do not
    checked = check_contract_against_shaders()
    print(f"contract: {checked} lines match the shaders in {_shader_dir()}")
    import pathlib
    import tempfile
    with tempfile.TemporaryDirectory() as tmp:
        tmp = pathlib.Path(tmp)
        for name in {n for n, _ in CONTRACT}:
            text = (_shader_dir() / name).read_text(encoding="utf-8")
            if name == "clouds.glsl":
                text = text.replace("* sunMask * (sunMap ? v : 1.0)", "* sunMask")
            (tmp / name).write_text(text, encoding="utf-8")
        try:
            check_contract_against_shaders(tmp)
        except AssertionError as e:
            assert "dreamSunVisibility" in str(e), e
        else:
            raise SystemExit("the contract check did not fail on a shader that dropped the sun visibility")
        (tmp / "clouds.glsl").write_text(
            (_shader_dir() / "clouds.glsl").read_text(encoding="utf-8").replace(" * (sunMap ? 1.0 : v);", ";"), encoding="utf-8")
        try:
            check_contract_against_shaders(tmp)
        except AssertionError as e:
            assert "moon term" in str(e), e
        else:
            raise SystemExit("the contract check did not fail on a shader that dropped the moon visibility")
        try:
            check_contract_against_shaders(doc=__doc__.replace("sunMask*sunV", "sunMask"))
        except AssertionError:
            pass
        else:
            raise SystemExit("the contract check did not fail on a header that dropped the sun visibility")
    print("contract: the check fails when a shader or the header loses a term")
    print("PASS enginelook self-test")


if __name__ == "__main__":
    _selftest()
