"""The measures of artkit.measure: on made-up meshes with a known answer and a fault, and on the shipped art.

Usage: python check_artkit_measure.py [--full] [--only PATTERN]
"""
import argparse
import fnmatch
import sys
from pathlib import Path

GATE = "quick"

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

import numpy as np  # noqa: E402

from contracts import artkit as kit  # noqa: E402
from contracts.artkit import Mesh, ShapeError, Weights  # noqa: E402

CASES = {}


def case(function):
    CASES[function.__name__.replace("_", "-")] = function
    return function


def expect(condition, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def near(got, wanted, within, what: str) -> None:
    expect(abs(got - wanted) <= within, f"{what}: {got:.4f}, not {wanted:.4f}")


def refused(call, what: str) -> None:
    try:
        call()
    except ShapeError:
        return
    raise AssertionError(f"{what}: no ShapeError")


# made-up meshes -------------------------------------------------------------------------------

def made(positions, faces, joint: str | None = None) -> Mesh:
    """A mesh of these triangles, carried by one joint, or by none."""
    positions, faces = np.asarray(positions, float), np.asarray(faces)
    weights = None
    if joint is not None:
        index = np.zeros((len(positions), 4), np.int64)
        index[:, 0] = kit.load_rig().joints.index(joint)
        weights = Weights(index, np.tile((1.0, 0, 0, 0), (len(positions), 1)))
    return Mesh(positions, np.tile((0.0, 0, 1), (len(positions), 1)), np.zeros((len(positions), 2)), faces, weights,
                (("made", 0, len(faces)),))


def square(x: float, y: float, z: float, width: float, height: float, joint: str | None = None) -> Mesh:
    """Facing +z, its lower left corner at (x, y, z)."""
    return made([(x, y, z), (x + width, y, z), (x + width, y + height, z), (x, y + height, z)],
                [(0, 1, 2), (0, 2, 3)], joint)


def floor(y: float, wide: float = 1) -> Mesh:
    """A level square that faces up."""
    h = wide / 2
    return made([(-h, y, -h), (-h, y, h), (h, y, h), (h, y, -h)], [(0, 1, 2), (0, 2, 3)])


def box(low, high, joint: str | None = None) -> Mesh:
    """A closed box, its faces outwards, its eight corners shared."""
    points = [(x, y, z) for x in (low[0], high[0]) for y in (low[1], high[1]) for z in (low[2], high[2])]
    sides = ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))
    return made(points, [corner for a, b, c, d in sides for corner in ((a, b, c), (a, c, d))], joint)


def moved(joint: str, by) -> np.ndarray:
    """The rest pose with one joint alone moved."""
    rig = kit.load_rig()
    joints = rig.rest.copy()
    joints[rig.joints.index(joint), :3, 3] += by
    return joints


# coverage -------------------------------------------------------------------------------------

@case
def coverage_numbers_the_meshes():
    rig = kit.load_rig()
    wall, patch = square(0, 1, 0, 1, 1), square(.4, 1.4, .1, .2, .2)
    front = kit.coverage(rig, [wall, patch], rig.rest, 0, 0, 100)
    near((front == 0).sum(), 9600, 250, "the wall from the front")
    near((front == 1).sum(), 400, 50, "the patch before it")
    expect(set(np.unique(front)) == {-1, 0, 1}, f"numbers {np.unique(front)}")
    behind = kit.coverage(rig, [wall, patch], rig.rest, 180, 0, 100)
    expect(not (behind == 1).any(), "the patch shows through the wall from behind")
    near((kit.coverage(rig, [wall], rig.rest, 0, 0) == 0).sum(), 160 * 160, 500, "160 pixels a unit without a scale")
    near((kit.coverage(rig, [wall], rig.rest, 60, 0, 100) == 0).sum(), 5000, 250, "the wall turned by 60 degrees")
    near((kit.coverage(rig, [floor(1)], rig.rest, 0, 50, 100) >= 0).sum(), 10000 * np.sin(np.radians(50)), 300,
         "a level square from 50 degrees above")


@case
def coverage_poses_the_meshes():
    rig = kit.load_rig()
    wall, patch = square(0, 1, 0, 1, 1), square(.4, 1.4, .1, .2, .2, "spine2")
    away = kit.coverage(rig, [wall, patch], moved("spine2", (2, 0, 0)), 0, 0, 100)
    near((away == 0).sum(), 10000, 250, "the wall without the patch that moved off it")
    near((away == 1).sum(), 400, 50, "the patch beside it")
    refused(lambda: kit.coverage(rig, [], rig.rest, 0), "no mesh")


