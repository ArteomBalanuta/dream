"""Backwards at 4.0 world units a second: low, quick and short, as fast as a body can go without seeing its way."""

ROW = dict(
    speed=4., flight=True, direction=180., knee=-1, t=.46, leave=.16, paw=.6, fall=.5, d=6 / 24, toe_out=8.,
    strike=30., flat=.5, heel_off=.74, off=-8.,
    width=.036, swing=((.26, -42, 88, 16), (.55, -14, 90, 36), (.82, 20, 56, 38)),
    drop=.100, bob=-.022, bob2=-.002, sway=.013, surge=.008,
    yaw=10., list=6., list_phase=.10, tilt=-9., lean=-18., chest_yaw=13., chest_list=3., crunch=2.5, head_lean=.32,
    arm_forward=22., arm_back=24., arm_base=-18., arm_lag=.03, out=15., out_back=6., inward=12., elbow=84.,
    elbow_swing=22.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("back-sprint", ROW, load_rig())
