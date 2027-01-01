"""R269: a ground drop shows the new design of its item, in today's brightness and colour range; props stay."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

import _design as D  # noqa: E402
from _accept import run  # noqa: E402

REQUIREMENTS = ("R269",)

PROPS = D.REPO / "dream" / "animations" / "props"
# sha256 of every prop file at commit 1fbfac0d (_design.file_hash)
PROPS_BEFORE = {
    "bone_pile.glb": "32218a6064234ccc75232620f38b0c3b4e0dc4080fac7cf911501118c562fcff",
    "bramble.glb": "a1c380d0da26edb43ba48be07344c6fe270b5b8eeacbad7e6e27fc7c575eba89",
    "brazier.glb": "63d6ca96823e48a2f9590c5389132814248331b1dd90f27c8140c33c8e52a209",
    "cart.glb": "e953d9832a0a6e56fc25079fc45c1b2bb664b46ef03229bd641208b320101166",
    "cottage.glb": "78d996e01b6c6b582f1b9b3684e824066323c3efeeaeea5b43054c0d187498fa",
    "crates.glb": "3347e3ab06af13b8640c73bbc50286d6cbc8bbeb02474a1a229efb4c92e1072b",
    "dead_oak.glb": "37f150b2b10b2558b276f76862c2391e2e34ad13a8f567cee79082efaf5c148b",
    "fence.glb": "fe398e88d64066f6ed254f303fb4d6350fbc0345284926079855b2b0e54f9cf1",
    "fence_broken.glb": "e5c880e9a705c52167c0ba600b96f385882bb13193025824c3023bf3745ea01f",
    "hovel.glb": "5923deea5846de4d9134b68cbfc6657ae142957f766f0537eb597df5fc6e3b1d",
    "inn.glb": "dd234beacfbf83f8cd291a3fb5a750c84b272009cd781a0cedba49654646b25b",
    "ruined_wall.glb": "4388014922390848c6992f442b6ab21a03268a882c47bc9dcf5dbc7f77ad9331",
    "rune_flask.glb": "6dcc0ebfec0e8da9b45d7368eeca7b07b541a1c56d71b3f390946b28dc4c6b2e",
    "rust_barrel.glb": "c3ebb0ac9e3899baa650efac07f49f8c2d1c2a36e9cbd4a45030daf2d54635b2",
    "sacks.glb": "2d61075f750dba36730c12038286599be6154c7259a049e970cd60d8f8ed19ab",
    "scarecrow.glb": "310da5f62044f5d53f978f8583a6e378ce47a0f33d5885318b7cdc86f6b902b9",
    "signpost.glb": "c4cf231f1b130acdd6241e48237271f76702896734afdeb06eca3e5637d560b2",
    "slate_rocks.glb": "9c9e2ed8cdc0c07481ba41fc6b8e5d7bfa2fffea31d427c612afe9c858ff9faa",
    "standing_stones.glb": "5a5624dfc9da7a96ca764b7885dbf9e520ac3aa897771ad1263caaa370864384",
    "tombstone.glb": "8b6cf01519ec08264ce1fea9ab1b2b7155a1905420b52cf9e2b1ce4816dd55d6",
    "well.glb": "93d14601c5cc202a205fb490c745b2ea391d4d79b31befab671188871dc74776",
    "woodpile.glb": "d80cb1f99190d744827d5afaf72e01a0d41e4e52ef1762ce7407e8059be2edb2",
}


def test_r269_drops_show_the_new_design_and_stay_as_dark_as_today():
    """At least one item ships a manifest with its drop; how many is asked by R128 and R130."""
    shipped = [vid for vid in D.ITEMS if D.paths(vid)[0].is_file() and D.paths(vid)[2].is_file()]
    assert shipped, f"R269: at least one drop with a manifest expected, 0 found in {D.EQUIPMENT}"
    missing = [D.paths(vid)[1] for vid in shipped if not D.paths(vid)[1].is_file()]
    assert not missing, f"R269: model of a shipped drop missing: {missing[:1]}"
    problems = []
    for vid in shipped:
        problems += D.drop_problems(vid)
        brightest = D.brightest(D.read(D.paths(vid)[2]).textures["base"])
        if brightest > D.ALBEDO_CEILING:
            problems.append(f"{vid}: the drop has a colour of {brightest:.3f}, limit {D.ALBEDO_CEILING}")
    D.report("R269", problems)


def test_r269_the_prop_files_are_unchanged():
    now = {path.name: D.file_hash(path) for path in PROPS.iterdir() if path.is_file()}
    D.report("R269", [f"props/{name}: {'missing' if name not in now else 'new' if name not in PROPS_BEFORE else 'changed'}"
                      f" since 1fbfac0d"
                      for name in sorted(set(now) | set(PROPS_BEFORE)) if now.get(name) != PROPS_BEFORE.get(name)])


run(D.self_check, test_r269_drops_show_the_new_design_and_stay_as_dark_as_today, test_r269_the_prop_files_are_unchanged)
