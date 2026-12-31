"""R290: the checks that the gates run refuse a joint jump, a broken blade path, a hand off the grip and a foot off
the ground, in swings, casts and stances. One shipped clip is broken in each way in a temporary copy, beside a
sibling of the same clip with one joint turned by a twentieth of a degree. No clip to break is red.

The other functions (R000) show on made-up data that the measures of accept_limits.py and of this file work.
"""
import os
import tempfile
from pathlib import Path

import numpy as np

from _accept import run
from _limits_copy import (Check, changed, copy, differences, judged, new_problems, problem_lines, reading, refusals,
                          settle, template, temporary_copy, without)
from _limits_glb import (PAD_HOOK, about, channel, item_files, item_glb, pad_glb, raised, read_glb,
                         split_primitives, turned, values, write_glb)

REQUIREMENTS = ("R000", "R290")

CLIPS = "dream/animations/clips/human"
# The names of the shipped clips: swings attack-*, casts cast-* and cleave, stances hold-*.
CATEGORIES = {"swing": ("attack-",), "cast": ("cast-", "cleave"), "stance": ("hold-",)}
TWO_HANDED = ("two-hand", "spear", "staff")
NUDGE = .05


def _clips(category: str) -> list[str]:
    folder = copy() / CLIPS
    found = sorted(p for p in folder.glob("*.glb") if p.stem.startswith(CATEGORIES[category]))
    assert found, f"no shipped {category} clip under {CLIPS}, so no check of one can refuse a broken sibling"
    return [p.relative_to(copy()).as_posix() for p in found]


def _keyed(name: str, joints: tuple[str, ...], path: str = "rotation") -> tuple[bytes, str] | None:
    data = (copy() / name).read_bytes()
    joint = next((j for j in joints if channel(data, j, path) is not None), None)
    return None if joint is None else (data, joint)


def _first(category: str, joints: tuple[str, ...], only=lambda stem: True) -> tuple[str, bytes, str]:
    for name in _clips(category):
        found = _keyed(name, joints) if only(Path(name).stem) else None
        if found:
            return name, *found
    raise AssertionError(f"no {category} clip keys any of {', '.join(joints)}")


def _keys(data: bytes, joint: str) -> int:
    doc, binary = read_glb(data)
    return len(values(doc, binary, channel(data, joint, "rotation"))[0])


def _refused(name: str, broken: bytes, sibling: bytes) -> list[str]:
    return refusals(("clips",), {"files": {name: broken}}, {"files": {name: sibling}})


