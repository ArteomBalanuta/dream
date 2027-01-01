"""The enemies posed from the clips in their own files, for pictures: the three enemy functions of ClipPlayer.

A gait plays at the rate of the speed asked for, within the limits of clip_format.json; past the fastest rate the listed
leg joints swing wider about their mean turn. `speed` is in world units a second and `ground` in model units, ahead (+Z):
the way the enemy has gone over it. Only gaits move. A hit is added as its turn from its own first key, and a change of
clip is a cross-fade over the time of the blend table, during which both clips go on.
"""
from __future__ import annotations

import math
from typing import NamedTuple

import numpy as np

from contracts import artkit
from contracts.clip_player import EnemySample

_STILL = np.array((0.0, 0.0, 0.0, 1.0))
_LOADED: dict = {}                   # model name -> _Model; a file is read once


class _Model(NamedTuple):
    numbers: dict                   # this enemy's entry of clip_format.json
    model: artkit.EnemyModel
    turns: np.ndarray               # (J,4) of the rest pose, each joint against its parent
    places: np.ndarray              # (J,3)
    scales: np.ndarray              # (J,3)
    scale: float                    # world units in one model unit


class _Play(NamedTuple):
    """How one clip is played at a speed."""
    clip: str
    kind: str                       # "gait", "idle", "attack", "death" or "hit"
    rate: float                     # seconds of the clip in one second
    widen: float                    # of the swing of the leg joints
    speed: float                    # world units a second over the ground


# quaternions, xyzw ------------------------------------------------------------------------------

def _times(a, b):
    ax, ay, az, aw = np.moveaxis(a, -1, 0)
    bx, by, bz, bw = np.moveaxis(b, -1, 0)
    return np.stack((aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                     aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz), axis=-1)


def _inverse(q):
    return q * np.array((-1.0, -1.0, -1.0, 1.0))


def _slerp(a, b, share):
    """From `a` to `b` the short way; a share above 1 turns on past `b`."""
    a, b = np.broadcast_arrays(a, b)
    dot = np.sum(a * b, axis=-1, keepdims=True)
    b = np.where(dot < 0, -b, b)
    angle = np.arccos(np.minimum(np.abs(dot), 1.0))
    sine = np.sin(angle)
    apart = sine > 1e-6
    sine = np.where(apart, sine, 1.0)
    out = (np.where(apart, np.sin((1 - share) * angle) / sine, 1 - share) * a
           + np.where(apart, np.sin(share * angle) / sine, share) * b)
    return out / np.linalg.norm(out, axis=-1, keepdims=True)


def _from_matrix(m):
    """The turn of a rotation matrix."""
    xx, yy, zz = m[0, 0], m[1, 1], m[2, 2]
    squares = np.array((1 + xx - yy - zz, 1 - xx + yy - zz, 1 - xx - yy + zz, 1 + xx + yy + zz))
    largest = int(np.argmax(squares))
    q = np.array(((squares[0], m[0, 1] + m[1, 0], m[0, 2] + m[2, 0], m[2, 1] - m[1, 2]),
                  (m[0, 1] + m[1, 0], squares[1], m[1, 2] + m[2, 1], m[0, 2] - m[2, 0]),
                  (m[0, 2] + m[2, 0], m[1, 2] + m[2, 1], squares[2], m[1, 0] - m[0, 1]),
                  (m[2, 1] - m[1, 2], m[0, 2] - m[2, 0], m[1, 0] - m[0, 1], squares[3]))[largest])
    return q / np.linalg.norm(q)


def _matrix(q):
    x, y, z, w = np.moveaxis(q, -1, 0)
    return np.stack((np.stack((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)), axis=-1),
                     np.stack((2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)), axis=-1),
                     np.stack((2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)), axis=-1)), axis=-2)


# the model --------------------------------------------------------------------------------------

