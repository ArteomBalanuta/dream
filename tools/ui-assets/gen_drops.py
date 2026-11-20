"""Ground drops: one original model per item category (25 categories + a sack fallback) and one shared rarity ring, as rigid
glTF with a baked albedo atlas. Every item that falls to the ground is drawn with one of these, scaled, with the ring under it.

    python tools/ui-assets/gen_drops.py [out_root] [--only a,b] [--preview]

Writes <out_root>/<stem>.glb and <out_root>/drops.json (default out_root: dream/animations/drops/). The manifest is NOT a
dream.ground/1 family (GroundAssetSet would load it as scenery): its schema is dream.drops/1, one entry per mesh in STEMS order
with the ring last, radius and height in world units, triangles, bytes and the per-channel maximum of the effective albedo.
--preview writes previews/drops.png (a review sheet, not a shipped asset) for the default root, else <out_root>/preview.png.

The container and the bake are groundkit's (class "item", layer "cover", 128 px atlas, ground albedo encoding at gain 1.5,
material "ground.baked", one node named after the stem, no emissive, no contact disc). Every mesh is authored in u (16 u = 1 m,
isoforge's z-up) and lies FLAT on z = 0, so that it reads from the iso camera: strong silhouette first, then the secondary detail.
Palette: blackened iron (a little rust), old wood, umber leather, ash cloth, bone; the heal potion is dark wine, the mana potion
slate-blue glass. Every albedo channel stays under 0.40. The ring is a flat bone-grey annulus lifted 0.004 wu, neutral, under 0.22.
"""
from __future__ import annotations

import dataclasses
import importlib
import json
import math
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

GP = importlib.import_module("gen_props")   # by name: check_sources.py allows tools to import only a fixed set of siblings
K = importlib.import_module("groundkit")
import isoforge as I  # noqa: E402
import uiart as U  # noqa: E402
Part = GP.Part

TAU = math.tau
SCHEMA = "dream.drops/1"
GENERATOR = "tools/ui-assets/gen_drops.py"
DROPS_ROOT = HERE.parents[1] / "dream" / "animations" / "drops"
MANIFEST = "drops.json"
# the order is the C# enum GroundDropModel's, pinned by GroundDropCatalog.FileStems; the ring is the shared tint disc
STEMS = ("blade", "dagger", "axe", "mace", "hammer", "spear", "bow", "staff", "lantern", "torch", "buckler", "kite_shield", "helm",
         "crown", "chest", "gloves", "boots", "legs", "cloak", "wings", "amulet", "ring", "wisp_jar", "potion_heal", "potion_mana",
         "sack")
RING_STEM = "rarity_ring"
ALL_STEMS = STEMS + (RING_STEM,)
RING_OUTER_WU, RING_INNER_WU, RING_LIFT_WU = 0.45, 0.36, 0.004
U_PER_WU = 1.0 / GP.WORLD_UNITS_PER_U
FAMILY = "drops"
CLS, LAYER, ATLAS = "item", "cover", 128
# per drop: triangles, bytes; for the family: bytes. The item class budget (600 triangles) is for ground clutter; a drop is the one
# thing on screen the player is looking for, so it may spend more (and is the only cover asset that does).
BUDGET = dict(tris_max=900, bytes_max=40_000, atlas=128, family_bytes_max=1_200_000)

# ---------------------------------------------------------------------------------------------- materials
M = GP.M
IRON = GP.IRON
IRON_OLD = GP.IRON_OLD
WOOD = GP.WOOD_OLD
WOOD_DARK = GP.WOOD_DARK
LEATHER = M("#3a2a1f", 0.86, cap=0.30, wear=0.8)             # umber
LEATHER_DARK = M("#2a1f18", 0.86, cap=0.28, wear=0.8)
CLOTH = M("#3b3832", 0.94, cap=0.20, wear=0.5)               # ash
CLOTH_DARK = M("#2a2724", 0.94, cap=0.20, wear=0.5)
BURLAP = GP.BURLAP
ROPE = GP.ROPE
BONE = GP.C.GRIM_MATS["grim.bone.old"]
WINE = M("#34191b", 0.55, cap=0.33, wear=0.2)                # dark wine glass
SLATE = M("#202c36", 0.55, cap=0.30, wear=0.2)               # slate-blue glass
ASH_GLASS = M("#3c3e3f", 0.55, cap=0.08, wear=0.2)            # near neutral: a blue-green cast is a forbidden hue
CORK = M("#4a3b2c", 0.92, cap=0.26, wear=0.5)
RING_GREY = M("#2b2b2a", 0.92, cap=0.03, wear=0.2)           # neutral bone-grey, kept low: albedo_max <= 0.22 after the 1.5 gain
IRON_AGE = (0.30, 0.45, 0.15, 0.05)                          # a little rust, on iron only
PLAIN_AGE = (0.25, 0.45, 0.0, 0.05)
RING_AGE = (0.10, 0.20, 0.0, 0.03)


# ---------------------------------------------------------------------------------------------- mesh helpers
def smooth(m: I.Mesh) -> I.Mesh:
    return m if m.n is not None else I.Mesh(m.v, m.f, I._smooth_normals(m.v, m.f), m.uv, m.tint)


def cat(meshes) -> I.Mesh:
    out = None
    for m in meshes:
        m = smooth(m)
        out = m if out is None else out.merge(m)
    return out


def squash(m: I.Mesh, k) -> I.Mesh:
    """Non-uniform scale (a slumped sack, an oval helm), normals rebuilt."""
    v = m.v.astype(np.float64) * np.asarray(k, dtype=np.float64)
    return I.Mesh(v, m.f.copy(), I._smooth_normals(v, m.f), m.uv, m.tint)


