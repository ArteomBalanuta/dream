"""R131: amulets and rings have a drop and an icon but no worn or held model (D-29: they stay as they are)."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _design as D  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R131",)

# sha256 at commit 1fbfac0d: the two shared drop files, and the eight icons' pixels (_design.picture_hash)
DROPS = D.REPO / "dream" / "animations" / "drops"
DROPS_BEFORE = {
    "amulet.glb": "69611e8801e763a8e11bc25d156d0cb21b111fb1f4331fcac428f7f3fe8c2762",
    "ring.glb": "ebc7627086466b7a5151c4a028dd9e597db1239b1be6b91cc75ccede99021c75",
}
ICONS_BEFORE = {
    "gear.ward-pendant": "4cb27538ee42a5c20c4088552a0ccc46f07a7c73b925bb8f7ad04db0b4e12f04",
    "gear.bone-amulet": "c5422c41956a46c2640d49784f48b753c7bdd310635a82f330ff5f2378b16fee",
    "gear.iron-torc": "eba73b582e4392923c2a58951f8f4840d2db8fc423d6d7e7571325303e7f24d5",
    "gear.hollow-locket": "8616cf8e5c92ab0d20a028f3bcd341beaa96ca2c9921d4897456b0454d8f0552",
    "gear.iron-band": "dfc68c2d4564bd2f86df41d902004cde7886312fe6acfe03ea72c81250e60866",
    "gear.silver-ring": "741f90f120383915859a2cd54f7999a403d457d35b174ee319a836de2bb864d8",
    "gear.bone-ring": "45e44b7a9139fb583c24888005231e888c791e6b58f526f0589be754701aadde",
    "gear.blood-ring": "364f4b271f1b84f71882fbd594e93c68f79bbba805935707cb695597459b5449",
}


def test_r131_the_two_shared_drop_files_are_unchanged():
    D.report("R131", [f"drops/{name}: {'missing' if not (DROPS / name).is_file() else 'changed since 1fbfac0d'}"
                      for name, before in DROPS_BEFORE.items()
                      if not (DROPS / name).is_file() or D.file_hash(DROPS / name) != before])


def test_r131_the_eight_icons_keep_their_pixels():
    assert len(ICONS_BEFORE) == 8
    icons = D.icons()
    D.report("R131", [f"item.{key}: {'missing' if key not in icons else 'pixels differ from 1fbfac0d'}"
                      for key, before in ICONS_BEFORE.items()
                      if key not in icons or D.picture_hash(icons[key]) != before])


def test_r131_no_amulet_or_ring_has_a_model_or_a_drop_of_its_own():
    found = sorted(D.EQUIPMENT.glob("worn.neck.*")) + sorted(D.EQUIPMENT.glob("worn.ring.*"))
    D.report("R131", [f"{path.name}: amulets and rings have no model and share their drop" for path in found])


run(D.self_check, test_r131_the_two_shared_drop_files_are_unchanged, test_r131_the_eight_icons_keep_their_pixels,
    test_r131_no_amulet_or_ring_has_a_model_or_a_drop_of_its_own)
