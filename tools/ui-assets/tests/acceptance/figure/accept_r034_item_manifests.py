"""R034: catalogues are one file per item: <id>.json beside <id>.glb, and no file lists two items."""
import _rig

from _accept import run

REQUIREMENTS = ("R034",)


def every_item_has_a_manifest_of_its_own():
    found = len(list(_rig.EQUIPMENT.glob("*.json")))
    assert found, f"R034: at least 1 item manifest expected, 0 found in {_rig.EQUIPMENT}"
    _rig.refuse("R034", _rig.manifest_problems(_rig.EQUIPMENT))


run(_rig.self_check, every_item_has_a_manifest_of_its_own)
