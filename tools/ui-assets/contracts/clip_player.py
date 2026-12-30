"""Contract ClipPlayer: the signatures by which Python tools get the same poses as the game. Forwards to clips/play.py.

`main_hand` and `off_hand` take a kind of the action table (dream/animations/actions.json) or `lantern`, the hold of a
light that hangs. `second_hand` is `held.secondHand` of the main hand's item; without it the left hand stays where the
clip has it. An unknown clip or kind is a ValueError. Cloth is at rest in `pose_at` and settled by the game's spring
rules in `transition`.

The enemy functions are for pictures only; models are "hound", "skeleton" and "wolf". They sample the clips in the
enemy's own GLB and do what the game does to them: playback rate and widened leg swing for `speed` in world units a
second (None: the clip's own), an additive hit on top, and the cross-fade. The numbers stand under `enemies` in
clip_format.json.
"""
from __future__ import annotations

from typing import NamedTuple

import numpy as np

from contracts._forward import target


def _to(name: str):
    return target("clips.play", "clip_player", name)


class PoseSample(NamedTuple):
    joints: np.ndarray      # (J, 4, 4) float64, rig space, column vectors, order of human_rig.json
    ground: np.ndarray      # (3,) rig units the ground moved under the figure since the start
    main_hand_left: bool    # as ActorPose.MainHandInLeft


class EnemySample(NamedTuple):
    joints: np.ndarray      # (J, 4, 4) model space, column vectors, order of the joints of ArtKit's EnemyModel
    ground: np.ndarray      # (3,) model units the ground moved under it since the start


def clip_names() -> list[str]:
    return _to("clip_names")()


def pose_at(clip: str, seconds: float, *, upper: str | None = None, upper_seconds: float = 0.0,
            main_hand: str | None = None, off_hand: str | None = None,
            second_hand: tuple[float, float, float] | None = None) -> PoseSample:
    return _to("pose_at")(clip, seconds, upper=upper, upper_seconds=upper_seconds, main_hand=main_hand,
                          off_hand=off_hand, second_hand=second_hand)


def transition(first: str, second: str, seconds: np.ndarray, *, switch_at: float,
               main_hand: str | None = None, off_hand: str | None = None,
               second_hand: tuple[float, float, float] | None = None) -> list[PoseSample]:
    return _to("transition")(first, second, seconds, switch_at=switch_at, main_hand=main_hand, off_hand=off_hand,
                             second_hand=second_hand)


def fit_poses(group: str) -> list[tuple[str, PoseSample]]:
    """`group` is "quick", "full" or "clip:<name>"."""
    return _to("fit_poses")(group)


def enemy_clips(model: str) -> list[str]:
    return _to("enemy_clips")(model)


def enemy_pose_at(model: str, clip: str, seconds: float, *, speed: float | None = None,
                  hit: str | None = None, hit_seconds: float = 0.0) -> EnemySample:
    return _to("enemy_pose_at")(model, clip, seconds, speed=speed, hit=hit, hit_seconds=hit_seconds)


def enemy_transition(model: str, first: str, second: str, seconds: np.ndarray, *, switch_at: float,
                     speed: float | None = None) -> list[EnemySample]:
    return _to("enemy_transition")(model, first, second, seconds, switch_at=switch_at, speed=speed)
