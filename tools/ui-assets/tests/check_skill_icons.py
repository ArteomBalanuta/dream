"""The eight new skill icons (tools/ui-assets/skill_icons.py), measured as the quickbar shows them.

Draws them, holds them to the limits of the Bolt and Mend icons at 40 and 30 px, compares them with every
other skill icon on the sheets, and measures what packing them adds to the HUD sheet. Writes only into a
temporary folder.
"""
from __future__ import annotations

import json
import sys
import tempfile
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
TOOLS = ROOT / "tools" / "ui-assets"
sys.path.insert(0, str(TOOLS))

import skill_icons  # noqa: E402
import uiart as U  # noqa: E402

SKILLS = ROOT / "dream" / "config" / "content" / "skills.json"
HUD = ROOT / "dream" / "ui" / "hud" / "hud.json"
ITEMS = ROOT / "dream" / "ui" / "items" / "items.json"
OLD_SKILLS = ("skill.cleave", "skill.bolt", "skill.mend")

# The limits check_hud.py sets for the Bolt and Mend icons, on the quickbar tile's ground.
TILE_GROUND = (0x0C, 0x08, 0x07)
TILE_PX = (40, 30)
ICON_COVER = (0.07, 0.30)
ICON_LUMA = (0.16, 0.36)
ICON_P95 = 0.60
ICON_IOU = 0.45
ICON_DIFF = 8.0            # mean absolute colour difference over the whole tile, 0..255
MAX_GROWTH = 100_000       # bytes of PNG and JSON the eight may add to the HUD sheet
SIZE_PX = 32 * U.PPU


def on_tile(img, px):
    """(RGB 0..255 over the tile ground, mask of the solid art) of a uint8 sprite box-filtered to px."""
    a = img.astype(np.float32) / 255
    a[..., :3] *= a[..., 3:]
    d = np.dstack([np.asarray(Image.fromarray(a[..., i], "F").resize((px, px), Image.BOX)) for i in range(4)])
    rgb = d[..., :3] * 255 + np.array(TILE_GROUND, np.float32) * (1 - d[..., 3:])
    return rgb, d[..., 3] > 128 / 255


def limit_errors(icons):
    """icons: name -> uint8 RGBA. Cover and brightness of each of the eight."""
    errs = []
    for px in TILE_PX:
        for name, img in icons.items():
            rgb, m = on_tile(img, px)
            at = f"{name} at {px} px"
            if not ICON_COVER[0] <= m.mean() <= ICON_COVER[1]:
                errs.append(f"{at}: covers {m.mean():.2f} of the tile, want {ICON_COVER[0]}..{ICON_COVER[1]}")
            lum = (rgb @ np.array((0.2126, 0.7152, 0.0722), np.float32))[m] / 255
            mean = lum.mean() if lum.size else 0.0
            if not ICON_LUMA[0] <= mean <= ICON_LUMA[1]:
                errs.append(f"{at}: mean luma {mean:.2f}, want {ICON_LUMA[0]}..{ICON_LUMA[1]}")
            if lum.size and np.percentile(lum, 95) > ICON_P95:
                errs.append(f"{at}: 95th percentile of luma {np.percentile(lum, 95):.2f}, want <= {ICON_P95}")
    return errs


def alike_errors(icons, others):
    """Every icon differs in outline and in picture from every other one, new or old."""
    errs = []
    every = {**others, **icons}
    for px in TILE_PX:
        tiles = {name: on_tile(img, px) for name, img in every.items()}
        names = list(tiles)
        for x, y in ((x, y) for i, x in enumerate(names) for y in names[i + 1 :]):
            if x not in icons and y not in icons:
                continue
            (rx, mx), (ry, my) = tiles[x], tiles[y]
            shared = (mx & my).sum() / max((mx | my).sum(), 1)
            if shared > ICON_IOU:
                errs.append(f"{x} and {y} at {px} px: silhouette IoU {shared:.2f}, want <= {ICON_IOU}")
            diff = np.abs(rx - ry).mean()
            if diff < ICON_DIFF:
                errs.append(f"{x} and {y} at {px} px: picture differs by only {diff:.1f}, want >= {ICON_DIFF}")
    return errs


def image_errors(name, img):
    if img.dtype != np.float32 or img.shape != (SIZE_PX, SIZE_PX, 4):
        return [f"{name}: {img.dtype} {img.shape}, want float32 of 32x32 u at {U.PPU} px/u"]
    if not (np.isfinite(img).all() and img.min() >= 0 and img.max() <= 1):
        return [f"{name}: values outside 0..1"]
    return []


def repeat_errors(first, second):
    return [f"{name}: two runs gave different bytes" for name in first if first[name].tobytes() != second[name].tobytes()]


def _packed_size(sprites, out):
    atlas = U.Atlas("hud", out)
    for s in sprites:
        atlas.add(U.Sprite(s.name, s.image, s.slice, s.pivot, s.tile, s.meta))
    return sum(path.stat().st_size for path in atlas.save())


