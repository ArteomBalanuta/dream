"""Landing on the run: the trunk gives way over the gait, which goes on, and the arms drop with it."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.06, added(dr=.058, pz=-.010, pp=4., cp=12., hp=3., afl=-6., afr=-6., aol=10., aor=10., cul=-5., cur=-5.)),
        (.14, added(dr=.050, pz=-.008, pp=4., cp=16., hp=13., afl=-12., afr=-12., aol=5., aor=5., ell=6., elr=6.,
                    cul=-4., cur=-4.)),
        (.27, added(dr=.008, cp=-1.5, hp=2., afl=2., afr=2., aol=1., aor=1., cul=1., cur=1.)),
        (.38, added()),
    ]
    return keyed("jump-land-run", poses, load_rig(), 26, kind="additive")
