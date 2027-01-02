"""Thrown back: the knees give way, the body sits down hard, back and head hit, the arms fall after."""


def clip():
    from clips.gaitlib import REST, keyed, lie_down
    from contracts.artkit import load_rig

    rig = load_rig()
    poses = [
        (0, {**REST, "ell": 54., "elr": 54.}),
        (0.09, {**REST, **dict(dr=.006, pz=-.012, cp=-15., hp=6., afl=16., ell=46., cul=7., afr=14., elr=48.,
                               cur=7.)}),
        (0.22, {**REST, **dict(dr=.045, pz=-.03, pp=-4., cp=-10., hp=-16., afl=34., aol=20., cul=7., afr=26., aor=18.,
                               elr=24., cur=7.)}),
        (0.44, {**REST, **dict(dr=.17, pz=-.066, pp=-10., pr=-4., cp=2., cr=5., hp=22., afl=30., aol=26., ell=28.,
                               cul=7., afr=20., aor=24., elr=26., cur=7., knl=8., knr=10.)}),
        (0.62, {**REST, **dict(dr=.319, pz=-.15, pp=-41., pr=-5., cp=-10., cr=6., hp=18., afl=26., aol=34., ell=20.,
                               cul=7., afr=8., aor=34., cur=7., knl=13.6, knr=16., ftl=-14.)}),
        (0.74, {**REST, **dict(dr=.451, pz=-.235, pp=-64., pr=-3., cy=-6., cp=-40., cr=4., hp=-6., afl=30., aol=46.,
                               ell=16., cul=7., afr=20., aor=50., elr=18., cur=7., fzl=.093, fzr=.01, knl=15.4, knr=22.,
                               ftl=-34., ftr=-6.)}),
        (0.9, {**REST, **dict(dr=.468, pz=-.262, pp=-80., pr=0., cy=-7., cp=-88., cr=2., hy=0., hp=-60., ht=4.,
                              afl=26.,
                              aol=58., atl=-30., ell=14., cul=7., afr=16., aor=62., atr=-25., cur=7., fzl=.215,
                              fzr=.06, knl=20., knr=34., ftl=-48., ftr=-14.)}),
        (1, {**REST, **dict(dr=.458, pz=-.262, pp=-79., pr=0., cy=-7., cp=-83., cr=2., hy=-4., hp=-90., ht=12.,
                            afl=8.,
                            aol=62., atl=-62., ell=12., cul=7., afr=2., aor=66., atr=-55., elr=22., cur=7., fzl=.255,
                            fzr=.085, knl=20., knr=50., ftl=-56., ftr=-18.)}),
        (1.1, {**REST, **dict(dr=.464, pz=-.262, pp=-83., pr=0., cy=-7., cp=-89., cr=2., hy=-6., hp=-85., ht=26.,
                              afl=-14.,
                              aol=64., atl=-98., ell=26., cul=7., afr=-16., aor=69., atr=-90., elr=38., cur=7.,
                              fzl=.275, fzr=.1, knl=20., knr=68., ftl=-60., ftr=-20.)}),
        (1.24, {**REST, **dict(dr=.466, pz=-.262, pp=-84., pr=0., cy=-7., cp=-89., cr=2., hy=-7., hp=-90., ht=38.,
                               afl=-20.,
                               aol=65., atl=-106., ell=26., cul=7., afr=-22., aor=70., atr=-96., elr=38., cur=7.,
                               fzl=.283, fzr=.108, knl=20., knr=78., ftl=-61., ftr=-20.)}),
        (1.45, {**REST, **dict(dr=.466, pz=-.262, pp=-84., pr=0., cy=-7., cp=-89., cr=2., hy=-7., hp=-90., ht=42.,
                               afl=-20.,
                               aol=65., atl=-106., ell=26., cul=7., afr=-22., aor=70., atr=-96., elr=38., cur=7.,
                               fzl=.285, fzr=.11, knl=20., knr=80., ftl=-61., ftr=-20.)}),
    ]
    return keyed("die-back", poses, rig, 113, kind="hold", after=lie_down(rig, .048, .030, .042),
                 contacts={"left": [], "right": []})
