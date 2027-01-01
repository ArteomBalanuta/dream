"""Holds the moments by which the game's poses are compared with ClipPlayer's (dream.Tests reads the same file).

The stored poses are ClipPlayer's own for idle, the walk and the changes between them. Without an option they are
compared with a fresh result; --write stores them anew.
Usage: python check_play_parity.py [--write] [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import json
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import numpy as np

from contracts import artkit as kit
from contracts import clip_player

GATE = "quick"
STORED = TOOLS.parents[1] / "dream.Tests" / "Rendering" / "Animation" / "clip-moments.json"
FRAMES_PER_SECOND = 60
SWITCH_AT = 1.0
# name, first clip, second clip, frames after the start at which the pose is taken
CHANGES = (
    ("idle-to-walk", "idle", "forward-walk", (15, 30, 45, 60, 63, 66, 69, 72, 84, 96, 108, 120)),
    ("walk-to-idle", "forward-walk", "idle", (15, 45, 63, 66, 69, 90, 150, 210)),
)


def head_start(first: str) -> float:
    """A figure that is walking when first seen starts at the phase of the change out of idle, not at 0."""
    if first != "forward-walk":
        return 0.0
    walk = kit.read_clip(kit.shipped("animations/clips/human/forward-walk.glb"))
    return kit.contract("clip_format")["blends"]["idle-to-gait"]["startPhase"] * float(walk.times[-1])


def moments() -> dict:
    changes = []
    for name, first, second, frames in CHANGES:
        ahead = head_start(first)
        seconds = np.array([frame / FRAMES_PER_SECOND + ahead for frame in frames])
        samples = clip_player.transition(first, second, seconds, switch_at=SWITCH_AT + ahead)
        changes.append({"name": name, "first": first, "second": second, "moments": [
            # per joint: its place, then the rows of its turn, both in rig space
            {"frame": frame, "joints": [[round(float(v), 5) + 0.0 for v in (*m[:3, 3], *m[:3, :3].reshape(-1))]
                                        for m in sample.joints]}
            for frame, sample in zip(frames, samples)]})
    return {"framesPerSecond": FRAMES_PER_SECOND, "switchAt": SWITCH_AT, "changes": changes}


def text(data: dict) -> str:
    """One line a moment."""
    changes = []
    for change in data["changes"]:
        head = ", ".join(f'"{key}": {json.dumps(change[key])}' for key in ("name", "first", "second"))
        lines = ",\n".join(json.dumps(moment, separators=(",", ":")) for moment in change["moments"])
        changes.append(f'{{{head}, "moments": [\n{lines}\n]}}')
    return (f'{{"framesPerSecond": {data["framesPerSecond"]}, "switchAt": {data["switchAt"]}, "changes": [\n'
            + ",\n".join(changes) + "\n]}\n")


def stored_moments_are_a_fresh_result():
    if not STORED.is_file():
        raise AssertionError(f"{STORED.name} is missing; run with --write")
    stored, fresh = json.loads(STORED.read_text(encoding="utf-8")), moments()
    count = sum(len(change["moments"]) for change in stored["changes"])
    if count != 20:
        raise AssertionError(f"{count} moments stored, not 20")
    if [(c["name"], [m["frame"] for m in c["moments"]]) for c in stored["changes"]] != [
            (c["name"], [m["frame"] for m in c["moments"]]) for c in fresh["changes"]]:
        raise AssertionError("the stored moments are not those of this check; run with --write")
    for old, new in zip(stored["changes"], fresh["changes"]):
        for was, now in zip(old["moments"], new["moments"]):
            most = np.abs(np.array(was["joints"]) - np.array(now["joints"])).max()
            if most > 2e-5:
                raise AssertionError(f"{old['name']} frame {was['frame']}: differs by {most:.5f}; run with --write")


CASES = {"stored-moments": stored_moments_are_a_fresh_result}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", metavar="PATTERN")
    args = parser.parse_args()
    if args.write:
        STORED.write_text(text(moments()), encoding="utf-8", newline="\n")
        print(f"wrote {STORED.name}")
        return 0
    chosen = {name: run for name, run in CASES.items() if not args.only or fnmatch.fnmatch(name, args.only)}
    problems = 0
    for name, run in chosen.items():
        try:
            run()
        except Exception as error:  # noqa: BLE001 - every failing case is reported
            problems += 1
            print(f"FAIL {name}: {error}")
    print(f"{problems} problems, {len(chosen)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
