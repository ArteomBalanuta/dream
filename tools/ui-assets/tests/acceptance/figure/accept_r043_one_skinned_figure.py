"""R043: the player is drawn as one continuous skinned figure."""
import _body as body
from _accept import run

REQUIREMENTS = ("R043",)


def one_skin_one_mesh_one_primitive():
    glb = body.Glb(body.shipped(body.HUMAN))
    skins = len(glb.json.get("skins", []))
    nodes = [n for n in glb.json.get("nodes", []) if "mesh" in n]
    skinned = [n for n in nodes if "skin" in n]
    primitives = glb.primitives()
    assert (skins, len(nodes), len(skinned), len(primitives)) == (1, 1, 1, 1), (
        f"R043 human.glb: {skins} skins, {len(nodes)} mesh nodes of which {len(skinned)} skinned, "
        f"{len(primitives)} primitives; 1 of each expected")
    assert {"JOINTS_0", "WEIGHTS_0"} <= set(primitives[0]["attributes"]), "R043 human.glb: the mesh has no weights"


def the_surface_is_one_figure():
    found = body.pieces(*body.Glb(body.shipped(body.HUMAN)).mesh())
    assert found == 1, (f"R043 human.glb: {found} separate surfaces; one, or parts that reach {body.PIXEL} units "
                        "(1 px) into each other, expected")

run(body.self_check, one_skin_one_mesh_one_primitive, the_surface_is_one_figure)
