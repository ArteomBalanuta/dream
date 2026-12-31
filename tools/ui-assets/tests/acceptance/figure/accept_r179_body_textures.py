"""R179: the player's body carries textures with painted or baked colour."""
import numpy as np

import _body as body
from _accept import run

REQUIREMENTS = ("R179",)


SIZE = 512                # actor_asset.json sizes.figure
SURFACE = (512, 256)      # actor_asset.json maps.surface.sizeOfBase 1 or 0.5
def the_body_has_base_and_surface_maps():
    glb = body.Glb(body.shipped(body.HUMAN))
    for primitive in glb.primitives():
        material = glb.json["materials"][primitive["material"]] if "material" in primitive else {}
        metallic = material.get("pbrMetallicRoughness", {})
        assert "baseColorTexture" in metallic, "R179 human.glb: no base colour map"
        base = glb.image(metallic["baseColorTexture"]["index"]).size
        assert base == (SIZE, SIZE), f"R179 human.glb: base map {base}, {SIZE} x {SIZE} expected"
        for slot, holder in (("metallicRoughnessTexture", metallic), ("occlusionTexture", material)):
            assert slot in holder, f"R179 human.glb: no surface map in {slot}"
            size = glb.image(holder[slot]["index"]).size
            assert size[0] == size[1] and size[0] in SURFACE, (
                f"R179 human.glb: surface map {size}, square of {SURFACE} expected")


def the_colour_is_painted():
    glb = body.Glb(body.shipped(body.HUMAN))
    used = []
    for primitive in glb.primitives():
        assert "TEXCOORD_0" in primitive["attributes"], "R179 human.glb: the mesh has no texture coordinates"
        metallic = glb.json["materials"][primitive["material"]]["pbrMetallicRoughness"]
        image = np.asarray(glb.image(metallic["baseColorTexture"]["index"]).convert("RGB"))
        uvs = glb.accessor(primitive["attributes"]["TEXCOORD_0"]).astype(float)
        _, faces = glb.triangles(primitive)
        used += [image[y, x] for x, y in body.texels(uvs, faces, image.shape[1], image.shape[0])]
    faults = body.flatness(used)
    assert not faults, "\n".join(f"R179 human.glb: {why}" for why in faults)

run(body.self_check, the_body_has_base_and_surface_maps, the_colour_is_painted)
