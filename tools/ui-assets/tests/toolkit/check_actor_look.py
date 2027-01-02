"""Proves that the look of marked actor assets is one fact: the shader, `contracts.actor_look` and the samples.

The samples are points shaded by `actor_look.shade`; the C# test ActorLookSampleGlTests draws the same points with the
shipped shader program. Usage: python check_actor_look.py [--full] [--only PATTERN] [--write]
`--write` makes the samples again, after a change of the look.
"""
import argparse
import fnmatch
import hashlib
import json
import re
import shutil
import sys
import tempfile
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import numpy as np

import enginelook
from contracts import actor_look as look
from contracts import artkit as kit
from pictures import assets, draw

GATE = "quick"
SAMPLES = TOOLS / "contracts" / "actor_look_samples.json"
SHADERS = TOOLS.parents[1] / "dream" / "shaders"
CASES = {}


def case(function):
    CASES[function.__name__.replace("_", "-")] = function
    return function


def expect(condition, message):
    if not condition:
        raise AssertionError(message)


def unit(vector) -> np.ndarray:
    v = np.asarray(vector, dtype=float)
    return v / np.linalg.norm(v)


# the points ------------------------------------------------------------------------------------------

LIGHTS = ("neutral", "day", "night", "torch")
KINDS = ("steel", "iron", "gold", "leather", "cloth", "wood", "bone", "lacquer", "skin", "hair")
# for the rows whose albedo the items choose
OWN_ALBEDO = {"cloth": (0.20, 0.04, 0.03), "lacquer": (0.20, 0.02, 0.02), "skin": (0.42, 0.25, 0.17),
              "hair": (0.12, 0.07, 0.03)}
EYE = unit((0.4545, 0.766, 0.4545))     # the isometric camera
# (normal, occlusion, trim, flash, hover rim): facing the eye; grazing and facing away from the lamps; facing up, so it
# mirrors the sky; facing down, so it mirrors the ground.
DIRECTIONS = (
    ((0.35, 0.60, 0.72), 1.0, 0.0, 0.0, (0.0, 0.0, 0.0)),
    ((-0.80, 0.25, 0.54), 0.8, 0.5, 0.0, (0.64, 0.40, 0.18)),
    ((0.02, 1.00, 0.05), 0.5, 0.0, 0.6, (0.0, 0.0, 0.0)),
    ((0.75, -0.55, -0.20), 0.25, 0.5, 0.0, (0.64, 0.40, 0.18)),
)
# cloth below, inside and above the step of the soft edge
CLOTH_ROUGHNESS = (0.80, 0.89, 0.95, 0.95)


def numbers(values, places: int = 6) -> list:
    return [round(float(x), places) for x in values]


def light_row(light) -> dict:
    return {"exposure": light.exposure, "ambientSky": numbers(light.ambient_sky),
            "ambientGround": numbers(light.ambient_ground), "ambientScale": light.ambient_scale, "floor": light.floor,
            "sunDirection": numbers(light.sun_direction, 8), "sunColour": numbers(light.sun_colour),
            "moonDirection": numbers(light.moon_direction, 8), "moonColour": numbers(light.moon_colour),
            "points": [{"position": numbers(p.position), "colour": numbers(p.colour), "radius": round(p.radius, 6)}
                       for p in light.points]}


def shaded(sample: dict, lights: dict) -> np.ndarray:
    surface = look.Surface(*(np.array([sample[field]], dtype=float) for field in
                             ("albedo", "normal", "position", "occlusion", "roughness", "metal", "trim")), None)
    tint = look.Tint(tuple(sample["primary"]), tuple(sample["accent"]))
    return look.shade(surface, np.array([sample["view"]]), lights[sample["light"]], tint=tint, flash=sample["flash"],
                      rim=sample["rim"])[0]


