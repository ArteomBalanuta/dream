"""Gates for the ground drops: tools/ui-assets/gen_drops.py and what it ships under dream/animations/drops/ (27 GLBs + drops.json).

    python tools/ui-assets/tests/check_drops.py [--fast] [--measure] [stem ...]

  --fast     skip the second build (determinism); the shipped-bytes comparison still runs
  --measure  print every metric for every mesh and exit, to calibrate the constants below

Exits nonzero on failure. Every gate has a synthetic negative that must fail it (self_test), the style of check_ground_stone.py.
Do not loosen a constant to pass: fix the art, or add an OVERRIDES entry that says why, with the measured value.

What is gated:
  * the set and the manifest: drops.json is schema dream.drops/1, lists exactly the 26 stems in the contract's order and then
    rarity_ring, every file exists, nothing else sits in the folder, and each entry's radius, height, tris, bytes and albedo_max
    equal what a fresh build measures;
  * the shipped bytes: gen_drops.main renders into a temp directory and is byte-compared with what is committed;
  * determinism: two builds give identical bytes (unless --fast);
  * the GLB container: groundkit.glb_errors for a cover asset (one node named after the stem, rigid, embedded PNG, no BLEND, no
    emissive, no contact disc) and exactly one material, ground.baked;
  * budgets: at most 900 triangles, 40 000 bytes, a 128 px atlas per mesh, and 1 200 000 bytes for the family;
  * size: the longest horizontal extent of each stem sits in its band (long weapons ~0.70 wu, one-hand weapons ~0.50, shields,
    chest, legs ~0.40, gloves and boots ~0.32, ring and amulet ~0.22 ...), the height is at most 0.22 wu (0.30 for the upright
    stems), and a lying item is flat: height <= 0.6 x radius (the upright stems are exempt);
  * albedo: every channel of the effective albedo (texel x baseColorFactor) is at most 0.40 (0.22 for the ring);
  * the ring: radius 0.45 wu, inner radius 0.36, lifted 0.004 wu, nothing else;
  * no baked key and the grim palette: the check_props gates (quadrant spread, low-frequency share, azimuth leakage, saturation,
    forbidden hues, chrome, value ceilings) on every atlas.
"""
from __future__ import annotations

import json
import math
import struct
import sys
import tempfile
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
TOOLS = HERE.parent
sys.path.insert(0, str(TOOLS))
sys.path.insert(0, str(HERE))
import check_props as CP  # noqa: E402
import gen_drops as GD  # noqa: E402
import groundkit as K  # noqa: E402
import uiart as U  # noqa: E402

STEMS = GD.STEMS
RING = GD.RING_STEM
ALL = GD.ALL_STEMS
EXPECTED_STEMS = ("blade", "dagger", "axe", "mace", "hammer", "spear", "bow", "staff", "lantern", "torch", "buckler", "kite_shield",
                  "helm", "crown", "chest", "gloves", "boots", "legs", "cloak", "wings", "amulet", "ring", "wisp_jar", "potion_heal",
                  "potion_mana", "sack")   # repeated on purpose: GroundDropCatalog.FileStems pins this order from the C# side
UPRIGHT = frozenset({"lantern", "potion_heal", "potion_mana", "wisp_jar", "helm", "crown", "boots"})
# longest horizontal extent (max of the x and z ranges of the vertices), world units, per stem
LONG, ONE_HAND, BIG, SMALL, JEWEL = (0.62, 0.78), (0.42, 0.58), (0.32, 0.48), (0.26, 0.40), (0.18, 0.30)
BANDS: dict[str, tuple[float, float]] = {
    "blade": LONG, "spear": LONG, "staff": LONG, "bow": LONG,
    "dagger": ONE_HAND, "axe": ONE_HAND, "mace": ONE_HAND, "hammer": ONE_HAND, "lantern": ONE_HAND, "torch": ONE_HAND,
    "buckler": BIG, "kite_shield": BIG, "chest": BIG, "legs": BIG, "cloak": BIG, "wings": (0.38, 0.52),
    "helm": SMALL, "crown": SMALL, "gloves": SMALL, "boots": SMALL, "sack": (0.24, 0.38),
    "amulet": JEWEL, "ring": JEWEL, "wisp_jar": (0.20, 0.30), "potion_heal": (0.10, 0.20), "potion_mana": (0.10, 0.20),
}
assert set(BANDS) == set(STEMS)

