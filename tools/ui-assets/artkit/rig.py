"""HumanRig: load it, pose it with its helper joints, skin a mesh to it.

Joints are matrices in rig space with column vectors, in the order of human_rig.json. Every rest rotation is the
identity, so a joint's local rotation is the turn it is given.
"""
from __future__ import annotations

import numpy as np

from contracts import artkit as kit
from contracts.artkit import Rig, RigError, ShapeError

HELPER_SHARE = 0.5


def _numbers(value, count):
    out = np.array(value, dtype=np.float64)
    if out.shape != (count,) or not np.isfinite(out).all():
        raise ValueError(f"expected {count} finite numbers, got {value!r}")
    return out


def _rotation(quat):
    """The 3x3 matrix of a unit quaternion (x, y, z, w)."""
    x, y, z, w = quat
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def _matrix(rotation, place):
    out = np.eye(4)
    out[:3, :3] = rotation
    out[:3, 3] = place
    return out


def load_rig() -> Rig:
    data = kit.contract("human_rig")
    field = "version"
    try:
        version = int(data[field])
        field = "height"
        height = float(data[field])

        field = "joints"
        names, parents, places, cloth = [], [], {}, []
        for joint in data[field]:
            name, parent = joint["name"], joint["parent"]
            if name in places:
                raise ValueError(f"{name!r} twice")
            # a parent comes before its children; index() raises for one that does not
            parents.append(-1 if parent is None else names.index(parent))
            places[name] = _numbers(joint["at"], 3)
            names.append(name)
            if joint["kind"] == "cloth":
                cloth.append(name)
        rest = np.stack([_matrix(np.eye(3), places[name]) for name in names])

        def known(name):
            if name not in places:
                raise ValueError(f"unknown joint {name!r}")
            return name

        field = "halves"
        helpers = {known(half["joint"]): (known(half["follows"]), HELPER_SHARE) for half in data[field]}
        field = "sockets"
        sockets = {}
        for socket in data[field]:
            joint = known(socket["joint"])
            quat = _numbers(socket["rotation"], 4)
            local = _matrix(_rotation(quat / np.linalg.norm(quat)), _numbers(socket["at"], 3) - places[joint])
            sockets[socket["name"]] = (joint, local)
        field = "chains"
        for chain in data[field]:
            for name in chain["joints"]:
                known(name)
            _numbers(chain["tip"], 3)
        field = "regions"
        regions = tuple(str(name) for name in data[field])
    except (KeyError, TypeError, ValueError) as error:
        raise RigError(f"human_rig: {field}: {error}") from error
    return Rig(tuple(names), tuple(parents), rest, helpers, sockets, tuple(cloth), regions, height, version)


def _turn(name, quat):
    out = np.array(quat, dtype=np.float64)
    length = np.linalg.norm(out) if out.shape == (4,) else 0.0
    if not (np.isfinite(length) and length > 0):
        raise ShapeError(f"pose: the turn of {name} is no quaternion: {quat!r}")
    return out / length


def _offset(name, value):
    try:
        return _numbers(value, 3)
    except ValueError as error:
        raise ShapeError(f"pose: the offset of {name}: {error}") from error


def pose(rig, turns, *, pelvis=(0, 0, 0), root=(0, 0, 0)) -> np.ndarray:
    unknown = [name for name in turns if name not in rig.joints]
    if unknown:
        raise RigError(f"pose: unknown joint {unknown[0]!r}")
    helped = [name for name in turns if name in rig.helpers]
    if helped:
        raise RigError(f"pose: {helped[0]} is a helper joint; it takes its turn from {rig.helpers[helped[0]][0]}")
    local = {name: _turn(name, quat) for name, quat in turns.items()}
    for helper, (follows, _) in rig.helpers.items():
        quat = local.get(follows)
        if quat is not None:
            # half way from the identity, along the shorter way round
            half = (quat if quat[3] >= 0 else -quat) + (0, 0, 0, 1)
            local[helper] = half / np.linalg.norm(half)
    offsets = {"pelvis": _offset("pelvis", pelvis), "root": _offset("root", root)}

    out = np.empty((len(rig.joints), 4, 4))
    for i, (name, parent) in enumerate(zip(rig.joints, rig.parents)):
        place = rig.rest[i, :3, 3] - (rig.rest[parent, :3, 3] if parent >= 0 else 0) + offsets.get(name, 0)
        matrix = _matrix(_rotation(local[name]) if name in local else np.eye(3), place)
        out[i] = out[parent] @ matrix if parent >= 0 else matrix
    return out


def skin(rig, mesh, joints) -> tuple[np.ndarray, np.ndarray]:
    positions = np.array(mesh.positions, dtype=np.float64)
    normals = np.array(mesh.normals, dtype=np.float64)
    joints = np.array(joints, dtype=np.float64)
    if joints.shape != (len(rig.joints), 4, 4):
        raise ShapeError(f"skin: joints of shape {joints.shape}, the rig has {len(rig.joints)}")
    if mesh.weights is None:
        raise ShapeError("skin: the mesh has no weights")
    index, weights = np.asarray(mesh.weights.joints), np.array(mesh.weights.weights, dtype=np.float64)
    rows = (len(positions), 4)
    if index.shape != weights.shape or index.shape not in (rows, (1, 4)):
        raise ShapeError(f"skin: weights of shape {index.shape} for {len(positions)} vertices")
    if not all(np.isfinite(a).all() for a in (positions, normals, joints, weights)):
        raise ShapeError("skin: a number that is not finite")
    if index.size and (index.min() < 0 or index.max() >= len(rig.joints)):
        raise RigError("skin: a weight names a joint that the rig does not have")

    # every rest rotation is the identity: undoing the rest pose is moving back by the joint's place
    moves = joints.copy()
    moves[:, :3, 3] -= np.einsum("jab,jb->ja", joints[:, :3, :3], rig.rest[:, :3, 3])
    index, weights = np.broadcast_to(index, rows), np.broadcast_to(weights, rows)
    blend = np.einsum("vk,vkab->vab", weights, moves[index][:, :, :3, :])
    posed = np.einsum("vab,vb->va", blend[:, :, :3], positions) + blend[:, :, 3]
    turned = np.einsum("vab,vb->va", blend[:, :, :3], normals)
    length = np.linalg.norm(turned, axis=1, keepdims=True)
    return posed, turned / np.where(length > 0, length, 1)
