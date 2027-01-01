"""The measures of a figure: one ruler for the checks of `figure` and `equipment` and for those who make the art.

The seeing measures look in a parallel view. A yaw of 0 looks at the front of the figure, which faces +z, and a pitch
looks down. A mesh without weights stays where it is.
"""
import math

import numpy as np

from contracts import artkit as kit
from contracts.artkit import ShapeError

PITCH, PIXELS = 50., 160.     # of the game's view; 4 times the real size
YAWS = range(0, 360, 45)
REACH = .14                   # an item covers the body point this far below it, no deeper one
TOUCHING, APART = .004, .05   # a layer in front of the next one by more than the first and at most the second pierces
MARGIN = 1                    # pixels round a picture
SAME_PLACE = 5                # decimals: the step to which the writers round positions


def _posed(rig, mesh, joints) -> np.ndarray:
    if mesh.weights is None:
        return np.asarray(mesh.positions, float)
    return kit.skin(rig, mesh, joints)[0]


def _camera(yaw: float, pitch: float) -> np.ndarray:
    """The rows right, up and towards the eye."""
    a, p = math.radians(yaw), math.radians(pitch)
    right = np.array((math.cos(a), 0, -math.sin(a)))
    toward = np.array((math.sin(a) * math.cos(p), math.sin(p), math.cos(a) * math.cos(p)))
    return np.stack([right, np.cross(toward, right), toward])


class _View:
    """One picture plane for all that is drawn into it, so pixels of two drawings can be compared."""

    def __init__(self, yaw: float, pitch: float, px_per_unit: float, points: np.ndarray):
        if not px_per_unit > 0:
            raise ShapeError(f"a picture at {px_per_unit} pixels a unit")
        self.matrix = np.eye(4)
        # x to the right, y down, and the depth grows away from the eye, in units
        self.matrix[:3, :3] = _camera(yaw, pitch) * np.array((px_per_unit, -px_per_unit, -1))[:, None]
        seen = points @ self.matrix[:3, :3].T
        low = np.floor(seen[:, :2].min(0)) - MARGIN
        self.matrix[:2, 3] = -low
        self.width, self.height = (np.ceil(seen[:, :2].max(0) - low).astype(int) + MARGIN).tolist()

    def draw(self, positions, faces):
        """(face, barycentrics, depth) per pixel, as `kit.raster`."""
        return kit.raster(positions, faces, self.matrix, self.width, self.height)

    def places(self, points) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
        """The pixel (row, column) and the depth of each point."""
        seen = points @ self.matrix[:3, :3].T + self.matrix[:3, 3]
        column = np.clip(seen[:, 0].astype(int), 0, self.width - 1)
        row = np.clip(seen[:, 1].astype(int), 0, self.height - 1)
        return row, column, seen[:, 2]


def _joined(positions, faces):
    """Several meshes as one: its points, its faces and for each face the number of its mesh."""
    firsts = np.cumsum([0] + [len(points) for points in positions])
    owner = np.repeat(np.arange(len(faces)), [len(mine) for mine in faces])
    return (np.concatenate(positions), np.concatenate([mine + first for mine, first in zip(faces, firsts)]), owner)


def coverage(rig, meshes, joints, yaw, pitch=PITCH, px_per_unit=PIXELS) -> np.ndarray:
    """(H,W) the number of the mesh each pixel shows, -1 where nothing is. The picture is cut to the meshes."""
    meshes = list(meshes)
    if not meshes:
        raise ShapeError("coverage of no mesh")
    positions, faces, owner = _joined([_posed(rig, mesh, joints) for mesh in meshes], [mesh.faces for mesh in meshes])
    triangle = _View(yaw, pitch, px_per_unit, positions).draw(positions, faces)[0]
    return np.where(triangle >= 0, owner[np.maximum(triangle, 0)], -1)