def make() -> dict:
    lights = look.lights()
    rare, neutral = look.tint("Rare"), look.NEUTRAL
    samples = []
    for kind in KINDS:
        row = look.material(kind)
        for name in LIGHTS:
            for number, (direction, occlusion, trim, flash, rim) in enumerate(DIRECTIONS):
                normal = unit(direction)
                tint = rare if trim else neutral
                sample = {
                    "kind": kind, "light": name, "albedo": numbers(row.albedo or OWN_ALBEDO[kind]),
                    "normal": numbers(normal, 8), "view": numbers(EYE, 8),
                    "position": numbers(normal * 0.25 + (0.0, 1.6, 0.0)), "occlusion": occlusion,
                    "roughness": CLOTH_ROUGHNESS[number] if kind == "cloth" else row.roughness, "metal": row.metal,
                    "trim": trim, "primary": numbers(tint.primary), "accent": numbers(tint.accent), "flash": flash,
                    "rim": list(rim)}
                sample["screen"] = numbers(shaded(sample, lights), 5)
                samples.append(sample)
    return {"lights": {name: light_row(lights[name]) for name in LIGHTS}, "samples": samples}


def text_of(table: dict) -> str:
    """One light and one sample a line, so a change of the look reads in a diff."""
    lights = ",\n".join(f"    {json.dumps(name)}: {json.dumps(row)}" for name, row in table["lights"].items())
    samples = ",\n".join(f"    {json.dumps(sample)}" for sample in table["samples"])
    return f'{{\n  "lights": {{\n{lights}\n  }},\n  "samples": [\n{samples}\n  ]\n}}\n'


def sample_problems(table: dict) -> list[str]:
    lights = look.lights()
    problems = []
    for name in LIGHTS:
        if table["lights"].get(name) != light_row(lights[name]):
            problems.append(f"the light {name} of the samples is not the light of actor_look")
    for i, sample in enumerate(table["samples"]):
        off = float(np.abs(shaded(sample, lights) - sample["screen"]).max())
        if off > 2e-5:
            problems.append(f"sample {i} ({sample['kind']}, {sample['light']}) is off by {off:.5f}")
    return problems


# the cases -------------------------------------------------------------------------------------------

@case
def shader_lines():
    enginelook.check_contract_against_shaders(SHADERS)
    listed = {line for name, line in enginelook.CONTRACT if name == "actorSurface.glsl"}
    source = (SHADERS / "actorSurface.glsl").read_text(encoding="utf-8")
    numbered = [code for code in (re.sub(r"//.*", "", line).strip() for line in source.splitlines())
                if re.search(r"(?<![A-Za-z_])\d", code)]
    missing = [line for line in numbered if line not in listed]
    expect(numbered and not missing, f"lines with a number that CONTRACT does not hold: {missing or 'none found'}")


@case
def a_changed_constant_fails():
    with tempfile.TemporaryDirectory() as folder:
        copy = Path(folder) / "shaders"
        shutil.copytree(SHADERS, copy)
        path = copy / "actorSurface.glsl"
        source = path.read_text(encoding="utf-8")
        expect("1.0 - 0.90 * m" in source, "the body line is not there")
        path.write_text(source.replace("1.0 - 0.90 * m", "1.0 - 0.70 * m"), encoding="utf-8")
        try:
            enginelook.check_contract_against_shaders(copy)
        except AssertionError as error:
            expect("actorSurface.glsl" in str(error), str(error))
            return
    raise AssertionError("a changed constant passed")


@case
def samples():
    table = json.loads(SAMPLES.read_text(encoding="utf-8"))
    expect(len(table["samples"]) == len(KINDS) * len(LIGHTS) * len(DIRECTIONS), f"{len(table['samples'])} samples")
    problems = sample_problems(table)
    expect(not problems, f"{len(problems)} problems: {problems[:3]}")
    expect(table == make(), "the samples are not what --write makes")


@case
def a_changed_sample_fails():
    table = json.loads(SAMPLES.read_text(encoding="utf-8"))
    table["samples"][7]["screen"][1] += 3 / 255
    problems = sample_problems(table)
    expect(len(problems) == 1 and problems[0].startswith("sample 7"), f"{problems[:3]}")


