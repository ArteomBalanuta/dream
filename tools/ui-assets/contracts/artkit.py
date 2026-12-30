"""Contract ArtKit: the types, errors and signatures of the art library. Every function forwards to the package `artkit`.

Callers put tools/ui-assets on sys.path and import from `contracts.artkit`. A script that lies in contracts/ replaces
sys.path[0] with tools/ui-assets first, or `import artkit` finds this file instead of the package.

Conventions. Model units, +Y up, +Z forward, +X the figure's left. Arrays are float64, faces int64, counter-clockwise
seen from outside. Quaternions are xyzw. Colours are linear albedo 0..1. No function keeps state, reads the clock or
the environment, or changes its arguments. All may be called from any process.
"""
from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
from typing import Callable, Mapping, NamedTuple, Sequence

import numpy as np

from contracts._forward import target


def _to(name: str):
    return target("artkit", "artkit", name)


# types and errors ----------------------------------------------------------------------------

class ArtError(ValueError):
    """Base; the message names the asset and the part."""


class RigError(ArtError):
    """Unknown joint, socket or region."""


class ShapeError(ArtError):
    """Not finite, empty, inside out, atlas full."""


class FormatError(ArtError):
    """Breaks ActorAssetFormat, ClipFormat or a limit."""


class OutputError(ArtError):
    """A path the module may not write."""


@dataclass(frozen=True)
class Rig:
    joints: tuple[str, ...]
    parents: tuple[int, ...]
    rest: np.ndarray                                  # (J,4,4) world matrices of the rest pose
    helpers: Mapping[str, tuple[str, float]]          # helper joint -> (joint it follows, share of its turn, 0.5)
    sockets: Mapping[str, tuple[str, np.ndarray]]     # socket -> (joint, 4x4 local)
    cloth: tuple[str, ...]
    regions: tuple[str, ...]
    height: float
    version: int                                      # of human_rig.json; every GLB carries it in dreamActor


@dataclass(frozen=True)
class Weights:                                        # at most 4 per vertex, rows sum to 1
    joints: np.ndarray                                # (V,4) indices into Rig.joints
    weights: np.ndarray                               # (V,4)


@dataclass(frozen=True)
class Chart:                                          # one patch: a grid of points before it becomes triangles
    name: str
    points: np.ndarray                                # (R,C,3)
    normals: np.ndarray                               # (R,C,3)
    material: str                                     # a material kind of ActorAssetFormat
    weights: Weights
    layer: int
    wrap: bool


@dataclass(frozen=True)
class Skin:                                           # a free triangle mesh before it is unwrapped
    positions: np.ndarray
    normals: np.ndarray
    faces: np.ndarray
    weights: Weights
    groups: tuple[tuple[str, np.ndarray], ...]        # name, face numbers; every face in one group


class Ring(NamedTuple):                               # one ring of a part; sample k at a = 2 pi k / 24
    t: float
    centre: np.ndarray
    u: np.ndarray
    v: np.ndarray
    r: np.ndarray
    weights: Weights


@dataclass(frozen=True)
class BodyForm:                                       # contracts/body_form.json, both sides
    version: int
    rig: int
    parts: Mapping[str, tuple[Ring, ...]]             # part name -> its rings by t


@dataclass(frozen=True)
class Mesh:
    positions: np.ndarray
    normals: np.ndarray
    uvs: np.ndarray
    faces: np.ndarray
    weights: Weights | None                           # None: a held, rigid item
    parts: tuple[tuple[str, int, int], ...]           # chart name, first face, end face


@dataclass(frozen=True)
class Asset:
    name: str
    mesh: Mesh
    textures: Mapping[str, np.ndarray]                # texture role of ActorAssetFormat -> uint8 (H,W,C)
    second: Mesh | None = None                        # a second draw, only if the manifest says so


@dataclass(frozen=True)
class ClipData:
    name: str
    times: np.ndarray
    rotations: Mapping[str, np.ndarray]               # joint -> (K,4)
    pelvis: np.ndarray                                # (K,3) offset of `pelvis` from its rest position; 0 = rest
    meta: Mapping[str, object]                        # the fields ClipFormat asks for
    root: np.ndarray | None = None                    # (K,3) offset of `root` from rest; clips of skills only


@dataclass(frozen=True)
class Output:
    path: str                                         # relative to dream/, with '/'
    data: bytes


