"""The range poses of the fit checks reach every end of the joint ranges, stay inside them and give the same bytes."""
import argparse
import fnmatch
import json
import sys
from pathlib import Path

import numpy as np

GATE = "quick"

ROOT = Path(__file__).resolve().parents[4]
TOOLS = ROOT / "tools" / "ui-assets"
sys.path.insert(0, str(TOOLS))

from clips import fitposes  # noqa: E402
from contracts import artkit as kit  # noqa: E402

POSES = 16
PARTS = ("flex", "side", "twist")
INSIDE = 1e-3       # degrees a rounded quaternion may stand beyond a limit
REACHED = 1e-2      # degrees between an end and the angle that reaches it
ELBOW_BENDS = (0, 45, 60, 90, 115, 135)
KNEE_BENDS = (0, 45, 60, 90, 115, 138)
STRIDE = (62, 82)   # knee, elbow
DEEP = (95, 105)


def table():
    return json.loads(fitposes.table_bytes())


def poses():
    found = table()["poses"]
    assert len(found) == POSES, f"{len(found)} poses, not {POSES}"
    return found


def angles(quat):
    """Flex, side and twist in degrees of a turn that is the swing applied after the twist about Y."""
    x, y, z, w = np.array(quat, dtype=float) / np.linalg.norm(quat)
    if w < 0:
        x, y, z, w = -x, -y, -z, -w
    length = np.hypot(y, w)
    ty, tw = (y / length, w / length) if length > 1e-9 else (0.0, 1.0)
    sx, sz, sw = x * tw + z * ty, z * tw - x * ty, w * tw + y * ty
    across = np.hypot(sx, sz)
    per = np.degrees(2 * np.arctan2(across, sw)) / across if across > 1e-12 else 0.0
    return float(sx * per), float(sz * per), float(np.degrees(2 * np.arctan2(ty, tw)))


def ranged_joints():
    """(joint of the rig, name in jointRange, sign of side and twist) for every joint that has a range."""
    ranges = kit.contract("clip_format")["jointRange"]
    for joint in kit.contract("human_rig")["joints"]:
        name = joint["name"]
        base, sign = (name[:-2], -1 if name.endswith("-r") else 1) if name.endswith(("-l", "-r")) else (name, 1)
        if joint["kind"] == "body" and base in ranges:
            yield name, base, sign


def measured(pose, joint, sign):
    """Flex, side and twist of a joint in the terms of the left side."""
    flex, side, twist = angles(pose["turns"].get(joint, (0, 0, 0, 1)))
    return flex, sign * side, sign * twist


def the_table_names_its_schema_and_rig():
    made = table()
    assert set(made) == {"schema", "rig", "poses"}, f"keys {sorted(made)}"
    assert made["schema"] == "dream.fit-poses/1", made["schema"]
    assert made["rig"] == kit.contract("human_rig")["version"], made["rig"]


def sixteen_poses_with_names_of_their_own():
    names = [pose["name"] for pose in poses()]
    assert len(set(names)) == len(names), f"a name twice: {names}"
    for pose in poses():
        assert set(pose) == {"name", "turns", "pelvis"}, f"{pose['name']}: keys {sorted(pose)}"
        pelvis = np.array(pose["pelvis"], dtype=float)
        assert pelvis.shape == (3,) and np.isfinite(pelvis).all(), f"{pose['name']}: pelvis {pose['pelvis']}"


def turns_are_unit_quaternions_of_joints_with_a_range():
    known = {name for name, _, _ in ranged_joints()}
    for pose in poses():
        for joint, quat in pose["turns"].items():
            assert joint in known, f"{pose['name']}: {joint} has no range (a helper, cloth or unknown joint)"
            assert len(quat) == 4 and abs(np.linalg.norm(quat) - 1) < 1e-5, f"{pose['name']}: {joint} {quat}"


def every_pose_stays_inside_the_ranges():
    form = kit.contract("clip_format")
    for pose in poses():
        for joint, base, sign in ranged_joints():
            for part, value in zip(PARTS, measured(pose, joint, sign)):
                low, high = form["jointRange"][base][part]
                assert low - INSIDE <= value <= high + INSIDE, (
                    f"{pose['name']}: {joint} {part} is {value:.3f}, outside {low} to {high}")
        for limit in form["jointRangeSums"]:
            flex, side, twist = np.sum([measured(pose, joint, 1) for joint in limit["joints"]], axis=0)
            assert abs(twist) <= limit["twist"] + INSIDE, f"{pose['name']}: {limit['joints']} twist {twist:.3f}"
            assert np.hypot(flex, side) <= limit["bend"] + INSIDE, (
                f"{pose['name']}: {limit['joints']} bend {np.hypot(flex, side):.3f}")