GATES = dict(CP.GATES)
GATES.update({
    "family_bytes_max": GD.BUDGET["family_bytes_max"],
    "tris_max": GD.BUDGET["tris_max"],
    "bytes_max": GD.BUDGET["bytes_max"],
    "atlas_px": GD.BUDGET["atlas"],
    "height_max": 0.22,          # world units: a lying drop (the player is 1.2 tall)
    "height_upright_max": 0.30,  # an upright stem: lantern, potions, jar, helm, crown, boots
    "flat_ratio_max": 0.6,       # height <= this x radius, lying items only
    "albedo_max": 0.40,          # every channel of the effective albedo: the world pass has no tonemap and gains up to 2.17x
    "ring_albedo_max": 0.22,
    "ring_outer": 0.45, "ring_inner": 0.36, "ring_lift": 0.004, "ring_tol": 0.006,
    "ground_tol": 0.01,          # the lowest vertex of an item, world units
    "bounds_tol": 0.0006,        # manifest vs measured, world units (the manifest rounds to 3 decimals)
})
# An override is a claim that the art needs it: say why, with the measured value, and keep it as tight as the measurement allows.
OVERRIDES: dict[str, dict] = {
    # Azimuth leakage is the correlation of a texel's luma with the way it faces, over the side-facing texels of each part. A drop lies
    # flat or is a few thin rods, so few texels face sideways and the edge wear and the cavity bake correlate with the normal by chance;
    # none of them carries a key (the synthetic key reads .4 to .75 on every one, and blind_errors below keeps each ceiling under it).
    # Each ceiling is the measured value rounded up to .01, so a real key (which adds several tenths) still fails.
    "mace": {"azimuth_max": 0.30, "seam_share_max": 0.025},        # measured .292; seam .0240 (16 of 666): flanges and ball merge to one wrap
    "hammer": {"seam_share_max": 0.025},                           # seam .0204 (6 of 294)
    "spear": {"azimuth_max": 0.24, "seam_share_max": 0.04},        # measured .238; seam .0385 (9 of 234): a thin shaft, socket and butt
    "lantern": {"azimuth_max": 0.24},                              # measured .236
    "torch": {"azimuth_max": 0.30, "seam_share_max": 0.02},        # measured .299 (keyed .396); seam .0162 (5 of 308)
    "kite_shield": {"azimuth_max": 0.36},                          # measured .356: one flat plate, the rim tube is the only side-facing part
    "chest": {"azimuth_max": 0.27, "seam_share_max": 0.05},        # measured .264 (keyed .411); seam .0469 (6 of 128): two shoulder blobs and a collar
    "gloves": {"azimuth_max": 0.25},                               # measured .245
    "boots": {"azimuth_max": 0.37},                                # measured .364
    "wings": {"azimuth_max": 0.47},                                # measured .464 (keyed .516): flat feather prisms, the edge strips are all that faces sideways
    "amulet": {"azimuth_max": 0.47},                               # measured .463: a thin chain torus and a small medal on a flat scrap
    "ring": {"azimuth_max": 0.35},                                 # measured .344: a small torus on a flat scrap
    "sack": {"azimuth_max": 0.33},                                 # measured .327
}
# no side-facing texels at all (a flat annulus): azimuth_leak has nothing to correlate and reads 0 for the keyed negative too
NO_SIDE_TEXELS = frozenset({RING})
CP.OVERRIDES.update(OVERRIDES)   # CP.atlas_errors reads its own cfg(): hand it our per-mesh seam ceilings


def cfg(name: str) -> dict:
    c = dict(GATES)
    c.update(OVERRIDES.get(name, {}))
    return c


# measuring ---------------------------------------------------------------------------------------------
def glb_json(data: bytes) -> dict | None:
    if len(data) < 20 or data[:4] != b"glTF":
        return None
    n, kind = struct.unpack_from("<II", data, 12)
    if kind != 0x4E4F534A:
        return None
    return json.loads(data[20:20 + n].decode("utf-8"))


class AtlasSpec:
    def __init__(self, atlas: int):
        self.atlas = atlas


