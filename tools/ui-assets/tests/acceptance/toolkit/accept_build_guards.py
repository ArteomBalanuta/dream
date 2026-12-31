"""R267: what needs the game's window is the user's to run, so the scenes and commands for it must be there.

The window stays closed to the agents that build. This test only reads files. What the user runs afterwards, from
the repository root, and looks at:
  tools/golden/run.ps1 -Scene all        the pictures of the golden scenes
  skills/capturing-dream-screenshots/scripts/capture.ps1 -Name <n> -Script <steps>   a single picture
  just perf                              the frame rate
"""
import json
import re

from _accept import run

from _builds_run import ROOT

REQUIREMENTS = ("R267",)

COMMANDS = {
    "tools/golden/run.ps1": r"\[string\]\$Scene\b",
    "skills/capturing-dream-screenshots/scripts/capture.ps1": r"\[string\]\$Script\b",
    "skills/profiling-dream-multiplayer/scripts/launch-and-summarize.ps1": r"\S",
    "justfile": r"(?m)^perf\b.*:",
}
TIMES = {"noon": "day", "night": "night"}
MOVES = ("walk", "run", "sprint", "runattack")
# An action of a figure that stands: neither at rest nor in motion.
ACTIONS = ("attack", "runattack", "skill")
CASES = [(time, motion) for time in ("day", "night") for motion in ("at rest", "in motion")]


def case_of(scene: dict) -> tuple | None:
    """(day or night, at rest or in motion) of a scene that pictures a geared figure, else None.

    CaptureMeasures.Classify in dream.Tests/Acceptance/Toolkit/Captures reads a scene by the same rules."""
    steps = [s.strip().lower().split(":") for s in str(scene.get("script", "")).split(",")]
    time = TIMES.get(scene.get("timeOfDay"))
    geared = pictured = moving = acting = False
    for step, *rest in steps:
        value = rest[0] if rest else ""
        if step == "tod":
            try:
                hour = float(value)
            except ValueError:
                continue
            time = "day" if 8 <= hour <= 16 else "night" if hour >= 21 or hour <= 4 else None
        geared |= step == "wear" and value != ""
        pictured |= (step == "snap" and not rest) or (step == "keysnap" and bool(rest))
        moving |= step == "act" and value in MOVES
        moving |= step == "keysnap" and any(key in ("w", "a", "s", "d") for key in value.split("+"))
        acting |= step == "act" and value in ACTIONS
    if time is None or not geared or not pictured or (acting and not moving):
        return None
    return time, "in motion" if moving else "at rest"


def r000_a_scene_counts_by_its_content():
    def scene(script: str, time: str = "noon") -> dict:
        return {"script": script, "timeOfDay": time}

    assert case_of(scene("play,wear:set.plate,wait:20,snap")) == ("day", "at rest")
    assert case_of(scene("play,wear:set.plate,act:stand,snap", "night")) == ("night", "at rest")
    assert case_of(scene("play,wear:set.plate,act:walk,snap")) == ("day", "in motion")
    assert case_of(scene("play,wear:set.plate,walkto:1:2:3,snap", "night")) == ("night", "at rest")
    for script, time, expected in (
            ("keysnap:w:40", "noon", ("day", "in motion")),
            ("keysnap:w:40,snap", "noon", ("day", "in motion")),
            ("keysnap:w+shift:40", "noon", ("day", "in motion")),
            ("tod:23,act:walk,snap", "noon", ("night", "in motion")),
            ("tod:off,snap", "noon", ("day", "at rest")),
            ("tod:19,snap", "noon", None),
            ("act:attack,snap", "noon", None),
            ("act:skill,snap", "noon", None)):
        found = case_of(scene(f"play,wear:set.plate,{script}", time))
        assert found == expected, f"{script} at {time}: {found}, not {expected}"
    for worthless in (scene("play,snap"), scene("play,wear:,snap"), scene("play,wear:set.plate"),
                      scene("play,wear:set.plate,snap", "dusk"), {}):
        assert case_of(worthless) is None, f"{worthless} counts"


def r267_the_commands_the_user_needs_exist():
    for name, expected in COMMANDS.items():
        path = ROOT / name
        assert path.is_file(), f"{name} is not there"
        assert re.search(expected, path.read_text(encoding="utf-8-sig")), f"{name} has nothing like {expected!r}"


def r267_the_gear_scenes_the_user_needs_exist():
    files = sorted((ROOT / "tools" / "golden" / "scenes").glob("*.json"))
    assert files, "tools/golden/scenes holds no scene"
    found: dict = {}
    for path in files:
        case = case_of(json.loads(path.read_text(encoding="utf-8-sig")))
        if case:
            found.setdefault(case, []).append(path.stem)
    missing = [f"by {time}, {motion}" for time, motion in CASES if (time, motion) not in found]
    assert not missing, (f"no golden scene of a geared figure {'; '.join(missing)} "
                         f"(read {len(files)} scenes: {', '.join(p.stem for p in files)}; "
                         f"{sum(map(len, found.values()))} of them wear gear)")


run(r000_a_scene_counts_by_its_content, r267_the_commands_the_user_needs_exist,
    r267_the_gear_scenes_the_user_needs_exist)