def flat(pts, z0: float, z1: float) -> I.Mesh:
    """A convex (or star-shaped from its first point) polygon given as (x, y), extruded from z0 to z1. Flat shaded."""
    return GP.prism([(x, -y) for x, y in pts], z0, z1).xform((90, 0, 0))


def hrod(a, b, r0, r1=None, sides=6, seg=3.0) -> I.Mesh:
    return I.tube([a, b], [r0, r0 if r1 is None else r1], sides=sides, seg_u=seg)


def blob(rx, ry, rz, at=(0, 0, 0), rot=(0, 0, 0), rows=4, sides=8) -> I.Mesh:
    return importlib.import_module("gen_iso_relics").blob(rx, ry, rz, rows, sides).xform(rot, at)


def bx(cx, cy, cz, w, d, h, rot=(0, 0, 0), chamfer=0.25) -> I.Mesh:
    """A box centred on (cx, cy, cz), turned about its centre."""
    return I.box(w, d, h, chamfer).xform((0, 0, 0), (0, 0, -h / 2)).xform(rot, (cx, cy, cz))


def lathe(profile, sides: int) -> I.Mesh:
    """isoforge.lathe turned half a segment about z: no vertex then sits exactly on the cylinder unwrap's cut (angle 0), where a vertex
    on the cut is mapped to either end of the u range and the triangles around it smear across the whole rectangle (seam_share)."""
    return I.lathe(profile, sides).xform((0, 0, 180.0 / sides))


def disc(r: float, h: float, at=(0, 0, 0), sides: int = 14) -> I.Mesh:
    return lathe([(0.0, 0.0), (r, 0.0), (r, h), (0.0, h)], sides).xform((0, 0, 0), at)


def scrap(name: str, r: float, thick: float = 0.4, n: int = 9) -> I.Mesh:
    """A small irregular dark patch of cloth or leather for a ring or an amulet to lie on."""
    g = U.rng(name)
    ang = np.linspace(0, TAU, n, endpoint=False) + g.uniform(-0.15, 0.15, n)
    rad = r * g.uniform(0.82, 1.0, n)
    return flat([(float(rr * math.cos(a)), float(rr * math.sin(a))) for rr, a in zip(rad, ang)], 0.0, thick)


# The bake peaks over the 0.41 albedo ceiling on the bare-metal wear marks; a drop must stay under 0.40 and not be squashed by the
# cap, so the bare-metal colour is pulled down hard and the base colour a little.
DIM_BASE, DIM_BARE = 0.85, 0.4


def dim(mat, base: float = DIM_BASE, bare: float = DIM_BARE):
    return dataclasses.replace(mat, albedo=tuple(c * base for c in mat.albedo),
                               bare_albedo=None if mat.bare_albedo is None else tuple(c * bare for c in mat.bare_albedo))


def ground(parts: list[Part]) -> list[Part]:
    """Centre on x and y (bounding box) and stand on z = 0."""
    ms = [p.mesh for p in parts if p.mesh is not None]
    v = np.vstack([m.v.astype(np.float64) for m in ms])
    dx, dy, dz = (v[:, 0].min() + v[:, 0].max()) / 2, (v[:, 1].min() + v[:, 1].max()) / 2, v[:, 2].min()
    return [Part(p.mesh.xform((0, 0, 0), (-dx, -dy, -dz)), dim(p.mat), p.emit) for p in parts if p.mesh is not None]


def lay(parts: list[Part], rot=(0, 0, 0)) -> list[Part]:
    """Turn every part about the origin (to lay an upright model on its side, or yaw it) before it is grounded."""
    return [Part(p.mesh.xform(rot), p.mat, p.emit) for p in parts]


# ---------------------------------------------------------------------------------------------- long weapons (~0.70 wu)
def blade():
    blade_ = flat([(-3.2, -1.4), (6.4, -1.3), (9.0, 0.0), (6.4, 1.3), (-3.2, 1.4)], 0.0, 0.55)
    ridge = flat([(-3.0, -0.5), (6.0, -0.3), (8.2, 0.0), (6.0, 0.3), (-3.0, 0.5)], 0.55, 0.95)
    guard = GP.bx(-3.9, 0.0, 0.0, 1.4, 7.0, 1.3, chamfer=0.3)
    grip = hrod((-8.0, 0, 0.7), (-4.5, 0, 0.7), 0.7)
    pommel = blob(1.1, 1.1, 1.0, (-8.7, 0, 0.95), sides=7)
    return [Part(cat([blade_, ridge]), IRON_OLD), Part(cat([guard, pommel]), IRON), Part(grip, LEATHER)]


def spear():
    shaft = hrod((-9.0, 0, 0.6), (5.2, 0, 0.6), 0.6, 0.5, sides=6)
    head = flat([(5.0, -0.7), (7.4, -1.9), (9.4, 0.0), (7.4, 1.9), (5.0, 0.7)], 0.0, 0.5)
    rib = flat([(5.2, -0.25), (7.6, -0.2), (9.0, 0.0), (7.6, 0.2), (5.2, 0.25)], 0.5, 0.8)
    socket = hrod((4.2, 0, 0.7), (6.0, 0, 0.7), 0.95, 0.8, sides=6)
    butt = hrod((-9.0, 0, 0.6), (-8.0, 0, 0.6), 0.85, sides=6)
    tassel = blob(0.9, 0.5, 0.5, (3.4, 0.0, 0.6), sides=6)
    return [Part(shaft, WOOD), Part(cat([head, rib]), IRON_OLD), Part(cat([socket, butt]), IRON), Part(tassel, LEATHER_DARK)]