def job(name: str):
    """Worker: one build, the GLB bytes, the metrics, and the asset pieces the gates need (plain data)."""
    spec = GD.ASSETS[name]
    a = K.build_ground_asset(GD.FAMILY, name, spec)
    glb = K.glb_bytes(a)
    samples = CP.texel_samples(a)
    rq, rl = CP.rect_metrics(a["atlas"], a["rects"])
    pos = a["primitives"][0].positions.astype(np.float64)
    horiz = np.hypot(pos[:, 0], pos[:, 2])
    enc = a["encoded"][..., :3].astype(np.float64) / 255.0 * a["scale"]
    m = {"rect_quad": rq, "rect_lowfreq": rl, "azimuth": CP.azimuth_leak(samples), "azimuth_keyed": CP.azimuth_leak(CP.with_key(samples)),
         **CP.palette(a["atlas"], a["rects"]), **CP.detail_metrics(a),
         "tris": sum(len(p.indices) for p in a["primitives"]), "bytes": len(glb), "atlas_px": spec.atlas, "nprims": len(a["primitives"]),
         "radius": float(horiz.max()), "inner": float(horiz.min()), "height": float(pos[:, 1].max()), "low_y": float(pos[:, 1].min()),
         "extent": float(max(np.ptp(pos[:, 0]), np.ptp(pos[:, 2]))), "albedo_chan_max": float(enc.max()),
         "albedo_vec": [float(c) for c in enc.reshape(-1, 3).max(axis=0)]}
    keep = {k: a[k] for k in ("meshes", "uvs", "rects", "encoded", "atlas", "primitives", "materials", "bounds")}
    keep["spec"] = AtlasSpec(spec.atlas)       # the GroundSpec holds a lambda, which cannot cross a process boundary
    return name, glb, m, keep


def run(names, workers: int):
    if workers <= 1:
        return {r[0]: r[1:] for r in map(job, names)}
    with ProcessPoolExecutor(max_workers=workers) as pool:
        return {r[0]: r[1:] for r in pool.map(job, names)}


# gates ---------------------------------------------------------------------------------------------------
def container_errors(name: str, data: bytes) -> list[str]:
    errs = K.glb_errors(name, data, "cover")
    doc = glb_json(data)
    if doc is not None:
        names = [m.get("name") for m in doc.get("materials", [])]
        if names != [K.BAKED_MATERIAL]:
            errs.append(f"{name}: materials {names}, expected exactly [{K.BAKED_MATERIAL!r}] (no contact disc on a drop)")
        if len(doc.get("meshes", [])) != 1:
            errs.append(f"{name}: {len(doc.get('meshes', []))} meshes, expected one")
        if any(m.get("emissiveFactor") for m in doc.get("materials", [])):
            errs.append(f"{name}: emissive")
    return errs


def metric_errors(name: str, m: dict) -> list[str]:
    c = cfg(name)
    errs = []
    if m["rect_quad"] > c["rect_quad_max"]:
        errs.append(f"{name}: part rectangles' quadrant luma spread {m['rect_quad']:.3f} > {c['rect_quad_max']} (baked direction)")
    if m["rect_lowfreq"] > c["rect_lowfreq_max"]:
        errs.append(f"{name}: part rectangles' low-frequency luma share {m['rect_lowfreq']:.3f} > {c['rect_lowfreq_max']} (baked gradient)")
    if m["azimuth"] > c["azimuth_max"]:
        errs.append(f"{name}: azimuth leakage {m['azimuth']:.3f} > {c['azimuth_max']} (a baked key: luma follows the way a surface faces)")
    if m["sat_p95"] > c["sat_p95_max"]:
        errs.append(f"{name}: saturation p95 {m['sat_p95']:.3f} > {c['sat_p95_max']}")
    if m["forbidden_hue"] > c["forbidden_hue_max"]:
        errs.append(f"{name}: {m['forbidden_hue']:.4f} of texels in forbidden hues > {c['forbidden_hue_max']}")
    if m["chrome"] > c["chrome_max"]:
        errs.append(f"{name}: chrome share {m['chrome']:.4f} > {c['chrome_max']}")
    if m["v_p99"] > c["v_p99_max"]:
        errs.append(f"{name}: p99 V {m['v_p99']:.3f} > {c['v_p99_max']} (too bright for the grim palette)")
    if m["v_p99"] < c["v_p99_min"]:
        errs.append(f"{name}: p99 V {m['v_p99']:.3f} < {c['v_p99_min']} (a black hole)")
    if m["mean_v"] > c["mean_v_max"]:
        errs.append(f"{name}: mean V {m['mean_v']:.3f} > {c['mean_v_max']}")
    errs += CP.detail_errors(name, m, c)
    return errs