@dataclass(frozen=True)
class EnemyModel:                                     # an enemy's GLB as it ships: its own skeleton, clips inside
    joints: tuple[str, ...]                           # all nodes above the skin's joints included
    parents: tuple[int, ...]
    rest: np.ndarray                                  # (J,4,4)
    inverse_bind: np.ndarray                          # (J,4,4)
    mesh: Mesh                                        # all primitives in one; weights index `joints`
    colour: np.ndarray                                # (F,3) base colour per face, times `texture` where there is one
    texture: np.ndarray | None                        # base colour (H,W,3)
    clips: Mapping[str, tuple[np.ndarray, Mapping[str, np.ndarray], Mapping[str, np.ndarray]]]  # times, turns, positions


Quat = tuple[float, float, float, float]
Field = Callable[[np.ndarray], np.ndarray]            # (N,3) points -> (N,) distances, negative inside


class Layout(NamedTuple):                             # chart name -> its rectangle in the atlas (x, y, w, h) in texels
    size: int
    rects: Mapping[str, tuple[int, int, int, int]]


class Texels(NamedTuple):                             # one row per covered texel
    xy: np.ndarray
    positions: np.ndarray
    normals: np.ndarray
    chart: np.ndarray
    size: int


class Table(NamedTuple):                              # a generated file that only tools read
    name: str
    data: bytes


class Job(NamedTuple):
    family: str
    name: str


class Report(NamedTuple):
    written: tuple[str, ...]
    unchanged: tuple[str, ...]
    stale: tuple[str, ...]                            # only with write=False
    failed: Mapping[str, str]                         # asset -> error and its last own line


# rig -----------------------------------------------------------------------------------------

def load_rig() -> Rig:
    return _to("load_rig")()


def pose(rig: Rig, turns: Mapping[str, Quat], *, pelvis=(0, 0, 0), root=(0, 0, 0)) -> np.ndarray:
    """(J,4,4) joints in rig space, column vectors; pelvis and root are offsets from rest. A turn for a helper is a
    RigError."""
    return _to("pose")(rig, turns, pelvis=pelvis, root=root)


def skin(rig: Rig, mesh: Mesh, joints) -> tuple[np.ndarray, np.ndarray]:
    """Posed positions and normals."""
    return _to("skin")(rig, mesh, joints)


# body form -----------------------------------------------------------------------------------

def load_body_form() -> BodyForm:
    """Refuses a `rig` that is not the rig's version."""
    return _to("load_body_form")()


def body_field(form: BodyForm, parts: Sequence[str] | None = None) -> Field:
    """Distance from the body's surface; None: all parts."""
    return _to("body_field")(form, parts)


def body_weights(form: BodyForm, points) -> Weights:
    """The body's own weights at the nearest place, interpolated."""
    return _to("body_weights")(form, points)


def body_mesh(form: BodyForm) -> Mesh:
    """The closed parts as triangles, for `occlusion`."""
    return _to("body_mesh")(form)


# field ---------------------------------------------------------------------------------------

def cone(a, b, ra, rb) -> Field:
    return _to("cone")(a, b, ra, rb)


def ellipsoid(centre, radii) -> Field:
    return _to("ellipsoid")(centre, radii)


def union(fields: Sequence[Field], blend: float) -> Field:
    return _to("union")(fields, blend)


def surface_nets(field, lo, hi, cell: float) -> tuple[np.ndarray, np.ndarray]:
    """Points and faces."""
    return _to("surface_nets")(field, lo, hi, cell)


def gradient(field, points, step=2e-3) -> np.ndarray:
    """Unit vectors, outward."""
    return _to("gradient")(field, points, step)


# forms ---------------------------------------------------------------------------------------

def curve(x, y, at) -> np.ndarray:
    """Monotone cubic."""
    return _to("curve")(x, y, at)


def plate(name, material, rows, weights, *, layer: int, base: Field | None, clear: float, nu=20, nv=6, arc=None,
          keel=None, hem0=None, hem1=None, thick=.012, rim=None, rim_material=None) -> list[Chart]:
    """A rigid plate: weights only from `rigid` and `lame`. Points are pushed out to `clear` from `base`, then by the
    offset of the layer. Rims are made only for the edges named."""
    return _to("plate")(name, material, rows, weights, layer=layer, base=base, clear=clear, nu=nu, nv=nv, arc=arc,
                        keel=keel, hem0=hem0, hem1=hem1, thick=thick, rim=rim, rim_material=rim_material)


