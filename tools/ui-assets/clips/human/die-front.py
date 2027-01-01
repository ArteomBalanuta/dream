"""Folds over the blow, the knees give and touch the ground in passing, and the body goes over them onto chest and
cheek, faster all the way down."""


def clip():
    from clips.gaitlib import REST, gathering, keyed, lie_down, one_after_another, over_knees
    from contracts.artkit import load_rig

    rig = load_rig()
    seconds, kneeling = 1.50, .44
    # thigh forward, out, knee, ankle down, toe; left and right
    legs = [
        (.44, (30, 6, 100, 15, -50), (26, 9, 102, 15, -50)),
        (.54, (28, 7, 108, 30, -30), (23, 10, 110, 30, -30)),
        (.68, (16, 7, 84, 48, -8), (11, 11, 82, 50, -8)),
        (.82, (8, 7, 46, 58, 0), (4, 12, 48, 60, 0)),
        (.96, (5, 7, 12, 64, 0), (2, 13, 18, 64, 0)),
        (1.10, (5, 7, 3, 66, 0), (3, 13, 8, 66, 0)),
        (1.50, (5, 7, 2, 67, 0), (3, 13, 6, 67, 0)),
    ]

    def pose(**channels):
        return {**REST, **channels}

    down = dict(fzl=-.10, fzr=-.155, fxl=.070, fxr=-.072, fyl=6., fyr=10.)
    poses = [
        (0, pose(afl=6., afr=2., ell=54., elr=54.)),
        (.09, pose(dr=.020, pz=-.030, pp=7., cp=20., cr=3., hp=-6., hy=0., afl=14., afr=20., ell=58., elr=62., cul=7.,
                   cur=6.)),
        (.24, pose(dr=.090, pz=.005, pp=12., cp=36., cr=5., hp=40., hy=-4., afl=30., afr=38., aol=8., aor=8., atl=34.,
                   atr=38., ell=74., elr=84., cul=3., cur=3., ftl=12., ftr=24., knl=4., knr=6.)),
        (.44, pose(**down, dr=.255, pz=.115, px=.004, pr=2., py=-5., pp=14., cp=34., cr=4., hp=46., hy=-4., afl=34.,
                   afr=40., aol=8., aor=8., atl=34., atr=38., ell=70., elr=80., ftl=58., ftr=62.)),
        (.56, pose(**down, dr=.3, pz=.115, pr=2., py=-5., pp=28., cp=44., cr=-1., cy=3., hp=54., hr=-2., hy=1.,
                   afl=30., afr=28., aol=14., aor=14., atl=12., atr=18., ell=52., elr=50., cul=-2., cur=-2., ftl=58.,
                   ftr=62.)),
        (.70, pose(**down, dr=.34, pz=.115, pr=1., py=-5., pp=52., cp=62., cr=-4., cy=4., hp=62., hr=-4., hy=2.,
                   ht=10., afl=26., afr=10., aol=36., aor=24., atl=-24., atr=8., ell=36., elr=22., cul=2., cur=2.,
                   ftl=58., ftr=62.)),
        (.84, pose(**down, dr=.4, pz=.115, pr=0., py=-6., pp=78., cp=84., cr=-1., cy=-1., hp=78., hr=-1., hy=-3.,
                   ht=32., afl=18., afr=2., aol=56., aor=30., atl=-56., atr=6., ell=56., elr=18., cul=8., cur=5.,
                   ftl=58., ftr=62.)),
        (.98, pose(**down, dr=.4, pz=.115, pr=0., py=-6., pp=87., cp=85., cr=0., cy=-2., hp=86., hr=0., hy=-6.,
                   ht=54., afl=5., afr=-5., aol=69., aor=30., atl=-76., atr=8., ell=73., elr=20., cul=8., cur=3.,
                   ftl=58., ftr=62.)),
        (1.50, pose(**down, dr=.4, pz=.115, pr=0., py=-6., pp=87., cp=87., cr=0., cy=-2., hp=88., hr=0., hy=-6.,
                   ht=60., afl=3., afr=-7., aol=72., aor=29., atl=-80., atr=8., ell=78., elr=20., cul=8., cur=2.,
                   ftl=58., ftr=62.)),
    ]
    fall = one_after_another(lie_down(rig, hand=.030, elbow=.042, legs=over_knees(rig, seconds, kneeling, legs)),
                             gathering(seconds, .07, 1.02, 1.8))
    return keyed("die-front", poses, rig, 113, kind="hold", after=fall, contacts={"left": [], "right": []})