def show_through(rig, body, items, joints, openings=(), yaws=YAWS) -> float:
    """Of the figure's pixels over all `yaws`, the share that shows body which an item covered at rest.

    A point of the body is covered when, seen from the same side at rest, an item lies before it and no further off
    than REACH. `openings` are fields in the rest pose, as `cone` and `ellipsoid` give them: body inside one is meant
    to be seen.
    """
    items = list(items)
    if not all(callable(opening) for opening in openings):
        raise ShapeError("an opening is a field: a function of points that is negative inside")
    rest = [_posed(rig, mesh, rig.rest) for mesh in (body, *items)]
    posed = [_posed(rig, mesh, joints) for mesh in (body, *items)]
    faces = [mesh.faces for mesh in (body, *items)]
    still, all_faces, owner = _joined(rest, faces)
    moved = _joined(posed, faces)[0]
    everything = np.concatenate([still, moved])
    item_faces = all_faces[owner > 0]
    figure = shown = 0
    for yaw in yaws:
        view = _View(yaw, PITCH, PIXELS, everything)
        triangle, bary, _ = view.draw(moved, all_faces)
        figure += int((triangle >= 0).sum())
        if not items:
            continue
        hit = (triangle >= 0) & (triangle < len(body.faces))
        # where the body that shows here was at rest
        points = np.einsum("nc,nci->ni", bary[hit], rest[0][body.faces[triangle[hit]]])
        row, column, depth = view.places(points)
        before = depth - view.draw(still, item_faces)[2][row, column]
        covered = (before > 1e-9) & (before <= REACH)
        for opening in openings:
            covered &= ~(opening(points) < 0)
        shown += int(covered.sum())
    return shown / figure if figure else 0.0


def stretch(rig, mesh, joints, percentile=99.) -> float:
    """The percentile of |posed length / rest length - 1| over the edges of the mesh; .08 is 8%."""
    edges = np.concatenate([mesh.faces[:, [0, 1]], mesh.faces[:, [1, 2]], mesh.faces[:, [2, 0]]])
    edges = np.unique(np.sort(edges, axis=1), axis=0)

    def lengths(points):
        return np.linalg.norm(points[edges[:, 0]] - points[edges[:, 1]], axis=1)

    rest, posed = lengths(_posed(rig, mesh, rig.rest)), lengths(_posed(rig, mesh, joints))
    real = rest > 1e-9
    if not real.any():
        raise ShapeError("stretch of a mesh without edges")
    return float(np.percentile(np.abs(posed[real] / rest[real] - 1), percentile))


def piercing(rig, under, over, joints) -> float:
    """The share of the pixels of the two meshes, seen from eight sides, where `under` lies in front of `over` by more
    than TOUCHING and at most APART units. Further in front it is another limb."""
    below, above = _posed(rig, under, joints), _posed(rig, over, joints)
    everything = np.concatenate([below, above])
    figure = pierced = 0
    for yaw in YAWS:
        view = _View(yaw, PITCH, PIXELS, everything)
        low, high = view.draw(below, under.faces)[2], view.draw(above, over.faces)[2]
        figure += int((np.isfinite(low) | np.isfinite(high)).sum())
        both = np.isfinite(low) & np.isfinite(high)
        front = high[both] - low[both]
        pierced += int(((front > TOUCHING) & (front <= APART)).sum())
    return pierced / figure if figure else 0.0


def clearance(mesh, field) -> np.ndarray:
    """(V,) the field at each point of the mesh in the rest pose."""
    found = np.asarray(field(np.asarray(mesh.positions, float)), float)
    if found.shape != (len(mesh.positions),) or not np.isfinite(found).all():
        raise ShapeError("clearance: the field gives no distance for each point")
    return found


def open_edges(mesh) -> int:
    """The edges without a partner that runs the other way, after equal places are joined."""
    _, place = np.unique(np.round(mesh.positions, SAME_PLACE), axis=0, return_inverse=True)
    corners = place.reshape(-1)[mesh.faces]
    corners = corners[(corners != np.roll(corners, 1, axis=1)).all(1)]  # a face without area has no edge
    edges = np.concatenate([corners[:, [0, 1]], corners[:, [1, 2]], corners[:, [2, 0]]])
    if not len(edges):
        return 0
    _, which = np.unique(np.sort(edges, axis=1), axis=0, return_inverse=True)
    balance = np.bincount(which.reshape(-1), weights=np.where(edges[:, 0] < edges[:, 1], 1, -1))
    return int(np.abs(balance).sum())
