"""Weights that bind points to the joints of the rig: whole, shared with a helper, by distance, or down cloth."""
from __future__ import annotations

import numpy as np

from contracts import artkit as kit
from contracts.artkit import RigError, ShapeError, Weights

_NEAREST = 1e-9                                       # keeps the inverse of a distance finite


def _index(rig, name):
    if name not in rig.joints:
        raise RigError(f"weights: unknown joint {name!r}")
    return rig.joints.index(name)


def _points(points):
    out = np.array(points, dtype=np.float64)
    if out.ndim != 2 or out.shape[1] != 3 or not len(out) or not np.isfinite(out).all():
        raise ShapeError(f"weights: points must be (N,3), finite and not empty, got shape {out.shape}")
    return out


def _row(entries):
    """One row from (joint, weight) pairs; an entry without weight is joint 0."""
    joints, weights = np.zeros((1, 4), np.int64), np.zeros((1, 4))
    for i, (joint, weight) in enumerate(e for e in entries if e[1] > 0):
        joints[0, i], weights[0, i] = joint, weight
    return Weights(joints, weights)


def _strongest(dense):
    """(V,J) shares of all joints -> the four largest of each row, brought to sum 1. Ties go to the earlier joint."""
    joints = np.argsort(-dense, axis=1, kind="stable")[:, :4]
    weights = np.take_along_axis(dense, joints, axis=1)
    joints = np.where(weights > 0, joints, 0)
    return Weights(joints.astype(np.int64), weights / weights.sum(axis=1, keepdims=True))


def rigid(joint: str) -> Weights:
    return _row([(_index(kit.load_rig(), joint), 1.0)])


def lame(joint: str, helper: str, share: float) -> Weights:
    """`share` is the helper's, the joint has the rest."""
    rig = kit.load_rig()
    first, second = _index(rig, joint), _index(rig, helper)
    if helper not in rig.helpers:
        raise RigError(f"weights: {helper} is no helper joint")
    if not 0 <= share <= 1:
        raise ShapeError(f"weights: a share of {share!r} is not between 0 and 1")
    if first == second:
        return _row([(first, 1.0)])
    return _row([(first, 1.0 - share), (second, float(share))])


def smooth(points, reach, blend: float) -> Weights:
    """A joint's share falls by 1/e with every `blend` that its field is farther than the nearest; 0: nearest only."""
    points = _points(points)
    rig = kit.load_rig()
    index = [_index(rig, name) for name in reach]
    if not index:
        raise ShapeError("weights: no field to bind to")
    if not (np.isfinite(blend) and blend >= 0):
        raise ShapeError(f"weights: a blend of {blend!r}")
    distances = []
    for name, field in reach.items():
        distance = np.asarray(field(points.copy()), dtype=np.float64)
        if distance.shape != (len(points),) or not np.isfinite(distance).all():
            raise ShapeError(f"weights: the field of {name} does not give one finite distance for each point")
        distances.append(distance)
    distance = np.stack(distances, axis=1)
    beyond = distance - distance.min(axis=1, keepdims=True)
    dense = np.zeros((len(points), len(rig.joints)))
    dense[:, index] = np.exp(-beyond / blend) if blend > 0 else (beyond == 0).astype(np.float64)
    return _strongest(dense)


def _chain(rig, data, names):
    """(joint numbers from the anchor down, the places of the chain's joints and of its end)."""
    if not len(names):
        raise ShapeError("weights: an empty cloth chain")
    index = [_index(rig, name) for name in names]
    for name, i in zip(names, index):
        if name not in rig.cloth:
            raise RigError(f"weights: {name} is no cloth joint")
    for above, below in zip(index, index[1:]):
        if rig.parents[below] != above:
            raise RigError(f"weights: {rig.joints[below]} does not hang from {rig.joints[above]}")
    whole = next((chain for chain in data["chains"] if names[-1] in chain["joints"]), None)
    if whole is None:
        raise RigError(f"weights: {names[-1]} is in no chain of the rig")
    after = whole["joints"].index(names[-1]) + 1
    end = rig.rest[_index(rig, whole["joints"][after]), :3, 3] if after < len(whole["joints"]) else whole["tip"]
    places = np.array([*(rig.rest[i, :3, 3] for i in index), end], dtype=np.float64)
    return [rig.parents[index[0]], *index], places


def _along(points, places):
    """Distance of each point to the chain, and where on it the nearest place lies: k + t on segment k."""
    start, step = places[:-1], np.diff(places, axis=0)
    t = np.einsum("vsa,sa->vs", points[:, None] - start, step) / np.maximum((step * step).sum(axis=1), _NEAREST)
    t = np.clip(t, 0, 1)
    distance = np.linalg.norm(points[:, None] - (start + t[:, :, None] * step), axis=2)
    nearest = distance.argmin(axis=1)
    rows = np.arange(len(points))
    return distance[rows, nearest], nearest + t[rows, nearest]


def cloth(points, chains) -> Weights:
    """Down a chain: the top stays on the joint the chain hangs from, the middle of each segment is its joint's alone,
    and a smooth step leads from one to the next. Between chains: the two nearest, by distance."""
    points = _points(points)
    rig = kit.load_rig()
    if not len(chains):
        raise ShapeError("weights: no cloth chain")
    data = kit.contract("human_rig")
    found = [_chain(rig, data, list(names)) for names in chains]

    distance, place = (np.stack(a, axis=1) for a in zip(*(_along(points, places) for _, places in found)))
    order = np.argsort(distance, axis=1, kind="stable")[:, :3]
    near = np.maximum(np.take_along_axis(distance, order, axis=1), _NEAREST)
    share = 1 / near[:, :2]
    if order.shape[1] == 3:
        # falls to 0 where the second chain and the third are equally near, so nothing jumps where they change places
        share -= 1 / near[:, 2:]
        level = share.sum(axis=1) <= 0
        share[level] = 1

    dense = np.zeros((len(points), len(rig.joints)))
    rows = np.arange(len(points))
    for rank in range(share.shape[1]):
        for number, (joints, _) in enumerate(found):
            mine = order[:, rank] == number
            # 0 is the anchor, i the middle of segment i - 1; the first half segment is all the way from 0 to 1
            along = place[mine, number]
            position = np.minimum(np.where(along < 0.5, 2 * along, along + 0.5), len(joints) - 1)
            upper = np.minimum(position.astype(np.int64), len(joints) - 2)
            part = position - upper
            part = part * part * (3 - 2 * part)
            joints = np.array(joints)
            np.add.at(dense, (rows[mine], joints[upper]), share[mine, rank] * (1 - part))
            np.add.at(dense, (rows[mine], joints[upper + 1]), share[mine, rank] * part)
    return _strongest(dense)
