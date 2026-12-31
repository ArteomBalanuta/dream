"""Helpers for figures made of rigid parts: lofts, plates, baked materials, atlas and clip encoding.

A copy of what other generators take from gen_char_player.py, unchanged, without the old player itself.
Its caller has tools/ui-assets on sys.path.
"""
from __future__ import annotations

import io
import math

import numpy as np
from PIL import Image

import charforge as C
import gltfwrite as G
import isoforge as I
import uiart as U

U_PER_M = 16.0
TAU = math.tau

# The figure is authored in u (16 u = 1 m) and EXPORTED in the engine's blocky-character units, not metres:
# PlayerModelAssetDefinition normalises by height, so the absolute size is free, but whatever the player holds
# rides in the model's own units - HeldWeaponRenderer puts the fist at (+-0.2, -0.9) in the arm's frame and
# draws the weapon at the blocky's proportions. The blocky is 2.7 tall with a 1.0 arm; a figure exported at
# 0.088 units per u is 2.7 tall with its hand at -0.9, so a held axe lands in the hand. Measured in-game
# before this: authored in metres, the axe floated a hand-width off the fist.
UNITS_PER_U = 0.088
ARM_OFFSET_U = 0.2 / UNITS_PER_U   # the grip sits 0.2 units outboard of the arm node (see arm_node_x below)

# Palette keys -> bake materials. grim.* where the palette has the material; the figure's value structure
# (a dark cold cloak against cool steel and pale bone) needs a few that it does not, so they live here:
# (hex, rough, f0, sat_cap, bare hex for worn-through edges or None).
CUSTOM = {
    "cloth.red": ("#5A1E1A", 0.90, 0.030, 0.40, None),       # the one saturated thing, as in the target
    "steel.cool": ("#5C6475", 0.50, 0.050, 0.26, "#7E869A"),
    "cloth.cold": ("#161A28", 0.92, 0.030, 0.28, None),
    # The breeches (was #1E2024): near-black, so the pale tunic over them is the figure's value contrast (see
    # cloth.tunic). Warm on purpose: a cool near-black such as #0D0F12 quantises into the palette gate's
    # forbidden cyan band (1367 texels) where this one makes none.
    "cloth.ash.cold": ("#101010", 0.94, 0.028, 0.24, None),
    # The traveller's tunic, sleeves and collar: dirty oatmeal, a soiled greige, the pale element of a figure that
    # no longer has steel to carry its value range. It is NOT a bright linen. It was #9E9A8C (value 0.62) and
    # that read as a lab coat: the atlas is lifted 3x (ALBEDO_LIFT) and the shader then multiplies by a gain of up
    # to ~2.2 near a brazier with no tonemap, so a texel above linear 0.153 (sRGB #6E) before the lift is
    # fully clipped at the peak, and #9E9A8C clipped 12% of the tunic at azimuth 35 and 31% at 145 (it is the 1.0000
    # p90 at 145). The hex is now chosen so the lit tunic stays under 1.0 at the strongest light, which is what
    # check_char.py's clipping gate enforces; the value contrast against the near-black breeches is what keeps the
    # figure legible, and it is a mid value, not a white one. Muted and warm (saturation ~0.17), never a clean white.
    "cloth.tunic": ("#645E4F", 0.92, 0.030, 0.22, None),
    # Boot leather and belt, darkened from grim.leather #241C16: the dark end of the histogram is as much a
    # part of the spread as the light end, and the boots are the figure's largest dark area.
    "leather.dark": ("#0F0F0E", 0.84, 0.035, 0.26, None),
    # The eye sockets' own surface. It is NOT baked into the atlas (it rides its own emissive material), but
    # bake_material has to answer for it anyway: the preview sheet renders every part build_parts returns.
    "ember.eye": ("#160A06", 0.95, 0.025, 0.30, None),
}
MATERIALS = {
    "bone": "grim.bone",
    "flesh.grey": "grim.flesh.grey",
}


def bake_material(key: str):
    if key in CUSTOM:
        hexv, rough, f0, cap, bare = CUSTOM[key]
        return I.IsoMat(tuple(C._lin(hexv)), (f0,) * 3, rough, tuple(C._lin(bare)) if bare else None,
                        (0.22,) * 3 if bare else None, 1.0 if bare else 0.5, None, cap)
    return C.GRIM_MATS[MATERIALS[key]]