def bow():
    xs = np.linspace(-8.9, 8.9, 13)
    arc = [(float(x), float(3.4 * (1.0 - (x / 8.9) ** 2) + 0.35 * math.sin(x * 0.6)), 0.6) for x in xs]
    rad = [0.35, 0.5, 0.6, 0.7, 0.75, 0.75, 0.8, 0.75, 0.75, 0.7, 0.6, 0.5, 0.35]
    limb = I.tube(arc, rad, sides=6, seg_u=2.4)
    string = hrod((-8.9, 0.0, 0.8), (8.9, 0.0, 0.8), 0.14, sides=3, seg=6.0)
    grip = hrod((-1.6, 3.4, 0.7), (1.6, 3.4, 0.7), 0.95, sides=6)
    nock_a = blob(0.6, 0.6, 0.5, (-8.9, 0.0, 0.7), sides=6)
    nock_b = blob(0.6, 0.6, 0.5, (8.9, 0.0, 0.7), sides=6)
    return [Part(limb, WOOD), Part(string, CLOTH), Part(cat([grip]), LEATHER), Part(cat([nock_a, nock_b]), BONE)]


def staff():
    shaft = hrod((-9.0, 0, 0.65), (6.2, 0, 0.65), 0.65, 0.55, sides=6)
    ring = I.torus(1.9, 0.42, 5, 16).xform((0, 0, 0), (7.6, 0, 1.0))
    claw_a = hrod((6.0, 0, 0.7), (8.4, 1.9, 0.9), 0.45, 0.3, sides=5)
    claw_b = hrod((6.0, 0, 0.7), (8.4, -1.9, 0.9), 0.45, 0.3, sides=5)
    band_a = hrod((5.3, 0, 0.65), (6.1, 0, 0.65), 0.95, sides=6)
    band_b = hrod((-1.0, 0, 0.65), (-0.5, 0, 0.65), 0.85, sides=6)
    foot = hrod((-9.0, 0, 0.65), (-7.9, 0, 0.65), 0.85, 0.7, sides=6)
    orb = blob(1.0, 1.0, 0.9, (7.6, 0, 0.9), sides=7)
    return [Part(shaft, WOOD), Part(ring, IRON), Part(cat([claw_a, claw_b]), IRON_OLD), Part(cat([band_a, band_b, foot]), IRON), Part(orb, BONE)]


# ---------------------------------------------------------------------------------------------- one-hand weapons, lantern, torch (~0.50 wu)
def dagger():
    blade_ = flat([(-1.0, -1.0), (4.4, -0.9), (6.4, 0.0), (4.4, 0.9), (-1.0, 1.0)], 0.0, 0.5)
    ridge = flat([(-0.8, -0.3), (4.2, -0.2), (6.0, 0.0), (4.2, 0.2), (-0.8, 0.3)], 0.5, 0.8)
    guard = GP.bx(-1.4, 0.0, 0.0, 1.0, 4.6, 1.0, chamfer=0.25)
    grip = hrod((-5.2, 0, 0.6), (-2.0, 0, 0.6), 0.65, 0.6)
    pommel = blob(0.95, 0.95, 0.9, (-5.9, 0, 0.85), sides=7)
    return [Part(cat([blade_, ridge]), IRON_OLD), Part(cat([guard, pommel]), IRON), Part(grip, LEATHER)]


def axe():
    haft = hrod((-6.4, 0, 0.6), (4.6, 0, 0.6), 0.6, 0.55)
    head = flat([(2.9, -1.1), (6.2, -4.3), (7.4, -3.3), (6.9, 0.0), (7.4, 3.3), (6.2, 4.3), (2.9, 1.1)], 0.0, 1.0)
    edge = flat([(7.0, -3.0), (7.5, -2.8), (7.3, 0.0), (7.5, 2.8), (7.0, 3.0)], 0.0, 0.5)
    poll = GP.bx(2.5, 0.0, 0.0, 1.6, 2.4, 1.4, chamfer=0.3)
    cap = hrod((-6.4, 0, 0.6), (-5.6, 0, 0.6), 0.85, sides=6)
    grip = hrod((-5.4, 0, 0.62), (-2.0, 0, 0.62), 0.78, sides=6)
    return [Part(haft, WOOD), Part(cat([head, edge, poll, cap]), IRON), Part(grip, LEATHER)]


def mace():
    haft = hrod((-6.0, 0, 0.6), (3.6, 0, 0.6), 0.6, 0.55)
    ball = blob(1.9, 1.9, 1.9, (5.2, 0, 1.9), rows=5, sides=9)
    flanges = [bx(5.2, 0.0, 1.9, 3.4, 0.5, 1.5, (60.0 * k, 0, 0), 0.12) for k in range(6)]
    collar = hrod((3.2, 0, 0.6), (4.0, 0, 0.6), 0.95, sides=6)
    grip = hrod((-5.4, 0, 0.62), (-2.2, 0, 0.62), 0.78, sides=6)
    cap = blob(0.9, 0.9, 0.85, (-6.4, 0, 0.85), sides=7)
    return [Part(haft, WOOD), Part(ball, IRON), Part(cat(flanges), IRON_OLD), Part(cat([collar, cap]), IRON), Part(grip, LEATHER)]