@case
def samples_reach_both_sides_of_every_step():
    table = json.loads(SAMPLES.read_text(encoding="utf-8"))
    cloth = [s["roughness"] for s in table["samples"] if s["metal"] == 0]
    expect(min(cloth) < 0.84 and max(cloth) > 0.94 and any(0.84 < r < 0.94 for r in cloth), "the soft edge of cloth")
    sides = set()
    for s in table["samples"]:
        n, v = unit(s["normal"]), unit(s["view"])
        height = 2 * (n @ v) * n[1] - v[1] - 0.15
        width = 0.12 + 0.90 * s["roughness"]
        sides.add("below" if height < -width else "above" if height > width else "inside")
    expect(sides == {"below", "inside", "above"}, f"the mirrored ramp: {sides}")
    brightest = [max(s["screen"]) for s in table["samples"]]
    expect(min(brightest) < 0.08 < max(brightest), "the neutralised shadows")
    expect(max(brightest) > 0.8, "the highlight shoulder")


# rendering 5, "Measured on spheres": median brightness of the brightest channel. The day column was measured again
# under the noon of world-look: the sun 50 degrees high on the camera's side, exposure 1.45.
SPHERE_COLUMNS = ("day", "neutral", "night", "night, edge", "torch")
SPHERES = {
    "steel": (0.544, 0.539, 0.057, 0.057, 0.285), "iron": (0.243, 0.247, 0.025, 0.040, 0.115),
    "gold": (0.559, 0.554, 0.028, 0.036, 0.341), "leather": (0.242, 0.238, 0.008, 0.036, 0.107),
    "cloth": (0.383, 0.375, 0.010, 0.035, 0.164), "wood": (0.440, 0.442, 0.012, 0.038, 0.193),
    "bone": (0.685, 0.688, 0.029, 0.053, 0.299), "lacquer": (0.348, 0.353, 0.014, 0.035, 0.184),
}


@case
def spheres():
    lights = look.lights()
    right = unit(np.cross(-EYE, (0.0, 1.0, 0.0)))
    up = np.cross(right, -EYE)
    x, y = (g.ravel() for g in np.meshgrid(*[np.linspace(-1, 1, 121)] * 2))
    inside = x * x + y * y <= 1
    x, y = x[inside], y[inside]
    normal = x[:, None] * right + y[:, None] * up + np.sqrt(np.maximum(1 - x * x - y * y, 0))[:, None] * EYE
    edge = x * x + y * y >= 0.81
    n = len(normal)
    problems = []
    for kind, wanted in SPHERES.items():
        row = look.material(kind)
        surface = look.Surface(np.tile(row.albedo or OWN_ALBEDO[kind], (n, 1)), normal, normal * 0.25 + (0, 1.6, 0),
                               np.ones(n), np.full(n, row.roughness), np.full(n, row.metal), np.zeros(n), None)
        for column, want in zip(SPHERE_COLUMNS, wanted):
            brightest = look.shade(surface, EYE, lights[column.split(",")[0]]).max(axis=1)
            got = float(np.median(brightest[edge] if column.endswith("edge") else brightest))
            if abs(got - want) > 0.02:
                problems.append(f"{kind}, {column}: {got:.3f}, the table says {want}")
    expect(not problems, "; ".join(problems))


def lab(colour) -> np.ndarray:
    return enginelook._lab(colour)


def metal_ball(kind: str, light) -> tuple[np.ndarray, np.ndarray]:
    """(N,3) what a ball of this material shows from the camera, and which points are its edge."""
    right = unit(np.cross(-EYE, (0.0, 1.0, 0.0)))
    up = np.cross(right, -EYE)
    x, y = (g.ravel() for g in np.meshgrid(*[np.linspace(-1, 1, 121)] * 2))
    inside = x * x + y * y <= 1
    x, y = x[inside], y[inside]
    normal = x[:, None] * right + y[:, None] * up + np.sqrt(np.maximum(1 - x * x - y * y, 0))[:, None] * EYE
    n, row = len(normal), look.material(kind)
    surface = look.Surface(np.tile(row.albedo, (n, 1)), normal, normal * 0.25 + (0, 1.6, 0), np.ones(n),
                           np.full(n, row.roughness), np.full(n, row.metal), np.zeros(n), None)
    return look.shade(surface, EYE, light), x * x + y * y >= 0.81