# The palette above is authored for a renderer that bakes light. The engine does not: enemyFragment lights an
# actor as (ambient * scale + direct * 0.75) * baseColor, then multiplies by exposure, with no GGX, no
# shadowing and no tonemap - strictly linear in albedo. Dark albedo in, dark pixels out.
#
# MEASURED in-game on the isometric view: iron.black at linear 0.0085 rendered to a mean sRGB luma of 0.175,
# so the engine's whole gain is about 3.0x. The grass beside it measured 0.218, which the actor has to beat or
# it reads as a hole rather than a figure.
#
# This is a render-target correction, not an art change: the authored hexes stay the art direction and the
# preview sheet keeps using them unlifted, since isoforge does bake its own light. The lift is applied exactly
# once, in encode_atlas(), to the linear albedo of the baked atlas.
ALBEDO_LIFT = 3.0
ATLAS_SIZE = 512
UNWRAP_AXIS = (0.0, 0.0, 1.0)   # a loft is built along iso z, so project around z, not around the longest extent
EMISSIVE_KEYS = ("ember.eye",)

PELVIS_Y = 0.92                      # hip height in m; the legs reach exactly this far down
PELVIS_U = PELVIS_Y * U_PER_M        # 14.72


def loft(rings, sides: int = 10) -> I.Mesh:
    """A closed solid through elliptical rings, bottom to top. ring = (z, rx, ry, cx, cy) in u. Few sides keep
    the facets (isoforge welds normals only across creases under 35 degrees, so 8 sides stays faceted).
    The two ends are closed with flat caps on their own vertices."""
    R = np.asarray(rings, dtype=np.float64)
    th = np.linspace(0.0, TAU, sides + 1)
    x = R[:, 3:4] + R[:, 1:2] * np.cos(th)[None, :]
    y = R[:, 4:5] + R[:, 2:3] * np.sin(th)[None, :]
    z = np.broadcast_to(R[:, 0:1], x.shape)
    P = np.stack((x, y, z), axis=-1)
    uv = np.stack((np.broadcast_to(th[None, :] / TAU, x.shape), z), axis=-1)
    out = I.grid(P, uv)
    for end, sgn in ((0, -1.0), (len(R) - 1, 1.0)):
        ring = P[end, :sides]
        centre = np.array((R[end, 3], R[end, 4], R[end, 0]))
        cap_v = np.vstack((ring, centre[None, :]))
        ii = np.arange(sides)
        cf = np.stack((ii, (ii + 1) % sides, np.full(sides, sides)), axis=1)
        cf = I._orient_outward(cap_v, cf, centre - np.array((0.0, 0.0, sgn)))
        cn = np.broadcast_to(np.array((0.0, 0.0, sgn)), cap_v.shape)
        out = out.merge(I.Mesh(cap_v, cf, cn, np.zeros((len(cap_v), 2), dtype=np.float32)))
    return out


# Radial schedule for a plate's broad faces, outermost first (1.0 = the outline, 0.0 = the centre, implicit).
# Not uniform, and that is the point. bake_albedo evaluates occlusion and curvature PER VERTEX and interpolates
# them across the triangle. A plate's outline vertices are shared with its rim and its underside, so their
# welded normal tilts outward and the plate's own rim occludes them: those vertices are legitimately dark. With
# evenly spaced rings that darkness interpolates across most of the face - at two rings it covers three quarters
# of the AREA. Crowding the first ring in to 0.9 of the outline confines it to the outer 19% and leaves the rest
# of the face at the occlusion it actually has, which for an up-facing plate in clear air is about 0.9.
# MEASURED: evenly spaced, the pauldron's top baked at a linear albedo of 0.27; on this schedule, 0.44.
PLATE_RINGS = (1.0, 0.50)


def _disc(o: np.ndarray, c: np.ndarray, z: float, rings: int):
    """One face of a plate: concentric copies of the outline shrinking to a centre vertex, triangulated.
    `rings` is how many of PLATE_RINGS to use (the centre vertex is always added)."""
    cols = [c + (o - c) * k for k in PLATE_RINGS[:rings]]
    pts = np.vstack([np.column_stack((v, np.full(len(v), z))) for v in cols]
                    + [np.array([[c[0], c[1], z]])])
    n = len(o)
    f = []
    for r in range(rings - 1):
        a0, b0 = r * n, (r + 1) * n
        for k in range(n):
            k2 = (k + 1) % n
            f += [(a0 + k, a0 + k2, b0 + k2), (a0 + k, b0 + k2, b0 + k)]
    last, centre = (rings - 1) * n, rings * n
    f += [(last + k, last + (k + 1) % n, centre) for k in range(n)]
    return pts, f


