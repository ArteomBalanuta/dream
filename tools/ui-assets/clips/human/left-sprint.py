"""Sprinting to the left at 4.0 world units a second; to the right it is mirrored."""

ROW = dict(
    speed=4., flight=True, direction=90., t=.50, d=6 / 24, pelvis_yaw=53.5, foot_yaw=56.8, toe_out=.7, width=.0565, around=.03,
    shift=-.026, paw=.85, fall=1.8,
    strike=-14., flat=.38, heel_off=.34, off=54., off_power=1.7, leave=.16,
    swing=((.20, -8, 86, 50), (.42, 26, 112, 30), (.65, 52, 96, 10), (.86, 42, 52, 4)),
    drop=.078, bob=-.022, bob2=-.002, sway=.013, surge=.008,
    yaw=7., list=4., list_phase=.10, tilt=5., lean=14., chest_yaw=9., chest_list=4., crunch=2.5, head_lean=.32,
    arm_forward=22., arm_back=36., arm_base=-13., arm_lag=.03, out=16., out_back=6., inward=12., elbow=92.,
    elbow_swing=22.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("left-sprint", ROW, load_rig(), mirror="right-sprint")
