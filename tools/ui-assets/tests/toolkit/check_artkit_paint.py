"""Proves artkit.paint.Painter on texels made here, with and without material.

Usage: python check_artkit_paint.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import hashlib
import importlib
import json
import sys
import time
from pathlib import Path

import numpy as np

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import artkit  # noqa: E402
from contracts import artkit as kit  # noqa: E402
from contracts.artkit import ShapeError, Texels  # noqa: E402

GATE = "quick"


def _contract(name):
    return json.loads((TOOLS / "contracts" / f"{name}.json").read_text(encoding="utf-8"))


def _rng(name):
    return np.random.default_rng(int.from_bytes(hashlib.sha256(name.encode()).digest()[:8], "little"))


# Fakes only while the real library lacks the function.
if not hasattr(artkit, "contract"):
    kit.contract = _contract
if not hasattr(artkit, "rng"):
    kit.rng = _rng

TABLE = _contract("actor_asset")["materials"]
CHART = [("name", "U32"), ("material", "U16"), ("u", "f8"), ("v", "f8")]
GREY = (.2, .2, .2)


def paint(texels, name="a"):
    return importlib.import_module("artkit.paint").Painter(texels, name)


def byte(value):
    return int(np.floor(value * 255 + .5))


def patch(name, material, x, y, w, h, z=0.0):
    """A flat w by h chart at texel (x, y), one unit wide and one high, at depth z."""
    column, row = np.meshgrid(np.arange(w), np.arange(h))
    u, v = column.ravel() / (w - 1), row.ravel() / (h - 1)
    xy = np.stack([x + column.ravel(), y + row.ravel()], 1)
    positions = np.stack([u, v, np.full(w * h, z)], 1)
    return name, material, xy, positions, u, v


def tube(name, material, x, y, w, h):
    """A chart wrapped round a cylinder: its first and last column lie in one place."""
    _, _, xy, _, u, v = patch(name, material, x, y, w, h)
    angle = u * 2 * np.pi
    positions = np.stack([.2 * np.cos(angle), v, .2 * np.sin(angle)], 1)
    return name, material, xy, positions, u, v


def texels(size, *patches):
    chart = np.zeros(sum(len(p[2]) for p in patches), CHART)
    at = 0
    for name, material, xy, positions, u, v in patches:
        rows = chart[at:at + len(xy)]
        rows["name"], rows["material"], rows["u"], rows["v"] = name, material, u, v
        at += len(xy)
    positions = np.concatenate([p[3] for p in patches])
    normals = np.tile((0.0, 0.0, 1.0), (len(chart), 1))
    return Texels(np.concatenate([p[2] for p in patches]), positions, normals, chart, size)


def three(size=64):
    """Steel, gold and leather plates, apart by more than twice the gutter."""
    return texels(size, patch("plate", "steel", 8, 8, 20, 20), patch("rim", "gold", 40, 8, 16, 20),
                  patch("strap", "leather", 8, 40, 40, 12, z=.5))


def bare(size=64):
    """Texels of a free mesh: a group name, no material."""
    return texels(size, patch("torso", "", 8, 8, 20, 20), patch("arm", "", 40, 8, 16, 20, z=.3))


def image(maps, role, t, mask=None):
    """The values of `role` at the texels of `mask`; the map must have the size of the base."""
    xy = t.xy if mask is None else t.xy[mask]
    return maps[role][xy[:, 1], xy[:, 0]].astype(int)


def surface(maps, t, mask=None):
    """The surface map at the texels, from its half size."""
    xy = t.xy if mask is None else t.xy[mask]
    return maps["surface"][xy[:, 1] // 2, xy[:, 0] // 2].astype(int)


def inside(t, name):
    """Texels of a chart whose 2 by 2 block of the surface map lies wholly in the chart."""
    of = t.chart["name"] == name
    low, high = t.xy[of].min(0), t.xy[of].max(0)
    return of & np.all((t.xy // 2 * 2 >= low) & (t.xy // 2 * 2 + 1 <= high), 1)


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def refused(act, what):
    try:
        act()
    except ShapeError:
        return
    raise AssertionError(f"{what} is not refused with a ShapeError")


def same(left, right):
    return left.keys() == right.keys() and all(np.array_equal(left[k], right[k]) for k in left)


# cases ---------------------------------------------------------------------------------------

def fill_writes_the_table_values():
    for material, row in TABLE.items():
        t = texels(64, patch("p", material, 8, 8, 20, 20))
        p = paint(t)
        p.fill(material, (.1, .2, .3))
        maps = p.textures()
        expect(np.all(image(maps, "base", t) == (byte(.1), byte(.2), byte(.3), 255)), f"{material}: colour")
        want = (byte(row["roughness"]), byte(row["metal"]), byte(row["trim"]))
        got = surface(maps, t, inside(t, "p"))[:, 1:]
        expect(np.all(got == want), f"{material}: surface {got[0]}, expected {want}")


def textures_have_roles_and_sizes():
    t = three()
    p = paint(t)
    maps = p.textures()
    expect(sorted(maps) == ["base", "surface"], f"roles {sorted(maps)}")
    expect(maps["base"].shape == (64, 64, 4) and maps["surface"].shape == (32, 32, 4), "sizes")
    expect(all(m.dtype == np.uint8 for m in maps.values()), "dtype")
    expect(np.all(maps["base"][..., 3] == 255), "alpha")
    expect(np.all(maps["surface"][..., 0] == 255), "occlusion is open until ao")


def borders_spread_into_the_gutter():
    for size, gutter in ((64, 4), (512, 8)):
        t = texels(size, patch("p", "steel", 16, 16, 20, 20))
        p = paint(t)
        p.fill("steel", (.3, .2, .1))
        base = p.textures()["base"]
        colour = [byte(.3), byte(.2), byte(.1)]
        ring = base[16 - gutter:36 + gutter, 16 - gutter:36 + gutter, :3]
        expect(np.all(ring == colour), f"{size}: the gutter of {gutter} texels is not the border colour")
        expect(np.all(base[16, 16 - gutter - 1, :3] == 0), f"{size}: paint spreads past the gutter")


def surface_is_a_mean_of_four():
    t = three()
    p = paint(t)
    of = t.chart["name"] == "plate"
    p.put(of, roughness=((t.xy[of].sum(1)) % 2).astype(float))
    got = surface(p.textures(), t, inside(t, "plate"))[:, 1]
    expect(np.all(got == byte(.5)), f"a checkerboard gives {sorted(set(got))}")


def one_name_gives_the_same_bytes():
    def bake(name):
        p = paint(three(), name)
        p.fill("steel", GREY)
        p.noise("steel", .2, 9)
        p.wear(.2)
        return p.textures()

    expect(same(bake("helm"), bake("helm")), "two runs differ")
    expect(not same(bake("helm"), bake("boot")), "the name does not seed the noise")


def albedo_stays_below_the_ceiling():
    t = three()
    p = paint(t)
    for material in ("steel", "gold", "leather"):
        p.fill(material, (.41, .9, .2))
        p.noise(material, .5, 7)
    p.wear(1.0)
    p.put([0, 1], colour=(1.0, 1.0, 1.0))
    p.shade("leather", (1, 0, 0), (.8, .8, .8), (.9, .9, .9))
    base = p.textures()["base"][..., :3]
    expect(base.max() == byte(.42), f"brightest channel {base.max()}, expected {byte(.42)}")


def noise_follows_the_place_and_the_material():
    t = texels(64, patch("p", "steel", 8, 8, 20, 20), patch("q", "steel", 40, 8, 20, 20),
               patch("r", "leather", 8, 40, 20, 20))
    p = paint(t)
    p.fill("steel", GREY)
    p.fill("leather", GREY)
    p.noise("steel", .3, 6)
    maps = p.textures()
    first, second = image(maps, "base", t, t.chart["name"] == "p"), image(maps, "base", t, t.chart["name"] == "q")
    expect(len(np.unique(first[:, 0])) > 5, "no variation")
    expect(np.array_equal(first, second), "equal places in two charts differ")
    expect(np.all(image(maps, "base", t, t.chart["name"] == "r")[:, 0] == byte(.2)), "another material changed")


def shade_runs_along_a_direction():
    t = three()
    p = paint(t)
    p.fill("leather", GREY)
    p.shade("steel", (0, 2, 0), (.1, .1, .1), (.3, .2, .1))
    maps = p.textures()
    of = t.chart["name"] == "plate"
    got, v = image(maps, "base", t, of)[:, :3], t.chart["v"][of]
    expect(np.all(got[v == 0] == byte(.1)), "dark end")
    expect(np.all(got[v == 1] == [byte(.3), byte(.2), byte(.1)]), "light end")
    order = np.argsort(v, kind="stable")
    expect(np.all(np.diff(got[order, 0]) >= 0), "not rising")
    expect(np.all(image(maps, "base", t, t.chart["name"] == "strap")[:, :3] == byte(.2)), "another material changed")


def wear_brightens_edges():
    t = three()
    p = paint(t)
    p.fill("steel", GREY)
    p.wear(.3)
    of = t.chart["name"] == "plate"
    got = image(p.textures(), "base", t, of)[:, 0]
    u, v = t.chart["u"][of], t.chart["v"][of]
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    expect(got[edge == 0].mean() > got[edge > .3].mean() + 5, "edges are not brighter")
    expect(np.all(got[edge > .3] == byte(.2)), "the middle of a plate changed")


def wear_has_no_edge_at_a_seam():
    t = texels(64, tube("haft", "wood", 8, 8, 32, 32))
    p = paint(t)
    p.fill("wood", GREY)
    p.wear(.3)
    got = image(p.textures(), "base", t)[:, 0]
    u, v = t.chart["u"], t.chart["v"]
    middle = (v > .35) & (v < .65)
    expect(np.all(got[middle] == byte(.2)), "the seam of a wrapped chart is worn like an edge")
    expect(got[v == 0].mean() > byte(.2) + 5, "the open ends are not worn")


def line_lies_in_one_chart():
    t = three()
    p = paint(t)
    p.fill("steel", GREY)
    p.line("plate", .5, .2, (.05, .1, .15))
    maps = p.textures()
    of = t.chart["name"] == "plate"
    got, v = image(maps, "base", t, of)[:, :3], t.chart["v"][of]
    band = np.abs(v - .5) <= .1
    expect(band.any() and np.all(got[band] == [byte(.05), byte(.1), byte(.15)]), "the band")
    expect(np.all(got[~band] == byte(.2)), "outside the band")
    expect(np.all(image(maps, "base", t, t.chart["name"] == "rim") == image(paint(t).textures(), "base", t,
                                                                          t.chart["name"] == "rim")), "another chart")


def occlusion_goes_to_the_surface_map_only():
    t = three()
    p = paint(t)
    before = p.textures()
    occ = np.where(t.chart["name"] == "plate", .5, 1.0)
    p.ao(occ, .8)
    after = p.textures()
    expect(np.all(surface(after, t, inside(t, "plate"))[:, 0] == byte(1 - .8 * .5)), "occlusion")
    expect(np.all(surface(after, t, inside(t, "rim"))[:, 0] == 255), "open texels")
    expect(np.array_equal(before["base"], after["base"]), "base colour carries no baked light")


def trim_by_chart_and_by_material():
    for target in ("strap", "leather"):
        t = three()
        p = paint(t)
        p.trim(target)
        maps = p.textures()
        expect(np.all(surface(maps, t, inside(t, "strap"))[:, 3] == 255), f"trim({target})")
        expect(np.all(surface(maps, t, inside(t, "plate"))[:, 3] == 0), f"trim({target}) reaches steel")


def gold_refuses_trim():
    t = three()
    p = paint(t)
    before = p.textures()
    gold = t.chart["name"] == "rim"
    refused(lambda: p.trim("rim"), "trim of a gold chart")
    refused(lambda: p.trim("gold"), "trim of gold")
    refused(lambda: p.put(gold, trim=1.0), "put trim on gold")
    refused(lambda: p.put(np.ones(len(t.xy), bool), trim=.5), "put trim on texels with gold among them")
    expect(same(before, p.textures()), "a refused call painted something")
    p.put(gold, trim=0.0)

    free = paint(bare())
    free.fill("gold", GREY)
    refused(lambda: free.trim("torso"), "trim of a group filled with gold")
    refused(lambda: free.put([0], trim=1.0), "put trim on a texel filled with gold")


def gold_has_no_trim_after_fill():
    t = three()
    p = paint(t)
    p.fill("gold", GREY)
    expect(np.all(surface(p.textures(), t, inside(t, "rim"))[:, 3] == 0), "gold has trim")


def texels_without_material_take_every_paint():
    t = bare()
    p = paint(t)
    p.fill("skin", GREY)
    maps = p.textures()
    expect(np.all(image(maps, "base", t)[:, :3] == byte(.2)), "fill misses texels")
    expect(np.all(surface(maps, t, inside(t, "torso"))[:, 1] == byte(TABLE["skin"]["roughness"])), "roughness")
    p.shade("skin", (1, 0, 0), (.1, .1, .1), (.3, .3, .3))
    got = image(p.textures(), "base", t)[:, 0]
    expect(got.min() == byte(.1) and got.max() == byte(.3), "shade misses texels")
    p.noise("hair", .3, 6)
    expect(not np.array_equal(got, image(p.textures(), "base", t)[:, 0]), "noise misses texels")
    before = p.textures()["base"]
    p.wear(.5)
    expect(not np.array_equal(before, p.textures()["base"]), "wear does nothing on a free mesh")
    p.trim("arm")
    expect(np.all(surface(p.textures(), t, inside(t, "arm"))[:, 3] == 255), "trim by group")


def put_takes_masks_and_rows():
    t = three()
    mask = t.chart["name"] == "plate"
    values = dict(colour=(.1, .2, .3), roughness=.25, metal=.75, trim=.5)
    by_mask, by_rows = paint(t), paint(t)
    by_mask.put(mask, **values)
    by_rows.put(np.flatnonzero(mask), **values)
    maps = by_mask.textures()
    expect(same(maps, by_rows.textures()), "mask and rows differ")
    expect(np.all(image(maps, "base", t, mask)[:, :3] == [byte(.1), byte(.2), byte(.3)]), "colour")
    expect(np.all(surface(maps, t, inside(t, "plate"))[:, 1:] == [byte(.25), byte(.75), byte(.5)]), "surface")

    colours = np.linspace(0, .4, 9).reshape(3, 3)
    by_rows.put([2, 0, 1], colour=colours)
    got = image(by_rows.textures(), "base", t)[[2, 0, 1], :3]
    expect(np.array_equal(got, np.floor(colours * 255 + .5)), "one colour per row, in the order of the rows")
    by_rows.put([], colour=(0, 0, 0))


def glow_map_only_when_painted():
    t = three()
    p = paint(t)
    p.put([0, 1], glow=(0, 0, 0))
    expect("glow" not in p.textures(), "black glow makes a map")
    p.put([0, 1], glow=(.9, .5, .1))
    maps = p.textures()
    expect(maps["glow"].shape == (64, 64, 3) and maps["glow"].dtype == np.uint8, "glow map")
    expect(np.all(image(maps, "glow", t)[[0, 1]] == [byte(.9), byte(.5), byte(.1)]), "glow has no ceiling")
    expect(np.all(maps["glow"][60, 60] == 0), "unpainted")


def unknown_names_are_refused():
    p = paint(three())
    for material in ("cloth", "mithril", ""):
        refused(lambda: p.fill(material, GREY), f"fill({material!r})")
        refused(lambda: p.shade(material, (1, 0, 0), GREY, GREY), f"shade({material!r})")
        refused(lambda: p.noise(material, .1, 3), f"noise({material!r})")
        refused(lambda: p.trim(material), f"trim({material!r})")
    refused(lambda: p.line("nothing", .5, .1, GREY), "line of an unknown chart")
    refused(lambda: paint(bare()).fill("mithril", GREY), "a material outside the table")
    refused(lambda: paint(texels(64, patch("p", "mithril", 8, 8, 4, 4))), "a chart of an unknown material")


def bad_values_are_refused():
    t = three()
    p = paint(t)
    before = p.textures()
    nan, inf, count = float("nan"), float("inf"), len(t.xy)
    cases = {
        "fill colour": lambda: p.fill("steel", (nan, 0, 0)),
        "negative colour": lambda: p.fill("steel", (-.1, 0, 0)),
        "two channels": lambda: p.fill("steel", (.1, .1)),
        "shade direction": lambda: p.shade("steel", (0, 0, 0), GREY, GREY),
        "shade colour": lambda: p.shade("steel", (1, 0, 0), GREY, (inf, 0, 0)),
        "noise amount": lambda: p.noise("steel", nan, 3),
        "noise scale": lambda: p.noise("steel", .1, 0),
        "huge scale": lambda: p.noise("steel", .1, 1e30),
        "wear": lambda: p.wear(-1),
        "line width": lambda: p.line("plate", .5, 0, GREY),
        "line place": lambda: p.line("plate", nan, .1, GREY),
        "occlusion length": lambda: p.ao(np.ones(count - 1), 1.0),
        "occlusion range": lambda: p.ao(np.full(count, 2.0), 1.0),
        "occlusion strength": lambda: p.ao(np.ones(count), nan),
        "mask length": lambda: p.put(np.ones(count - 1, bool), metal=1),
        "row past the end": lambda: p.put([count], metal=1),
        "negative row": lambda: p.put([-1], metal=1),
        "row that is no number": lambda: p.put([.5], metal=1),
        "roughness": lambda: p.put([0], colour=GREY, roughness=2),
        "metal": lambda: p.put([0], metal=nan),
        "trim": lambda: p.put([0], trim=-1),
        "glow": lambda: p.put([0], glow=(2, 0, 0)),
        "values for other rows": lambda: p.put([0, 1], metal=np.ones(3)),
    }
    for what, act in cases.items():
        refused(act, what)
    expect(same(before, p.textures()), "a refused call painted something")


def a_figure_atlas_is_quick():
    t = texels(512, patch("p", "steel", 8, 8, 240, 496), patch("q", "leather", 264, 8, 240, 496))
    begun = time.perf_counter()
    p = paint(t)
    p.fill("steel", GREY)
    p.noise("steel", .1, 9)
    p.wear(.2)
    p.ao(np.ones(len(t.xy)), 1.0)
    p.textures()
    taken = time.perf_counter() - begun
    expect(taken < 5, f"{len(t.xy)} texels take {taken:.1f} s")


CASES = [fill_writes_the_table_values, textures_have_roles_and_sizes, borders_spread_into_the_gutter,
         surface_is_a_mean_of_four, one_name_gives_the_same_bytes, albedo_stays_below_the_ceiling,
         noise_follows_the_place_and_the_material, shade_runs_along_a_direction, wear_brightens_edges,
         wear_has_no_edge_at_a_seam, line_lies_in_one_chart, occlusion_goes_to_the_surface_map_only,
         trim_by_chart_and_by_material, gold_refuses_trim, gold_has_no_trim_after_fill,
         texels_without_material_take_every_paint, put_takes_masks_and_rows, glow_map_only_when_painted,
         unknown_names_are_refused, bad_values_are_refused]
FULL_CASES = [a_figure_atlas_is_quick]


def main() -> int:
    options = argparse.ArgumentParser(description=__doc__)
    options.add_argument("--full", action="store_true")
    options.add_argument("--only", metavar="PATTERN")
    arguments = options.parse_args()
    cases = CASES + (FULL_CASES if arguments.full else [])
    if arguments.only:
        cases = [c for c in cases if fnmatch.fnmatch(c.__name__, arguments.only)]
        if not cases:
            print(f"no case matches {arguments.only!r}")
            return 2
    problems = 0
    for case in cases:
        try:
            case()
        except Exception as error:  # a stub or a fault is a problem of its case, not the end of the check
            problems += 1
            print(f"{case.__name__}: {type(error).__name__}: {error}".replace("\n", " "))
    print(f"check_artkit_paint: {len(cases)} cases, {problems} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