def hammer():
    haft = hrod((-6.4, 0, 0.6), (4.4, 0, 0.6), 0.65, 0.55)
    head = GP.bx(4.8, 0.0, 0.0, 3.0, 5.4, 2.8, chamfer=0.45)
    spike = flat([(4.8, 2.7), (4.8, -2.7), (7.4, 0.0)], 0.0, 1.5).xform((0, 0, 0), (0, 0, 0.5))
    face = GP.bx(4.8, -3.0, 0.0, 3.3, 1.2, 3.2, chamfer=0.3)
    grip = hrod((-5.6, 0, 0.62), (-2.2, 0, 0.62), 0.8, sides=6)
    cap = blob(0.9, 0.9, 0.85, (-6.6, 0, 0.85), sides=7)
    return [Part(haft, WOOD), Part(cat([head, face]), IRON), Part(spike, IRON_OLD), Part(cap, IRON), Part(grip, LEATHER)]


def lantern():
    cage = [hrod((3.0 * math.cos(TAU * k / 6), 3.0 * math.sin(TAU * k / 6), 1.0), (2.6 * math.cos(TAU * k / 6), 2.6 * math.sin(TAU * k / 6), 9.0),
                 0.3, 0.3, 3) for k in range(6)]
    base = lathe([(0.0, 0.0), (3.6, 0.0), (3.6, 1.2), (3.0, 1.4), (0.0, 1.4)], 8)
    cap = lathe([(3.4, 9.0), (3.4, 9.8), (2.0, 11.2), (1.0, 11.6), (0.0, 11.8), (0.0, 9.0)], 8)
    ring = I.torus(1.0, 0.25, 4, 10).xform((0, 0, 0), (0, 0, 12.2))
    bail = hrod((-3.0, 0.0, 9.4), (0.0, 0.0, 14.0), 0.32, 0.32, 4).merge(hrod((0.0, 0.0, 14.0), (3.0, 0.0, 9.4), 0.32, 0.32, 4))
    glass = lathe([(0.0, 1.4), (2.7, 1.4), (2.7, 9.0), (0.0, 9.0)], 8)
    parts = [Part(cat(cage), IRON), Part(cat([base, cap]), IRON_OLD), Part(cat([ring, bail]), IRON), Part(glass, ASH_GLASS)]
    return lay(parts, (0, 90, 0))


def torch():
    haft = hrod((-6.4, 0, 0.7), (3.2, 0, 0.7), 0.7, 0.62)
    head = blob(2.7, 1.5, 1.5, (4.7, 0, 1.5), rows=5, sides=8).displace("drops.torch.head", 0.35, 1.5, 3.0)
    wrap = [hrod((3.0 + 0.9 * k, 0, 0.7), (3.3 + 0.9 * k, 0, 0.7), 1.65 - 0.1 * k, sides=7) for k in range(3)]
    band = hrod((2.4, 0, 0.7), (3.0, 0, 0.7), 1.05, sides=6)
    return [Part(haft, WOOD), Part(head, CLOTH_DARK), Part(cat(wrap), ROPE), Part(band, IRON)]


# ---------------------------------------------------------------------------------------------- shields, headgear, armour (~0.40 wu)
def buckler():
    board = disc(4.3, 0.8, sides=18)
    rim = I.torus(4.2, 0.45, 5, 22).xform((0, 0, 0), (0, 0, 0.8))
    boss = lathe([(0.0, 0.8), (1.9, 0.8), (1.9, 1.3), (1.2, 2.1), (0.0, 2.5)], 12)
    studs = [blob(0.35, 0.35, 0.3, (3.0 * math.cos(TAU * k / 6 + 0.3), 3.0 * math.sin(TAU * k / 6 + 0.3), 1.0), rows=2, sides=5) for k in range(6)]
    return [Part(board, WOOD), Part(cat([rim, boss] + studs), IRON)]


def kite_shield():
    outline = [(-5.4, -4.3), (-5.4, 4.3), (-1.0, 4.1), (2.5, 2.6), (5.6, 0.0), (2.5, -2.6), (-1.0, -4.1)]
    board = flat(outline, 0.0, 0.9)
    loop = outline + [outline[0]]
    rim = I.tube([(x * 0.97, y * 0.97, 0.9) for x, y in loop], 0.4, sides=4, seg_u=2.4)
    strap = GP.bx(0.2, 0.0, 0.9, 10.0, 0.9, 0.35, chamfer=0.1)
    cross = GP.bx(-1.5, 0.0, 0.9, 0.9, 7.2, 0.35, chamfer=0.1)
    boss = lathe([(0.0, 0.9), (1.7, 0.9), (1.7, 1.3), (1.1, 2.0), (0.0, 2.3)], 12).xform((0, 0, 0), (-0.2, 0, 0))
    return [Part(board, WOOD), Part(cat([rim, strap, cross, boss]), IRON)]


def helm():
    prof = [(6.6, 0.0), (7.0, 3.0), (6.8, 6.8), (5.6, 9.8), (3.2, 11.8), (0.0, 12.4), (0.0, 11.7), (2.9, 11.2), (5.0, 9.4), (6.1, 6.9), (6.3, 3.0), (5.9, 0.3)]
    shell = lathe(prof, 10).displace("drops.helm.dent", 0.5, 2.5, 5.0)
    brim = I.torus(6.7, 0.55, 4, 10).xform((0, 0, 0), (0, 0, 0.3))
    crest = I.box(1.0, 12.0, 1.6, 0.0).xform((0, 0, 0), (0, 0, 11.7))
    shell = cat([shell, brim, crest])
    shell = I.Mesh(shell.v * np.array([1.0, 0.9, 1.0]), shell.f, shell.n)
    visor = GP.bx(0.0, 6.25, 5.6, 9.0, 0.9, 1.3, chamfer=0.0)        # the eye slit: a dark bar across the face
    nasal = GP.bx(0.0, 6.3, 1.0, 1.3, 0.9, 6.8, chamfer=0.0)
    plates = [GP.bx(s * 5.6, 3.6, 0.0, 1.0, 5.0, 5.2, rot=(0, 0, -s * 28), chamfer=0.0) for s in (-1, 1)]   # cheek plates
    parts = [Part(shell, IRON_OLD), Part(cat([visor, nasal] + plates), IRON)]
    return [Part(p.mesh.xform((-8, 0, 28), (0, 0, 0), 0.5), p.mat) for p in parts]