def limb(a, b, rows) -> np.ndarray:
    """Rows along a bone."""
    return _to("limb")(a, b, rows)


def sheet(name, material, rows, cols, at: Callable, weights, *, layer: int) -> list[Chart]:
    return _to("sheet")(name, material, rows, cols, at, weights, layer=layer)


def prism(name, material, outline, origin, ex, ey, thick, weights, *, bulge=0., layer=0) -> list[Chart]:
    return _to("prism")(name, material, outline, origin, ex, ey, thick, weights, bulge=bulge, layer=layer)


def loft(name, material, sections: Sequence[np.ndarray], weights, *, layer=0, caps=True) -> list[Chart]:
    """Blades and hafts."""
    return _to("loft")(name, material, sections, weights, layer=layer, caps=caps)


def tube(name, material, path, radii, weights, *, sides=8, layer=0) -> list[Chart]:
    return _to("tube")(name, material, path, radii, weights, sides=sides, layer=layer)


def spike(name, material, base, direction, radius, length, weights, *, sides=3, layer=0) -> list[Chart]:
    return _to("spike")(name, material, base, direction, radius, length, weights, sides=sides, layer=layer)


def mirrored(charts) -> list[Chart]:
    """Mirrored in x; left and right joint names swapped."""
    return _to("mirrored")(charts)


# bind ----------------------------------------------------------------------------------------

def rigid(joint: str) -> Weights:
    """One row, spread over a chart."""
    return _to("rigid")(joint)


def lame(joint: str, helper: str, share: float) -> Weights:
    return _to("lame")(joint, helper, share)


def smooth(points, reach: Mapping[str, Field], blend: float) -> Weights:
    """Free soft shapes; fitted soft layers take `body_weights`."""
    return _to("smooth")(points, reach, blend)


def cloth(points, chains: Sequence[Sequence[str]]) -> Weights:
    return _to("cloth")(points, chains)


# paint and bake ------------------------------------------------------------------------------

def layout(charts, size: int) -> Layout:
    """By surface size, not by triangles."""
    return _to("layout")(charts, size)


def build_mesh(charts, layout: Layout) -> tuple[Mesh, Texels]:
    """The UV of a point is its place in the chart's grid, inside the chart's rectangle. A chart the layout does not
    know is a ShapeError; one that is left out is not."""
    return _to("build_mesh")(charts, layout)


def unwrap(skin: Skin, size: int, *, gutter=4) -> tuple[Mesh, Texels]:
    """A free mesh instead of charts; faces stay sorted by group. No patch crosses a group, no texel belongs to two
    faces, stretch at most 2, else ShapeError."""
    return _to("unwrap")(skin, size, gutter=gutter)


def occlusion(texels: Texels, occluders: Sequence[Mesh], *, directions=72) -> np.ndarray:
    return _to("occlusion")(texels, occluders, directions=directions)


