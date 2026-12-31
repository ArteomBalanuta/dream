"""R037: the new look of the player and the equipment suits a gothic, isometric action RPG.

A test can only hold the colours dark and muted. For the user's eye: the four full sets (leather, iron, plate,
sorcerer), in the pictures of `python tools/ui-assets/pictures set <set>` and worn in the game.
"""
import numpy as np

import _body as body
from _accept import run

REQUIREMENTS = ("R037",)


WORN = {
    "head": "leather-cap iron-helm greathelm sorcerer-crown",
    "body": "leather-vest chain-hauberk plate-cuirass sorcerer-regalia",
    "hands": "leather-gloves iron-gauntlets plate-gauntlets sorcerer-gauntlets",
    "legs": "leather-leggings chain-chausses plated-leggings plate-greaves sorcerer-greaves",
    "feet": "leather-boots iron-boots plate-sabatons sorcerer-sabatons",
    "back": "travel-cloak hooded-cloak grave-mantle sorcerer-mantle gossamer-wings",
    "companion": "ember-wisp",
}
HELD = {
    "weapon": "dagger short-sword iron-blade sword greatsword axe hand-axe mace hammer spear bow short-bow staff "
              "bone-staff",
    "shield": "buckler kite tower",
    "tool": "blade maul builder torch lantern",
    "gear": "ward-lantern",
}
ITEMS = [f"{kind}.{slot}.{name}" for kind, table in (("worn", WORN), ("held", HELD))
         for slot, names in table.items() for name in names.split()]
def the_colours_of_the_equipment_are_muted_and_dark():
    folder = body.ANIMATIONS / "equipment"
    missing = [item for item in ITEMS if not (folder / f"{item}.glb").is_file()]
    assert len(ITEMS) == 50 and not missing, (
        f"R037: 27 worn and 23 held models expected in {folder}, {len(ITEMS) - len(missing)} found; "
        f"missing: {', '.join(missing[:8])}")
    used = []
    for item in ITEMS:
        glb = body.Glb((folder / f"{item}.glb").read_bytes())
        for primitive in glb.primitives():
            material = glb.json["materials"][primitive["material"]] if "material" in primitive else {}
            base = material.get("pbrMetallicRoughness", {}).get("baseColorTexture")
            assert base, f"R037 {item}: no base colour map"
            image = np.asarray(glb.image(base["index"]).convert("RGB"))
            uvs = glb.accessor(primitive["attributes"]["TEXCOORD_0"]).astype(float)
            _, faces = glb.triangles(primitive)
            used += [image[y, x] for x, y in body.texels(uvs, faces, image.shape[1], image.shape[0])]
    faults = body.loudness(np.concatenate(used) / 255)
    assert not faults, "\n".join(f"R037 equipment: {why}" for why in faults)

run(body.self_check, the_colours_of_the_equipment_are_muted_and_dark)