def blind_errors(name: str, m: dict) -> list[str]:
    """The azimuth gate must be able to see a key on this mesh (unless it has no side-facing texels to measure)."""
    if name in NO_SIDE_TEXELS:
        return [f"{name}: listed in NO_SIDE_TEXELS but the azimuth gate now measures it (keyed {m['azimuth_keyed']:.3f})"] if m["azimuth_keyed"] > 0 else []
    if m["azimuth_keyed"] <= cfg(name)["azimuth_max"]:
        return [f"{name}: the azimuth gate is blind on this mesh: a synthetic key reads {m['azimuth_keyed']:.3f}, under the {cfg(name)['azimuth_max']} ceiling"]
    return []


def budget_errors(name: str, m: dict) -> list[str]:
    c = cfg(name)
    errs = []
    if m["tris"] > c["tris_max"]:
        errs.append(f"{name}: {m['tris']} triangles over the {c['tris_max']} budget")
    if m["bytes"] > c["bytes_max"]:
        errs.append(f"{name}: {m['bytes']} bytes over the {c['bytes_max']} budget")
    if m["atlas_px"] > c["atlas_px"]:
        errs.append(f"{name}: atlas {m['atlas_px']} px over the {c['atlas_px']} px budget")
    return errs


def shape_errors(name: str, m: dict) -> list[str]:
    """Size band, height, flatness, albedo and grounding; the ring has its own rules."""
    c = cfg(name)
    errs = []
    if name == RING:
        if abs(m["radius"] - c["ring_outer"]) > c["ring_tol"]:
            errs.append(f"{name}: outer radius {m['radius']:.3f} wu, expected {c['ring_outer']}")
        if abs(m["inner"] - c["ring_inner"]) > c["ring_tol"]:
            errs.append(f"{name}: inner radius {m['inner']:.3f} wu, expected {c['ring_inner']}")
        if abs(m["height"] - c["ring_lift"]) > 0.0005 or abs(m["low_y"] - c["ring_lift"]) > 0.0005:
            errs.append(f"{name}: lifted {m['low_y']:.4f}..{m['height']:.4f} wu, expected a flat annulus at {c['ring_lift']}")
        if m["albedo_chan_max"] > c["ring_albedo_max"]:
            errs.append(f"{name}: albedo {m['albedo_chan_max']:.3f} > {c['ring_albedo_max']}")
        return errs
    lo, hi = BANDS[name]
    if not lo <= m["extent"] <= hi:
        errs.append(f"{name}: extent {m['extent']:.3f} wu outside its size band {lo}..{hi}")
    up = name in UPRIGHT
    cap = c["height_upright_max"] if up else c["height_max"]
    if m["height"] > cap:
        errs.append(f"{name}: height {m['height']:.3f} wu over the {cap} limit")
    if not up and m["height"] > c["flat_ratio_max"] * m["radius"]:
        errs.append(f"{name}: height {m['height']:.3f} > {c['flat_ratio_max']} x radius {m['radius']:.3f}: a lying item must be flat")
    if m["albedo_chan_max"] > c["albedo_max"]:
        errs.append(f"{name}: albedo channel {m['albedo_chan_max']:.3f} > {c['albedo_max']} (it clips under the world's gain)")
    if abs(m["low_y"]) > c["ground_tol"]:
        errs.append(f"{name}: lowest vertex at y = {m['low_y']:.4f}, must stand on 0 (tolerance {c['ground_tol']})")
    return errs


def family_total_errors(sizes: dict[str, int]) -> list[str]:
    total = sum(sizes.values())
    return [f"family total {total} bytes over the {GATES['family_bytes_max']} budget"] if total > GATES["family_bytes_max"] else []