def crown():
    band = lathe([(3.1, 0.0), (3.55, 0.0), (3.55, 1.7), (3.1, 1.7)], 14)
    band = I.Mesh(band.v, band.f[:, ::-1].copy(), None)    # the profile runs the other way round: turn the faces out
    band = smooth(band)
    spikes = []
    for k in range(7):
        a = TAU * k / 7
        tall = 3.6 if k % 2 == 0 else 2.2
        spikes.append(lathe([(0.0, 0.0), (0.85, 0.0), (0.0, tall)], 6).xform((0, 0, 0), (3.35 * math.cos(a), 3.35 * math.sin(a), 1.5)))
    gems = [blob(0.55, 0.55, 0.5, (3.62 * math.cos(TAU * (k + 0.5) / 7), 3.62 * math.sin(TAU * (k + 0.5) / 7), 0.9), rows=3, sides=6) for k in range(0, 7, 2)]
    return [Part(band, IRON), Part(cat(spikes), IRON_OLD), Part(cat(gems), BONE)]


def chest():
    rows = np.linspace(-5.2, 5.2, 9)
    cols = np.linspace(-1.0, 1.0, 9)
    P = np.zeros((len(rows), len(cols), 3))
    for j, y in enumerate(rows):
        t = (y + 5.2) / 10.4                                   # 0 hem .. 1 shoulders
        hw = 3.8 + 1.0 * t + 0.55 * math.sin(t * math.pi * 1.5)
        for i, c in enumerate(cols):
            P[j, i] = (c * hw, y, 0.5 + 1.9 * (1 - c * c) * (0.7 + 0.3 * t))
    plate = I.grid(P)
    edge_l = I.tube([tuple(P[j, 0] + (0, 0, 0.1)) for j in range(len(rows))], 0.34, sides=4, seg_u=2.5)
    edge_r = I.tube([tuple(P[j, -1] + (0, 0, 0.1)) for j in range(len(rows))], 0.34, sides=4, seg_u=2.5)
    ridge = I.tube([tuple(P[j, 4] + (0, 0, 0.1)) for j in range(len(rows))], 0.4, sides=4, seg_u=2.5)
    bands = [I.tube([tuple(P[j, i] + (0, 0, 0.12)) for i in range(len(cols))], 0.3, sides=4, seg_u=2.2) for j in (2, 5)]
    strap = [GP.bx(s * 3.9, 5.5, 0.0, 1.3, 2.0, 0.7, chamfer=0.15) for s in (-1, 1)]
    collar = I.torus(1.5, 0.45, 4, 12).xform((0, 0, 0), (0.0, 5.0, 2.4))
    pauldrons = [blob(2.0, 1.6, 0.9, (s * 5.1, 4.4, 1.5), (0, 0, -s * 20), rows=3, sides=8) for s in (-1, 1)]
    return [Part(cat([plate, edge_l, edge_r, ridge, collar] + pauldrons + bands), IRON_OLD), Part(cat(strap), LEATHER)]


def legs():
    meshes, knees, straps = [], [], []
    for s in (-1, 1):
        y = 2.5 * s
        body = I.tube([(-5.0, y, 1.9), (0.0, y, 1.75), (5.0, y, 1.5)], [2.0, 1.75, 1.45], sides=8, seg_u=3.0)
        knee = blob(2.3, 2.0, 1.1, (-5.0, y, 1.9), sides=8)
        ridge = hrod((-4.8, y, 3.3), (4.6, y, 2.9), 0.35, sides=4)
        meshes += [body, ridge]
        knees.append(knee)
        straps += [hrod((x, y - 0.2, 1.75), (x + 0.5, y + 0.2, 1.75), 2.15 - 0.1 * i, sides=6) for i, x in enumerate((-2.2, 1.6))]
    return [Part(cat(meshes + knees), IRON_OLD), Part(cat(straps), LEATHER)]


# ---------------------------------------------------------------------------------------------- gloves, boots (~0.32 wu)
def _glove(y: float, yaw: float) -> I.Mesh:
    palm = GP.bx(0.0, 0.0, 0.0, 3.2, 3.4, 1.3, chamfer=0.4)
    fingers = [hrod((1.3, -1.35 + 0.9 * k, 0.6), (3.7 - 0.2 * abs(k - 1.5), -1.5 + 1.0 * k, 0.6), 0.52, 0.42, sides=5) for k in range(4)]
    thumb = hrod((0.2, 1.5, 0.6), (2.2, 3.0, 0.6), 0.55, 0.45, sides=5)
    cuff = I.tube([(-1.6, 0.0, 0.8), (-3.9, 0.0, 0.8)], [1.9, 2.3], sides=8, seg_u=2.0).xform((0, 0, 0), (0, 0, 0.4))
    cuff = squash(cuff, (1.0, 1.0, 0.55))
    g = cat([palm] + fingers + [thumb, cuff])
    return g.xform((0, 0, yaw), (0, y, 0))


