"""The measures of accept_enemies.py, each with an example it passes and one it refuses. R000 is no requirement."""
import subprocess
import tempfile
from pathlib import Path

import numpy as np

import _enemies_measure as measure
from _accept import run

REQUIREMENTS = ("R000",)

ROOT = Path(__file__).resolve().parents[5]
TIMES = np.arange(0.0, 4.0, 1.0 / measure.CONTACT_RATE)


def _turning(degrees: list[float]) -> np.ndarray:
    """Poses of a still root and one joint turned about x by each angle."""
    poses = np.tile(np.eye(4), (len(degrees), 2, 1, 1))
    for frame, angle in enumerate(np.radians(degrees)):
        poses[frame, 1, 1:3, 1:3] = [[np.cos(angle), -np.sin(angle)], [np.sin(angle), np.cos(angle)]]
    return poses


def r000_added_turn_allows_a_blend_and_refuses_a_jump():
    first, second = _turning([0, 1, 2, 3, 4, 5]), _turning([40, 40, 40, 40, 40, 40])
    blend, jump = _turning([0, 1, 2, 10, 20, 30]), _turning([0, 1, 2, 40, 40, 40])
    parents, joints = (-1, 0), np.array([1])
    assert measure.added_turn(blend, first, second, parents, joints)[0] <= 12
    degrees, frame, joint = measure.added_turn(jump, first, second, parents, joints)
    assert round(degrees) == 37 and (frame, joint) == (2, 1), (degrees, frame, joint)


def r000_added_turn_does_not_blame_a_change_for_a_quick_clip():
    quick, still = _turning([0, 30, 60, 90]), _turning([0, 0, 0, 0])
    assert measure.added_turn(quick, quick, still, (-1, 0), np.array([1]))[0] < 0.001


def _foot(speed: float, carried: float, lift: float = 0.2) -> np.ndarray:
    """A sole of one point that goes back at `carried` while down and forward while up, one second each."""
    down = np.arange(measure.CONTACT_RATE) / measure.CONTACT_RATE
    z = np.r_[-carried * down, -carried * (1 - down)]
    y = np.r_[np.zeros_like(down), lift * np.sin(np.pi * down)]
    return np.stack([np.zeros_like(z), y, z], axis=1)[:, None, :]


def r000_slide_passes_a_planted_foot_and_refuses_a_skating_one():
    assert measure.slide([_foot(1.0, 1.0)], 1.0) < 0.01
    assert abs(measure.slide([_foot(1.0, 0.6)], 1.0) - 0.4) < 0.01
    assert abs(measure.slide([_foot(1.0, 1.5)], 1.0) - 0.5) < 0.01


def r000_slide_does_not_count_a_wobble_that_ends_where_it_began():
    path = _foot(1.0, 1.0)
    path[10:110:2, 0, 2] += 0.002
    assert measure.slide([path], 1.0) < 0.01


def r000_slide_refuses_a_foot_that_never_stands():
    hover = _foot(1.0, 1.0)
    hover[:, 0, 2] = np.linspace(0, 1, len(hover))
    try:
        measure.slide([hover], 1.0)
    except AssertionError as error:
        assert "no stance" in str(error)
        return
    raise AssertionError("a foot without a stance was measured")


def r000_slide_bound_is_half_of_the_old_slide_but_never_under_a_pixel_a_stance():
    paths = [_foot(1.0, 1.0)]
    assert measure.slide_bound(0.4, paths, 1.0) == 0.2
    floor = measure.slide_bound(0.02, paths, 1.0)  # a stance covers about 1 unit, so a pixel is 2.5% of it
    assert abs(floor - 0.025) < 0.001, floor


def r000_ground_error_passes_the_speed_and_refuses_another():
    seconds = np.array([0.0, 0.5, 1.0])
    ground = np.outer(seconds, [0.0, 0.0, 4.0])  # model units, at a quarter of a world unit each
    assert measure.ground_error(ground, seconds, 1.0, 0.25) < 1e-9
    assert measure.ground_error(ground, seconds, 1.2, 0.25) > measure.PIXEL


