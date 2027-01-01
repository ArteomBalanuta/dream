"""Sprinting forward at 4.0 world units a second."""

ROW = dict(
    speed=4., flight=True, t=.52, d=6 / 24, width=.012, shift=-.045, paw=.7, fall=1.6, strike=-18., flat=.35,
    heel_off=.34, off=54., off_power=1.7, leave=.16,
    swing=((.16, -20, 64, 68), (.42, 32, 122, 36), (.65, 70, 98, 8), (.86, 50, 50, 2)),
    drop=.066, bob=-.022, bob2=-.002, sway=.014, surge=.008,
    yaw=14., list=6., list_phase=.10, tilt=12., lean=21., chest_yaw=19., chest_list=4., crunch=2.5, head_lean=.32,
    arm_forward=38., arm_back=52., arm_base=0., arm_lag=.03, out=13., out_back=6., inward=12., elbow=84.,
    elbow_swing=28.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("forward-sprint", ROW, load_rig())
