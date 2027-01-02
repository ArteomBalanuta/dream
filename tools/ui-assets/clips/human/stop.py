"""The hips brake first and sink, chest, arms and head swing on over them, come back a little too far and settle.
Laid on idle, turned into the direction the figure came from and scaled by the speed it had."""


def clip():
    from clips.gaitlib import added, keyed
    from contracts.artkit import load_rig

    poses = [
        (0, added()),
        (.08, added(pz=.034, dr=.034, pp=-9., cp=-7., hp=5., afl=8., afr=6., aol=3., aor=3.)),
        (.18, added(pz=.048, dr=.052, pp=-5., cp=12., hp=12., afl=32., afr=27., aol=7., aor=6., ell=12., elr=14.,
                    cul=3., cur=3.)),
        (.30, added(pz=.018, dr=.026, pp=2., cp=10., hp=9., afl=20., afr=16., aol=8., aor=7., ell=14., elr=14.,
                    cul=1., cur=1.)),
        (.43, added(pz=-.010, dr=.002, pp=.5, cp=-3., hp=-2., afl=-6., afr=-5., aol=3., aor=3., ell=3., elr=3.)),
        (.60, added()),
    ]
    return keyed("stop", poses, load_rig(), 39, kind="additive")
