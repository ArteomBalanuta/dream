"""The two shipped items, measured on their files: closed and bound as their kind asks, the cuirass in its bands and
over every region it hides and not baked black where it shows, the sword's grip, length and place in the fist, and kind and tier as the game has them.

Every rule has a made-up bad example that it must refuse.
Usage: python check_shipped_items.py [--full] [--only PATTERN]
"""
from __future__ import annotations

import argparse
import dataclasses
import fnmatch
import json
import re
import sys
from pathlib import Path
from typing import NamedTuple

TOOLS = Path(__file__).resolve().parents[2]
ROOT = TOOLS.parents[1]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import numpy as np

import check_cuirass as fit
from contracts import artkit as kit
from equipment import _limits, _plate

GATE = "quick"
SWORD, CUIRASS = "held.weapon.sword", "worn.body.plate-cuirass"
METRE = 1.408
# how far under a hidden skin the suit may lie: what the fit checks call one place, and less than half the trunk's depth,
# so that it is never the far side of the suit
NEAR_BEHIND, SAME_SIDE = fit.NEAR, .10
OUTLINE = 4            # pixels of a region in one view that may stick out past the suit's outline
DARKEST_OPEN = .45     # the occlusion channel of outward surface that a pose shows head on
HEAD_ON = .8           # the cosine between such a surface's normal and the way to the eye
# rightly darker, with the shade each may have: at the widest of each hip the belt folds back on itself
DARKER = {"main.belt": .41}

failures: list[str] = []


def expect(condition, message: str) -> None:
    if not condition:
        failures.append(message)


_read: dict = {}


def shipped(path: str):
    if path not in _read:
        _read[path] = kit.read_asset(kit.shipped(path))
    return _read[path]


def item(name: str, ending: str = ".glb"):
    return shipped(f"animations/equipment/{name}{ending}").mesh


def manifest(name: str) -> dict:
    return json.loads(kit.shipped(f"animations/equipment/{name}.json"))


def socketed(rig, name: str) -> np.ndarray:
    joint, local = rig.sockets[name]
    return rig.rest[rig.joints.index(joint)] @ local


# rules: each returns a list of what is wrong --------------------------------------------------