def every_end_of_every_range_is_reached_on_both_sides():
    ranges = kit.contract("clip_format")["jointRange"]
    missed = []
    for joint, base, sign in ranged_joints():
        seen = np.array([measured(pose, joint, sign) for pose in poses()])
        for i, part in enumerate(PARTS):
            for end in ranges[base][part]:
                if np.abs(seen[:, i] - end).min() > REACHED:
                    missed.append(f"{joint} {part} {end}")
    assert not missed, f"{len(missed)} ends never reached: {', '.join(missed[:8])}"


def elbows_and_knees_stop_at_the_named_bends():
    for joint, sign, bends in (("forearm", -1, ELBOW_BENDS), ("shin", 1, KNEE_BENDS)):
        for name in (f"{joint}-l", f"{joint}-r"):
            seen = [sign * measured(pose, name, 1)[0] for pose in poses()]
            for bend in bends:
                assert min(abs(value - bend) for value in seen) <= REACHED, f"{name} never bends {bend}"


def a_stride_and_a_deep_bend_are_among_them():
    for side in ("l", "r"):
        for knee, elbow in (STRIDE, DEEP):
            assert any(abs(measured(pose, f"shin-{side}", 1)[0] - knee) <= REACHED
                       and abs(-measured(pose, f"forearm-{side}", 1)[0] - elbow) <= REACHED for pose in poses()), (
                f"no pose with knee {knee} and elbow {elbow} on side {side}")


def both_sides_are_posed_alike():
    for pose in poses():
        for joint, base, sign in ranged_joints():
            if joint.endswith("-l"):
                left, right = measured(pose, joint, 1), measured(pose, f"{base}-r", -1)
                assert np.abs(np.subtract(left, right)).max() <= REACHED, f"{pose['name']}: {base} {left} {right}"


def helper_joints_follow_at_half_the_turn():
    rig = kit.load_rig()
    for pose in poses():
        posed = kit.pose(rig, pose["turns"], pelvis=pose["pelvis"])
        for helper, (follows, share) in rig.helpers.items():
            i, j = rig.joints.index(helper), rig.joints.index(follows)
            parent = rig.parents[i]
            local = posed[parent][:3, :3].T @ posed[i][:3, :3]
            of = posed[rig.parents[j]][:3, :3].T @ posed[j][:3, :3]
            turn = np.degrees(np.arccos(np.clip((np.trace(local) - 1) / 2, -1, 1)))
            whole = np.degrees(np.arccos(np.clip((np.trace(of) - 1) / 2, -1, 1)))
            assert abs(turn - share * whole) <= REACHED, f"{pose['name']}: {helper} turns {turn:.2f} of {whole:.2f}"


def two_calls_give_the_same_bytes():
    poses()
    first = fitposes.table_bytes()
    assert first == fitposes.table_bytes(), "the bytes differ between two calls"
    assert first.endswith(b"\n") and first == kit.json_bytes(json.loads(first)), "not canonical JSON"


CASES = [
    the_table_names_its_schema_and_rig,
    sixteen_poses_with_names_of_their_own,
    turns_are_unit_quaternions_of_joints_with_a_range,
    every_pose_stays_inside_the_ranges,
    every_end_of_every_range_is_reached_on_both_sides,
    elbows_and_knees_stop_at_the_named_bends,
    a_stride_and_a_deep_bend_are_among_them,
    both_sides_are_posed_alike,
    helper_joints_follow_at_half_the_turn,
    two_calls_give_the_same_bytes,
]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full", action="store_true", help="the same cases")
    parser.add_argument("--only", metavar="PATTERN", help="the cases whose names match")
    options = parser.parse_args()
    cases = [c for c in CASES if options.only is None or fnmatch.fnmatchcase(c.__name__, options.only)]
    if not cases:
        print(f"check_fit_poses: no case matches {options.only!r}")
        return 2
    problems = 0
    for case in cases:
        try:
            case()
        except Exception as error:
            problems += 1
            print(f"FAIL {case.__name__}: {type(error).__name__}: {' '.join(str(error).split())[:300]}")
    print(f"check_fit_poses: {problems} problems, {len(cases)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
