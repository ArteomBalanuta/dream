"""R028: the asset format is settled as a contract (actor_asset.json), and what ships obeys it."""
import _rig

from _accept import run

REQUIREMENTS = ("R028",)

KINDS = ("body", "worn", "held", "drop")
ATTRIBUTES = ("POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0", "indices")
MAPS = ("base", "surface", "glow")
LIMITS = ("fileBytes", "vertices", "triangles", "texturePixels", "textures", "glowMaps", "joints")
# Source art of 450 MB that is not a shipped actor file.
NOT_SHIPPED = "library"


def the_contract_states_the_format():
    fmt = _rig.contract("actor_asset")
    problems = [f"actor_asset.json states no {part} '{name}'"
                for part, names in (("kinds", KINDS), ("attributes", ATTRIBUTES), ("maps", MAPS), ("limits", LIMITS))
                for name in names if name not in fmt.get(part, {})]
    if not fmt.get("rules"):
        problems.append("actor_asset.json states no rules")
    _rig.refuse("R028", problems)


def every_shipped_actor_file_obeys_it():
    fmt, rig = _rig.contract("actor_asset"), _rig.contract("human_rig")
    names = [joint["name"] for joint in rig["joints"]]
    marked, problems = 0, []
    for path in sorted(_rig.ANIMATIONS.rglob("*.glb")):
        shown = path.relative_to(_rig.ANIMATIONS).as_posix()
        if shown.split("/")[0] == NOT_SHIPPED:
            continue
        data = path.read_bytes()
        try:
            document, _ = _rig.read_glb(data)
        except ValueError as why:
            problems.append(f"{shown}: {why}")
            continue
        if _rig.marker_of(document) is None:
            continue
        marked += 1
        problems += [f"{shown}: {line}" for line in _rig.asset_problems(data, fmt, names, rig["version"])]
    assert marked, f"R028: at least 1 file with asset.extras.dreamActor expected, 0 found below {_rig.ANIMATIONS}"
    _rig.refuse("R028", problems)


run(_rig.self_check, the_contract_states_the_format, every_shipped_actor_file_obeys_it)
