"""A blow from the left: the trunk folds away to the right and turns, the head stays and whips over, the left arm is
thrown across; mirrored for a blow from the right."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.045, added(cp=2., cr=17., cy=-12., hr=2., hy=4., hp=2., cul=12., cur=-3., aol=14., aor=4., afl=6., ell=12.,
                     elr=6.)),
        (.10, added(cp=5., cr=18., cy=-15., hr=16., hy=-10., hp=5., cul=8., cur=-4., aol=26., aor=12., afl=14.,
                    afr=-8.,
                    ell=30., elr=16.)),
        (.19, added(cp=1., cr=-2., cy=-1., hr=6., hy=-5., hp=2., cul=0., cur=1., aol=9., aor=5., afl=5., afr=-2.,
                    ell=14.,
                    elr=10.)),
        (.25, added(cp=-.5, cr=-2.5, cy=1.5, hr=-3., hy=0., aol=1., aor=2., ell=4., elr=4.)),
        (.32, added()),
    ]
    return keyed("hit-left", poses, load_rig(), 25, kind="additive", layer="upper", mirror="hit-right")
