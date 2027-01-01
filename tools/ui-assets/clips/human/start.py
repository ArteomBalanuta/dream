"""The weight comes after the start: hips and chest stay behind for a moment, then throw themselves into the run.
Laid on any gait, turned into the direction of travel and scaled by the change of speed."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.06, added(pz=-.050, dr=.026, pp=4., cp=6., hp=-6., cul=3., cur=3., afl=-8., afr=-8., ell=8., elr=8.)),
        (.14, added(pz=-.030, dr=.030, pp=8., cp=14., hp=-1., cul=1., cur=1., afl=-12., afr=-12., aol=4., aor=4.,
                    ell=12., elr=12.)),
        (.22, added(pz=-.006, dr=.010, pp=4., cp=7., hp=3., afl=-4., afr=-4., aol=2., aor=2., ell=5., elr=5.)),
        (.32, added()),
    ]
    return keyed("start", poses, load_rig(), 22, kind="additive")