def _load(name: str) -> _Model:
    if name in _LOADED:
        return _LOADED[name]
    enemies = artkit.contract("clip_format")["enemies"]
    if name not in enemies:
        raise ValueError(f"enemyplay: unknown model {name!r}")
    numbers = enemies[name]
    model = artkit.read_enemy(artkit.shipped("animations/" + numbers["file"]))

    local = np.array([model.rest[j] if p < 0 else np.linalg.solve(model.rest[p], model.rest[j])
                      for j, p in enumerate(model.parents)])
    scales = np.linalg.norm(local[:, :3, :3], axis=1)
    scales[np.linalg.det(local[:, :3, :3]) < 0, 0] *= -1
    turns = np.array([_from_matrix(m[:3, :3] / s) for m, s in zip(local, scales)])

    mesh = model.mesh
    points = np.c_[mesh.positions, np.ones(len(mesh.positions))]
    matrices = model.rest @ model.inverse_bind
    heights = np.einsum("vk,vkj,vj->v", mesh.weights.weights, matrices[mesh.weights.joints][:, :, 1], points)
    scale = numbers["size"] / float(np.ptp(heights))
    return _LOADED.setdefault(name, _Model(numbers, model, turns, local[:, :3, 3], scales, scale))


def _play(it: _Model, clip: str, speed: float | None) -> _Play:
    if clip not in it.model.clips:
        raise ValueError(f"enemyplay: {it.numbers['file']} has no clip {clip!r}")
    if speed is not None and not (math.isfinite(speed) and speed >= 0):
        raise ValueError(f"enemyplay: a speed of {speed}")
    # a file may hold a clip a second time without the armature's name before it
    name = clip.split("|")[-1]
    own = next((gait["speed"] for gait in it.numbers["gaits"].values() if gait["clip"].split("|")[-1] == name), None)
    if own is None:
        lower = name.lower()
        kind = ("hit" if "hit" in lower else "attack" if lower == "attack" else
                "death" if lower in ("die", "death") else "idle")
        return _Play(clip, kind, 1.0, 1.0, 0.0)
    wanted = own if speed is None else float(speed)
    low, high = it.numbers["playback"]
    rate = min(max(wanted / own, low), high)
    widen = min(max(wanted / (own * rate), 1.0), it.numbers["widen"]["max"])
    return _Play(clip, "gait", rate, widen, wanted)


def _loops(play: _Play) -> bool:
    return play.kind in ("gait", "idle")


def _keys(it: _Model, clip: str, time: float):
    """(turns, places) of every joint at a time within the clip; a joint without a track is at rest."""
    times, turns, places = it.model.clips[clip]
    time = min(max(time, float(times[0])), float(times[-1]))
    i = max(int(np.searchsorted(times, time, side="right")) - 1, 0)
    j = min(i + 1, len(times) - 1)
    share = 0.0 if i == j else (time - times[i]) / (times[j] - times[i])
    q, p = it.turns.copy(), it.places.copy()
    for k, joint in enumerate(it.model.joints):
        if joint in turns:
            q[k] = _slerp(turns[joint][i], turns[joint][j], share)
        if joint in places:
            p[k] = places[joint][i] * (1 - share) + places[joint][j] * share
    return q, p


def _sample(it: _Model, play: _Play, seconds: float):
    """(turns, places) of the clip `seconds` after it started, at its rate and widening."""
    if not math.isfinite(seconds):
        raise ValueError(f"enemyplay: a time of {seconds}")
    length = float(it.model.clips[play.clip][0][-1])
    time = seconds * play.rate
    if _loops(play) and length > 0:
        time %= length
    q, p = _keys(it, play.clip, time)
    if play.widen > 1.0:
        _, turns, _ = it.model.clips[play.clip]
        for k, joint in enumerate(it.model.joints):
            if joint in it.numbers["widen"]["joints"] and joint in turns:
                # the last key of a loop is the first again
                keys = turns[joint][:-1] if len(turns[joint]) > 1 else turns[joint]
                mean = np.where((keys @ keys[0])[:, None] < 0, -keys, keys).sum(axis=0)
                mean /= np.linalg.norm(mean)
                q[k] = _times(mean, _slerp(_STILL, _times(_inverse(mean), q[k]), play.widen))
    return q, p


