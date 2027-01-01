"""The weight goes over to the left leg: the hip sinks into it, the right heel comes off the ground and the knee
falls in; the figure rests there for a breath and settles back."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        # the head and a small dip announce it
        (.42, added(px=-.006, dr=.008, pr=-.8, cp=1.2, hp=3., hy=6., cr=.4)),
        # the hips travel first, the chest stays behind and tips against them
        (1.00, added(px=.040, dr=.012, pr=6.5, py=10., cr=-3., cy=-4., hy=2., hp=2., aol=2., aor=3., afl=-3., afr=5.,
                     ftr=12., knr=-4.)),
        (1.45, added(px=.054, dr=.003, pr=9.5, py=14., cr=-5.5, cy=-9., hr=3.5, hy=-7., hp=0., cp=-1., aol=1., aor=5.,
                     afl=-6., afr=9., elr=7., cul=-1., cur=1.5, ftr=25., knr=-8.)),
        # one breath on the left leg
        (2.10, added(px=.053, dr=-.001, pr=9., py=14., cr=-5., cy=-10., hr=3., hy=-15., hp=-1.5, cp=-3.4, aol=2.5,
                     aor=6.5, afl=-6., afr=10., elr=9., ell=2., cul=3., cur=4., ftr=26., knr=-8.)),
        (2.60, added(px=.050, dr=.006, pr=8.5, py=13., cr=-4.6, cy=-8., hr=2.5, hy=-12., hp=1.5, cp=.8, aol=1.,
                     aor=4.,
                     afl=-5., afr=7., elr=6., ftr=24., knr=-7.)),
        (3.10, added(px=.012, dr=.012, pr=2., py=5., cr=1., cy=-1., hr=0., hy=-3., hp=3., cp=1., aol=2., aor=1.,
                     afl=1., afr=-2., elr=4., ftr=5., knr=-2.)),
        (3.48, added(px=-.006, dr=.003, pr=-.8, py=-1., cr=.7, cy=1., hy=1., hp=1., afr=-2., elr=1.)),
        (3.90, added()),
    ]
    return keyed("idle-shift", poses, load_rig(), 101, kind="once")
