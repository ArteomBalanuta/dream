"""Standing, 4 s: the weight on the right leg, a deep breath running up through hips, chest, shoulders and hands."""

# the first and last pose; the others are given as what they add to it (gaitlib's channels)
REST = dict(px=-.010, dr=.014, pz=-.004, py=-9., pp=1., pr=-2.6, cy=5., cp=.5, cr=1.6, hy=2., hp=2., hr=-.8,
            afl=4., aol=10., atl=12., ell=24., wrl=-8., cul=0., afr=0., aor=11., atr=10., elr=20., wrr=-6., cur=0.,
            fxl=.082, fzl=.030, fyl=14., fxr=-.070, fzr=-.034, fyr=20.)


def pose(**added):
    return {**REST, **{channel: REST[channel] + value for channel, value in added.items()}}


POSES = [
    (0, REST),
    (1.0, pose(dr=-.0077, px=-.0084, cp=-5.8, hp=-2.2, cul=5.4, cur=5.4, aol=2.6, aor=2.6, ell=3.2, elr=3.2, cy=-1.9,
               pr=-.6)),
    (1.55, pose(dr=-.0088, px=-.014, cp=-6.5, hp=-2.5, cul=6.2, cur=6.2, aol=3.2, aor=3.2, ell=4.8, elr=4.8, cy=-2.9,
                hy=-2.4, pr=-1.)),
    (2.7, pose(dr=.0055, px=-.0056, cp=2.2, hp=1.8, cul=-1., cur=-1., aol=-.6, aor=-.6, ell=-2.4, elr=-2.4, cy=1.2,
               hy=-4.8, pr=0.)),
    (3.4, pose(dr=.0044, px=.0056, cp=1.4, hp=1.4, cul=-.6, cur=-.6, aol=-.5, aor=-.5, ell=-1.6, elr=-1.6, cy=1.9,
               hy=-1.6, pr=.6)),
    (4.0, REST),
]


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.keyed("idle", POSES, load_rig(), 49)