# show_through ---------------------------------------------------------------------------------

def dressed():
    """A trunk and a closed case of plate .03 around it, each on a joint of its own."""
    return (box((-.3, 1.2, -.15), (.3, 1.8, .15), "spine1"),
            box((-.33, 1.17, -.18), (.33, 1.83, .18), "spine2"))


@case
def show_through_sees_body_that_the_item_left():
    rig = kit.load_rig()
    body, plate = dressed()
    expect(kit.show_through(rig, body, [plate], rig.rest) == 0, "closed at rest")
    slipped = moved("spine2", (.4, 0, 0))
    yaws = range(0, 360, 45)
    seen = [kit.coverage(rig, [body, plate], slipped, yaw) for yaw in yaws]
    wanted = sum((view == 0).sum() for view in seen) / sum((view >= 0).sum() for view in seen)
    got = kit.show_through(rig, body, [plate], slipped)
    expect(got > .1, f"the plate slid off and only {got:.4f} shows")
    near(got, wanted, .01, "all body that shows was under the plate")
    expect(kit.show_through(rig, body, [], slipped) == 0, "without an item nothing was covered")


@case
def show_through_counts_only_what_was_covered():
    rig = kit.load_rig()
    body, _ = dressed()
    apron = square(-.4, 1.1, .2, .8, .3, "spine2")  # before the lower part only
    slid = moved("spine2", (2, 0, 0))
    half = kit.show_through(rig, body, [apron], slid, yaws=(0,))
    view = kit.coverage(rig, [body, apron], slid, 0)
    expect(0 < half < (view == 0).sum() / (view >= 0).sum() - .1, f"{half:.4f} of the figure was under the apron")
    far = square(-.4, 1.1, .6, .8, .8, "spine2")  # it hides the trunk from the front but does not lie on it
    expect(kit.show_through(rig, body, [far], slid, yaws=(0,)) == 0, "what only stands before the body covers none")


@case
def show_through_leaves_the_openings_out():
    rig = kit.load_rig()
    body, plate = dressed()
    slid = moved("spine2", (.4, 0, 0))
    whole = kit.show_through(rig, body, [plate], slid)
    everywhere = kit.ellipsoid((0, 1.5, 0), (2, 2, 2))
    expect(kit.show_through(rig, body, [plate], slid, openings=(everywhere,)) == 0, "one opening over all")
    upper = box_field((-1, 1.5, -1), (1, 3, 1))
    part = kit.show_through(rig, body, [plate], slid, openings=(upper,))
    expect(.25 * whole < part < .75 * whole, f"the upper half is an opening: {part:.4f} of {whole:.4f}")
    refused(lambda: kit.show_through(rig, body, [plate], slid, openings=("eye-slit",)), "a name for an opening")


def box_field(low, high):
    low, high = np.asarray(low, float), np.asarray(high, float)
    return lambda points: np.maximum(low - points, points - high).max(1)


# stretch --------------------------------------------------------------------------------------

@case
def stretch_of_edges():
    rig = kit.load_rig()
    triangle = made([(0, 0, 0), (1, 0, 0), (0, 1, 0)], [(0, 1, 2)], "spine1")
    triangle.weights.joints[1, 0] = rig.joints.index("spine2")
    expect(kit.stretch(rig, triangle, rig.rest) < 1e-9, "rest")
    pulled = moved("spine2", (.1, 0, 0))
    near(kit.stretch(rig, triangle, pulled, 100), .1, 1e-6, "the longest change")
    near(kit.stretch(rig, triangle, pulled, 50), np.hypot(1.1, 1) / np.sqrt(2) - 1, 1e-6, "the middle change")
    pushed = moved("spine2", (-.5, 0, 0))
    near(kit.stretch(rig, triangle, pushed, 100), .5, 1e-6, "shorter counts as longer does")
    # a plate on one joint stays as long as it is
    turned = kit.pose(rig, {"forearm-l": (np.sin(-.8), 0, 0, np.cos(.8))})
    expect(kit.stretch(rig, box((0, 1, 0), (.1, 1.4, .1), "forearm-l"), turned, 100) < 1e-9, "a rigid plate")


# piercing -------------------------------------------------------------------------------------

