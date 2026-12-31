"""R085: the worn models have straps, at least one in each set (D-28)."""
import _details as d
from _accept import run

REQUIREMENTS = ("R085",)

SETS = {
    "leather": ["worn.head.leather-cap", "worn.body.leather-vest", "worn.hands.leather-gloves",
                "worn.legs.leather-leggings", "worn.feet.leather-boots", "worn.back.travel-cloak"],
    "iron": ["worn.head.iron-helm", "worn.body.chain-hauberk", "worn.hands.iron-gauntlets",
             "worn.legs.chain-chausses", "worn.feet.iron-boots", "worn.back.hooded-cloak",
             "worn.legs.plated-leggings"],
    "plate": ["worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets",
              "worn.legs.plate-greaves", "worn.feet.plate-sabatons", "worn.back.grave-mantle"],
    "sorcerer": ["worn.head.sorcerer-crown", "worn.body.sorcerer-regalia", "worn.hands.sorcerer-gauntlets",
                 "worn.legs.sorcerer-greaves", "worn.feet.sorcerer-sabatons", "worn.back.sorcerer-mantle"],
}


def each_set_has_a_strap():
    d.require([item for items in SETS.values() for item in items])
    segments = d.rig_segments()
    failures = []
    for name, items in SETS.items():
        def strapped(item):
            asset = d.read(f"{d.EQUIPMENT}/{item}.glb")
            soup = d.soup(asset)
            return any(d.is_soft(soup, part, asset.textures["surface"]) for part in d.straps(soup, segments))
        if not any(strapped(item) for item in items):
            failures.append(f"R085 set {name}: 0 straps on its {len(items)} items; wanted is a band of leather or "
                            f"cloth at most {d.STRAP_WIDTH} wide, {d.STRAP_ASPECT:.0f} times as long, on the piece")
    assert not failures, "\n".join(failures)


run(d.self_check, each_set_has_a_strap)
