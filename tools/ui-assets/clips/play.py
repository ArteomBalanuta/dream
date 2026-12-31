"""ClipPlayer: the poses the game shows, worked out in Python. contracts/clip_player.py forwards here.

The functions that end in `_of` take the clips and the action table as arguments; those of the contract hand in the
shipped ones.
"""


def _missing(*_args, **_kwargs):
    raise NotImplementedError("clips.play")


clip_names = pose_at = transition = fit_poses = _missing
enemy_clips = enemy_pose_at = enemy_transition = _missing
clip_names_of = pose_of = transition_of = fit_poses_of = forget = _missing
