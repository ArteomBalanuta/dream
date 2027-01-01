"""R129: the inventory icon of an item shows the same design as its worn or held model."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _design as D  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R129",)

# sha256 of each item's icon pixels at commit 1fbfac0d (_design.picture_hash): three drawings unrelated to the model
ICONS_BEFORE = {
    "gear.leather-cap": "18000038c178f122246f6efedb38a87060e0c082bb50ea1350d5222c736199ba",
    "gear.iron-helm": "11e1040d174d59cffb1a89d63ab2abe6aa4c720c34c32c830c28084d5b4c950b",
    "gear.greathelm": "9c9507f6de805697d9f880d4be512b0ac0c9cbfe071161f787899d1e4ceed4f8",
    "gear.sorcerer-crown": "45b9445a4dafa36943a282d85c49369fb17332ecd752d6f558935f137f78dcfc",
    "gear.leather-vest": "cb0f6835049bf1cfc83a257aa218c88e975e9160e47affb7db5aa410a501b865",
    "gear.chain-hauberk": "adb920af42f52f0a40c687c718ce5574dce82f11a083d1d4c435e0039704d49b",
    "gear.plate-cuirass": "54648fb42ac33ccc81227b3211cb57500430124c19cda83ecf5fca9035b3d3be",
    "gear.sorcerer-regalia": "6e55c25f98db16bd5a59738e17fe7d09a5ce6b3b993c0020e4dcfb95410e6541",
    "gear.leather-gloves": "56079365bbcff99f78385de7f2b8677b1948df81e6a0424e661bcd9a26d0f29e",
    "gear.iron-gauntlets": "cf03f14289ae9f6b871c422126ade792b284ba6bde610195c297dad4ee874ce9",
    "gear.plate-gauntlets": "b66d6ef72f4bb6f5e634c5822864b1ea918be38a9d907c2209a0cb729befff38",
    "gear.sorcerer-gauntlets": "12ac2105fcda4f26d68d1d2cf35281a807c3a29a509d90a21102c65004c993d9",
    "gear.leather-leggings": "8c79020497a5312fb324f48e7b4215b64861a56f696dc8796debc67f013f82bd",
    "gear.chain-chausses": "988577b989903364f8586ab25c3f7be55237416d235a6f2007311d6be5f0dd7b",
    "gear.plated-leggings": "c55e0ecf20a5fbbc1c83ecc7d1d2753024127f0087f9abb9ab01846d27e11be6",
    "gear.plate-greaves": "32d119eb64df87de52eb02b59d5dc9c52e5f854492b9d189919d67ef23db5c1a",
    "gear.sorcerer-greaves": "ea101215c56597487bb7d6221a6fae295d304feb6dc30bce763eaf4a9f365afd",
    "gear.leather-boots": "fc2e5b4b653a83ba20205b06491b7d1f474251ac527a8a276c04a3631de41e6d",
    "gear.iron-boots": "f96b6c2caf337f764624320995ddb05f18b8ca6ebc1679273aec82c5b8c5565a",
    "gear.plate-sabatons": "1327ca6b123d569353ca3a6243e7da4a0d74830c64d25f7fa01e909a7843a4d2",
    "gear.sorcerer-sabatons": "33e667d4f19b2367a5c5f94ec5c5369d80a130199e32c46a88ce5b07ffc6faf8",
    "gear.travel-cloak": "2946dbc8e384fe1af84508dc0bb932ecf17739bc33ae46598e800fd2b2a5ff93",
    "gear.hooded-cloak": "e66e959628975895e4f5ff6cfcdec2a0dc1c96e2fc13f99bb94bc74605ff06f9",
    "gear.grave-mantle": "7bfb49581d36ffe906f68a85485ffac8228c9d931e2c30432cad15b98e9565c1",
    "gear.sorcerer-mantle": "dfcfc9bb2ecffeebbaf251c07a696411dab3a700c61bdbb1f1ad9eba66e6efe5",
    "gear.gossamer-wings": "297b97f9b7117023a4e24058359844fe200c774fd02432eab9bf2ea59216cba5",
    "gear.ember-wisp": "ae301ef04c9ab23775a0c97e950df938c46850d8a27160b1601d318da049aabe",
    "gear.iron-dagger": "77a0cb26f389a21bf1d7d92e361009b4968e541e1c7b68b515be1879b14d36a9",
    "gear.short-sword": "cee404e278299b030c097930dfa8a3eb8305415e0c30eed6d28fae18889110d6",
    "gear.iron-blade": "a1840ec3a19aa529fa896684ee44cafbb3f95593f1b10509f74479083afafe4c",
    "gear.long-sword": "eea320ba812ccac83473f4a510e345bdbaeeaff89cf2e3817134697f33e3efc6",
    "gear.greatsword": "bc44d06a67cf07845a48208910faf957803291bbae72bae5529c1952c5e07b54",
    "gear.battle-axe": "2a41995af87061d2c27d6ce41632dfe11d9225e6dccdfc449b98e137b8e67e25",
    "gear.hand-axe": "d48b3e4f9098bbb01c07c8ef0f6d2c03721b67e6a1609de916c07ad5ecc53d9a",
    "gear.flanged-mace": "b5487fd45c7fe2fccde2942d8de2889a1b934130e4876b7b5602cbe35e6afa63",
    "gear.war-hammer": "45a2cca558b5ea0fafeab1518bb4ac603df65de8e7e95a5e9c7e658b28362bdb",
    "gear.hunting-spear": "b424fb4a8db6db9c5189b77d8880f7919979a189c17b94710ca7d6869252cc60",
    "gear.long-bow": "1841d0903530f27bb69ae3e1ebfe9c911d816acf044fcf872d1a3e032574dc8f",
    "gear.short-bow": "22644e403ce9198118523848d52c38a032ebc6e7b03c12d8572c4a639a68c0fa",
    "gear.ash-staff": "593602bcc1cfd15706463e2c875e88c4f5a2197e9c868dd71453a5b884240628",
    "gear.bone-staff": "bc59e69ae85d66aae15039acccf26a506f9e0d1ecaf1e8c2d721a0d68b92d481",
    "gear.wooden-buckler": "4668005cf7ba439c68c021d8b533d2b37a9ca15662d90f5a5a86d58f4f1458ca",
    "gear.kite-shield": "7654c977277d49ff4e2a386d7de8e9b47cabbd2444779af536dc550a4ee38dfb",
    "gear.tower-shield": "c447e5353b72ebe6cd5e9c523bd4fe4a8e05b846421172a44c67dbab99daa000",
    "tool.field-blade": "9b26cc114fbdeeef5d40a895c86afee04c60dc7f9263c8f0d7de32649ee7488e",
    "tool.stone-maul": "6292e822836b2f3b2f3965bbf62d983e57f01ca893703e57ef5b128a0b375da2",
    "tool.builder-hammer": "9732df4f5df9fafe684d2116eb3b5499a71e3de05a6644c8d81b7703995fbd1e",
    "tool.torch": "2273f39b424a24f0298a589490cbc27ca27428b059c6fea4e4d4949d64fa928e",
    "tool.survey-lantern": "eef242848836fa0bc23162e4f4d8e6fe0352f24bbd50b3073a82a605cdeb2df0",
    "gear.ward-lantern": "77927a8d7e18695038cdbb0c875ee44ba857b7244b9133691e142b1557a4248d",
}


def test_r129_every_item_icon_is_drawn_anew():
    assert len(ICONS_BEFORE) == len(D.ITEMS) == 50
    icons = D.icons()
    missing = [key for key in ICONS_BEFORE if key not in icons]
    assert not missing, f"R129: 50 icons expected, {len(missing)} missing, first: item.{missing[0]}"
    D.report("R129", [f"item.{key}: the icon still has the pixels of 1fbfac0d"
                      for key, before in ICONS_BEFORE.items() if D.picture_hash(icons[key]) == before])


def test_r129_every_icon_has_the_outline_of_its_model():
    """An icon must fit its own model, seen from some side, as well as any other model of its slot does."""
    D.require_files("R129")
    icons = D.icons()
    slot_of = {vid: ("MainHand" if vid.startswith(("held.weapon", "held.tool", "held.gear")) else
                     vid.rsplit(".", 1)[0]) for vid in D.ITEMS}
    outlines = {vid: D.alpha_outline(icons[D.ICON_KEY[vid]][..., 3]) for vid in D.ITEMS}
    points = {vid: D.surface(D.read(D.paths(vid)[1]), omit=(D.manifest(vid).get("icon") or {}).get("omit") or ())[0]
              for vid in D.ITEMS}

    def rivals(vid):
        same = [other for other in D.ITEMS if slot_of[other] == slot_of[vid]]
        return same if len(same) > 1 else list(D.ITEMS)   # the companion is alone in its slot

    # every model is searched once, for all the icons it is compared with
    fits = {}
    for model in D.ITEMS:
        wanted = [vid for vid in D.ITEMS if model in rivals(vid)]
        for vid, fit in zip(wanted, D.outline_fits([outlines[v] for v in wanted], points[model])):
            fits[vid, model] = fit

    problems = []
    for vid in D.ITEMS:
        own = fits[vid, vid]
        best, other = max((fits[vid, model], model) for model in rivals(vid) if model != vid)
        if own < best - D.OUTLINE_MARGIN:
            problems.append(f"{vid}: item.{D.ICON_KEY[vid]} fits its own model {own:.2f} and {other} {best:.2f}, "
                            f"limit {D.OUTLINE_MARGIN} below the best")
    D.report("R129", problems)


run(D.self_check, test_r129_every_item_icon_is_drawn_anew, test_r129_every_icon_has_the_outline_of_its_model)
