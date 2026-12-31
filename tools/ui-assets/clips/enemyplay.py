"""The enemies posed from the clips in their own files, for pictures: the three enemy functions of ClipPlayer."""
from __future__ import annotations

import numpy as np

from contracts.clip_player import EnemySample


def enemy_clips(model: str) -> list[str]:
    raise NotImplementedError("enemyplay: enemy_clips")


def enemy_pose_at(model: str, clip: str, seconds: float, *, speed: float | None = None,
                  hit: str | None = None, hit_seconds: float = 0.0) -> EnemySample:
    raise NotImplementedError("enemyplay: enemy_pose_at")


def enemy_transition(model: str, first: str, second: str, seconds: np.ndarray, *, switch_at: float,
                     speed: float | None = None) -> list[EnemySample]:
    raise NotImplementedError("enemyplay: enemy_transition")
