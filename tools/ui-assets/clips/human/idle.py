"""Standing, 4 s: the weight on the right leg, the breath running up through hips, chest, shoulders and hands."""

# the first and last pose; the others are given as what they add to it (gaitlib's channels)
REST = dict(px=-.010, dr=.014, pz=-.004, py=-9., pp=1., pr=-2.6, cy=5., cp=.5, cr=1.6, hy=2., hp=2., hr=-.8,
            afl=4., aol=10., atl=12., ell=24., wrl=-8., cul=0., afr=0., aor=11., atr=10., elr=20., wrr=-6., cur=0.,
            fxl=.082, fzl=.030, fyl=14., fxr=-.070, fzr=-.034, fyr=20.)


def pose(**added):
    return {**REST, **{channel: REST[channel] + value for channel, value in added.items()}}


POSES = [
    (0, REST),
    (1.0, pose(dr=-.0035, px=-.003, cp=-2.4, hp=-1.2, cul=3.4, cur=3.4, aol=1.6, aor=1.6, ell=2., elr=2., cy=-.8,
               pr=-.3)),
    (1.55, pose(dr=-.004, px=-.005, cp=-2.7, hp=-1.4, cul=3.9, cur=3.9, aol=2., aor=2., ell=3., elr=3., cy=-1.2,
                hy=-1.5, pr=-.5)),
    (2.7, pose(dr=.0025, px=-.002, cp=.9, hp=1.0, cul=-.6, cur=-.6, aol=-.4, aor=-.4, ell=-1.5, elr=-1.5, cy=.5,
               hy=-3., pr=0.)),
    (3.4, pose(dr=.002, px=.002, cp=.6, hp=.8, cul=-.4, cur=-.4, aol=-.3, aor=-.3, ell=-1., elr=-1., cy=.8, hy=-1.,
               pr=.3)),
    (4.0, REST),
]


def clip():
    from clips import gaitlib
    from contracts.artkit import load_rig

    return gaitlib.keyed("idle", POSES, load_rig(), 49)
