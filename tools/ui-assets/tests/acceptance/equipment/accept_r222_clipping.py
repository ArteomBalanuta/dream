"""R222: a check measures clipping of the real surfaces in every clip.

The damaged cuirass is exactly right at rest and follows the pelvis alone, so only a check that poses it in
the clips can see that the body comes through.
"""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _broken  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R222",)


def a_cuirass_that_only_clips_in_motion_is_refused():
    absent = _broken.missing(_broken.ROOT, clips=True)
    assert not absent, "R222: " + "; ".join(absent)
    from contracts import clip_player

    known = set(clip_player.clip_names())
    unknown = sorted(p.stem for p in (_broken.ROOT / _broken.CLIPS).rglob("*.glb") if p.stem not in known)
    assert not unknown, f"R222: clips that clip_player.clip_names() does not know: {', '.join(unknown[:20])}"
    _broken.must_be_refused("R222", {"its weights on the pelvis alone": _broken.bound_to_the_pelvis}, clips=True)


run(_broken.self_check, a_cuirass_that_only_clips_in_motion_is_refused)