def manifest_errors(doc: dict, root: Path | None, measured: dict[str, dict] | None, sizes: dict[str, int] | None = None) -> list[str]:
    errs = []
    if doc.get("schema") != GD.SCHEMA:
        errs.append(f"manifest: schema {doc.get('schema')!r}, expected {GD.SCHEMA!r}")
    if doc.get("generator") != GD.GENERATOR:
        errs.append(f"manifest: generator {doc.get('generator')!r}, expected {GD.GENERATOR!r}")
    meshes = doc.get("meshes")
    if not isinstance(meshes, list):
        return errs + ["manifest: meshes is missing"]
    got = [e.get("stem") for e in meshes]
    want = list(EXPECTED_STEMS) + [RING]
    if got != want:
        errs.append(f"manifest: stems {got} differ from the contract's {want} (or their order)")
    tol = GATES["bounds_tol"]
    for e in meshes:
        stem = str(e.get("stem"))
        if e.get("file") != f"{stem}.glb":
            errs.append(f"{stem}: file {e.get('file')!r} is not '{stem}.glb'")
        if root is not None and not (Path(root) / f"{stem}.glb").is_file():
            errs.append(f"{stem}: {stem}.glb does not exist under {root}")
        for key in ("radius", "height", "tris", "bytes"):
            v = e.get(key)
            if not isinstance(v, (int, float)) or isinstance(v, bool) or not math.isfinite(v) or v < 0 or (key == "radius" and v <= 0):
                errs.append(f"{stem}: {key} {v!r} is not a valid number")
        am = e.get("albedo_max")
        if not (isinstance(am, list) and len(am) == 3 and all(isinstance(x, (int, float)) and 0 <= x <= 1 for x in am)):
            errs.append(f"{stem}: albedo_max {am!r} must be three numbers in 0..1")
        m = (measured or {}).get(stem)
        if m is None or not isinstance(e.get("radius"), (int, float)):
            continue
        if abs(float(e["radius"]) - m["radius"]) > tol:
            errs.append(f"{stem}: manifest radius {e['radius']} != measured {m['radius']:.4f}")
        if abs(float(e.get("height", -1)) - m["height"]) > tol:
            errs.append(f"{stem}: manifest height {e.get('height')} != measured {m['height']:.4f}")
        if e.get("tris") != m["tris"]:
            errs.append(f"{stem}: manifest tris {e.get('tris')} != measured {m['tris']}")
        if e.get("bytes") != m["bytes"]:
            errs.append(f"{stem}: manifest bytes {e.get('bytes')} != measured {m['bytes']}")
        if isinstance(am, list) and len(am) == 3 and any(abs(float(a) - b) > tol for a, b in zip(am, m["albedo_vec"])):
            errs.append(f"{stem}: manifest albedo_max {am} != measured {[round(x, 3) for x in m['albedo_vec']]}")
    if root is not None and Path(root).is_dir():
        listed = {f"{s}.glb" for s in got}
        for g in sorted(Path(root).glob("*.glb")):
            if g.name not in listed:
                errs.append(f"stale: {g.name} is not in the manifest")
    return errs


def text_errors(path: Path) -> list[str]:
    """The manifest bytes: LF only, indent 2, a trailing newline, exactly what json.dumps writes."""
    raw = path.read_bytes()
    errs = []
    if b"\r" in raw:
        errs.append(f"{path.name}: contains CR (the manifest is LF)")
    if not raw.endswith(b"\n"):
        errs.append(f"{path.name}: no trailing newline")
    try:
        doc = json.loads(raw.decode("utf-8"))
    except ValueError as e:
        return errs + [f"{path.name}: not JSON ({e})"]
    if raw.decode("utf-8") != json.dumps(doc, indent=2, ensure_ascii=False) + "\n":
        errs.append(f"{path.name}: not json.dumps(indent=2) + newline")
    return errs


def shipped_errors() -> list[str]:
    """gen_drops.main into a temp directory, byte-compared with the committed folder, both ways."""
    old = tempfile.tempdir
    tempfile.tempdir = K._tmp_parent()
    seen: set[str] = set()
    try:
        def render(out_root):
            GD.main(Path(out_root))
            seen.update(p.name for p in Path(out_root).glob("*.glb"))
        errs = U.shipped_errors(render, ".", GD.DROPS_ROOT)
    finally:
        tempfile.tempdir = old
    for g in sorted(GD.DROPS_ROOT.glob("*.glb")):
        if seen and g.name not in seen:
            errs.append(f"{g.name} is committed but the generator no longer makes it")
    return errs


