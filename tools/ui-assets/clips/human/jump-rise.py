"""The drive up, 0.14 to 0.50 s after the ground: the left knee comes up, the right leg trails and is drawn in."""


def clip():
    from clips.gaitlib import keyed, leap
    from contracts.artkit import load_rig

    rig = load_rig()
    poses = leap(rig)
    return keyed("jump-rise", [(0, poses["off"]), (.14, poses["drive"]), (.36, poses["top"])], rig, 24, kind="hold",
                 contacts={"left": [], "right": []})