def growth_errors(shipped, added):
    """Bytes that packing the added sprites with the shipped ones costs."""
    with tempfile.TemporaryDirectory() as tmp:
        grown = _packed_size(shipped + added, Path(tmp) / "with") - _packed_size(shipped, Path(tmp) / "without")
    print(f"skill icons add {grown} bytes to the HUD sheet")
    return [f"the eight add {grown} bytes to the HUD sheet, want <= {MAX_GROWTH}"] if grown > MAX_GROWTH else []


def shipped_hud():
    doc = json.loads(HUD.read_text(encoding="utf-8"))
    sheet = np.asarray(Image.open(HUD.parent / doc["image"]).convert("RGBA"))
    return [
        U.Sprite(name, sheet[r["y"] : r["y"] + r["h"], r["x"] : r["x"] + r["w"]].copy(),
                 tuple(r["slice"]) if r["slice"] else None, tuple(r["pivot"]), r["tile"], r["meta"])
        for name, r in doc["sprites"].items() if name not in skill_icons.NAMES
    ]


def other_icons():
    """Every skill icon the sheets hold beside the eight."""
    keys = [s["iconKey"] for s in json.loads(SKILLS.read_text(encoding="utf-8"))["skills"]]
    found = {}
    for sheet in (HUD, ITEMS):
        held = json.loads(sheet.read_text(encoding="utf-8"))["sprites"]
        for key in keys:
            if key in held and key not in skill_icons.NAMES:
                found[key] = U.sprite_pixels(sheet, key)
    return found


def content_errors():
    keys = {s["iconKey"] for s in json.loads(SKILLS.read_text(encoding="utf-8"))["skills"]}
    want = keys - set(OLD_SKILLS)
    if set(skill_icons.NAMES) != want or len(skill_icons.NAMES) != len(want):
        return [f"NAMES is {skill_icons.NAMES}, the content's new icons are {sorted(want)}"]
    return []


def unknown_name_errors():
    try:
        skill_icons.draw("skill.none")
    except KeyError:
        return []
    return ["draw of an unknown name did not raise KeyError"]


def self_test():
    """Each limit must be able to fail on a synthetic picture."""
    def art(rect, rgb):
        img = np.zeros((128, 128, 4), np.uint8)
        x, y, w, h = rect
        img[y : y + h, x : x + w] = (*rgb, 255)
        return img

    grey = (65, 65, 65)
    top, low = art((8, 8, 112, 20), grey), art((8, 92, 112, 24), (60, 75, 40))
    errs = []
    if found := limit_errors({"a": top, "b": low}) + alike_errors({"a": top}, {"b": low}):
        errs.append(f"self_test: two good, distinct icons were rejected: {found}")
    bright = top.copy()
    bright[8:12, 8:120, :3] = 240
    noise = U.rng("check.skill_icons").integers(0, 256, (8, 128, 128, 4), dtype=np.uint8)
    flat = np.zeros((SIZE_PX, SIZE_PX, 4), np.float32)
    cases = (
        ("covers", limit_errors({"a": art((8, 8, 32, 16), grey)})),
        ("covers", limit_errors({"a": art((0, 32, 128, 56), grey)})),
        ("mean luma", limit_errors({"a": art((8, 8, 112, 20), (30, 20, 40))})),
        ("mean luma", limit_errors({"a": art((8, 8, 112, 20), (120, 150, 80))})),
        ("95th percentile", limit_errors({"a": bright})),
        ("silhouette IoU", alike_errors({"a": top}, {"b": top})),
        ("differs by only", alike_errors({"a": art((8, 8, 112, 16), (48, 40, 56)), "b": art((8, 60, 112, 16), (40, 50, 30))}, {})),
        ("want float32", image_errors("a", top)),
        ("outside 0..1", image_errors("a", flat + 2)),
        ("different bytes", repeat_errors({"a": top}, {"a": low})),
        ("to the HUD sheet", growth_errors([U.Sprite("old", top)], [U.Sprite(f"n{i}", n) for i, n in enumerate(noise)])),
    )
    for word, found in cases:
        if not any(word in e for e in found):
            errs.append(f"self_test: a picture passed the '{word}' limit")
    return errs


def main():
    import gen_hud

    errs = self_test() + content_errors() + unknown_name_errors()
    names = skill_icons.NAMES
    # the first run is handed the kit; the second finds it by itself, in other processes
    first = {name: skill_icons.draw(name, gen_hud) for name in names}
    with ProcessPoolExecutor(max_workers=4) as pool:
        second = dict(zip(names, pool.map(skill_icons.draw, names)))
    errs += [e for name in names for e in image_errors(name, first[name])]
    errs += repeat_errors(first, second)
    icons = {name: U.downsample(img) for name, img in first.items()}
    others = other_icons()
    if "skill.cleave" not in others:
        errs.append("the sheets hold no skill.cleave to compare with")
    errs += limit_errors(icons)
    errs += alike_errors(icons, others)
    errs += growth_errors(shipped_hud(), [U.Sprite(name, img) for name, img in icons.items()])
    for e in errs:
        print("FAIL", e)
    print(f"skill icons: {len(errs)} problems, {len(icons)} icons compared with {len(others)} others")
    return 1 if errs else 0


if __name__ == "__main__":
    sys.exit(main())