@case
def piercing_of_one_layer_through_another():
    rig = kit.load_rig()
    over = floor(1)
    # under is wider, so that it hides over's square from every side: of its pixels 1 in 1.44 pierce
    for gap, wanted, what in ((.02, 1 / 1.44, "under lies in front"), (.002, 0, "touching"), (.2, 0, "another limb"),
                              (-.02, 0, "under lies under")):
        near(kit.piercing(rig, floor(1 + gap, 1.2), over, rig.rest), wanted, .01, what)
    # two crossing pieces: half of one comes through
    tilted = made([(-.5, .98, -.5), (-.5, .98, .5), (.5, 1.02, .5), (.5, 1.02, -.5)], [(0, 1, 2), (0, 2, 3)])
    got = kit.piercing(rig, tilted, over, rig.rest)
    expect(.2 < got < .6, f"crossing pieces: {got:.4f}")
    inner, outer = box((-.2, 1.2, -.2), (.2, 1.6, .2), "spine1"), box((-.22, 1.18, -.22), (.22, 1.62, .22), "spine2")
    expect(kit.piercing(rig, inner, outer, rig.rest) == 0, "a closed layer over another")
    expect(kit.piercing(rig, inner, outer, moved("spine1", (0, .05, 0))) > .02, "the inner layer rose through")


# clearance ------------------------------------------------------------------------------------

@case
def clearance_from_a_field():
    ball = lambda points: np.linalg.norm(points, axis=1) - 1  # noqa: E731
    mesh = made([(1.02, 0, 0), (0, 1.005, 0), (0, 0, .9)], [(0, 1, 2)], "spine1")
    got = kit.clearance(mesh, ball)
    expect(np.allclose(got, (.02, .005, -.1)), f"distances {got}")
    expect((got < .02 - 1e-9).sum() == 2, "a piece too near is not found")
    refused(lambda: kit.clearance(mesh, lambda points: points), "a field that gives no distance")


# open_edges -----------------------------------------------------------------------------------

@case
def open_edges_of_a_box():
    closed = box((0, 0, 0), (1, 1, 1))
    expect(kit.open_edges(closed) == 0, "a closed box")
    for faces, wanted, what in ((closed.faces[2:], 4, "without one side"), (closed.faces[1:], 3, "without a triangle"),
                                (np.r_[closed.faces[:1][:, ::-1], closed.faces[1:]], 6, "one triangle turned"),
                                (np.r_[closed.faces, closed.faces[:1]], 3, "one triangle twice")):
        got = kit.open_edges(made(closed.positions, faces))
        expect(got == wanted, f"{what}: {got} open edges, not {wanted}")
    # corners of their own for each face, at equal places
    apart = made(closed.positions[closed.faces].reshape(-1, 3), np.arange(36).reshape(12, 3))
    expect(kit.open_edges(apart) == 0, "equal places are one")
    # a face shrunk to a line adds no edge
    flat = made(closed.positions, np.r_[closed.faces, [(0, 0, 1)]])
    expect(kit.open_edges(flat) == 0, "a face without area")


# shipped art ----------------------------------------------------------------------------------

def shipped(name: str) -> Mesh:
    return kit.read_asset(kit.shipped(f"animations/equipment/{name}.glb")).mesh


@case
def shipped_cuirass_and_sword():
    rig = kit.load_rig()
    body = kit.body_mesh(kit.load_body_form())
    cuirass, sword = shipped("worn.body.plate-cuirass"), shipped("held.weapon.sword")
    # the checks of tests/equipment find both closed with rules of their own
    expect(kit.open_edges(cuirass) == 0 and kit.open_edges(sword) == 0, "open edges in the shipped art")
    expect(kit.show_through(rig, body, [cuirass], rig.rest) == 0, "show-through at rest")
    expect(kit.stretch(rig, cuirass, rig.rest) < 1e-6, "stretch at rest")
    bend = kit.pose(rig, {"spine1": (np.sin(.2), 0, 0, np.cos(.2)), "forearm-l": (np.sin(-.6), 0, 0, np.cos(.6))})
    got = kit.show_through(rig, body, [cuirass], bend)
    expect(0 <= got < .02, f"show-through in a bend: {got:.4f}")
    expect(0 < kit.stretch(rig, cuirass, bend) < .5, "stretch in a bend")


# run ------------------------------------------------------------------------------------------

def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true", help="the same cases: none is left out without it")
    parser.add_argument("--only", metavar="PATTERN")
    options = parser.parse_args()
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
    print(f"artkit measure: {problems} problems in {len(names)} cases")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