def plate(outline, thick: float, taper: float = 0.70, rings: int | None = None,
          bevel: float = 0.0, bevel_drop: float = 1.0) -> I.Mesh:
    """A flat slab: the convex polygon `outline` ((x, y) in u, in order) at z = +thick/2, and the same polygon
    shrunk about its centroid by `taper` at z = -thick/2, closed by a rim.

    Flat-faceted, and that is the entire point. The top is ONE plane however many triangles it takes, so every
    pixel of it falls in the same N.L bucket: a plate puts a SPIKE in the figure's lambert histogram where a
    6-12 sided elliptical loft puts a smooth ramp, and p90-p10 of the rendered value is a histogram statistic.
    MEASURED: the figure's lambert histogram before the plates was 64% at N.L < 0.1 and a flat 4-6% smear
    across every bucket above it; the spread that produced was 0.2901 against M3's floor of 0.50.

    `taper` under 1 tucks the underside in, so the plate overhangs what it is mounted on. The engine has no
    shadowing, so an undercut is not a shadow - it is a surface whose normal points down and inward, which
    takes the point light's 0.25 wrap term alone and nothing else. That is the dark half of the histogram.

    `bevel` (a fraction of the half-extent) puts a narrow secondary facet around the outer rim, dropped by
    `bevel_drop` of the thickness, so the broad face stops short of the outline and a chamfer carries the edge
    down and outward. That is a SILHOUETTE fix, not a lighting one: a broad pale slab with square corners reads
    as a crate at this camera distance rather than as plate. It deliberately does NOT round the face - the
    coplanar face is what earns M3 - it only takes a strip off its edge and gives that strip its own N.L bucket,
    which lands in the dark half. Applied to the big shoulder plates only, where the box-read showed.

    `bevel_drop` is how far down the chamfer ring sits, as a fraction of the thickness from the broad face. It
    has to be STEEP and the measurement says so: a shallow chamfer (0.45) faces down-and-outward at about 39
    degrees, which still catches enough light to render mid-grey, and mid-grey pixels dilute both tails - that
    setting cost 0.038 of M3. At 1.0 the chamfer runs the full thickness, reads at about 61 degrees, and falls
    into the wrap term with the rest of the dark half; the measured cost is 0.016."""
    o = np.asarray(outline, dtype=np.float64)
    if len(o) < 3:
        raise ValueError("a plate needs at least three outline points")
    n = len(o)
    c = o.mean(axis=0)
    rings = len(PLATE_RINGS) if rings is None else rings
    face = c + (o - c) * (1.0 - bevel) if bevel > 0.0 else o
    tv, tf = _disc(face, c, thick * 0.5, rings)
    bv, bf = _disc(c + (o - c) * taper, c, -thick * 0.5, rings)
    v = np.vstack((tv, bv))
    off = len(tv)
    chamfer = []
    if bevel > 0.0:
        # one ring on the outline itself, between the broad face and the rim
        ring = len(v)
        v = np.vstack((v, np.column_stack((o, np.full(n, thick * (0.5 - bevel_drop))))))
        for k in range(n):
            a, b = k, (k + 1) % n
            chamfer += [(a, ring + a, ring + b), (a, ring + b, b)]
        off_rim = ring   # the rim now starts from the chamfer ring, not from the broad face
    else:
        off_rim = 0
    # Triangle ORDER matters and is load-bearing. A slab's thin axis makes charforge project it planar, and a
    # planar projection maps the two broad faces onto the SAME atlas rectangle; bake_albedo resolves an overlap
    # by letting the last triangle win. So the underside goes first, then the rim, then the top: the face the
    # camera actually sees is the one that owns the texels. MEASURED with the order the other way round: the
    # pauldron baked at a linear albedo of 0.08 (its own shaded underside) instead of 0.45.
    f = [(a + off, b + off, d + off) for a, b, d in bf]
    for k in range(n):                              # the rim, between the outermost top ring and the underside
        a, b = off_rim + k, off_rim + (k + 1) % n
        f += [(a, off + k, off + (k + 1) % n), (a, off + (k + 1) % n, b)]
    f += chamfer
    f += list(tf)
    f = np.array(f, dtype=np.int32)
    return I.Mesh(v, I._orient_outward(v, f, np.array((c[0], c[1], 0.0))))


def _oct(hx: float, hy: float, cut: float = 0.34, front: float = 1.0, taper_x: float = 1.0):
    """A chamfered rectangle 2hx by 2hy with its corners cut by `cut` of the half-extent: eight points, convex,
    in order. `front` scales the +y half (a trapezoid), `taper_x` the +y end's width."""
    cx, cy = hx * cut, hy * cut
    fy, fx = hy * front, hx * taper_x
    return [(-hx + cx, -hy), (hx - cx, -hy), (hx, -hy + cy), (fx, fy - cy),
            (fx - cx, fy), (-fx + cx, fy), (-fx, fy - cy), (-hx, -hy + cy)]


