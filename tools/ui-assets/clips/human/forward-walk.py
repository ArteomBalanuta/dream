"""Walking forward at 0.64 world units a second. The left foot lands at phase 0, the right at 0.5."""


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("forward-walk", {}, load_rig())
