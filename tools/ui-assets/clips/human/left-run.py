"""Running to the left at 1.72 world units a second; to the right it is mirrored."""

ROW = dict(
    speed=1.72, flight=True, direction=90., t=.56, leave=.28, settle=.66, d=10 / 24, pelvis_yaw=28., foot_yaw=50.,
    toe_out=4., width=.100, shift=-.012,
    strike=-15., flat=.22, heel_off=.34, off=46.,
    swing=((.25, -4, 82, 42), (.48, 28, 100, 14), (.70, 42, 82, 2), (.89, 37, 52, -2)),
    drop=.058, bob=-.017, bob2=-.0015, sway=.017, surge=.006,
    yaw=6., list=5., tilt=4., lean=8., chest_yaw=8., chest_list=3.5, crunch=2.,
    arm_forward=12., arm_back=24., arm_base=-12., arm_lag=.04, out=15., out_back=5., inward=13., elbow=90.,
    elbow_swing=22.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("left-run", ROW, load_rig(), mirror="right-run")
