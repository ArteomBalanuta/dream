"""Walking forward at .64 world units a second: calm and heavy, the weight rolling from hip to hip. The left foot
lands at phase 0, the right at 0.5."""

ROW = dict(
    drop=.022, bob=.0180, bob2=-.0015, sway=.031, surge=.007, yaw=9., list=6.5, lean=4.5, tilt=2.5,
    chest_yaw=12., chest_lag=.06, chest_list=5.4, crunch=2.6, nod=1.8, head_yaw=.10, head_lean=.30,
    arm_forward=19., arm_back=24., arm_base=-2., arm_lag=.06, out=8., out_back=3., elbow=17., elbow_swing=18.,
    elbow_lag=.11, shrug=2.4, clavicle=5.5)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("forward-walk", ROW, load_rig())