def r000_a_move_and_a_sink_are_measured_in_world_units():
    standing = np.array([[[0.0, 2.0, 0.0], [0.0, 4.0, 0.0]]])
    struck, fallen = standing + [0.0, 0.0, 0.4], standing - [0.0, 2.0, 0.0]
    assert abs(measure.farthest_move(struck, standing, 0.5) - 0.2) < 1e-9
    assert measure.farthest_move(standing, standing, 0.5) == 0.0
    assert measure.sink(struck, standing, 0.5) == 0.0 and measure.sink(fallen, standing, 0.5) == 1.0


def r000_blow_passes_a_thrust_at_its_time_and_refuses_a_late_or_a_missing_one():
    seconds = np.arange(30) / 60
    on_time = np.interp(seconds, [0.0, 0.1, 0.2, 0.3, 0.5], [0.0, -0.3, 0.6, 0.6, 0.0])
    drawn, farthest, near = measure.blow(on_time, seconds, 0.2)
    assert abs(drawn + 0.3) < 1e-9 and farthest - near <= measure.PIXEL and farthest - drawn > 0.8
    late = np.interp(seconds, [0.0, 0.1, 0.27, 0.5], [0.0, -0.3, 0.6, 0.0])
    _, farthest, near = measure.blow(late, seconds, 0.2)
    assert farthest - near > measure.PIXEL
    drawn, farthest, _ = measure.blow(np.interp(seconds, [0.0, 0.2, 0.5], [0.0, -0.3, -0.3]), seconds, 0.2)
    assert farthest - drawn < 2 * measure.PIXEL


# The slide of the clips that shipped at 1fbfac0d, the literals of accept_enemies.py. Method: the GLB of that commit,
# looped at the playback rate EnemyVisualCatalog.cs gave that speed there (the speed over the gait's reference speed,
# held in 0.6 to 1.6), four seconds at 120 frames a second, `measure.slide` over the soles.
#   (model, size in clip_format.json, feet, [(clip, speed, rate, slide)])
BASELINE = (
    ("wolf", 0.6, 4, [("AnimalArmature|Walk", 1.0, 1.0 / 1.4, 0.652),
                      ("AnimalArmature|Gallop", 3.0, 0.6, 0.698),
                      # the walk clip: 1.52 was below the speed at which the game took the gallop
                      ("AnimalArmature|Walk", 1.52, 1.52 / 1.4, 0.657),
                      ("AnimalArmature|Walk", 0.52, 0.6, 0.433)]),
    ("hound", 0.6, 4, [("walk", 1.3, 1.3 / 1.4, 0.685), ("gallop", 3.8, 3.8 / 6.0, 0.843)]),
    # the skeleton had one gait; its reference speed was 0.8337
    ("skeleton", 1.2, 2, [("walk", 1.25, 1.25 / 0.8337, 0.029), ("walk", 3.6, 1.6, 0.627)]),
)


def r000_the_old_clips_slide_as_much_as_the_literals_say():
    with tempfile.TemporaryDirectory() as folder:
        for name, size, feet, gaits in BASELINE:
            copy = Path(folder) / f"{name}.glb"
            with copy.open("wb") as out:
                subprocess.run(["git", "show", f"1fbfac0d:dream/animations/enemies/{name}.glb"], cwd=ROOT, stdout=out,
                               check=True)
            model = measure.read_glb(copy.read_bytes())
            for clip, speed, rate, literal in gaits:
                paths = measure.sole_paths(model, measure.loop_poses(model, clip, TIMES, rate), size, feet)
                found = measure.slide(paths, speed)
                print(f"  1fbfac0d {name} at {speed}: {clip} at rate {rate:.3f} slides {found:.3f}")
                assert abs(found - literal) < 0.001, f"{name} at {speed}: {found:.4f}, the literal is {literal}"


run(r000_added_turn_allows_a_blend_and_refuses_a_jump,
    r000_added_turn_does_not_blame_a_change_for_a_quick_clip,
    r000_slide_passes_a_planted_foot_and_refuses_a_skating_one,
    r000_slide_does_not_count_a_wobble_that_ends_where_it_began,
    r000_slide_refuses_a_foot_that_never_stands,
    r000_slide_bound_is_half_of_the_old_slide_but_never_under_a_pixel_a_stance,
    r000_ground_error_passes_the_speed_and_refuses_another,
    r000_a_move_and_a_sink_are_measured_in_world_units,
    r000_blow_passes_a_thrust_at_its_time_and_refuses_a_late_or_a_missing_one,
    r000_the_old_clips_slide_as_much_as_the_literals_say)
