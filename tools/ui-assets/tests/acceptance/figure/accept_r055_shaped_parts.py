"""R055: the figure has shaped shoulders, calves, forearms, hands and boots."""
import _body as body
from _accept import run

REQUIREMENTS = ("R055",)


# part -> (joint at the start, joint at the end, from, to, as shares of that bone)
BONES = {
    "calf": ("shin", "foot", .1, .9),
    "forearm": ("forearm", "hand", .1, .9),
    "hand": ("hand", "fingers", .15, 1.5),            # past the finger joint to the tips
}


def every_part_is_shaped():
    points, faces = body.body()
    at = body.joints()
    faults = []
    for side, sign in (("l", 1), ("r", -1)):
        for part, (start, end, first, last) in BONES.items():
            loops = body.part_loops(points, faces, at[f"{start}-{side}"], at[f"{end}-{side}"], first, last)
            faults += [f"R055 {part}-{side}: {why}" for why in body.shape_faults(loops)]
        faults += [f"R055 shoulder-{side}: {why}"
                   for why in body.shape_faults(body.shoulder_loops(points, faces, sign))]
        faults += [f"R055 boot-{side}: {why}" for why in body.shape_faults(body.boot_loops(points, faces, sign))]
    assert not faults, "\n".join(faults[:20])

run(body.self_check, every_part_is_shaped)