def surface_faults(positions, faces) -> list[str]:
    """Joined by place: every edge run once each way, and every solid with its faces outwards."""
    _, place = np.unique(np.round(positions, 5), axis=0, return_inverse=True)
    ids = place.reshape(-1)[faces]
    real = (ids != np.roll(ids, 1, axis=1)).all(1)
    ids, corners = ids[real], positions[faces[real]]
    edges = np.concatenate([ids[:, [0, 1]], ids[:, [1, 2]], ids[:, [2, 0]]])
    once, count = np.unique(edges, axis=0, return_counts=True)
    have = {tuple(edge) for edge in once.tolist()}
    wrong = []
    if (count > 1).any():
        wrong.append(f"{int((count > 1).sum())} edges run twice the same way")
    open_edges = sum((b, a) not in have for a, b in have)
    if open_edges:
        wrong.append(f"{open_edges} open edges")
    parent = list(range(int(ids.max()) + 1))

    def top(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b in have:
        parent[top(a)] = top(b)
    solid = np.array([top(int(face[0])) for face in ids])
    for number in np.unique(solid):
        mine = corners[solid == number]
        mine = mine - mine.reshape(-1, 3).mean(0)
        if not np.einsum("ij,ij->i", mine[:, 0], np.cross(mine[:, 1], mine[:, 2])).sum() > 0:
            wrong.append("a solid is inside out")
    return wrong


def budget_faults(name: str, held: bool) -> list[str]:
    mesh, found = item(name), manifest(name)
    limits = kit.contract("item_manifest")["fields"]
    wrong = []
    for key, value in (("model.triangles", len(mesh.faces)), ("model.vertices", len(mesh.positions)),
                       ("model.bytes", len(kit.shipped(f"animations/equipment/{name}.glb")))):
        group, field = key.split(".")
        expect(found[group][field] == value, f"{name}: manifest {key} is {found[group][field]}, the file has {value}")
        low, high = limits[key].get("range", (0, float("inf")))
        if not low <= value <= high:
            wrong.append(f"{key} {value} is outside {low} to {high}")
    if len(mesh.faces) < 300:
        wrong.append(f"{len(mesh.faces)} triangles, fewer than 300")
    if (mesh.weights is None) != held:
        wrong.append("a held item has no weights and a worn one has them")
    drop = item(name, ".drop.glb")
    if len(drop.faces) > _limits.DROP_TRIANGLES or abs(drop.positions[:, 1].min()) > 1e-5:
        wrong.append(f"drop of {len(drop.faces)} triangles at y {drop.positions[:, 1].min():.5f}")
    return wrong


def labels(name: str = CUIRASS) -> tuple[np.ndarray, np.ndarray]:
    """For each vertex and face of the shipped cuirass the plate it belongs to, from the module's charts."""
    charts = _plate.cuirass(1.0)
    mesh = kit.build_mesh(charts, kit.layout(charts, _plate.CUIRASS["texture"]))[0]
    file = item(name)
    if mesh.positions.shape != file.positions.shape or np.abs(mesh.positions - file.positions).max() > 2e-5:
        raise AssertionError("the file does not have the module's points")
    faces = np.empty(len(mesh.faces), object)
    for chart, first, end in mesh.parts:
        faces[first:end] = fit.plate_of(chart)
    vertices = np.empty(len(mesh.positions), object)
    vertices[mesh.faces] = faces[:, None]
    return vertices, faces


def binding_faults(mesh, plates, rig) -> list[str]:
    """At most four joints a point; a hard plate rides one joint, or one joint and a helper."""
    ids, share = mesh.weights.joints, mesh.weights.weights
    wrong = []
    if ids.shape[1] > 4 or not np.allclose(share.sum(1), 1, atol=1e-3):
        wrong.append("more than four weights, or weights that do not sum to 1")
    for plate in sorted(set(plates)):
        if not plate.startswith("main."):
            continue
        at = plates == plate
        rows = np.unique(np.concatenate([ids[at], np.round(share[at], 4)], 1), axis=0)
        used = {rig.joints[int(j)] for j, s in zip(ids[at].ravel(), share[at].ravel()) if s > 0}
        if len(rows) != 1 or not (len(used) == 1 or (len(used) == 2 and used & set(rig.helpers))):
            wrong.append(f"{plate} is not rigid: {sorted(used)} in {len(rows)} rows")
    return wrong


def band_faults(positions, plates) -> list[str]:
    form = kit.load_body_form()
    wrong = []
    for plate in sorted(set(plates)):
        places = positions[plates == plate]
        found = kit.body_field(form, fit.base_of(plate))(places)
        low, high = fit.limits(plate, places)
        under, over = (low - found).max(), (found - high).max()
        if max(under, over) > fit._bands.TOLERANCE:
            wrong.append(f"{plate}: {under:.4f} inside and {over:.4f} outside its band")
    return wrong


def fit_poses() -> list[tuple[str, dict]]:
    table = json.loads((TOOLS / "clips" / "_fit_poses.json").read_text("utf-8"))
    return [(one["name"], one["turns"]) for one in table["poses"]]


def clip_poses() -> list[tuple[str, dict]]:
    """Rest, and 8 moments of each shipped clip: what standing and walking show."""
    found = [("rest", {})]
    for name in ("idle", "forward-walk"):
        clip = kit.read_clip(kit.shipped(f"animations/clips/human/{name}.glb"))
        for number in range(8):
            key = number * (len(clip.times) - 1) // 8
            found.append((f"{name}-{number}", {joint: turns[key] for joint, turns in clip.rotations.items()}))
    return found


class Seen(NamedTuple):
    """The worst of a region over poses and views, as shares of the figure's pixels, each with where it was."""

    front: tuple[float, str] = (0.0, "never")      # its skin lies in front of everything
    near_gap: tuple[float, str] = (0.0, "never")   # in front, and nothing within NEAR_BEHIND to show instead
    gap: tuple[float, str] = (0.0, "never")        # the same within SAME_SIDE
    holes: int = 0                                 # pixels with nothing behind at all that open the figure
    outline: tuple = ()                            # (pose and view, pixels) that only move its outline in


def _grown(mask) -> np.ndarray:
    """The mask and the 8 neighbours of each of its pixels."""
    wide = mask.copy()
    wide[1:] |= mask[:-1]
    wide[:-1] |= mask[1:]
    tall = wide.copy()
    tall[:, 1:] |= wide[:, :-1]
    tall[:, :-1] |= wide[:, 1:]
    return tall


def _background(empty) -> np.ndarray:
    """The empty pixels joined to the border of the picture by their sides."""
    found = np.zeros_like(empty)
    for edge in (np.s_[0], np.s_[-1], np.s_[:, 0], np.s_[:, -1]):
        found[edge] = empty[edge]
    while True:
        more = found.copy()
        more[1:] |= found[:-1]
        more[:-1] |= found[1:]
        more[:, 1:] |= found[:, :-1]
        more[:, :-1] |= found[:, 1:]
        more &= empty
        if (more == found).all():
            return found
        found = more


def real_holes(bare, shown, regions) -> np.ndarray:
    """Which of the `bare` pixels, those of a hidden skin with nothing behind, open the figure.

    A bare pixel only moves the outline in when it is joined to the background, touches something that stays drawn,
    belongs to a line nowhere thicker than a pixel, and its region (`regions`) has at most OUTLINE of them here.
    """
    if not bare.any():
        return bare
    block = bare[1:, 1:] & bare[1:, :-1] & bare[:-1, 1:] & bare[:-1, :-1]
    thick = np.zeros_like(bare)
    for rows in (np.s_[1:], np.s_[:-1]):
        for columns in (np.s_[1:], np.s_[:-1]):
            thick[rows, columns] |= block
    # a whole line is a hole when any of it is thick
    while True:
        more = _grown(thick) & bare
        if (more == thick).all():
            break
        thick = more
    crowded = np.zeros_like(bare)
    for region in np.unique(regions[bare]):
        mine = bare & (regions == region)
        if mine.sum() > OUTLINE:
            crowded |= mine
    return bare & (~_background(~shown) | ~_grown(shown) | thick | crowded)


def coverage(rig, body, worn, hides, poses) -> dict[str, Seen]:
    """What hiding each region of `hides` under `worn` would open, by rays from outside.

    Hiding skin that pokes through the suit shows the suit right behind it. What counts against an item is skin with
    nothing of the suit's outer faces, and no skin that stays drawn, close behind it.
    """
    region = np.full(len(body.faces), -1)
    for name, first, end in body.parts:
        if name in hides:
            region[first:end] = hides.index(name)
    kept = body.faces[region < 0]
    faces = np.concatenate([body.faces, worn.faces + len(body.positions)])
    found = {name: Seen() for name in hides}
    for pose_name, turns in poses:
        joints = kit.pose(rig, turns)
        bare, dressed = kit.skin(rig, body, joints)[0], kit.skin(rig, worn, joints)[0]
        positions = np.concatenate([bare, dressed])
        a, b, c = (dressed[worn.faces[:, i]] for i in range(3))
        outward = np.cross(b - a, c - a)
        for view_name, camera in fit.views():
            frame = fit.frame_of(positions, camera)
            triangle, depth = fit.picture(positions, faces, camera, frame)
            figure = max(1, int((triangle >= 0).sum()))
            front = (triangle >= 0) & (triangle < len(body.faces))
            skin = np.where(front, region[np.where(front, triangle, 0)], -1)
            suit_hit, suit = fit.picture(dressed, worn.faces[outward @ camera[2] > 0], camera, frame)
            kept_hit, rest = fit.picture(bare, kept, camera, frame)
            behind = np.full(depth.shape, np.inf)
            with np.errstate(invalid="ignore"):
                behind = np.where(suit_hit >= 0, np.minimum(behind, suit - depth), behind)
                behind = np.where(kept_hit >= 0, np.minimum(behind, rest - depth), behind)
            shown = (suit_hit >= 0) | (kept_hit >= 0)
            missing = (skin >= 0) & ~shown
            opened = real_holes(missing, shown, skin)
            for number, name in enumerate(hides):
                mine = skin == number
                was = found[name]
                here = f"{pose_name}, {view_name}"
                shares = [max(old, (float((mine & test).sum()) / figure, here), key=lambda entry: entry[0])
                          for old, test in ((was.front, True), (was.near_gap, behind >= NEAR_BEHIND),
                                            (was.gap, behind >= SAME_SIDE))]
                moved = int((mine & missing & ~opened).sum())
                found[name] = Seen(*shares, was.holes + int((mine & opened).sum()),
                                   was.outline + (((here, moved),) if moved else ()))
    return found


def hole_faults(found: dict[str, Seen]) -> list[str]:
    """Over the range poses."""
    wrong = []
    for name, seen in found.items():
        if seen.holes:
            wrong.append(f"{name} is hidden and {seen.holes} pixels show a hole")
        if seen.gap[0] > fit.SHOWING:
            wrong.append(f"{name} is hidden but gapes on {seen.gap[0]:.4%} of the figure in {seen.gap[1]}")
    return wrong


def calm_faults(found: dict[str, Seen]) -> list[str]:
    """At rest, standing and walking."""
    return [f"{name} is hidden but gapes on {seen.near_gap[0]:.4%} of the figure in {seen.near_gap[1]}"
            for name, seen in found.items() if seen.near_gap[0] > fit.SHOWING]


def grip_faults(mesh) -> list[str]:
    start = mesh.positions[mesh.faces]
    end = np.roll(start, -1, axis=1)
    crossing = (start[..., 1] < 0) != (end[..., 1] < 0)
    start, end = start[crossing], end[crossing]
    if not len(start):
        return ["no grip crosses the origin"]
    at = start + (end - start) * (start[:, 1] / (start[:, 1] - end[:, 1]))[:, None]
    radius = np.hypot(at[:, 0], at[:, 2])
    wrong = []
    if radius.min() < .022 or radius.max() > .030:
        wrong.append(f"grip of radius {radius.min():.4f} to {radius.max():.4f}, not .026 within .004")
    if max(abs(at[:, 0].mean()), abs(at[:, 2].mean())) > .002:
        wrong.append("the grip is off the origin")
    return wrong


def length_faults(mesh) -> list[str]:
    metres = np.ptp(mesh.positions[:, 1]) / METRE
    return [] if abs(metres - .95) <= .019 else [f"{metres:.4f} m long, not .95 within 2%"]


def fist_faults(rig, body, sword, socket: np.ndarray) -> list[str]:
    """The right hand closes round the grip held on `socket`: it neither cuts into it nor stands away from it."""
    hand = next(np.unique(body.faces[first:end]) for name, first, end in body.parts if name == "hand-r")
    inverse = np.linalg.inv(socket)
    local = body.positions[hand] @ inverse[:3, :3].T + inverse[:3, 3]
    local = local[(local[:, 1] > -.04) & (local[:, 1] < .05)]
    radius = np.hypot(local[:, 0], local[:, 2])
    if not len(local):
        return ["no part of the hand lies along the grip"]
    wrong = []
    if radius.min() < .018:
        wrong.append(f"the hand cuts {.026 - radius.min():.4f} into the grip")
    near = local[radius < .045]
    sectors = len(set((np.floor((np.arctan2(near[:, 2], near[:, 0]) + np.pi) / (np.pi / 4)).astype(int) % 8).tolist()))
    if sectors < 5:
        wrong.append(f"the fist is round {sectors} of 8 sides of the grip")
    return wrong


def table_faults(name: str, kind: str | None, tier: str) -> list[str]:
    actions = json.loads((ROOT / "dream" / "animations" / "actions.json").read_text("utf-8"))
    source = (ROOT / "dream" / "Rendering" / "Actors" / "EquipmentTintCatalog.cs").read_text("utf-8")
    known = re.search(rf'\["{re.escape(name)}"\]\s*=\s*EquipmentTier\.(\w+)', source)
    wrong = []
    if known is None or known.group(1) != tier:
        wrong.append(f"tier {tier}, the game has {known.group(1) if known else None}")
    if kind is not None:
        held = actions["items"].get(name)
        held = held.get("kind") if isinstance(held, dict) else held
        if kind not in actions["kinds"] or (held is not None and held != kind):
            wrong.append(f"kind {kind}, actions.json has {held}")
    return wrong


def chart_spans() -> tuple:
    """(chart name, first face, end face) of the shipped cuirass, whose file holds one part: from the module."""
    labels()            # refuses a file that does not have the module's points
    charts = _plate.cuirass(1.0)
    return kit.build_mesh(charts, kit.layout(charts, _plate.CUIRASS["texture"]))[0].parts


def outward_samples(mesh, surface) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Places on the outer faces of the shipped item: (face, weights of its corners), and the occlusion painted there.

    Outer faces are those of a part named for a plate or a layer itself, not for its inside or its edges.
    """
    outer = [np.arange(first, end) for name, first, end in mesh.parts if name.count(".") == 1]      # "main.back"
    shares = np.array(((1, 1, 1), (4, 1, 1), (1, 4, 1), (1, 1, 4))) / np.array((3, 6, 6, 6))[:, None]
    faces = np.repeat(np.concatenate(outer), len(shares))
    weights = np.tile(shares, (len(faces) // len(shares), 1))
    uv = np.einsum("nk,nkc->nc", weights, mesh.uvs[mesh.faces[faces]])
    side = surface.shape[0]
    at = np.clip((uv * side).astype(int), 0, side - 1)
    return faces, weights, surface[at[:, 1], at[:, 0], 0] / 255


def open_and_dark(rig, body, worn, hides, surface, poses) -> dict[str, tuple[int, float, float]]:
    """For each part of `worn`: how many of its places a pose shows head on that are darker than DARKEST_OPEN, the
    darkest of them, and how many of all it shows are so.

    A place under another plate, or deep in a crease, is not seen head on by any view, so its shade is not held.
    """
    hidden = np.zeros(len(body.faces), bool)
    for name, first, end in body.parts:
        hidden[first:end] = name in hides
    faces, weights, shade = outward_samples(worn, surface)
    dark = np.flatnonzero(shade < DARKEST_OPEN)
    shown, showing = np.zeros(len(faces), bool), np.concatenate([worn.faces, body.faces[~hidden] + len(worn.positions)])
    for _, turns in poses:
        joints = kit.pose(rig, turns)
        dressed, bare = kit.skin(rig, worn, joints)[0], kit.skin(rig, body, joints)[0]
        positions = np.concatenate([dressed, bare])
        corners = dressed[worn.faces[faces]]
        places = np.einsum("nk,nkc->nc", weights, corners)
        normals = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
        normals /= np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-12)
        for _, camera in fit.views():
            seen = np.flatnonzero((normals @ camera[2] > HEAD_ON) & ~shown)
            if not len(seen):
                continue
            frame = fit.frame_of(positions, camera)
            drawn, _ = fit.picture(positions, showing, camera, frame)
            low = frame[0]
            x = ((places[seen] @ camera[0] - low[0]) * fit.PX).astype(int)
            y = ((low[1] - places[seen] @ camera[1]) * fit.PX).astype(int)
            # the picture shows that very face there; the faces of `worn` come first
            shown[seen[drawn[y, x] == faces[seen]]] = True
    names = np.empty(len(worn.faces), object)
    for name, first, end in worn.parts:
        names[first:end] = name
    found = {}
    for name in sorted({names[face] for face in faces}):
        mine = names[faces] == name
        bad = mine & shown & (shade < DARKEST_OPEN)
        found[name] = (int(bad.sum()), float(shade[bad].min()) if bad.any() else 1.0, int((mine & shown).sum()))
    return found


# cases ---------------------------------------------------------------------------------------

def surfaces() -> None:
    for name in (SWORD, CUIRASS):
        for ending in (".glb", ".drop.glb"):
            mesh = item(name, ending)
            if name == CUIRASS and ending == ".glb":
                _, plates = labels()
                for plate in sorted(set(plates)):
                    for fault in surface_faults(mesh.positions, mesh.faces[plates == plate]):
                        expect(False, f"{name} {plate}: {fault}")
            else:
                for fault in surface_faults(mesh.positions, mesh.faces):
                    expect(False, f"{name}{ending}: {fault}")
    mesh = item(SWORD)
    expect(surface_faults(mesh.positions, mesh.faces[1:]), "an open sword passes")
    expect(surface_faults(mesh.positions, mesh.faces[:, ::-1]), "a sword inside out passes")


def budgets() -> None:
    for name, held in ((SWORD, True), (CUIRASS, False)):
        for fault in budget_faults(name, held):
            expect(False, f"{name}: {fault}")
    expect(budget_faults(SWORD, False), "a worn item without weights passes")


def binding() -> None:
    rig, mesh = kit.load_rig(), item(CUIRASS)
    plates = labels()[0]
    for fault in binding_faults(mesh, plates, rig):
        expect(False, fault)
    joints = mesh.weights.joints.copy()
    joints[np.flatnonzero(plates == "main.breast")[0], 0] = rig.joints.index("head")
    bent = dataclasses.replace(mesh, weights=dataclasses.replace(mesh.weights, joints=joints))
    expect(binding_faults(bent, plates, rig), "a plate bound to two joints passes")


def bands() -> None:
    mesh, plates = item(CUIRASS), labels()[0]
    for fault in band_faults(mesh.positions, plates):
        expect(False, fault)
    wide = mesh.positions.copy()
    wide[plates == "main.breast"] *= (1.5, 1, 1.5)
    expect(band_faults(wide, plates), "a breast far off the body passes")


def hides() -> None:
    """Hiding the listed regions opens no hole in any range pose and no gap in what the game shows."""
    rig, body = kit.load_rig(), shipped("animations/players/human.glb").mesh
    listed, poses = manifest(CUIRASS)["hides"], fit_poses()
    expect(len(poses) == 16 and listed == _plate.CUIRASS["hides"], "not the 16 poses or not the module's regions")
    ranged = coverage(rig, body, item(CUIRASS), listed, poses)
    calm = coverage(rig, body, item(CUIRASS), listed, clip_poses())
    for name in listed:
        seen = ranged[name]
        # the first two count skin that only pokes through the suit; the finished plate set has to close them
        print(f"hides {name}: range poses: skin in front {seen.front[0]:.4%} ({seen.front[1]}), no suit within "
              f"{NEAR_BEHIND} {seen.near_gap[0]:.4%}, within {SAME_SIDE} {seen.gap[0]:.4%}, holes {seen.holes}; "
              f"standing and walking: no suit within {NEAR_BEHIND} {calm[name].near_gap[0]:.4%}")
        for where, pixels in seen.outline:
            print(f"outline {name}: {pixels} pixels in {where}")
    for fault in hole_faults(ranged) + calm_faults(calm):
        expect(False, fault)
    # a thigh the cuirass does not cover
    more = [*listed, "thigh-l"]
    expect(hole_faults(coverage(rig, body, item(CUIRASS), more, poses[:1])), "a hidden thigh passes the range poses")
    # a forearm and no glove over it: open to the background, and far more than an outline
    arm = coverage(rig, body, item(CUIRASS), [*listed, "forearm-lower-l"], clip_poses()[:1])
    expect(arm["forearm-lower-l"].holes, "a hidden forearm with nothing over it passes")
    shown = np.ones((7, 7), bool)
    shown[3, 3] = False
    shown[[0, -1]] = shown[:, [0, -1]] = False
    expect(real_holes(~shown & _grown(shown) & (np.indices((7, 7)) == 3).all(0), shown,
                      np.zeros((7, 7), int)).sum() == 1, "an enclosed hole passes")
    expect(calm_faults(coverage(rig, body, item(CUIRASS), more, clip_poses()[:1])), "a hidden thigh passes at rest")


def shade() -> None:
    """No outward surface of the cuirass that a range pose shows is baked dark by a limb that moves away."""
    rig, body = kit.load_rig(), shipped("animations/players/human.glb").mesh
    listed, asset = manifest(CUIRASS)["hides"], shipped(f"animations/equipment/{CUIRASS}.glb")
    surface, worn = asset.textures["surface"], dataclasses.replace(asset.mesh, parts=chart_spans())
    found = open_and_dark(rig, body, worn, listed, surface, fit_poses())
    for name, (dark, darkest, seen) in found.items():
        print(f"shade {name}: {dark} of {seen} places shown head on under {DARKEST_OPEN}"
              + (f", down to {darkest:.2f}" if dark else ""))
        expect(not dark or darkest >= DARKER.get(name, DARKEST_OPEN),
               f"{name}: {dark} of {seen} places shown head on are darker than {DARKEST_OPEN}, down to {darkest:.2f}")
    black = surface.copy()
    black[..., 0] = 0
    expect(any(dark for dark, _, _ in open_and_dark(rig, body, worn, listed, black, fit_poses()[:1]).values()),
           "a black cuirass passes")


def sword() -> None:
    rig, mesh = kit.load_rig(), item(SWORD)
    body = shipped("animations/players/human.glb").mesh
    socket = socketed(rig, "grip-r")
    for fault in grip_faults(mesh) + length_faults(mesh) + fist_faults(rig, body, mesh, socket):
        expect(False, fault)
    found = manifest(SWORD)["held"]
    expect(found["socket"] == "grip" and found["grip"] == "Hand", f"held by {found['grip']} on {found['socket']}")
    expect(abs(found["gripRadius"] - .026) <= .004, f"manifest gripRadius {found['gripRadius']}")
    expect(abs(found["lengthMetres"] - .95) <= .019, f"manifest lengthMetres {found['lengthMetres']}")
    thick = dataclasses.replace(mesh, positions=mesh.positions * (1.4, 1, 1.4))
    expect(grip_faults(thick), "a thick grip passes")
    long = dataclasses.replace(mesh, positions=mesh.positions * (1, 1.05, 1))
    expect(length_faults(long), "a long sword passes")
    aside = socket.copy()
    aside[:3, 3] += (.05, 0, 0)
    expect(fist_faults(rig, body, mesh, aside), "a sword beside the fist passes")


def tables() -> None:
    for name in (SWORD, CUIRASS):
        found = manifest(name)
        kind = found.get("held", {}).get("kind")
        for fault in table_faults(name, kind, found["tier"]):
            expect(False, f"{name}: {fault}")
    expect(table_faults(SWORD, "staff-of-none", "Uncommon"), "an unknown kind passes")
    expect(table_faults(CUIRASS, None, "Common"), "another tier passes")


CASES = (surfaces, budgets, binding, bands, hides, shade, sword, tables)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.add_argument("--only", default="*")
    arguments = parser.parse_args()
    ran = [case for case in CASES if fnmatch.fnmatch(case.__name__, arguments.only)]
    for case in ran:
        before = len(failures)
        try:
            case()
        except Exception as error:  # a case that cannot run is a failed one, and the others still run
            failures.append(f"{type(error).__name__}: {error}")
        failures[before:] = [f"{case.__name__}: {message}" for message in failures[before:]]
    for message in failures:
        print("FAIL", message)
    print(f"shipped items: {len(ran)} cases, {len(failures)} problems")
    return 1 if failures or not ran else 0


if __name__ == "__main__":
    sys.exit(main())