def _joints(it: _Model, q, p) -> np.ndarray:
    local = np.tile(np.eye(4), (len(q), 1, 1))
    local[:, :3, :3] = _matrix(q) * it.scales[:, None, :]
    local[:, :3, 3] = p
    out = np.empty_like(local)
    for j, parent in enumerate(it.model.parents):       # parents come first
        out[j] = local[j] if parent < 0 else out[parent] @ local[j]
    return out


def _ground(it: _Model, distance: float) -> np.ndarray:
    return np.array((0.0, 0.0, distance / it.scale))


def _smoothstep(u: float) -> float:
    u = min(max(u, 0.0), 1.0)
    return u * u * (3 - 2 * u)


# the three functions ----------------------------------------------------------------------------

def enemy_clips(model: str) -> list[str]:
    return list(_load(model).model.clips)


def enemy_pose_at(model: str, clip: str, seconds: float, *, speed: float | None = None,
                  hit: str | None = None, hit_seconds: float = 0.0) -> EnemySample:
    it = _load(model)
    play = _play(it, clip, speed)
    q, p = _sample(it, play, seconds)
    if hit is not None:
        added = _play(it, hit, None)._replace(kind="hit")       # held on its last key, never looped
        length = float(it.model.clips[hit][0][-1])
        fade = artkit.contract("clip_format")["blends"]["enemy-hit"]["seconds"]
        weight = _smoothstep(min(hit_seconds, length - hit_seconds) / fade)
        if weight > 0:
            start_q, start_p = _keys(it, hit, 0.0)
            hit_q, hit_p = _sample(it, added, hit_seconds)
            q = _times(q, _slerp(_STILL, _times(_inverse(start_q), hit_q), weight))
            p = p + weight * (hit_p - start_p)
    return EnemySample(_joints(it, q, p), _ground(it, play.speed * seconds))


def _blend_of(first: _Play, second: _Play) -> str:
    if second.kind == "death":
        return "enemy-death"
    if second.kind == "attack":
        return "enemy-bite-in"
    if first.kind == "attack":
        return "enemy-bite-out"
    if second.kind == "hit":
        return "enemy-hit"
    return "enemy-gait" if first.kind == second.kind == "gait" else "enemy-idle"


def enemy_transition(model: str, first: str, second: str, seconds: np.ndarray, *, switch_at: float,
                     speed: float | None = None) -> list[EnemySample]:
    it = _load(model)
    one, two = _play(it, first, speed), _play(it, second, speed)
    blend = artkit.contract("clip_format")["blends"][_blend_of(one, two)]
    over = blend["seconds"]

    length, next_length = (float(it.model.clips[clip][0][-1]) for clip in (first, second))
    phase = switch_at * one.rate / length % 1 if blend["matchPhase"] else blend["startPhase"]
    entry = phase * next_length / two.rate          # seconds into the second clip, as it is played

    out = []
    for moment in np.asarray(seconds, dtype=np.float64):
        since = float(moment) - switch_at
        if since <= 0:
            q, p = _sample(it, one, float(moment))
            distance = one.speed * float(moment)
        else:
            q, p = _sample(it, two, entry + since)
            share = _smoothstep(since / over)
            if share < 1:
                from_q, from_p = _sample(it, one, float(moment))
                q, p = _slerp(from_q, q, share), from_p * (1 - share) + p * share
            u = min(since / over, 1.0)
            faded = over * (u ** 3 - u ** 4 / 2) + max(since - over, 0.0)      # the integral of the share
            distance = one.speed * float(moment) + (two.speed - one.speed) * faded
        out.append(EnemySample(_joints(it, q, p), _ground(it, distance)))
    return out