@case
def metals_stay_apart():
    lights = look.lights()
    for name in ("day", "neutral", "torch"):
        medians = [lab(np.median(metal_ball(kind, lights[name])[0], axis=0)) for kind in ("steel", "iron", "gold")]
        apart = min(np.linalg.norm(a - b) for i, a in enumerate(medians) for b in medians[i + 1:])
        expect(apart >= 8, f"{name}: two metals are only {apart:.1f} apart in Lab")
    for name in ("day", "neutral"):
        brightest = metal_ball("steel", lights[name])[0].max(axis=1)
        contrast = np.percentile(brightest, 95) / np.percentile(brightest, 20)
        expect(contrast >= 1.8, f"{name}: the contrast of steel is {contrast:.2f}")
    colour, edge = metal_ball("steel", lights["night"])
    night = float(np.median(colour.max(axis=1)[edge]))
    expect(night >= 0.035, f"the night edge of steel is {night:.3f}")


@case
def steel_without_a_lamp_is_a_ramp():
    dark = (0.0, 0.0, 0.0)
    light = look.lights()["day"]._replace(sun_colour=dark, moon_colour=dark, points=())
    # normals from down to up, on the side the camera sees
    level = unit((EYE[0], 0.0, EYE[2]))
    angles = np.radians(np.linspace(-60, 90, 31))
    normal = np.cos(angles)[:, None] * level + np.sin(angles)[:, None] * np.array((0.0, 1.0, 0.0))
    n, row = len(normal), look.material("steel")
    surface = look.Surface(np.tile(row.albedo, (n, 1)), normal, normal * 0.25 + (0, 1.6, 0), np.ones(n),
                           np.full(n, row.roughness), np.full(n, row.metal), np.zeros(n), None)
    brightest = look.shade(surface, EYE, light).max(axis=1)
    expect(brightest.min() > 0.02, f"somewhere steel mirrors nothing: {brightest.min():.3f}")
    expect(brightest[-1] > 1.2 * brightest[0], f"up {brightest[-1]:.3f} is not above down {brightest[0]:.3f}")
    expect(len(np.unique(np.round(brightest * 255))) >= 10, "steel is one flat tone")


# The screen values of the samples without metal, taken from the file before the metal terms changed.
WITHOUT_METAL = "be0121bbdda0dd9017b82d3cb40c8fcaec7b5faaec0d7fb8611d2dd0dfc23662"


@case
def samples_without_metal_are_those_of_the_base():
    table = json.loads(SAMPLES.read_text(encoding="utf-8"))
    kept = [[s["kind"], s["light"], s["screen"]] for s in table["samples"] if s["metal"] == 0]
    expect(len(kept) == 96, f"{len(kept)} samples without metal")
    found = hashlib.sha256(json.dumps(kept).encode("utf-8")).hexdigest()
    expect(found == WITHOUT_METAL, f"a sample without metal changed: {found}")


def steel_mask(surface, view, light, **_):
    """In place of `shade`: steel white, everything else black, told as FigureEyeSteelMask.cs tells it."""
    steel = ((surface.metal > 0.9) & (surface.roughness > 0.18) & (surface.roughness < 0.46)
             & (surface.albedo[:, 2] > surface.albedo[:, 0]))
    return np.repeat(steel[:, None], 3, axis=1).astype(float)


def six_views(distance: float):
    """(N,3) the steel pixels of cuirass and sword as the picture tool draws them, standing and walking, from front,
    side and back."""
    sources = assets.Sources()
    camera = sources.tool_json("pictures/camera.json") | {"distance": distance}
    rig = kit.load_rig()
    items = [sources.item(name) for name in ("worn.body.plate-cuirass", "held.weapon.sword")]
    for clip, seconds in (("idle", 1.25), ("forward-walk", 1.25)):
        sources.clip(clip)
        parts = assets.figure(sources, rig, items, assets.pose(rig, items, clip, seconds), body=True)
        for yaw in (45.0, 135.0, 225.0):
            job = draw.Job(parts, camera, rig.height, "day", yaw, "real", ["steel"], "")
            shown, box = draw.render(job)
            shade = draw.actor_look.shade
            draw.actor_look.shade = steel_mask
            try:
                told, _ = draw.render(job)
            finally:
                draw.actor_look.shade = shade
            rows, columns = slice(box["y"], box["y"] + box["height"]), slice(box["x"], box["x"] + box["width"])
            steel = (told[rows, columns] == 255).all(axis=2)
            expect(steel.any(), f"{clip}, yaw {yaw:g}: no steel")
            yield shown[rows, columns][steel] / 255


