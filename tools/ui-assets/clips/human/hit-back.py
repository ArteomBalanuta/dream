"""A blow from behind: the chest is thrown forward over the hips, the head is left behind and then drops after it;
the arms trail."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.045, added(cp=20., cy=-9., cr=-3., hp=-11., hy=2., cul=6., cur=9., afl=-16., afr=-20., aol=6., aor=5.,
                     ell=4.,
                     elr=4.)),
        (.10, added(cp=21., cy=-10., cr=-3., hp=18., hy=-6., hr=-2., cul=2., cur=4., afl=-24., afr=-30., aol=14.,
                    aor=12., ell=16., elr=14.)),
        (.19, added(cp=-2., cy=-1., cr=.5, hp=8., hy=-4., hr=-1., cul=0., cur=0., afl=2., afr=0., aol=7., aor=6.,
                    ell=12.,
                    elr=12.)),
        (.25, added(cp=-2.5, cy=1., hp=-3., hy=0., afl=4., afr=4., aol=2., aor=2., ell=4., elr=4.)),
        (.32, added()),
    ]
    return keyed("hit-back", poses, load_rig(), 25, kind="additive", layer="upper")
