"""The fall: the arms spread for balance, the legs open and reach for the ground. Held while the fall lasts."""


def clip():
    from clips.gaitlib import keyed, leap
    from contracts.artkit import load_rig

    rig = load_rig()
    poses = leap(rig)
    # a long fall is not a frozen one
    last = {**poses["reach"], "aol": 56., "aor": 53., "afl": 18., "afr": 14., "cp": 10.}
    return keyed("jump-fall", [(0, poses["top"]), (.26, poses["open"]), (.50, poses["reach"]), (1.2, last)], rig, 77,
                 kind="hold", contacts={"left": [], "right": []})