# synthetic negatives: each must fail its gate --------------------------------------------------------------
def self_test() -> list[str]:
    errs = []
    base = {"rect_quad": 0.05, "rect_lowfreq": 0.2, "azimuth": 0.02, "sat_p95": 0.2, "forbidden_hue": 0.0, "chrome": 0.0, "v_p99": 0.3,
            "mean_v": 0.1, "tris": 100, "bytes": 1000, "atlas_px": 128, "low_y": 0.0, "height": 0.05, "radius": 0.30, "inner": 0.0,
            "extent": 0.50, "albedo_chan_max": 0.30, "albedo_vec": [0.3, 0.3, 0.3], "hf": 0.05, "albedo_max": 0.3,
            "precap_albedo_max": 0.3, "cap_scale": 1.0, "moved_fraction": 0.0,
            "eff_mean_v": 0.15, "eff_mean_sat": 0.3, "base_mean_v": 0.15, "base_mean_sat": 0.3}
    if metric_errors("dagger", base) or budget_errors("dagger", base) or shape_errors("dagger", base):
        errs.append("self-test: a clean metric set fails its own gates")
    for k, v in {"rect_quad": 0.9, "rect_lowfreq": 0.99, "azimuth": 0.8, "sat_p95": 0.9, "forbidden_hue": 0.5, "chrome": 0.2, "v_p99": 0.95,
                 "v_p99_": 0.01, "mean_v": 0.7, "hf": 0.004, "precap_albedo_max": 5.0, "cap_scale": 0.01, "eff_mean_sat": 0.01}.items():
        mm = {**base, "v_p99": 0.01} if k == "v_p99_" else {**base, k: v}
        if not metric_errors("dagger", mm):
            errs.append(f"self-test: gate {k} did not fail its negative")
    if not blind_errors("dagger", {"azimuth_keyed": 0.0}) or blind_errors("dagger", {"azimuth_keyed": 0.7}):
        errs.append("self-test: the blindness gate is wrong")
    if not blind_errors("wings", {"azimuth_keyed": 0.47}) or blind_errors("wings", {"azimuth_keyed": 0.52}):
        errs.append("self-test: the blindness gate ignores the per-mesh override")
    if not blind_errors(RING, {"azimuth_keyed": 0.7}) or blind_errors(RING, {"azimuth_keyed": 0.0}):
        errs.append("self-test: the NO_SIDE_TEXELS gate is wrong")
    for k, v in {"tris": 901, "bytes": 40_001, "atlas_px": 256}.items():
        if not budget_errors("dagger", {**base, k: v}):
            errs.append(f"self-test: budget {k} did not fail its negative")
    for label, mut in {"a too-long dagger": {"extent": 0.9}, "a too-short dagger": {"extent": 0.2}, "a tall lying item": {"height": 0.23, "radius": 0.5},
                       "a lying item taller than 0.6 x radius": {"height": 0.2, "radius": 0.30}, "a bright albedo": {"albedo_chan_max": 0.41},
                       "a buried item": {"low_y": -0.05}, "a floating item": {"low_y": 0.05}}.items():
        if not shape_errors("dagger", {**base, **mut}):
            errs.append(f"self-test: {label} passed")
    if shape_errors("potion_heal", {**base, "extent": 0.15, "height": 0.29, "radius": 0.08}):
        errs.append("self-test: an upright potion (0.29 tall, taller than its radius) was rejected")
    if not shape_errors("potion_heal", {**base, "extent": 0.15, "height": 0.31, "radius": 0.08}):
        errs.append("self-test: an upright stem over 0.30 passed")
    if not shape_errors("blade", {**base, "extent": 0.50}):
        errs.append("self-test: a blade at 0.50 wu passed the long-weapon band")
    ring = {**base, "radius": 0.45, "inner": 0.36, "height": 0.004, "low_y": 0.004, "albedo_chan_max": 0.2}
    if shape_errors(RING, ring):
        errs.append(f"self-test: a clean ring fails: {shape_errors(RING, ring)}")
    for label, mut in {"a small ring": {"radius": 0.40}, "a thick ring": {"inner": 0.30}, "an unlifted ring": {"height": 0.0, "low_y": 0.0},
                       "a raised ring": {"height": 0.02, "low_y": 0.02}, "a bright ring": {"albedo_chan_max": 0.25}}.items():
        if not shape_errors(RING, {**ring, **mut}):
            errs.append(f"self-test: {label} passed")
    if not family_total_errors({"a": GATES["family_bytes_max"] + 1}) or family_total_errors({"a": 10}):
        errs.append("self-test: the family total gate is wrong")
    # the azimuth gate against a real key, on a flat-shaded cylinder wall
    r = np.random.default_rng(3)
    th = r.uniform(0, math.tau, 20000)
    clean = [(0.2 + 0.02 * r.standard_normal(th.shape), np.cos(th), np.sin(th), np.zeros_like(th))]
    if CP.azimuth_leak(clean) > GATES["azimuth_max"] or CP.azimuth_leak(CP.with_key(clean)) <= GATES["azimuth_max"]:
        errs.append("self-test: the azimuth gate is blind to a baked key")
    ramp = np.tile(np.linspace(0.05, 0.4, 64, dtype=np.float32), (64, 1))
    rgba = np.zeros((64, 64, 4), np.uint8)
    rgba[..., :3] = (ramp[..., None] * 255).astype(np.uint8)
    rgba[..., 3] = 255
    rq, rl = CP.rect_metrics(rgba, [CP.C.Rect(0, 0, 64, 64)])
    if rq <= GATES["rect_quad_max"] and rl <= GATES["rect_lowfreq_max"]:
        errs.append("self-test: a lit ramp passed the rectangle gates")
    # the container gate
    if not container_errors("x", b"not a glb"):
        errs.append("self-test: garbage passed the container gate")
    a = K.build_ground_asset(GD.FAMILY, "potion_mana", GD.ASSETS["potion_mana"])
    good = K.glb_bytes(a)
    if container_errors("potion_mana", good):
        errs.append(f"self-test: a clean GLB fails the container gate: {container_errors('potion_mana', good)}")
    if not container_errors("blade", good):
        errs.append("self-test: a GLB with the wrong node name passed")
    disc = K.build_ground_asset("flora", "demo_disc", K._demo_spec("accent", "rock", (6.0, 6.0), 256))
    if not container_errors("demo_disc", K.glb_bytes(disc)):
        errs.append("self-test: a GLB with a contact disc passed")
    # the manifest gates: a good manifest passes; a wrong bound, a wrong order, a wrong schema and a stale file fail
    m = job("potion_mana")[2]
    entry = GD.entry("potion_mana", a, good)
    fake = {"schema": GD.SCHEMA, "generator": GD.GENERATOR, "meshes": [entry]}
    meas = {"potion_mana": m}
    with tempfile.TemporaryDirectory(dir=K._tmp_parent()) as d:
        (Path(d) / "potion_mana.glb").write_bytes(good)
        ok = [e for e in manifest_errors(fake, Path(d), meas) if "differ from the contract's" not in e]
        if ok:
            errs.append(f"self-test: a valid manifest fails: {ok}")
        for label, mut, needle in (("a wrong radius", lambda x: x["meshes"][0].__setitem__("radius", entry["radius"] + 0.05), "radius"),
                                   ("a wrong height", lambda x: x["meshes"][0].__setitem__("height", entry["height"] + 0.05), "height"),
                                   ("a wrong tris", lambda x: x["meshes"][0].__setitem__("tris", 1), "tris"),
                                   ("a wrong byte count", lambda x: x["meshes"][0].__setitem__("bytes", 1), "bytes"),
                                   ("a wrong albedo_max", lambda x: x["meshes"][0].__setitem__("albedo_max", [0.1, 0.1, 0.1]), "albedo_max"),
                                   ("a wrong schema", lambda x: x.__setitem__("schema", "dream.ground/1"), "schema"),
                                   ("a wrong file", lambda x: x["meshes"][0].__setitem__("file", "x.glb"), "file")):
            bad = json.loads(json.dumps(fake))
            mut(bad)
            if not any(needle in e for e in manifest_errors(bad, Path(d), meas)):
                errs.append(f"self-test: {label} passed the manifest gate")
        (Path(d) / "stale.glb").write_bytes(good)
        if not any("stale" in e for e in manifest_errors(fake, Path(d), meas)):
            errs.append("self-test: a stale GLB passed the manifest gate")
        (Path(d) / "stale.glb").unlink()
        (Path(d) / "ok.json").write_bytes(GD.manifest_text([entry]).encode("utf-8"))
        (Path(d) / "crlf.json").write_bytes(GD.manifest_text([entry]).replace("\n", "\r\n").encode("utf-8"))
        (Path(d) / "tight.json").write_bytes(json.dumps({"a": 1}).encode("utf-8"))
        if text_errors(Path(d) / "ok.json") or not text_errors(Path(d) / "crlf.json") or not text_errors(Path(d) / "tight.json"):
            errs.append("self-test: the manifest text gate is wrong")
    if not any("differ from the contract's" in e for e in manifest_errors(fake, None, None)):
        errs.append("self-test: a manifest that lists too few meshes passed")
    swapped = {**fake, "meshes": [dict(entry, stem="blade")] + [dict(entry, stem="dagger")]}
    if not any("differ from the contract's" in e for e in manifest_errors(swapped, None, None)):
        errs.append("self-test: a wrong stem order passed")
    if tuple(STEMS) != EXPECTED_STEMS:
        errs.append("self-test: gen_drops.STEMS differs from the contract's order")
    return errs


