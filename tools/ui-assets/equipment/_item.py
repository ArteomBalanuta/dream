"""The steps every item module shares: mesh, bake, paint, drop and manifest.

An item module has FACTS, charts(density), lay(mesh) and may have paint(painter). FACTS holds slot, set, tier, hides,
held (None for a worn item) and icon as in the manifest, "colours" {kind: colour} for the kinds whose colour is the
item's, and "texture", the size of the atlas in texels.
"""
from dataclasses import replace

import numpy as np

from contracts import actor_look
from contracts import artkit as kit
from contracts.artkit import ArtError, Asset, Output
from equipment import _limits

METRE = 1.408          # model units
GRIP_RADIUS = .026     # of what the fist closes round; for a grip that no section at the origin measures
WORLD_HEIGHT = 1.2     # of the figure in world units, in which drops are made
OCCLUSION = 1.         # the whole of the baked occlusion goes into its channel
GROUPS = ("under", "main", "trim")


def steps(n: int, density: float) -> int:
    """`n` points of a plate at `density`: rounded, at least 2."""
    return max(2, int(n * density + .5))


def outputs(name: str, module) -> list[Output]:
    """The GLB, the drop and the manifest of one item module, in this order."""
    facts = module.FACTS
    held = facts["held"] is not None
    rig = kit.load_rig()
    charts = module.charts(1.0)
    place = kit.layout(charts, facts["texture"])
    mesh, texels = kit.build_mesh(charts, place)
    textures = _painted(name, module, mesh, texels, held)
    if held:
        mesh = replace(mesh, weights=None)
    glb = kit.item_glb(Asset(name, mesh, textures), rig, "held" if held else "worn")

    # the same atlas, so a thinner plate keeps its place in the item's texture
    laid = module.lay(kit.build_mesh(module.charts(_limits.DROP_DENSITY), place)[0])
    drop = replace(laid, positions=laid.positions * (WORLD_HEIGHT / rig.height), weights=None)
    drop_glb = kit.item_glb(Asset(name, drop, _drop_textures(textures, facts["tier"])), rig, "drop")

    design = kit.design_hash(charts, textures)
    manifest = _manifest(name, facts, design, mesh, glb, textures, drop, drop_glb)
    stem = f"animations/equipment/{name}"
    return [Output(f"{stem}.glb", glb), Output(f"{stem}.drop.glb", drop_glb),
            Output(f"{stem}.json", kit.json_bytes(manifest))]


def _painted(name, module, mesh, texels, held) -> dict:
    painter = kit.Painter(texels, name)
    for kind, colour in module.FACTS["colours"].items():
        painter.fill(kind, colour)
    if hasattr(module, "paint"):
        module.paint(painter)
    # a worn item is shaded by the body below it too
    body = [] if held else [kit.body_mesh(kit.load_body_form())]
    painter.ao(kit.occlusion(texels, [mesh, *body]), OCCLUSION)
    return painter.textures()


# drop ----------------------------------------------------------------------------------------

def _reduced(pixels: np.ndarray, size: int) -> np.ndarray:
    """At most `size` pixels wide, each the mean of a block."""
    share = pixels.shape[0] // size
    if share <= 1:
        return pixels.copy()
    means = pixels.reshape(size, share, size, share, -1).mean(axis=(1, 3))
    return np.floor(means + .5).astype(np.uint8)


def _drop_textures(textures: dict, tier: str) -> dict:
    """The item's textures made small. The game draws drops without a tint, so the tier's is in the base colour."""
    found = {role: _reduced(pixels, _limits.DROP_PIXELS) for role, pixels in textures.items()}
    base, surface = found["base"], found["surface"]
    share = base.shape[0] // surface.shape[0]      # the surface map has the base's size or half of it
    trim = surface[..., 3].repeat(share, 0).repeat(share, 1)
    colour = actor_look.tinted(base[..., :3].reshape(-1, 3) / 255, trim.reshape(-1) / 255, actor_look.tint(tier))
    colour = np.clip(colour, 0, _limits.DROP_ALBEDO).reshape(base[..., :3].shape)
    base[..., :3] = np.floor(colour * 255 + .5)
    surface[..., 3] = 0
    return found


# manifest ------------------------------------------------------------------------------------

def _written(positions) -> np.ndarray:
    """As the writers store them."""
    return np.round(positions, 5).astype(np.float32).astype(float)


def _plate(chart: str) -> str:
    """The plate a chart belongs to: "main.breast" of "main.breast.inner", "blade" of "blade.back"."""
    parts = chart.split(".")
    return ".".join(parts[:2 if parts[0] in GROUPS else 1])


def _grip_radius(name: str, mesh) -> float:
    """Halfway between the widest and the narrowest place of the surface where it crosses y = 0, from the Y axis."""
    start = mesh.positions[mesh.faces]
    end = np.roll(start, -1, axis=1)
    crossing = (start[..., 1] < 0) != (end[..., 1] < 0)
    start, end = start[crossing], end[crossing]
    if not len(start):
        raise ArtError(f"{name}: no grip crosses the origin")
    at = start + (end - start) * (start[:, 1] / (start[:, 1] - end[:, 1]))[:, None]
    radius = np.hypot(at[:, 0], at[:, 2])
    return float(radius.max() + radius.min()) / 2


def _held(name: str, facts: dict, mesh) -> dict:
    """The hand-written facts and what the finished mesh says about length and grip."""
    found = {key: facts[key] for key in ("grip", "kind", "ranged", "socket")}
    found.update(secondHand=facts.get("secondHand"), flame=facts.get("flame"))
    found["lengthMetres"] = float(np.ptp(_written(mesh.positions)[:, 1])) / METRE
    # only a hand's grip stands along +Y through the origin
    found["gripRadius"] = (_grip_radius(name, mesh) if facts["grip"] == "Hand"
                           else facts.get("gripRadius", GRIP_RADIUS))
    return found


def _manifest(name, facts, design, mesh, glb, textures, drop, drop_glb) -> dict:
    positions, lying = _written(mesh.positions), _written(drop.positions)
    found = {
        "schema": kit.contract("item_manifest")["schema"],
        "id": name,
        "slot": facts["slot"],
        "set": facts["set"],
        "tier": facts["tier"],
        "design": design,
        "model": {"bytes": len(glb), "triangles": len(mesh.faces), "vertices": len(positions),
                  "plates": len({_plate(chart) for chart, _, _ in mesh.parts}), "draws": 1,
                  "texturePixels": textures["base"].shape[0],
                  "min": positions.min(axis=0).tolist(), "max": positions.max(axis=0).tolist()},
        "hides": list(facts["hides"]),
        "drop": {"bytes": len(drop_glb), "triangles": len(drop.faces),
                 "radius": float(np.hypot(lying[:, 0], lying[:, 2]).max()), "height": float(lying[:, 1].max()),
                 "from": design},
        "icon": facts["icon"],
    }
    if facts["held"] is not None:
        found["held"] = _held(name, facts["held"], mesh)
    return found
