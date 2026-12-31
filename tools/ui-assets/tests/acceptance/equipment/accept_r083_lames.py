"""R083: worn plate has overlapping plates."""
import _details as d
from _accept import run

REQUIREMENTS = ("R083",)

ITEMS = ["worn.body.plate-cuirass", "worn.hands.plate-gauntlets", "worn.legs.plate-greaves",
         "worn.feet.plate-sabatons"]


def the_plate_pieces_have_overlapping_lames():
    d.require(ITEMS)
    failures = []
    for item in ITEMS:
        row = d.longest_row(d.soup(d.read(f"{d.EQUIPMENT}/{item}.glb")))
        if row < d.ROW:
            failures.append(f"R083 {item}: at most {row} plates in a row overlap by {d.HALF_PIXEL} or more, "
                            f"at least {d.ROW} wanted")
    assert not failures, "\n".join(failures)


run(d.self_check, the_plate_pieces_have_overlapping_lames)