@case
def steel_of_the_six_views():
    problems = []
    for distance in (18.0, 10.0):
        colour = np.concatenate(list(six_views(distance)))
        luma = colour @ np.array((0.2126, 0.7152, 0.0722))
        p20, median, p95 = (float(np.percentile(luma, share)) for share in (20, 50, 95))
        blue = float(np.median([lab(pixel)[2] for pixel in colour]))
        if not (0.38 <= median <= 0.44 and 2 * p20 <= p95 <= 0.90 and blue >= -7.3):
            problems.append(f"{distance:g} m: p20 {p20:.3f}, median {median:.3f}, p95 {p95:.3f}, b* {blue:.1f}")
    expect(not problems, "; ".join(problems))


@case
def refusals():
    light = look.lights()["day"]
    one = look.Surface(np.full((2, 3), 0.2), np.tile((0.0, 1.0, 0.0), (2, 1)), np.zeros((2, 3)), np.ones(2),
                       np.ones(2), np.zeros(2), np.zeros(2), None)
    expect(look.shade(one, EYE, light).shape == (2, 3), "two points")
    for what, call in (
            ("a short column", lambda: look.shade(one._replace(metal=np.zeros(3)), EYE, light)),
            ("a number that is none", lambda: look.shade(one._replace(occlusion=np.array((1.0, np.nan))), EYE, light)),
            ("a flat albedo", lambda: look.shade(one._replace(albedo=np.zeros(3)), EYE, light)),
            ("a light that is none", lambda: look.shade(one, EYE, "day")),
            ("an unknown material", lambda: look.material("mithril")),
            ("an unknown tier", lambda: look.tint("Mythic"))):
        try:
            call()
        except ValueError:
            continue
        raise AssertionError(f"{what} was accepted")


@case
def tints_and_report():
    expect(look.tint(None) == look.NEUTRAL, "no tier is neutral")
    albedo = np.array(((0.40, 0.40, 0.40), (0.40, 0.40, 0.40)))
    both = look.tinted(albedo, np.array((0.0, 1.0)), look.Tint((1.0, 1.0, 1.2), (0.5, 0.5, 0.5)))
    expect(np.allclose(both, ((0.40, 0.40, 0.42), (0.20, 0.20, 0.20))), f"{both}")
    steel, leather = look.material("steel"), look.material("leather")
    surface = look.Surface(np.array((steel.albedo, steel.albedo, leather.albedo, leather.albedo)),
                           np.tile((0.0, 1.0, 0.0), (4, 1)), np.zeros((4, 3)), np.array((1.0, 0.5, 1.0, 0.5)),
                           np.array((steel.roughness, steel.roughness, leather.roughness, leather.roughness)),
                           np.array((1.0, 1.0, 0.0, 0.0)), np.zeros(4), None)
    rgb = np.array(((0.95, 0.95, 0.95), (0.3, 0.3, 0.3), (0.2, 0.1, 0.05), (0.1, 0.05, 0.02)))
    found = look.material_report(surface, rgb, ground=(0.2, 0.2, 0.2), edge=np.array((True, False, False, True)))
    expect(set(found) == {"setKinds", "steelContrast", "glare", "crease", "outline"}, f"{sorted(found)}")
    expect(found["glare"] == 0.25 and found["outline"] == 1.0 and found["crease"] < 0.75, f"{found}")
    expect(found["setKinds"] > 8 and found["steelContrast"] > 1.8, f"{found}")


# run ------------------------------------------------------------------------------------------------

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true", help="the same cases: none is left out without it")
    parser.add_argument("--only", metavar="PATTERN")
    parser.add_argument("--write", action="store_true", help="make the samples again")
    options = parser.parse_args()
    if options.write:
        SAMPLES.write_text(text_of(make()), encoding="utf-8", newline="\n")
        print(f"wrote {SAMPLES}")
        return 0
    names = [name for name in CASES if options.only is None or fnmatch.fnmatch(name, options.only)]
    if not names:
        print(f"no case matches {options.only}")
        return 2
    problems = 0
    for name in names:
        try:
            CASES[name]()
        except Exception as error:
            problems += 1
            print(f"{name}: {type(error).__name__}: {' '.join(str(error).split())}")
    print(f"actor look: {problems} problems in {len(names)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
