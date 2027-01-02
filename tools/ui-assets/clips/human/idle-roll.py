"""The shoulders are rolled up and back under the weight of the armour, the neck is eased."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (0.4, added(cp=3., hp=6., cul=-3., cur=-3., cfl=5., cfr=5., dr=.003)),
        (0.9, added(cp=-1., hp=2., cul=11., cur=10., cfl=6., cfr=5., dr=-.004, ell=8., elr=10., aol=4., aor=4.,
                    cr=1.)),
        (1.35, added(cp=-6., hp=-6., cul=7., cur=8., cfl=-9., cfr=-9., dr=-.005, ell=12., elr=12., aol=6., aor=6.,
                     cr=-1., afl=-8., afr=-8., hr=5.)),
        (1.85, added(cp=1., hp=3., cul=-3., cur=-3., cfl=-3., cfr=-3., dr=.005, ell=-3., elr=-3., aol=6., aor=6.,
                     cr=-1., afl=-8., afr=-8., hr=-4.)),
        (2.3, added(cp=-.6, hp=0., cul=.8, cur=.8, cfl=-3., cfr=-3., dr=.005, ell=1.5, elr=1.5, aol=6., aor=6.,
                    cr=-1., afl=-8., afr=-8., hr=-1.5)),
        (2.9, added()),
    ]
    return keyed("idle-roll", poses, load_rig(), 94, kind="once")
