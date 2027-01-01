"""Holds equipment/_bands.py and equipment/_limits.py to the design's clearance table and limits, row by row, and to
item_manifest.json and actor_asset.json wherever those hold the same number.
Usage: python check_limits.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import importlib
import re
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from contracts import artkit as kit

GATE = "quick"
MISSING = object()

# The clearance table, row by row. A pair is a band (inner, outer) or two ends along a bone or an axis.
BANDS = {
    "Head": {"HEAD": (.012, .075), "HEAD_CREST_HALF_WIDTH": .26, "HEAD_CREST_HEIGHT": .55,
             "HEAD_CREST_Z": (-.32, .24), "HEAD_BRIM": .12},
    "Neck": {"BODY_COLLAR": (.008, .036), "BODY_COLLAR_END_T": .55, "HEAD_SKIRT_TOP": .050,
             "HEAD_SKIRT_EDGE": (.080, .110), "HEAD_SKIRT_END_T": (.10, .30), "BACK_COLLAR": (.120, .200),
             "BACK_COLLAR_OPEN_DEGREES": 140},
    "Shoulder": {"BODY_SLEEVE": (.008, .022), "PAULDRON": (.024, .120), "PAULDRON_INNER": .070,
                 "PAULDRON_INNER_X": (.60, .72)},
    "Shoulder, back piece": {"BACK_YOKE": (.080, .175), "BACK_YOKE_X": .72},
    "Chest and back": {"BODY_CHEST": (.008, .075), "BODY_KEEL": .095, "BODY_BACK": (.008, .070),
                       "BACK_PIECE_MIN": .080},
    "Waist": {"LEGS_WAIST": (.008, .016), "BODY_WAIST": (.020, .120), "BODY_WAIST_BELOW_HIP": .10},
    "Upper thigh": {"THIGH_UPPER_T": .55, "LEGS_THIGH": (.008, .034), "BODY_SKIRT": (.042, .130),
                    "BODY_SKIRT_END_T": .55, "BODY_TABARD_END_T": .95, "BACK_CLOTH_MIN": .140},
    "Lower thigh and knee": {"LEGS_HOSE": (.008, .020), "LEGS_PLATE": (.026, .100)},
    "Upper arm and elbow": {"UPPER_ARM_LOWEST": .15, "BODY_ARM_PLATE": (.024, .034), "HANDS_PLATE": (.040, .085)},
    "Forearm": {"BODY_SLEEVE_END_T": .45, "HANDS_CUFF_FROM_T": .30, "HANDS_CUFF": (.030, .085),
                "HANDS_CUFF_LOW_INNER": .008},
    "Hand": {"HANDS_HAND": (.004, .030), "HANDS_GRIP_SIDE_MAX": .008},
    "Shin": {"LEGS_HOSE_END_T": .86, "FEET_SHAFT": (.024, .036), "FEET_SHAFT_TURNED_MAX": .046,
             "FEET_SHAFT_TOP_T": (.55, .70), "LEGS_GREAVE": (.042, .085), "LEGS_GREAVE_END_T": (.86, .93)},
    "Ankle and foot": {"FEET_FOOT": (.008, .070), "SOLE_TOLERANCE": .003},
    "Around the wisp": {"WISP_CLEAR": .10},
    "Shield arm": {"SHIELD_ARM_CLEAR": .100},
    "Layers": {"LAYER_GAP": .004, "TOLERANCE": .002},
}
TRIANGLES = {"MainHand": 1500, "OffHand": 1200, "Head": 2000, "Body": 4500, "Hands": 2400, "Feet": 1900,
             "Legs": 2200, "Back": 1800, "Companion": 600}
# The checks and the changed limits, row by row.
LIMITS = {
    "check_item_manifests": {"BYTES_BODY": 800_000, "BYTES_OTHER": 500_000, "BYTES_TOGETHER": 30_000_000,
                             "LENGTH_TOLERANCE": .02, "MANIFEST_BYTES": 16_000, "MAX_DRAWS": 2,
                             "MAX_VERTICES": 40_000},
    "check_fit": {"FIT_TOLERANCE": .002, "GRIP_RADIUS": (.022, .030)},
    "check_surfaces": {"OPEN_EDGES": 0, "MAX_WEIGHTS": 4, "WEIGHT_SUM_TOLERANCE": .01,
                       "EDGE_THICKNESS": (.010, .016)},
    "check_clipping": {"SHOW_THROUGH": .005, "SHOW_THROUGH_GOAL": .002, "CROSSINGS": .0015, "CROSSING_DEPTH": .004,
                       "PATCH_PIXELS": 2, "DISTORTION": ((60, .04), (115, .125)), "SUPERSAMPLE": 4},
    "check_forms": {"FLAT_PATCH": .12, "OUTLINE_DIFFERENCE": .12, "LAMES": 3, "LAME_OVERLAP": .012,
                    "RIM_SHARE": .80, "BLADE_TIP_WIDTH": .60, "BLADE_TIP_AT": (.10, .90), "BLADE_EDGE": .004,
                    "FULLER_DEPTH": .003, "AXE_ARC": .12, "BOW_THINNING": .40, "SHIELD_RISE": .06,
                    "SHIELD_RIM": .010, "TAPER_EXEMPT": ("held.weapon.iron-blade",)},
    "check_sets": {"SET_OUTLINE_SHARED": .88, "PIXELS_PER_UNIT": 40, "PLATE_SET_TRIANGLES": (9000, 13000),
                   "SET_TRIANGLES": 13_000},
    "R208 ui": {"UI_BYTES": 22_000_000},
    "R209 drops": {"DROP_TRIANGLES": 1200, "DROP_BYTES": 90_000, "DROP_BYTES_TOGETHER": 3_000_000,
                   "DROP_PIXELS": 128, "DROP_DENSITY": .5, "DROP_SIZE_TOLERANCE": .15, "DROP_RADIUS": .7,
                   "DROP_HEIGHT": .45},
    "R212 plates": {"PLATES": (2, 24), "WISP_PLATES": (2, 6)},
    "R213 triangles": {"TRIANGLES": TRIANGLES, "TRIANGLES_MIN": 300},
    "R215 drop colour": {"DROP_SATURATION_P95": .80, "DROP_CHROME": (.60, .002), "DROP_VALUE_P99": (.10, .40),
                         "DROP_VALUE_MEAN": (.05, .28)},
    "R216 icons": {"ICON_P99": (.30, .58), "ICON_P999": .62, "ICON_SATURATION_P90": .75, "ICON_GRADE_CEILING": .54},
    "R223 texture": {"TEXTURE_PIXELS": 256, "TEXTURE_PIXELS_BODY": 512, "TEXTURE_PIXELS_WISP": 128,
                     "TEXELS_PER_UNIT": 48},
    "R224 colour": {"ALBEDO_CEILING": .42, "DROP_ALBEDO": .40, "ALBEDO_PERCENTILE": 99.9, "ALBEDO_MEAN_MIN": .03,
                    "GLOW_ABOVE": .2, "GLOW_SHARE": .02},
    "check_paint": {"PLATE_VALUE_SPREAD": .18, "PLATE_MEAN_TOLERANCE": .25, "ROUGHNESS_SPREAD": .10,
                    "GOLD_SHARE": .12,
                    "GOLD_SHARE_OF": {"worn.head.sorcerer-crown": .42, "held.gear.ward-lantern": .88},
                    "GOLD_BONE_UP": .05, "TRIM_SHARE": (.05, .25), "TRIM_TOLERANCE": .03, "TRIM_TEXEL": .5,
                    "SLOT_LAB": 8},
    "group art": {"ART_SECONDS": 180, "PART_SECONDS": 900},
}
SAMPLES = ("held.weapon.sword", "worn.body.plate-cuirass")


def held_to(module, rows: dict) -> list[str]:
    """What `module` gets wrong of `rows`: a constant that is missing or holds another value."""
    problems = []
    for row, constants in rows.items():
        for name, wanted in constants.items():
            found = getattr(module, name, MISSING)
            if found is MISSING:
                problems.append(f"{row}: no {name}")
            elif found != wanted:  # a Band compares equal to its pair
                problems.append(f"{row}: {name} is {found}, not {wanted}")
    return problems


def bands_match_the_clearance_table() -> list[str]:
    module = importlib.import_module("equipment._bands")
    problems = held_to(module, BANDS)
    for name in ("BODY_COLLAR", "BODY_CHEST", "BODY_BACK", "BODY_WAIST", "BODY_SKIRT", "BODY_SLEEVE",
                 "BODY_ARM_PLATE", "PAULDRON"):
        band = getattr(module, name, None)
        if not isinstance(band, module.Band) or not 0 < band.inner < band.outer:
            problems.append(f"{name} is {band!r}, not a Band from inside to outside")
    return problems


def limits_match_the_checks_and_changed_limits() -> list[str]:
    module = importlib.import_module("equipment._limits")
    problems = held_to(module, LIMITS)
    if getattr(module, "SAMPLES", None) != SAMPLES:
        problems.append(f"SAMPLES is {getattr(module, 'SAMPLES', None)}, not {SAMPLES}")
    return problems


def contract_numbers() -> list[tuple[str, object, str]]:
    """(where a contract holds it, its value, the constant that holds the same number)."""
    manifest, asset = kit.contract("item_manifest"), kit.contract("actor_asset")
    fields = manifest["fields"]

    def by_slot(key, slot):
        return fields[key]["bySlot"][slot]

    found = [("maxBytes", manifest["maxBytes"], "MANIFEST_BYTES"),
             ("model.vertices", fields["model.vertices"]["range"][1], "MAX_VERTICES"),
             ("limits.vertices", asset["limits"]["vertices"], "MAX_VERTICES"),
             ("model.draws", fields["model.draws"]["range"][1], "MAX_DRAWS"),
             ("model.plates", fields["model.plates"]["range"], "PLATES"),
             ("model.plates wisp", by_slot("model.plates", "Companion"), "WISP_PLATES"),
             ("held.lengthMetres", fields["held.lengthMetres"]["tolerance"], "LENGTH_TOLERANCE"),
             ("held.gripRadius", fields["held.gripRadius"]["range"], "GRIP_RADIUS"),
             ("drop.bytes", fields["drop.bytes"]["range"][1], "DROP_BYTES"),
             ("drop.triangles", fields["drop.triangles"]["range"][1], "DROP_TRIANGLES"),
             ("drop.radius", fields["drop.radius"]["range"][1], "DROP_RADIUS"),
             ("drop.height", fields["drop.height"]["range"][1], "DROP_HEIGHT"),
             ("albedoCeiling", asset["albedoCeiling"], "ALBEDO_CEILING"),
             ("limits.albedoPercentile", asset["limits"]["albedoPercentile"], "ALBEDO_PERCENTILE"),
             ("plateAlbedoMeanTolerance", asset["limits"]["plateAlbedoMeanTolerance"], "PLATE_MEAN_TOLERANCE"),
             ("weightSumTolerance", asset["weightSumTolerance"], "WEIGHT_SUM_TOLERANCE"),
             ("trimShare", asset["trimShare"], "TRIM_SHARE"),
             ("sizes.drop", asset["sizes"]["drop"], "DROP_PIXELS"),
             ("sizes.other", asset["sizes"]["other"], "TEXTURE_PIXELS"),
             ("sizes.bodySlot", asset["sizes"]["bodySlot"], "TEXTURE_PIXELS_BODY"),
             ("sizes.wisp", asset["sizes"]["wisp"], "TEXTURE_PIXELS_WISP")]
    for slot in TRIANGLES:
        low, high = by_slot("model.triangles", slot)
        found.append((f"model.triangles {slot} low", low, "TRIANGLES_MIN"))
        found.append((f"model.triangles {slot}", high, f"TRIANGLES[{slot}]"))
        found.append((f"model.bytes {slot}", by_slot("model.bytes", slot)[1],
                      "BYTES_BODY" if slot == "Body" else "BYTES_OTHER"))
        largest = by_slot("model.texturePixels", slot)[1]
        name = {"Body": "TEXTURE_PIXELS_BODY", "Companion": "TEXTURE_PIXELS_WISP"}.get(slot, "TEXTURE_PIXELS")
        found.append((f"model.texturePixels {slot}", largest, name))
    return found


def differing(module, numbers) -> list[str]:
    problems = []
    for where, value, constant in numbers:
        name, _, key = constant.partition("[")
        held = getattr(module, name, MISSING)
        if held is not MISSING and key:
            held = held.get(key.rstrip("]"), MISSING)
        if held is MISSING:
            problems.append(f"{where}: no {constant}")
        elif (list(held) if isinstance(held, tuple) else held) != value:
            problems.append(f"{where} holds {value}, {constant} is {held}")
    return problems


def limits_match_the_contracts() -> list[str]:
    return differing(importlib.import_module("equipment._limits"), contract_numbers())


def todays_colours_cover_every_part_model() -> list[str]:
    colours = getattr(importlib.import_module("equipment._limits"), "TODAY_COLOURS", None)
    if colours is None:
        return ["no TODAY_COLOURS"]
    problems = []
    worn = [name for name in colours if name.startswith("worn.")]
    held = [name for name in colours if name.startswith("held.")]
    if (len(worn), len(held), len(colours)) != (27, 23, 50):
        problems.append(f"TODAY_COLOURS has {len(worn)} worn and {len(held)} held of {len(colours)}, not 27 and 23")
    pattern = kit.contract("item_manifest")["fields"]["id"]["pattern"]
    problems += [f"TODAY_COLOURS: {name} is no visual id" for name in colours if not re.match(pattern, name)]
    problems += [f"TODAY_COLOURS: no {name}" for name in SAMPLES if name not in colours]
    for name, pair in colours.items():
        flat = [channel for colour in pair for channel in colour]
        if len(pair) != 2 or len(flat) != 6 or not all(0 < channel <= .42 for channel in flat):
            problems.append(f"TODAY_COLOURS: {name} is {pair}, not a mean and an accent colour")
    return problems


def a_wrong_number_is_reported() -> list[str]:
    """The check's own failing example."""
    class Wrong:
        HEAD = (.012, .080)
        TRIANGLES = {"Body": 4600}

    found = held_to(Wrong, {"Head": {"HEAD": (.012, .075), "HEAD_BRIM": .12}})
    found += differing(Wrong, [("triangles", 4500, "TRIANGLES[Body]"), ("triangles", 600, "TRIANGLES[Companion]")])
    if len(found) != 4:
        return [f"a wrong and a missing constant are reported as {found}"]
    return []


CASES = (bands_match_the_clearance_table, limits_match_the_checks_and_changed_limits, limits_match_the_contracts,
         todays_colours_cover_every_part_model, a_wrong_number_is_reported)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN", help="only the cases whose name matches")
    options = parser.parse_args()
    cases = [case for case in CASES if options.only is None or fnmatch.fnmatch(case.__name__, options.only)]
    if not cases:
        print(f"no case matches {options.only}")
        return 2
    problems = []
    for case in cases:
        try:
            problems += [f"{case.__name__}: {problem}" for problem in case()]
        except Exception as error:  # one broken case must not hide the others
            problems.append(f"{case.__name__}: {type(error).__name__}: {' '.join(str(error).split())}")
    for problem in problems:
        print("FAIL", problem)
    print(f"limits: {len(problems)} problems in {len(cases)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