# main ------------------------------------------------------------------------------------------------
def main() -> int:
    fast, meas = "--fast" in sys.argv, "--measure" in sys.argv
    errs: list[str] = [] if meas else self_test()
    only = [x for x in sys.argv[1:] if not x.startswith("--")]
    names = [n for n in ALL if not only or n in only]
    workers = 4 if len(names) > 3 else 1
    print(f"check_drops: building {len(names)} meshes ({workers} workers)")
    first = run(names, workers)
    if meas:
        for n, (_, m, _) in first.items():
            print(n, " ".join(f"{k} {v:.4f}" if isinstance(v, float) else f"{k} {v}" for k, v in m.items() if k != "albedo_vec"))
        return 0
    if tuple(STEMS) != EXPECTED_STEMS:
        errs.append("set: gen_drops.STEMS differs from the contract's order")
    sizes = {}
    for n, (glb, m, a) in first.items():
        sizes[n] = len(glb)
        errs += container_errors(n, glb)
        errs += metric_errors(n, m)
        errs += budget_errors(n, m)
        errs += shape_errors(n, m)
        errs += CP.atlas_errors(n, a)
        errs += blind_errors(n, m)
        print(f"  {n:12s} tris {m['tris']:4d} bytes {m['bytes']:6d} ext {m['extent']:.2f} r {m['radius']:.3f} h {m['height']:.3f} "
              f"amax {m['albedo_chan_max']:.3f} quad {m['rect_quad']:.2f} low {m['rect_lowfreq']:.2f} az {m['azimuth']:.2f} "
              f"satp95 {m['sat_p95']:.2f} vp99 {m['v_p99']:.2f}")
    if not only:
        errs += family_total_errors(sizes)
        print(f"  family total {sum(sizes.values())} bytes of {GATES['family_bytes_max']}")
    manifest_path = GD.DROPS_ROOT / GD.MANIFEST
    if not manifest_path.is_file():
        errs.append(f"{manifest_path} is missing: run tools/ui-assets/gen_drops.py and commit")
    else:
        doc = json.loads(manifest_path.read_text(encoding="utf-8"))
        measured = {n: first[n][1] for n in names}
        errs += [e for e in manifest_errors(doc, GD.DROPS_ROOT, measured) if not only or "differ from the contract's" not in e]
        errs += text_errors(manifest_path)
    if not only:
        errs += shipped_errors()
    if not fast:
        second = run(names, workers)
        for n in names:
            if first[n][0] != second[n][0]:
                errs.append(f"{n}: two builds produced different GLB bytes")
        det = sum(first[n][0] == second[n][0] for n in names)
        print(f"  deterministic: {det}/{len(names)} identical across two builds")
    for e in errs:
        print("FAIL", e)
    print(f"drops: {len(errs)} problems, {len(names)} meshes checked")
    return 1 if errs else 0


if __name__ == "__main__":
    sys.exit(main())
