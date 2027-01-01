"""The body form's distance field is its own mirror image: what is at a point is also at the point across the middle.

Every part is measured alone against the part on the other side, the centre parts against themselves, and the whole body
against itself.
Usage: python check_body_mirror.py [--full]
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(TOOLS))

import numpy as np

from contracts import artkit as kit

GATE = "quick"
FLIP = np.array((-1.0, 1.0, 1.0))
CLOSE = 1e-5                    # the form is stored with 6 digits
POINTS = 1500                   # per part
NEAR = .02                      # how far from the skin the points lie at most


def twin(name: str) -> str:
    end = {"-l": "-r", "-r": "-l"}.get(name[-2:])
    return name[:-2] + end if end else name


def around(form, names, count: int) -> np.ndarray:
    """Points near the skin of these parts, the same ones at every run."""
    random = np.random.default_rng(1)
    rings = [ring for name in names for ring in form.parts[name]]
    angles = 2 * np.pi * np.arange(24) / 24
    loops = [ring.centre + np.asarray(ring.r)[:, None]
             * (np.cos(angles)[:, None] * ring.u + np.sin(angles)[:, None] * ring.v) for ring in rings]
    skin = np.concatenate(loops)
    # between samples of the same ring and of the ring above, where the two ways to split a quad differ
    mixed = skin[random.integers(0, len(skin), (count, 1))[:, 0]]
    mixed = (mixed + skin[random.integers(0, len(skin), count)]) / 2
    near = skin[random.integers(0, len(skin), count)]
    return np.concatenate((near, mixed)) + random.uniform(-NEAR, NEAR, (2 * count, 3))


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--full", action="store_true")
    parser.parse_args()
    form = kit.load_body_form()
    problems = []
    for name in sorted(form.parts):
        points = around(form, [name], POINTS)
        gap = np.abs(kit.body_field(form, [name])(points) - kit.body_field(form, [twin(name)])(points * FLIP))
        if gap.max() > CLOSE:
            problems.append(f"mirror: {name} differs from {twin(name)} by {gap.max():.4f} at "
                            f"{np.round(points[gap.argmax()], 3).tolist()}, {int((gap > CLOSE).sum())} points")
    points = around(form, list(form.parts), POINTS)
    field = kit.body_field(form)
    gap = np.abs(field(points) - field(points * FLIP))
    if gap.max() > CLOSE:
        problems.append(f"mirror: the whole body differs by {gap.max():.4f}")
    for line in problems:
        print(line)
    print(f"body mirror: {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
