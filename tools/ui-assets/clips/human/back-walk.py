"""Walking backwards at .64 world units a second: the toes reach back and take the weight before the heel comes
down."""

ROW = dict(
    direction=180., knee=-1, t=.94, toe_out=8., strike=24., flat=.42, heel_off=.72, off=-13., width=.044, clear=.019,
    swing=((.32, -16, 44, 4), (.66, 2, 46, 20), (.88, 16, 30, 26)),
    drop=.024, bob=.0125, yaw=6., list=4., lean=-5., tilt=-3., chest_yaw=8., chest_list=3., sway=.022,
    arm_forward=11., arm_back=13.,
    arm_base=-5., elbow=34., elbow_swing=14.)


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.gait("back-walk", ROW, load_rig())
