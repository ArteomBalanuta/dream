"""R095: worn pieces are bound to the player's skeleton."""
import _bend
from _accept import run

REQUIREMENTS = ("R095",)

WORN = tuple(f"worn.{slot}.{name}" for slot, names in (
    ("head", ("leather-cap", "iron-helm", "greathelm", "sorcerer-crown")),
    ("body", ("leather-vest", "chain-hauberk", "plate-cuirass", "sorcerer-regalia")),
    ("hands", ("leather-gloves", "iron-gauntlets", "plate-gauntlets", "sorcerer-gauntlets")),
    ("legs", ("leather-leggings", "chain-chausses", "plated-leggings", "plate-greaves", "sorcerer-greaves")),
    ("feet", ("leather-boots", "iron-boots", "plate-sabatons", "sorcerer-sabatons")),
    ("back", ("travel-cloak", "hooded-cloak", "grave-mantle", "sorcerer-mantle", "gossamer-wings")),
    ("companion", ("ember-wisp",))) for name in names)


def every_worn_model_is_skinned_to_the_rig():
    assert len(WORN) == 27
    paths = _bend.item_paths(WORN)
    problems = _bend.missing_files("R095", paths, "worn models")
    joints = _bend.rig_joint_names()
    for name, path in zip(WORN, paths):
        if path.is_file():
            problems += [f"R095 {name}: {why}" for why in _bend.skin_problems(path.read_bytes(), joints)]
    _bend.report(problems)


run(_bend.self_check, every_worn_model_is_skinned_to_the_rig)
