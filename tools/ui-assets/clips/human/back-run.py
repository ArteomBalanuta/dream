"""Running backwards at 1.72 world units a second, on the balls of the feet, the knees in front."""

ROW = dict(
    speed=1.72, flight=True, direction=180., knee=-1, t=.50, leave=.28, settle=.66, d=10 / 24, toe_out=8.,
    strike=30., flat=.45, heel_off=.72, off=-11.,
    width=.040, swing=((.28, -34, 74, 4), (.56, -14, 78, 18), (.82, 12, 48, 28)),
    drop=.066, bob=-.017, bob2=-.0015, sway=.014, surge=.006,
    yaw=7., list=5., tilt=-7., lean=-13., chest_yaw=10., chest_list=3., crunch=2., head_lean=.3,
    arm_forward=16., arm_back=18., arm_base=-16., arm_lag=.04, out=12., out_back=5., inward=13., elbow=78.,
    elbow_swing=18.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("back-run", ROW, load_rig())
