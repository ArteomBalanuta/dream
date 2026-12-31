"""R115: items that a player can tell apart by colour today can still be told apart by colour.

Measured: every two items of one slot whose main colours are at least 8 Lab apart at 1fbfac0d are still at least that
far apart. "Today" is what commit 1fbfac0d drew: each item's part model, its material colours under its tier's tint,
weighted by the area of the parts. Glow is left out on both sides.
"""
from itertools import combinations

import _sets
from _accept import run

REQUIREMENTS = ("R115",)
# look.setKinds.minLab of contracts/actor_asset.json: what the contract takes for two colours a player tells apart.
MIN_LAB = 8.0
# How many pairs of the colours below are that far apart, so that a changed table or slot rule cannot shrink the test.
PAIRS = 155

# At 1fbfac0d: the area-weighted mean linear albedo of each item, from ArmourMeshCatalog and WeaponMeshCatalog with
# EquipmentTintCatalog, EquipmentSurface.AccentMix and EquipmentShapeLibrary.
TODAY = {
    "held.gear.ward-lantern": (0.2436, 0.1284, 0.1147),
    "held.shield.buckler": (0.1610, 0.1292, 0.1142),
    "held.shield.kite": (0.1915, 0.1369, 0.0950),
    "held.shield.tower": (0.1436, 0.1173, 0.1097),
    "held.tool.blade": (0.2402, 0.2306, 0.2327),
    "held.tool.builder": (0.2485, 0.2178, 0.2049),
    "held.tool.lantern": (0.1411, 0.1015, 0.0881),
    "held.tool.maul": (0.1902, 0.1718, 0.1706),
    "held.tool.torch": (0.1741, 0.1028, 0.0617),
    "held.weapon.axe": (0.1913, 0.1785, 0.1662),
    "held.weapon.bone-staff": (0.3055, 0.2435, 0.2452),
    "held.weapon.bow": (0.2085, 0.1636, 0.0985),
    "held.weapon.dagger": (0.2208, 0.2111, 0.2160),
    "held.weapon.greatsword": (0.1933, 0.1941, 0.2160),
    "held.weapon.hammer": (0.1657, 0.1504, 0.1568),
    "held.weapon.hand-axe": (0.2000, 0.1730, 0.1643),
    "held.weapon.iron-blade": (0.2133, 0.2221, 0.2281),
    "held.weapon.mace": (0.2054, 0.1900, 0.1643),
    "held.weapon.short-bow": (0.2356, 0.1740, 0.1219),
    "held.weapon.short-sword": (0.2299, 0.2339, 0.2124),
    "held.weapon.spear": (0.1790, 0.1436, 0.1138),
    "held.weapon.staff": (0.1564, 0.0980, 0.0933),
    "held.weapon.sword": (0.2102, 0.2151, 0.1893),
    "worn.back.gossamer-wings": (0.1028, 0.0677, 0.1632),
    "worn.back.grave-mantle": (0.0984, 0.0748, 0.1269),
    "worn.back.hooded-cloak": (0.1082, 0.1410, 0.1096),
    "worn.back.sorcerer-mantle": (0.0879, 0.0625, 0.1458),
    "worn.back.travel-cloak": (0.1465, 0.1379, 0.1296),
    "worn.body.chain-hauberk": (0.1115, 0.1173, 0.1269),
    "worn.body.leather-vest": (0.1547, 0.1122, 0.0853),
    "worn.body.plate-cuirass": (0.1721, 0.1798, 0.2065),
    "worn.body.sorcerer-regalia": (0.1345, 0.0752, 0.1764),
    "worn.companion.ember-wisp": (0.2159, 0.0925, 0.0463),
    "worn.feet.iron-boots": (0.1342, 0.1345, 0.1293),
    "worn.feet.leather-boots": (0.1561, 0.1230, 0.1059),
    "worn.feet.plate-sabatons": (0.1306, 0.1343, 0.1535),
    "worn.feet.sorcerer-sabatons": (0.1289, 0.0740, 0.1817),
    "worn.hands.iron-gauntlets": (0.1432, 0.1504, 0.1507),
    "worn.hands.leather-gloves": (0.1485, 0.1176, 0.1013),
    "worn.hands.plate-gauntlets": (0.1809, 0.1905, 0.2186),
    "worn.hands.sorcerer-gauntlets": (0.2060, 0.1121, 0.1458),
    "worn.head.greathelm": (0.1519, 0.1554, 0.1833),
    "worn.head.iron-helm": (0.1282, 0.1367, 0.1393),
    "worn.head.leather-cap": (0.1409, 0.0998, 0.0778),
    "worn.head.sorcerer-crown": (0.1757, 0.0968, 0.1501),
    "worn.legs.chain-chausses": (0.1294, 0.1365, 0.1337),
    "worn.legs.leather-leggings": (0.1250, 0.0866, 0.0750),
    "worn.legs.plate-greaves": (0.1306, 0.1343, 0.1533),
    "worn.legs.plated-leggings": (0.1051, 0.1170, 0.1171),
    "worn.legs.sorcerer-greaves": (0.1144, 0.0717, 0.1604),
}


def slot(item):
    """One of the slots of contracts/item_manifest.json: every held item but a shield is in the main hand."""
    kind, group, _ = item.split(".")
    if kind == "worn":
        return group
    return "off hand" if group == "shield" else "main hand"


def pairs_apart():
    today = {item: _sets.lab(colour) for item, colour in TODAY.items()}
    return [(a, b, _sets.distance(today[a], today[b])) for a, b in combinations(sorted(TODAY), 2)
            if slot(a) == slot(b) and _sets.distance(today[a], today[b]) >= MIN_LAB]


def items_told_apart_today_still_are():
    assert len(TODAY) == 50, f"50 items expected, {len(TODAY)} recorded"
    pairs = pairs_apart()
    assert len(pairs) == PAIRS, f"{PAIRS} pairs told apart today expected, {len(pairs)} found in the table"
    _sets.require(sorted(TODAY))
    now = {item: _sets.main_colour(_sets.item_samples(item)) for item in TODAY}
    faults = [f"{a} and {b}: {_sets.distance(now[a], now[b]):.1f} Lab apart, {before:.1f} at 1fbfac0d, "
              f"at least {MIN_LAB} expected" for a, b, before in pairs if _sets.distance(now[a], now[b]) < MIN_LAB]
    assert not faults, f"R115: {len(faults)} of {len(pairs)} pairs\n" + "\n".join(faults[:20])


run(_sets.self_check, items_told_apart_today_still_are)