def gloves():
    a, b = _glove(-2.1, 0), _glove(2.2, 12)
    knuckle = [GP.bx(1.4, -2.1 + 2.1 * 0 + dy, 1.0, 0.9, 3.4, 0.5, chamfer=0.15) for dy in (0.0,)]
    knuckle += [GP.bx(1.4 * math.cos(math.radians(12)) - 0.0, 2.2, 1.0, 0.9, 3.4, 0.5, rot=(0, 0, 12), chamfer=0.15)]
    return [Part(cat([a, b]), dim(LEATHER, 0.8, 1.0)), Part(cat(knuckle), IRON)]


def _boot(y: float, yaw: float) -> tuple[I.Mesh, I.Mesh, I.Mesh]:
    shaft = I.tube([(-1.6, 0.0, 0.8), (-1.6, 0.0, 7.0)], [1.75, 1.95], sides=6, seg_u=3.5)
    foot = GP.bx(1.1, 0.0, 0.0, 7.2, 3.3, 2.1, chamfer=0.7)
    toe = blob(1.9, 1.65, 1.1, (4.0, 0.0, 1.0), rows=3, sides=7)
    cuff = I.torus(1.95, 0.36, 3, 8).xform((0, 0, 0), (-1.6, 0.0, 6.9))
    sole = GP.bx(1.0, 0.0, 0.0, 7.8, 3.5, 0.55, chamfer=0.0)
    return (cat([shaft, foot, toe, cuff]).xform((0, 0, yaw), (0, y, 0)), cat([sole]).xform((0, 0, yaw), (0, y, 0)), cuff)


def boots():
    a, sole_a, _ = _boot(-2.4, 0)
    b, sole_b, _ = _boot(2.6, 14)
    return [Part(a, LEATHER), Part(b, LEATHER), Part(cat([sole_a, sole_b]), WOOD_DARK)]


# ---------------------------------------------------------------------------------------------- cloth, wings, jewellery, vessels
def cloak():
    def sheet(name, w, d, z, rot, at, amp):
        xs, ys = np.linspace(-w / 2, w / 2, 8), np.linspace(-d / 2, d / 2, 7)
        P = np.array([[(x, y, 0.0) for x in xs] for y in ys])
        g = I.grid(P).displace(name, amp, 2.0, 4.5)
        return g.xform(rot, (at[0], at[1], z))
    s1 = sheet("drops.cloak.a", 10.2, 8.2, 0.9, (0, 0, 5), (0.0, 0.0), 0.55)
    s2 = sheet("drops.cloak.b", 8.2, 6.4, 1.6, (0, 0, -14), (0.6, 0.3), 0.5)
    s3 = sheet("drops.cloak.c", 5.2, 4.4, 2.2, (0, 0, 24), (-0.8, 0.6), 0.45)
    hem = I.tube([(-4.9, -3.9, 1.0), (-1.0, -4.2, 1.2), (3.5, -3.9, 1.0), (5.0, -1.0, 1.1)], 0.45, sides=5, seg_u=2.5)
    clasp = lathe([(0.0, 0.0), (0.9, 0.0), (0.9, 0.35), (0.0, 0.5)], 8).xform((0, 0, 0), (-0.8, 0.6, 2.35))
    return [Part(cat([s1, s2, s3, hem]), CLOTH), Part(clasp, IRON)]


def wings():
    def wing(sgn: float, z: float, turn: float) -> tuple[I.Mesh, I.Mesh]:
        feathers = []
        for k, ang in enumerate((6, 22, 38, 54)):
            ln = 10.6 - 0.9 * k
            f = flat([(0.0, -0.5), (0.55 * ln, -1.05), (ln, 0.0), (0.55 * ln, 1.05), (0.0, 0.5)], z + 0.12 * k, z + 0.12 * k + 0.22)
            feathers.append(f.xform((0, 0, sgn * ang)))
        arm = hrod((0.0, 0.0, z + 0.55), (7.0, sgn * 3.0, z + 0.55), 0.38, 0.22, sides=4)
        m = cat(feathers).xform((0, 0, turn), (-5.0, 0.0, 0.0))
        return m, arm.xform((0, 0, turn), (-5.0, 0.0, 0.0))
    wa, sa = wing(1.0, 0.0, -10)
    wb, sb = wing(-1.0, 0.7, 10)
    return [Part(cat([wa, wb]), CLOTH), Part(cat([sa, sb]), BONE)]


def amulet():
    patch = scrap("drops.amulet.scrap", 2.8)
    chain = I.torus(1.9, 0.2, 4, 18).xform((0, 0, 0), (0.0, 0.4, 0.4 + 0.2))
    medal = lathe([(0.0, 0.0), (1.0, 0.0), (1.0, 0.45), (0.0, 0.6)], 8).xform((0, 0, 0), (0.0, -1.6, 0.4))
    bead = blob(0.5, 0.5, 0.45, (0.0, 0.0, 0.0), sides=6).xform((0, 0, 0), (0.0, 2.3, 0.55))
    return [Part(patch, LEATHER_DARK), Part(chain, IRON_OLD), Part(medal, IRON), Part(bead, BONE)]


def ring():
    patch = scrap("drops.ring.scrap", 2.8)
    band = I.torus(1.0, 0.36, 5, 14).xform((0, 0, 0), (0.1, 0.0, 0.4 + 0.36))
    stone = blob(0.55, 0.55, 0.4, (0.1, 1.2, 0.4 + 0.4), rows=3, sides=6)
    return [Part(patch, LEATHER_DARK), Part(band, IRON_OLD), Part(stone, BONE)]


