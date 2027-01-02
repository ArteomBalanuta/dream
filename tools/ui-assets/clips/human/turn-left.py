"""Turning on the spot to the left: the eyes go first and the chest follows, arms and shoulders trail and swing
past. The feet step by themselves, one after the other; to the right it is mirrored."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.08, added(hy=24., hp=4., cy=5., cp=2., aol=2., aor=3.)),
        (.19, added(hy=20., hp=2., hr=-2., cy=13., cr=-3., cp=3.5, afl=-12., afr=13., aol=7., aor=10., ell=8.,
                    elr=10.)),
        (.32, added(hy=3., cy=3., cr=-1., cp=1., afl=-2., afr=3., aol=6., aor=7., ell=5., elr=6.)),
        (.43, added(hy=-3., cy=-3.5, cr=1., cp=-.5, afl=6., afr=-5., aol=2., aor=2., ell=2., elr=2.)),
        (.58, added()),
    ]
    return keyed("turn-left", poses, load_rig(), 38, kind="additive", layer="upper", mirror="turn-right",
                 contacts={"left": [[0, 1]], "right": [[0, 1]]})
