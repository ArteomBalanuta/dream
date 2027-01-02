"""A look over the right shoulder and a longer one to the left: the eyes lead, the chest follows, the hips give a
little."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.30, added(hy=-16., hp=2., cy=-1.)),
        (.72, added(hy=-50., hp=-2., hr=2., cy=-15., cr=-.8, py=-3., pr=-.5, px=-.006, afl=5., afr=-4., aor=1.5)),
        (1.45, added(hy=-52., hp=-3., hr=2.5, cy=-18., cr=-1., cp=-2.2, py=-4., pr=-.6, px=-.007, afl=6., afr=-5.,
                     aor=2., cul=2., cur=2.5)),
        # the chin drops as the head comes round
        (1.85, added(hy=-12., hp=5., hr=0., cy=-8., cp=0., py=-1., px=-.002, afl=2., afr=-1., aor=1., cul=0.,
                     cur=0.)),
        (2.35, added(hy=46., hp=0., hr=-2.5, cy=14., cr=.5, py=5., pr=1., px=.010, afl=-5., afr=6., aol=1.)),
        (2.75, added(hy=54., hp=-2., hr=-3., cy=20., cr=.8, cp=-1.6, py=7., pr=1.4, px=.014, afl=-7., afr=8., aol=2.,
                     cul=2., cur=1.5)),
        (3.25, added(hy=50., hp=0., hr=-2.5, cy=18., cr=.6, cp=.6, py=6., pr=1.2, px=.012, afl=-6., afr=7., aol=1.,
                     cul=0., cur=0.)),
        (3.62, added(hy=14., hp=4., hr=-.5, cy=7., cp=.8, py=2., px=.004, afl=-1., afr=2., aol=.5)),
        (3.95, added()),
    ]
    return keyed("idle-look", poses, load_rig(), 101, kind="once")
