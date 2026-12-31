"""R216: the brightness and saturation limits of icons are changed on purpose, with new numbers and a check that can
fail.

"Changed" is read as widened from the p99 of .46 at 1fbfac0d. If a later change narrows it on purpose, the case that
must pass is wrong."""
import json
from pathlib import Path

import numpy as np
from PIL import Image

import _numbers as n
from _accept import run

REQUIREMENTS = ("R216",)

ICON = "item.gear.plate-cuirass"    # the icon of the worn item that ships first
ATLAS = "dream/ui/items/items.png"
MASK = "dream/ui/items/items_mask.png"
SPRITES = "dream/ui/items/items.json"
PASS_P99 = 0.48    # chosen: over the .46 of check_items.py at 1fbfac0d
WORDS = r"p99|bright|ceiling|channel"


def _icon(peak: float = 0.0, level: int = 6):
    """The atlas written anew; with `peak`, the lit pixels of the icon at that 99th percentile."""
    def change(root: Path) -> None:
        with Image.open(root / ATLAS) as image:
            sheet = np.array(image.convert("RGBA"))
        if peak:
            r = json.loads((root / SPRITES).read_text(encoding="utf-8"))["sprites"][ICON]
            area = (slice(r["y"], r["y"] + r["h"]), slice(r["x"], r["x"] + r["w"]))
            with Image.open(root / MASK) as mask:
                glows = np.array(mask.convert("RGBA"))[area][..., 3] > 64
            sprite = sheet[area]
            lit = (sprite[..., 3] > 204) & ~glows    # the pixels check_items.py measures
            sprite[lit, :3] = np.round(n.peaked(sprite[lit, :3] / 255.0, peak) * 255)
        before = (root / ATLAS).read_bytes()
        data = n.png_bytes(sheet, level)
        (root / ATLAS).write_bytes(data if data != before else n.png_bytes(sheet, 1))

    return change


def the_colour_limits_of_icons_have_new_numbers_that_can_fail():
    failures = n.missing_checks(n.ROOT, (n.EQUIPMENT,)) + n.missing_files(ATLAS, MASK, SPRITES)
    if not n.missing_files(SPRITES) and ICON not in json.loads((n.ROOT / SPRITES).read_text(encoding="utf-8"))["sprites"]:
        failures.append(f"icon {ICON} missing in {SPRITES}")
    n.Judged(failures).report("R216")
    cases = [n.Case(f"{ICON} at p99 {PASS_P99}", _icon(PASS_P99), False, WORDS, (ICON,)),
             n.Case(f"{ICON} at p99 1.0", _icon(1.0), True, WORDS, (ICON,))]
    n.judge(cases, _icon(level=1), (n.OLD_ITEMS,), timeout=n.ITEMS_TIMEOUT_S).report("R216")


run(n.self_check, the_colour_limits_of_icons_have_new_numbers_that_can_fail)
