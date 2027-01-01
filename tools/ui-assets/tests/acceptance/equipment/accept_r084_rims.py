"""R084: worn plate has rolled rims."""
import _details as d
from _accept import run

REQUIREMENTS = ("R084",)

ITEMS = ["worn.body.plate-cuirass", "worn.hands.plate-gauntlets", "worn.legs.plate-greaves",
         "worn.feet.plate-sabatons", "worn.head.greathelm"]


def the_plate_pieces_have_rolled_rims():
    d.require(ITEMS)
    segments = d.rig_segments()
    failures = []
    for item in ITEMS:
        thick, total = d.rim_lengths(d.soup(d.read(f"{d.EQUIPMENT}/{item}.glb")), segments)
        if total <= 0:
            failures.append(f"R084 {item}: no rim of a plate could be measured")
        elif thick < d.RIM_SHARE * total:
            failures.append(f"R084 {item}: {thick / total:.0%} of {total:.2f} units of rim are {d.RIM_THICKER} times "
                            f"as thick as the plate {d.RIM_INWARD} further in, at least {d.RIM_SHARE:.0%} wanted")
    assert not failures, "\n".join(failures)


run(d.self_check, the_plate_pieces_have_rolled_rims)
