"""Landing on the spot: deep into the knees, the chest folds over them, the arms are beaten down and swing back;
then the hips lead the way up and the head comes last."""


def clip():
    from clips.gaitlib import REST, added, keyed, leap
    from contracts.artkit import load_rig

    rig = load_rig()
    reach = leap(rig)["reach"]
    feet = {name: REST[name] for name in ("fxl", "fzl", "fyl", "fxr", "fzr", "fyr")}
    touch = {**reach, **feet, "ftl": 0., "fll": 0., "ftr": 0., "flr": 0., "dr": .016, "px": -.004, "pr": -1.}
    poses = [
        (0, touch),
        (.07, {**touch, "dr": .115, "pz": -.018, "pp": 12., "cp": 22., "hp": 14., "aol": 42., "aor": 39., "afl": 18.,
               "afr": 20., "wrl": 24., "wrr": 24., "cul": 2., "cur": 2., "knl": 5., "knr": 5.}),
        (.15, added(dr=.172, pz=-.030, pp=16., cp=37., hp=26., cy=-1., aol=16., aor=16., afl=20., afr=18., ell=14.,
                    elr=16., cul=-6., cur=-6., wrl=-4., wrr=-4., knl=7., knr=7.)),
        (.25, added(dr=.135, pz=-.024, pp=15., cp=31., hp=31., aol=10., aor=11., afl=-12., afr=-18., ell=8., elr=6.,
                    cul=-4., cur=-4., wrl=-14., wrr=-14., knl=5., knr=5.)),
        (.40, added(dr=.040, pz=-.008, pp=5., cp=12., hp=15., aol=8., aor=8., afl=-10., afr=-12., ell=10., elr=8.,
                    cul=2., cur=2., knl=1., knr=1.)),
        (.54, added(dr=-.002, pz=.002, pp=-.5, cp=-2., hp=1., aol=3., aor=3., afl=4., afr=3., ell=5., elr=4., cul=2.,
                    cur=2.)),
        (.70, added()),
    ]
    return keyed("jump-land", poses, rig, 71, kind="once", contacts={"left": [[0, 1]], "right": [[0, 1]]})
