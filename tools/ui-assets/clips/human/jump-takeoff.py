"""The push: the body is off the ground at once, the legs are stretched behind it and the arms thrown up."""


def clip():
    from clips.gaitlib import keyed, leap
    from contracts.artkit import load_rig

    rig = load_rig()
    poses = leap(rig)
    return keyed("jump-takeoff", [(0, poses["push"]), (.14, poses["off"])], rig, 10, kind="once",
                 contacts={"left": [], "right": []})