def raster(positions, faces, view, width, height) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Triangle, barycentrics and depth."""
    return _to("raster")(positions, faces, view, width, height)


class Painter:
    """Paints the texels of one asset; `name` seeds its noise. The implementation is `artkit.Painter`."""

    def __init__(self, texels: Texels, name: str):
        self._painter = _to("Painter")(texels, name)

    def _method(self, name: str):
        method = getattr(getattr(self, "_painter", None), name, None)
        if method is None:
            raise NotImplementedError(f"artkit: Painter.{name}")
        return method

    def fill(self, material, colour):
        """Also roughness, metal and the trim share of the kind, from the material table."""
        return self._method("fill")(material, colour)

    def shade(self, material, along, dark, light):
        return self._method("shade")(material, along, dark, light)

    def noise(self, material, amount, scale):
        return self._method("noise")(material, amount, scale)

    def wear(self, amount):
        return self._method("wear")(amount)

    def line(self, chart, v, width, colour):
        return self._method("line")(chart, v, width, colour)

    def ao(self, occ, strength):
        return self._method("ao")(occ, strength)

    def trim(self, chart_or_material):
        """Sets the trim share to 1; refuses gold."""
        return self._method("trim")(chart_or_material)

    def put(self, where, *, colour=None, roughness=None, metal=None, trim=None, glow=None):
        """Values per texel, for faces and sewn clothes."""
        return self._method("put")(where, colour=colour, roughness=roughness, metal=metal, trim=trim, glow=glow)

    def textures(self) -> dict[str, np.ndarray]:
        return self._method("textures")()


# measure -------------------------------------------------------------------------------------

def coverage(rig: Rig, meshes, joints, yaw, pitch=50., px_per_unit=160.) -> np.ndarray:
    """(H,W) mesh number, -1 = empty; 160 px a unit is 4 x real size."""
    return _to("coverage")(rig, meshes, joints, yaw, pitch, px_per_unit)


def show_through(rig: Rig, body, items, joints, openings=(), yaws=range(0, 360, 45)) -> float:
    """Share of the figure's pixels where body appears that the item covered at rest; the item's openings do not
    count."""
    return _to("show_through")(rig, body, items, joints, openings, yaws)


def stretch(rig: Rig, mesh: Mesh, joints, percentile=99.) -> float:
    return _to("stretch")(rig, mesh, joints, percentile)


def piercing(rig: Rig, under, over, joints) -> float:
    return _to("piercing")(rig, under, over, joints)


def clearance(mesh: Mesh, field: Field) -> np.ndarray:
    """In the rest pose."""
    return _to("clearance")(mesh, field)


def open_edges(mesh: Mesh) -> int:
    return _to("open_edges")(mesh)


# write ---------------------------------------------------------------------------------------
# Every writer rounds positions to 1e-5 units, weights to 1/65535 and times to 1e-6 s, and refuses non-finite numbers,
# more than 64 joints, more than 4 weights, bad indices, unknown joints and anything else ActorAssetFormat or
# ClipFormat forbids.

def item_glb(asset: Asset, rig: Rig, kind: str) -> bytes:
    """`kind` is "worn", "held" or "drop". `worn` needs Mesh.weights, the others must have none, else FormatError. A
    drop writes a trim mask of 0. The marker dreamActor carries version, kind and Rig.version."""
    return _to("item_glb")(asset, rig, kind)


def body_glb(asset: Asset, rig: Rig, regions: Mapping[str, np.ndarray]) -> bytes:
    """Marked with the kind `body`; writes a trim mask of 0."""
    return _to("body_glb")(asset, rig, regions)


def clip_glb(clip: ClipData, rig: Rig) -> bytes:
    """One shared time accessor; `meta` in the animation's extras as dreamClip; a translation track for `pelvis` and,
    when `root` is given, for `root`, both as local positions."""
    return _to("clip_glb")(clip, rig)


def json_bytes(value) -> bytes:
    """Sorted keys, LF, floats to 6 digits."""
    return _to("json_bytes")(value)


def read_asset(data: bytes) -> Asset:
    return _to("read_asset")(data)


def read_clip(data: bytes) -> ClipData:
    """Gives offsets from rest again, and `root` as None when the file has no such track. A track or turn of `root` in
    a clip whose meta has no `marks` is a FormatError."""
    return _to("read_clip")(data)


def read_enemy(data: bytes) -> EnemyModel:
    """LINEAR keys, turns and positions; anything else is a FormatError."""
    return _to("read_enemy")(data)


def contract(name: str) -> Mapping:
    """contracts/<name>.json."""
    return _to("contract")(name)


def table(family: str, name: str) -> Mapping:
    """<family>/_<name>.json."""
    return _to("table")(family, name)


def shipped(path: str) -> bytes:
    """A generated file under dream/."""
    return _to("shipped")(path)


def design_hash(charts, textures) -> str:
    """sha256 of rounded geometry and paint."""
    return _to("design_hash")(charts, textures)


def rng(name: str) -> np.random.Generator:
    """Seeded by sha256 of the name."""
    return _to("rng")(name)


# jobs: called by build_all.py and the checks, not by asset modules ----------------------------

def discover(root: Path) -> list[Job]:
    """Job(family, name), sorted."""
    return _to("discover")(root)


def build(jobs: Sequence[Job], out_root: Path, workers: int | None = None, *, write=True) -> Report:
    return _to("build")(jobs, out_root, workers, write=write)


def fresh(family: str, name: str) -> list[Output]:
    """What the family builds now, in memory, nothing written; also a name that assets() does not list yet."""
    return _to("fresh")(family, name)
