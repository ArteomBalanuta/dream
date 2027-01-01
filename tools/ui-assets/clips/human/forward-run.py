"""Running forward at 1.72 world units a second."""

ROW = dict(
    speed=1.72, flight=True, t=.60, leave=.28, settle=.66, d=10 / 24, width=.020, shift=-.028, strike=-17., flat=.22,
    heel_off=.34, off=54.,
    swing=((.20, -12, 62, 56), (.50, 34, 98, 16), (.72, 48, 72, 0), (.90, 41, 34, -6)),
    drop=.054, bob=-.017, bob2=-.0015, sway=.015, surge=.006,
    yaw=9., list=5., tilt=7.5, lean=15., chest_yaw=14., chest_list=3.5, crunch=2.,
    arm_forward=20., arm_back=46., arm_base=0., arm_lag=.04, out=12., out_back=5., inward=13., elbow=80.,
    elbow_swing=26.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("forward-run", ROW, load_rig())