def wisp_jar():
    body = lathe([(0.0, 0.0), (1.6, 0.0), (2.5, 0.5), (2.7, 1.9), (2.2, 3.6), (1.3, 4.3), (1.1, 4.9), (1.2, 5.4), (0.0, 5.4)], 9)
    stopper = lathe([(0.0, 5.2), (0.95, 5.2), (1.15, 6.3), (0.0, 6.4)], 8)
    wire = [hrod((0.0, 0.0, 6.0), (2.7, 0.0, 2.5), 0.18, 0.18, 4), hrod((0.0, 0.0, 6.0), (-2.7, 0.0, 2.5), 0.18, 0.18, 4)]
    handle = I.torus(1.1, 0.2, 4, 12).xform((90, 0, 0), (2.9, 0.0, 3.2))
    return [Part(body, ASH_GLASS), Part(stopper, CORK), Part(cat(wire + [handle]), IRON_OLD)]


def potion_heal():
    body = lathe([(0.0, 0.0), (1.3, 0.0), (1.9, 0.6), (2.15, 1.7), (1.85, 2.9), (1.0, 3.8), (0.7, 4.5), (0.7, 6.0), (0.9, 6.3), (0.0, 6.3)], 12)
    cork = lathe([(0.0, 5.9), (0.65, 5.9), (0.7, 7.3), (0.0, 7.3)], 8)
    seal = I.torus(0.85, 0.22, 4, 10).xform((0, 0, 0), (0, 0, 5.7))
    return [Part(body, WINE), Part(cork, CORK), Part(seal, LEATHER_DARK)]


def potion_mana():
    body = lathe([(0.0, 0.0), (1.4, 0.0), (1.65, 0.5), (1.65, 4.0), (1.1, 4.8), (0.65, 5.4), (0.65, 6.6), (0.85, 6.9), (0.0, 6.9)], 6)
    cap = lathe([(0.0, 6.5), (0.8, 6.5), (0.8, 7.5), (0.0, 7.5)], 6)
    band = I.torus(0.9, 0.2, 4, 10).xform((0, 0, 0), (0, 0, 6.4))
    return [Part(body, SLATE), Part(cat([cap, band]), IRON)]


def sack():
    belly = blob(2.9, 2.4, 0.95, (0, 0, 0), rows=6, sides=10).displace("drops.sack.belly", 0.3, 2.0, 4.0)
    neck = lathe([(0.0, 0.0), (1.25, 0.0), (0.8, 0.8), (0.7, 1.7), (1.5, 2.6), (1.3, 3.0), (0.0, 3.0)], 9)
    neck = squash(neck, (1.0, 1.0, 1.0)).xform((0, 90, 0), (2.2, 0.0, 0.1))          # the gathered mouth lies along +x
    neck = squash(neck, (1.0, 1.0, 0.55))
    fold = blob(1.5, 1.1, 0.4, (-0.8, 1.1, 0.7), (0, 0, 20), rows=3, sides=7)
    tie = I.torus(0.95, 0.28, 4, 10).xform((0, 90, 0), (3.1, 0.0, 0.2))
    tie = squash(tie, (1.0, 1.0, 0.6))
    return [Part(cat([belly, neck, fold]), BURLAP), Part(tie, ROPE)]


# ---------------------------------------------------------------------------------------------- the ring
def rarity_ring():
    sides = 40
    ro, ri = RING_OUTER_WU * U_PER_WU, RING_INNER_WU * U_PER_WU
    z = RING_LIFT_WU * U_PER_WU
    th = np.linspace(0, TAU, sides + 1)
    P = np.array([[(r * math.cos(t), r * math.sin(t), z) for t in th] for r in (ri, ro)])
    m = I.grid(P)
    if float(m.n[:, 2].mean()) < 0:
        m = I.grid(P[::-1])
    return [Part(m, dim(RING_GREY, 0.4, 0.4))]


BUILDERS = {n: globals()[n] for n in STEMS}
BUILDERS[RING_STEM] = rarity_ring
HIGH_RUST = {"blade", "dagger", "axe", "mace", "hammer", "spear", "buckler", "kite_shield", "helm", "crown", "chest", "legs", "gloves",
             "lantern", "staff", "torch", "wisp_jar"}
AGES = {s: (IRON_AGE if s in HIGH_RUST else PLAIN_AGE) for s in STEMS}
AGES[RING_STEM] = RING_AGE


# builders are drawn at the size that reads best, then brought to their size band with one uniform factor
FIT = {"chest": 0.8, "legs": 0.85, "gloves": 0.8, "boots": 0.85, "hammer": 0.93, "lantern": 0.96}


def fitted(stem: str):
    k = FIT.get(stem, 1.0)
    return lambda: ground([Part(p.mesh.xform((0, 0, 0), (0, 0, 0), k), p.mat, p.emit) for p in BUILDERS[stem]()])


def spec_for(stem: str) -> K.GroundSpec:
    if stem == RING_STEM:
        return K.GroundSpec(BUILDERS[stem], CLS, LAYER, ATLAS, age=AGES[stem])
    return K.GroundSpec(fitted(stem), CLS, LAYER, ATLAS, age=AGES[stem])


# the grain of a small, smooth drop is too faint for the texture-gradient floor at the item class's depth: deepen it for these stems only
# (a per-asset entry like groundkit's own; the keys are stems no other family uses)
K.ASSET_STRENGTH.update({**{s: 1.6 for s in ("blade", "dagger", "axe", "mace", "hammer", "spear", "staff", "crown", "amulet", "ring", "potion_heal",
                                          "potion_mana", "rarity_ring")}, "ring": 2.0})
ASSETS: dict[str, K.GroundSpec] = {s: spec_for(s) for s in ALL_STEMS}


# ---------------------------------------------------------------------------------------------- build and write
def albedo_max(a: dict) -> list[float]:
    enc = a["encoded"][..., :3].astype(np.float64) / 255.0 * a["scale"]
    return [round(float(c), 3) for c in enc.reshape(-1, 3).max(axis=0)]


