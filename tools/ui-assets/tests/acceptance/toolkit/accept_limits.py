"""No limit of D-toolchain.md 4.1 that refused better assets is merely removed: each still refuses an absurd one.

One function a row. Everything runs in a temporary copy of the repository, and each broken example stands beside a
harmless sibling that changes the same thing of the same file; see _limits_copy.py for what counts as a refusal.
The limits that lived in C# tests and in check_char.py are asked of the new assets.
"""
import io

import numpy as np
from PIL import Image

from _accept import run
from _limits_copy import (ACTOR_ABSURD, UI_ABSURD, acted, actors, copy, hooked, item_refusals, padded, refusals,
                          refused_actors, room, source_probe, ui_refusals, ui_total)
from _limits_glb import DROP_HOOK, item_files, pad_glb, read_glb, split_primitives

REQUIREMENTS = ("R218",)

GROUND = "tools/ui-assets/groundkit.py"
DROP = "dagger"
DROP_FILE = f"dream/animations/drops/{DROP}.glb"


def r218_a_generator_with_an_unlisted_import_is_refused():
    found = source_probe("import trimesh\n")
    assert found, "no check refuses a generator that imports trimesh: the list of 4.1 is gone"


def r218_an_absurd_interface_folder_is_refused():
    assert ui_refusals(ui_total() + UI_ABSURD), f"no check refuses {UI_ABSURD} more bytes in dream/ui"


def _drop_refusals(broken: dict, sibling: dict) -> list[str]:
    assert (copy() / DROP_FILE).is_file(), f"{DROP_FILE} is not there"
    return refusals(("drops",), broken, sibling, older=("check_drops",))


def r218_an_absurd_drop_file_is_refused():
    found = _drop_refusals(padded({DROP_FILE: 5_000_000}), padded({DROP_FILE: room(DROP_FILE)}))
    assert found, f"no check refuses a drop of 5,000,000 bytes{acted()}"


def r218_an_absurd_drop_mesh_is_refused():
    broken = hooked({}, (GROUND, DROP_HOOK), {"LIMITS_DROP": f"{DROP}:tris:200"})
    sibling = hooked({}, (GROUND, DROP_HOOK), {"LIMITS_DROP": f"{DROP}:tris:2"})
    found = _drop_refusals(broken, sibling)
    assert found, f"no check refuses a drop of 200 times the triangles of today's{acted()}"


def r218_a_garish_drop_is_refused():
    broken = hooked({}, (GROUND, DROP_HOOK), {"LIMITS_DROP": f"{DROP}:paint:1.0"})
    sibling = hooked({}, (GROUND, DROP_HOOK), {"LIMITS_DROP": f"{DROP}:paint:0.02"})
    found = _drop_refusals(broken, sibling)
    assert found, f"no check refuses a drop painted in pure magenta{acted()}"


def r218_a_glaring_icon_sheet_is_refused():
    name = "dream/ui/items/items.png"
    sheet = np.asarray(Image.open(copy() / name).convert("RGBA")).copy()

    def png(pixels) -> bytes:
        out = io.BytesIO()
        Image.fromarray(pixels, "RGBA").save(out, "PNG")
        return out.getvalue()

    glaring = sheet.copy()
    top = np.maximum(glaring[..., :3].max(axis=-1, keepdims=True), 1).astype(np.float64)
    glaring[..., :3] = np.round(glaring[..., :3] * (255.0 / top)).astype(np.uint8)  # full brightness, hue kept
    slight = sheet.copy()
    slight[0, 0, 0] ^= 1
    found = refusals(("dream/ui", '"ui"'), {"files": {name: png(glaring)}}, {"files": {name: png(slight)}},
                     older=("check_items",))
    assert found, "no check refuses icons drawn at full brightness"


def r218_an_absurd_actor_file_is_refused():
    ceilings = actors()
    refused = refused_actors({name: ACTOR_ABSURD for name in ceilings})
    assert refused == set(ceilings), f"no ceiling refuses {ACTOR_ABSURD} bytes for {sorted(set(ceilings) - refused)}"


# the limits that lived in C# tests and in check_char.py, asked of the new assets -----------------

def r218_an_item_with_too_many_triangles_is_refused():
    # 1004 triangles stand against 12044; ItemManifest allows a one-hand weapon 1500.
    found = item_refusals(item_files(model_rings=250), item_files())
    assert found, "no check refuses a made-up held weapon of 12,044 triangles: no limit holds for new items"


def _bodies() -> list[str]:
    out = []
    for path in sorted((copy() / "dream" / "animations").rglob("*.glb")):
        marker = read_glb(path.read_bytes())[0].get("asset", {}).get("extras", {}).get("dreamActor", {})
        if marker.get("kind") == "body":
            out.append(path.relative_to(copy()).as_posix())
    return out


def r218_a_body_in_forty_materials_is_refused():
    bodies = _bodies()
    assert bodies, ("no skinned body of the new figure ships (no GLB marked dreamActor kind body), so nothing holds "
                    "the materials and skin of the player that check_char.py limited")
    name = bodies[0]
    data = (copy() / name).read_bytes()
    found = refusals(("players", "dreamActor", "read_asset", "body"), {"files": {name: split_primitives(data, 40)}},
                     {"files": {name: pad_glb(data, room(name))}})
    assert found, f"no check refuses {name} drawn in 40 primitives with 40 materials"


run(
    r218_a_generator_with_an_unlisted_import_is_refused,
    r218_an_absurd_interface_folder_is_refused,
    r218_an_absurd_drop_file_is_refused,
    r218_an_absurd_drop_mesh_is_refused,
    r218_a_garish_drop_is_refused,
    r218_a_glaring_icon_sheet_is_refused,
    r218_an_absurd_actor_file_is_refused,
    r218_an_item_with_too_many_triangles_is_refused,
    r218_a_body_in_forty_materials_is_refused,
)
