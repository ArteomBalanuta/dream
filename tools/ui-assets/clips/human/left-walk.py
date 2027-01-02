"""Walking to the left at .64 world units a second, the hips half turned; to the right it is mirrored."""

ROW = dict(
    direction=90., t=.92, pelvis_yaw=30., foot_yaw=43., toe_out=4., strike=-15., off=30., width=.090, clear=.024,
    swing=((.30, 4, 68, 24), (.60, 24, 58, 2), (.85, 24, 26, -6)),
    drop=.024, bob=.014, sway=.026, yaw=5., lean=2., chest_yaw=8., arm_forward=11., arm_back=14.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("left-walk", ROW, load_rig(), mirror="right-walk")
