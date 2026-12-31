"""R185: folds and the joints between plates are darker than the surfaces around them.

Folds and joints are found in the depth the camera sees at real size, not in the paint: pixels that lie behind their
neighbours on both sides. They are at most look.crease.max as bright as the flat surface beside them.
"""
import _look as look
from _accept import run

REQUIREMENTS = ("R185",)

ASSETS = ["body", *look.CLOAKS, "worn.body.sorcerer-regalia", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets",
          "worn.legs.plate-greaves", "worn.feet.plate-sabatons"]
# chosen: a pixel three quarters covered has a depth and a colour of its own, not of what lies behind.
COVERED = 0.75


def folds_and_joints_are_darker_than_around_them():
    paths = {name: look.BODY if name == "body" else look.item_file(name) for name in ASSETS}
    look.need_files("R185", [look.BODY], "body model")
    look.need_files("R185", [p for name, p in paths.items() if name != "body"], "models with folds or plate joints")
    assets = {name: look.load("R185", path) for name, path in paths.items()}
    problems = []
    for light_name in ("day", "neutral"):
        light = look.look_light("R185", light_name)
        for name, asset in assets.items():
            ratios = []
            for facing in look.FRONT_AND_BACK:
                samples = look.draw([asset], facing)
                colour, share = look.to_pixels(samples, look.shade("R185", samples.values, look.to_eye(), light))
                depth = look.to_pixels(samples, samples.depth)[0]
                crease, flat = look.creases(depth, share >= COVERED)
                ratios.append(look.crease_ratios(look.luminance(colour), crease, flat))
            problems += look.crease_problems(f"{name}, {light_name}", look.np.concatenate(ratios))
    look.report("R185", problems)

run(look.self_check, folds_and_joints_are_darker_than_around_them)