def entry(stem: str, a: dict, data: bytes) -> dict:
    radius, _foot, height = a["bounds"]
    return {"stem": stem, "file": f"{stem}.glb", "radius": K._r3(radius), "height": K._r3(height),
            "tris": int(sum(len(p.indices) for p in a["primitives"])), "bytes": len(data), "albedo_max": albedo_max(a)}


def manifest_text(entries: list[dict]) -> str:
    return json.dumps({"schema": SCHEMA, "generator": GENERATOR, "meshes": entries}, indent=2, ensure_ascii=False) + "\n"


def main(out_root: Path = DROPS_ROOT, only: list[str] | None = None) -> dict:
    unknown = [n for n in (only or []) if n not in ALL_STEMS]
    if unknown:
        raise SystemExit(f"unknown drops: {unknown}")
    out_root = Path(out_root)
    out_root.mkdir(parents=True, exist_ok=True)
    entries, built, total = [], {}, 0
    for stem in ALL_STEMS:
        if only and stem not in only:
            continue
        a = K.build_ground_asset(FAMILY, stem, ASSETS[stem])
        data = K.glb_bytes(a)
        (out_root / f"{stem}.glb").write_bytes(data)
        built[stem] = a
        e = entry(stem, a, data)
        entries.append(e)
        total += len(data)
        print(f"gen_drops: {stem:12s} tris={e['tris']:4d} size={len(data):6d} radius={e['radius']:.3f} height={e['height']:.3f} albedo_max={e['albedo_max']}")
    if only:
        print(f"gen_drops: partial run, {MANIFEST} is untouched (a full run rewrites it)")
    else:
        (out_root / MANIFEST).write_bytes(manifest_text(entries).encode("utf-8"))
    print(f"gen_drops: {len(built)} meshes, {total} bytes -> {out_root}")
    return built


# ---------------------------------------------------------------------------------------------- review sheet
def preview(built: dict, out: Path, cols: int = 7, tile: int = 220, ss: int = 3) -> Path:
    """A contact sheet of every mesh, painter-sorted and flat-lit from the baked atlas at the iso camera angle: a review aid."""
    from PIL import Image, ImageDraw
    if len(built) <= 8:
        cols, tile = min(4, len(built)), 400      # a short list is for looking closely
    rows = (len(built) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * tile, rows * tile), (58, 58, 56))
    yaw, pitch = math.radians(35.0), math.radians(40.0)
    cy, sy, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch)
    light = np.array([-0.45, 0.8, 0.4]) / np.linalg.norm([-0.45, 0.8, 0.4])
    for n, (stem, a) in enumerate(built.items()):
        prim = a["primitives"][0]
        pos, nrm, uv, idx = prim.positions.astype(np.float64), prim.normals.astype(np.float64), prim.uvs.astype(np.float64), prim.indices.astype(np.int64)
        enc = a["encoded"]
        tex = enc.shape[0]
        x = pos[:, 0] * cy + pos[:, 2] * sy
        z = -pos[:, 0] * sy + pos[:, 2] * cy
        sx, syv, depth = x, pos[:, 1] * cp - z * sp, pos[:, 1] * sp + z * cp
        k = (tile * ss * 0.8) / 0.95            # one scale for every tile: the sizes are comparable across the sheet
        ox, oy = tile * ss / 2 - k * (sx.min() + sx.max()) / 2, tile * ss * 0.55 + k * (syv.min() + syv.max()) / 2
        px, py = ox + sx * k, oy - syv * k
        cen_uv = uv[idx].mean(1)
        tx = np.clip((cen_uv[:, 0] * tex).astype(int), 0, tex - 1)
        ty = np.clip((cen_uv[:, 1] * tex).astype(int), 0, tex - 1)
        albedo = enc[ty, tx, :3].astype(np.float64) / 255.0 * a["scale"]
        fn = nrm[idx].mean(1)
        fn /= np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-9)
        lit = 0.45 + 0.55 * np.clip(fn @ light, 0, 1) + 0.15 * np.clip(fn[:, 1], 0, 1)
        col = np.clip((albedo * lit[:, None] * 1.9) ** (1 / 2.2), 0, 1)
        order = np.argsort(depth[idx].mean(1))
        img = Image.new("RGB", (tile * ss, tile * ss), (58, 58, 56))
        dr = ImageDraw.Draw(img)
        for t in order:
            q = idx[t]
            dr.polygon([(px[q[0]], py[q[0]]), (px[q[1]], py[q[1]]), (px[q[2]], py[q[2]])], fill=tuple(int(c * 255) for c in col[t]))
        img = img.resize((tile, tile), Image.LANCZOS)
        ImageDraw.Draw(img).text((4, 3), stem, fill=(190, 190, 180))
        sheet.paste(img, ((n % cols) * tile, (n // cols) * tile))
    out.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out, format="PNG", optimize=True)
    return out


if __name__ == "__main__":
    argv = sys.argv[1:]
    only_arg = None
    if "--only" in argv:
        i = argv.index("--only")
        only_arg = argv[i + 1].split(",")
        del argv[i:i + 2]
    want_preview = "--preview" in argv
    pos_args = [x for x in argv if not x.startswith("--")]
    root = Path(pos_args[0]) if pos_args else DROPS_ROOT
    built_ = main(root, only_arg)
    if want_preview:
        shipped = root.resolve() == DROPS_ROOT.resolve() and not only_arg
        print("preview:", preview(built_, HERE / "previews" / "drops.png" if shipped else root / "preview.png"))
