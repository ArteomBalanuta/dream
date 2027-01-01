"""A blow from the front: one shoulder is driven back and the chest with it, the head stays behind with the chin
down and then snaps after it; the arms are flung forward and out."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.045, added(cp=-28., cy=14.9, cr=3.9, hp=10.8, hy=-3.6, hr=-1.2, cul=10.8, cur=7.2, afl=12.5, afr=7.5,
                     aol=6.2, aor=7.5, ell=10., elr=12.5)),
        (.10, added(cp=-26.6, cy=17.6, cr=4.5, hp=-19.2, hy=9.6, hr=3.6, cul=7.2, cur=3.6, afl=25., afr=17.5, aol=15.,
                    aor=17.5, ell=27.5, elr=32.5)),
        (.19, added(cp=4.2, cy=1.4, cr=-.7, hp=-6., hy=6., hr=1.2, cul=-1.2, cur=-1.2, afl=7.5, afr=6.2, aol=7.5,
                    aor=8.8, ell=17.5, elr=18.8)),
        (.25, added(cp=4.2, cy=-2., cr=-.7, hp=4.8, hy=0., afl=-2.5, afr=-2.5, aol=2.5, aor=2.5, ell=5., elr=5.)),
        (.32, added()),
    ]
    return keyed("hit-front", poses, load_rig(), 25, kind="additive", layer="upper")