def unwrap_axes(meshes):
    """One projection spec per part for charforge.unwrap_split: iso z for a loft, which is the axis it was
    built along, and an explicit planar unwrap for a flat-faceted plate. Forcing a cylinder about z on a
    horizontal plate would collapse its rectangle to the slab's thickness, a couple of texels tall; letting PCA
    choose leaves it one authoring tweak away from flipping to a cylinder about its own long axis, which is the
    one projection the seam splitter cannot fully open."""
    return ["planar" if m.n is None else UNWRAP_AXIS for m in meshes]


def split_parts(parts):
    """(baked, emissive): the parts that go in the albedo atlas, and the ones that ride their own flat emissive
    material. Keeps build_parts a single list, so the preview sheet still sees the whole figure."""
    baked = [p for p in parts if p[2] not in EMISSIVE_KEYS]
    emissive = [p for p in parts if p[2] in EMISSIVE_KEYS]
    return baked, emissive


def _render_arrays(mesh: I.Mesh, uv_in: np.ndarray):
    """isoforge Mesh in u -> glTF (positions, normals, uvs, indices) in metres, Y up (from iso Z up).

    Every mesh from loft() carries vertex normals; a mesh with n=None is flat-shaded, so its faces are
    unwelded and each corner takes its face normal (and its own uv)."""
    v = np.asarray(mesh.v, dtype=np.float64)
    f = np.asarray(mesh.f, dtype=np.int64)
    uv = np.asarray(uv_in, dtype=np.float64)
    if mesh.n is None:
        tri = v[f]
        fn = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
        fn = fn / np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12)
        pos, nrm = tri.reshape(-1, 3), np.repeat(fn, 3, axis=0)
        uv = uv[f].reshape(-1, 2)
        idx = np.arange(len(pos), dtype=np.uint32).reshape(-1, 3)
    else:
        pos, nrm, idx = v, np.asarray(mesh.n, dtype=np.float64), f.astype(np.uint32)
    # iso (x, y, z) -> glTF (x, z, y): handedness kept, iso +Y (forward) lands on glTF +Z
    pos = np.stack((pos[:, 0], pos[:, 2], pos[:, 1]), axis=1) * UNITS_PER_U
    nrm = np.stack((nrm[:, 0], nrm[:, 2], nrm[:, 1]), axis=1)
    return (pos.astype(np.float32), nrm.astype(np.float32),
            np.ascontiguousarray(uv, dtype=np.float32), np.ascontiguousarray(idx))


def quat_x(deg: float) -> tuple:
    a = math.radians(deg) * 0.5
    return (math.sin(a), 0.0, 0.0, math.cos(a))


def encode_atlas(atlas_rgba: np.ndarray, lift: float = ALBEDO_LIFT):
    """Baked sRGB atlas -> (PNG bytes, baseColorFactor scale).

    What the engine does with a texture, VERIFIED in code: TextureDecoder.UploadTexture2D uploads plain
    PixelInternalFormat.Rgba (no sRGB internal format) and enemyFragment multiplies baseColorFactor by the
    raw sample, so the texel bytes ARE linear albedo in the shader - the same space the old flat
    baseColorFactor lived in. So this does not write sRGB bytes:
      1. decode the baked atlas to linear albedo,
      2. apply the engine lift ONCE (the factor path no longer carries it: the single material's factor is the
         texture's scale, not a colour),
      3. store linear / scale in the bytes and put `scale` in baseColorFactor, so the 8 bits span the actual
         range of the figure instead of 0..1 (dark iron would otherwise get 6 levels).
    A glTF viewer that treats the texture as sRGB shows this brighter than the engine does; the engine is the
    target."""
    cov = atlas_rgba[..., 3] > 0
    lin = U.srgb_to_linear(atlas_rgba[..., :3].astype(np.float32) / 255.0).astype(np.float64) * lift
    top = float(lin[cov].max())
    scale = min(1.0, math.ceil(top * 200.0) / 200.0)
    enc = np.zeros(atlas_rgba.shape, dtype=np.uint8)
    enc[..., :3] = np.round(np.clip(lin / scale, 0.0, 1.0) * 255.0).astype(np.uint8)
    enc[..., 3] = 255
    buf = io.BytesIO()
    Image.fromarray(enc, "RGBA").save(buf, format="PNG", compress_level=9)
    return buf.getvalue(), scale, enc


def _clip(name, t, rot=None, trs=None, index=None) -> G.GltfAnimation:
    t = np.asarray(t, dtype=np.float32)
    rotations = {index[n]: (t, np.array(q, dtype=np.float32)) for n, q in (rot or {}).items()}
    translations = {index[n]: (t, np.array(v, dtype=np.float32)) for n, v in (trs or {}).items()}
    return G.GltfAnimation(name=name, rotations=rotations, translations=translations)
