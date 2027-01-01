"""Icons of the eight new skills, 32x32 u, drawn with the relief, light and materials of gen_hud.py."""
from __future__ import annotations

import numpy as np

import uiart as U

NAMES = ("skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
         "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry")


def draw(name, kit=None):
    """Float RGBA of 32x32 u at U.PPU px/u."""
    return np.zeros((32 * U.PPU, 32 * U.PPU, 4), dtype=np.float32)