def r290_a_joint_that_jumps_is_refused():
    missed = []
    for category in CATEGORIES:
        name, data, joint = _first(category, ("forearm-r", "upperarm-r", "forearm-l", "upperarm-l"))
        keys = _keys(data, joint)
        assert keys >= 3, f"{name}: {keys} keys leave none between the first and the last"
        broken = turned(data, joint, 1, 90, key=keys // 2)
        if not _refused(name, broken, turned(data, joint, 1, NUDGE, key=keys // 2)):
            missed.append(f"{name} ({joint} turned 90 degrees on key {keys // 2} of {keys})")
    assert not missed, f"no check refuses a joint jump in {'; '.join(missed)}"


def r290_a_broken_blade_path_is_refused():
    # The whole arm turned out of its place: smooth, and the blade cuts another way than the action says.
    name, data, joint = _first("swing", ("upperarm-r",), lambda stem: "bow" not in stem)
    found = _refused(name, turned(data, joint, 1, 60), turned(data, joint, 1, NUDGE))
    assert found, f"no check refuses {name} with its blade path turned by 60 degrees at {joint}"


def r290_a_hand_off_the_grip_is_refused():
    missed = []
    for category in ("swing", "stance"):
        name, data, joint = _first(category, ("upperarm-l",),
                                   lambda stem: any(k in stem for k in TWO_HANDED) and not stem.endswith("-one"))
        if not _refused(name, turned(data, joint, 0, -40), turned(data, joint, 0, -NUDGE)):
            missed.append(f"{name} (left arm 40 degrees off)")
    assert not missed, f"no check refuses a hand off the grip in {'; '.join(missed)}"


def _off_ground(data: bytes, up: float, degrees: float) -> bytes | None:
    """The figure lifted by the pelvis, or else one leg at the hip; None when the clip keys neither."""
    if channel(data, "pelvis", "translation") is not None:
        return raised(data, "pelvis", up)
    if channel(data, "thigh-l", "rotation") is not None:
        return turned(data, "thigh-l", 0, -degrees)
    return None


def r290_a_foot_off_the_ground_is_refused():
    missed, tried = [], []
    for category in CATEGORIES:
        for name in _clips(category):
            data = (copy() / name).read_bytes()
            broken = _off_ground(data, .35, 50)
            if broken is None:
                continue  # an upper-body clip takes its feet from the gait
            tried.append(name)
            if not _refused(name, broken, _off_ground(data, .0005, NUDGE)):
                missed.append(name)
            break
    assert tried, "no swing, cast or stance clip keys the pelvis or a leg, so no foot can be lifted"
    assert not missed, f"no check refuses a foot off the ground in {', '.join(missed)}"


# self-tests of the measures ------------------------------------------------------------------

def _made_up_clip() -> bytes:
    """Three keys of upperarm-r at rest and of pelvis at rest."""
    rotations = np.tile(np.array([0, 0, 0, 1], np.float32), (3, 1)).tobytes()
    offsets = np.zeros((3, 3), np.float32).tobytes()
    doc = {
        "asset": {"version": "2.0"}, "buffers": [{"byteLength": len(rotations) + len(offsets)}],
        "bufferViews": [{"buffer": 0, "byteOffset": 0, "byteLength": len(rotations)},
                        {"buffer": 0, "byteOffset": len(rotations), "byteLength": len(offsets)}],
        "accessors": [{"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC4"},
                      {"bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3"}],
        "nodes": [{"name": "upperarm-r"}, {"name": "pelvis"}],
        "animations": [{"samplers": [{"output": 0}, {"output": 1}],
                        "channels": [{"sampler": 0, "target": {"node": 0, "path": "rotation"}},
                                     {"sampler": 1, "target": {"node": 1, "path": "translation"}}]}],
    }
    return write_glb(doc, rotations + offsets)


def _keys_of(data: bytes, accessor: int) -> np.ndarray:
    doc, binary = read_glb(data)
    return values(doc, binary, accessor)[0]


def r000_one_key_turns_and_the_others_stay():
    keys = _keys_of(turned(_made_up_clip(), "upperarm-r", 1, 90, key=1), 0)
    assert np.allclose(keys[1], about(1, 90)) and np.allclose(keys[[0, 2]], [0, 0, 0, 1]), keys
    assert np.allclose(_keys_of(turned(_made_up_clip(), "upperarm-r", 0, 40), 0), about(0, 40))


def r000_a_raised_pelvis_moves_only_the_pelvis():
    lifted = raised(_made_up_clip(), "pelvis", .35)
    assert np.allclose(_keys_of(lifted, 1), [0, .35, 0]) and np.allclose(_keys_of(lifted, 0), [0, 0, 0, 1])
    assert channel(lifted, "thigh-l", "rotation") is None and channel(lifted, "pelvis", "translation") == 1


def r000_a_padded_file_has_the_size_asked_and_the_same_model():
    data = item_glb("drop", 4)[0]
    padded = pad_glb(data, 40_000)
    assert len(padded) == 40_000 and read_glb(padded)[1] == read_glb(data)[1]
    try:
        pad_glb(data, len(data) - 4)
    except AssertionError:
        return
    raise AssertionError("a file was padded to less than its size")


def r000_the_made_up_item_tells_the_truth_about_its_files():
    import json
    files = item_files(model_rings=250, drop_rings=24, drop_bytes=80_000)
    manifest = json.loads(next(v for k, v in files.items() if k.endswith(".json")))
    model, drop = (next(v for k, v in files.items() if k.endswith(e) and (".drop." in k) == d)
                   for e, d in ((".glb", False), (".glb", True)))
    for data, told in ((model, manifest["model"]), (drop, manifest["drop"])):
        doc, _ = read_glb(data)
        indices = doc["accessors"][doc["meshes"][0]["primitives"][0]["indices"]]["count"]
        assert told["bytes"] == len(data) and told["triangles"] == indices // 3, told
    assert (manifest["model"]["triangles"], manifest["drop"]["triangles"]) == (12_044, 1_196)
    parts = read_glb(split_primitives(model, 40))[0]["meshes"][0]["primitives"]
    assert len(parts) == 40 and len({p["material"] for p in parts}) == 40


def r000_a_number_alone_is_no_refusal_and_a_new_rule_is():
    sibling = {"c": ["FAIL hound: the generator produces 210 bytes, sha1 0a1b2c3d4e5f, on disk 214"]}
    same = {"c": ["FAIL hound: the generator produces 9,999 bytes, sha1 ffee00112233, on disk 214"]}
    rule = {"c": [*same["c"], "FAIL hound: 9999 bytes over the 500 ceiling"]}
    assert new_problems(same, sibling) == [], new_problems(same, sibling)
    assert new_problems(rule, sibling) == ["c: FAIL hound: 9999 bytes over the 500 ceiling"]
    assert new_problems({"d": sibling["c"]}, sibling), "a line of another check counts as known"
    assert template("v_p99 0.50") == template("v_p99 1.25e-3")


def r000_the_path_of_a_copy_makes_no_line_differ():
    a, b = Path(tempfile.gettempdir()) / "dream-limits-abc", Path(tempfile.gettempdir()) / "dream-limits-xyz"
    assert without(f"FAIL {a} {a.as_posix()}", a) == without(f"FAIL {b} {b.as_posix()}", b) == "FAIL <copy> <copy>"


def r000_a_check_that_fails_without_fail_reports_with_all_its_lines():
    assert problem_lines("ok a\n  FAIL b\n", 1) == ["FAIL b"]
    assert problem_lines("ValueError: too big\n", 1) == ["ValueError: too big"]
    assert problem_lines("12 assets, FAILSAFE\n", 0) == []


CRASH = 'Traceback (most recent call last):\n  File "c.py", line 3, in <module>\n    ceiling[9]\nIndexError: out of range\n'
FINE = ("12 assets, ok\n", 0)


def _told(broken: dict, sibling: dict) -> list[str]:
    return settle(*differences(judged(broken), judged(sibling)))


def _raised(broken: dict, sibling: dict) -> str:
    try:
        found = _told(broken, sibling)
    except AssertionError as why:
        return str(why)
    raise AssertionError(f"a crash was told as {found}")


def r000_a_crash_alone_is_no_refusal_and_names_the_check():
    why = _raised({"sizes": (CRASH, 1)}, {"sizes": FINE})
    assert "sizes" in why and "IndexError: out of range" in why, why


def r000_a_known_fail_before_a_crash_is_no_answer():
    known = "FAIL hound: 214 bytes on disk\n"
    why = _raised({"sizes": (known + CRASH, 1)}, {"sizes": (known, 1)})
    assert "sizes" in why, why


def r000_a_new_fail_is_a_refusal_beside_a_crash():
    fail = "FAIL hound: over the ceiling\n"
    found = _told({"sizes": (CRASH, 1), "paint": (fail, 1)}, {"sizes": FINE, "paint": FINE})
    assert found == ["paint: FAIL hound: over the ceiling"], found
    assert _told({"paint": (fail + CRASH, 1)}, {"paint": FINE}) == found


def r000_a_crash_on_the_sibling_leaves_nothing_to_compare_with():
    why = _raised({"sizes": ("FAIL hound: over the ceiling\n", 1)}, {"sizes": (CRASH, 1)})
    assert "sizes" in why and "sibling" in why, why


def r000_the_copy_leaves_the_library_out_and_is_removed_after_a_failure():
    with tempfile.TemporaryDirectory() as made_up:
        repo = Path(made_up)
        (repo / "tools").mkdir()
        (repo / "tools" / "a.py").write_text("a", encoding="utf-8")
        try:
            with temporary_copy(repo, ["tools/a.py"]) as root:
                assert (root / "tools" / "a.py").read_text(encoding="utf-8") == "a"
                raise KeyError("the test fails")
        except KeyError:
            pass
        assert not root.exists(), f"{root} stayed"
    root = copy()
    assert (root / "tools" / "dev" / "pygates.ps1").is_file() and not (root / "dream" / "animations" / "library").exists()


def r000_a_change_of_the_copy_is_put_back():
    with tempfile.TemporaryDirectory() as made_up:
        root = Path(made_up)
        (root / "a.py").write_bytes(b"a")
        with changed(root, {"new/b": b"b"}, {"a.py": "c"}):
            assert (root / "a.py").read_bytes() == b"ac" and (root / "new" / "b").is_file()
        assert (root / "a.py").read_bytes() == b"a" and not (root / "new" / "b").exists()


def r000_only_checks_that_read_the_kind_are_picked():
    with tempfile.TemporaryDirectory() as made_up:
        root = Path(made_up)
        tests = root / "tools" / "ui-assets" / "tests" / "x"
        tests.mkdir(parents=True)
        (tests / "check_direct.py").write_text("FOLDER = 'clips'\n", encoding="utf-8")
        (tests / "check_helped.py").write_text("import helper\n", encoding="utf-8")
        (tests / "helper.py").write_text("FOLDER = 'clips'\n", encoding="utf-8")
        (tests / "check_other.py").write_text("FOLDER = 'drops'\n", encoding="utf-8")
        checks = [Check(n, (f"tools\\ui-assets\\tests\\x\\check_{n}.py",)) for n in ("direct", "helped", "other")]
        assert [c.name for c in reading(root, checks, ("clips",))] == ["direct", "helped"]


def r000_the_padding_hook_acts_only_on_the_file_it_is_given():
    import hashlib
    import json
    import struct
    scope = {"json": json, "struct": struct, "_pad": lambda b, p: b + p * (-len(b) % 4)}
    exec("def build_glb(data):\n    return data\n" + PAD_HOOK, scope)
    data, other = item_glb("drop", 4)[0], item_glb("drop", 5)[0]
    with tempfile.TemporaryDirectory() as folder:
        os.environ["LIMITS_MARK"] = str(Path(folder) / "mark")
        os.environ["LIMITS_PAD"] = json.dumps({hashlib.sha1(data).hexdigest(): 40_000})
        try:
            assert scope["build_glb"](other) == other
            padded = scope["build_glb"](data)
        finally:
            del os.environ["LIMITS_PAD"], os.environ["LIMITS_MARK"]
    assert len(padded) == 40_000 and read_glb(padded)[1] == read_glb(data)[1]


run(
    r000_one_key_turns_and_the_others_stay,
    r000_a_raised_pelvis_moves_only_the_pelvis,
    r000_a_padded_file_has_the_size_asked_and_the_same_model,
    r000_the_made_up_item_tells_the_truth_about_its_files,
    r000_a_number_alone_is_no_refusal_and_a_new_rule_is,
    r000_the_path_of_a_copy_makes_no_line_differ,
    r000_a_check_that_fails_without_fail_reports_with_all_its_lines,
    r000_a_crash_alone_is_no_refusal_and_names_the_check,
    r000_a_known_fail_before_a_crash_is_no_answer,
    r000_a_new_fail_is_a_refusal_beside_a_crash,
    r000_a_crash_on_the_sibling_leaves_nothing_to_compare_with,
    r000_the_copy_leaves_the_library_out_and_is_removed_after_a_failure,
    r000_a_change_of_the_copy_is_put_back,
    r000_only_checks_that_read_the_kind_are_picked,
    r000_the_padding_hook_acts_only_on_the_file_it_is_given,
    r290_a_joint_that_jumps_is_refused,
    r290_a_broken_blade_path_is_refused,
    r290_a_hand_off_the_grip_is_refused,
    r290_a_foot_off_the_ground_is_refused,
)
