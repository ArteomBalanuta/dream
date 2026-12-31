"""R041: every body item covers the upper arms (D-26), at rest and in the quick fit poses."""
import _details as d
from _accept import run

REQUIREMENTS = ("R041",)

ITEMS = [f"worn.body.{n}" for n in ("leather-vest", "chain-hauberk", "plate-cuirass", "sorcerer-regalia")]


def every_body_item_covers_the_upper_arms():
    d.require(ITEMS, body=True)
    rig = d.artkit.load_rig()
    body = d.read(d.BODY)
    arms = d.upper_arm_faces(body, list(rig.joints))
    assert len(arms), f"R041: {d.BODY} has no upper arm surface"
    poses = [("rest", None)] + [(name, pose.joints) for name, pose in d.clip_player.fit_poses("quick")]
    assert len(poses) > 1, 'R041: fit_poses("quick") gives no pose'
    skins = [d.soup(body, rig, joints) for _, joints in poses]
    failures = []
    for item in ITEMS:
        asset = d.read(f"{d.EQUIPMENT}/{item}.glb")
        shares = [(d.covered_share(skin, arms, d.soup(asset, rig, joints)), name)
                  for skin, (name, joints) in zip(skins, poses)]
        share, name = min(shares)
        if share < d.ARM_COVER:
            failures.append(f"R041 {item}: covers {share:.1%} of the upper arms in pose {name}, "
                            f"at least {d.ARM_COVER:.0%} wanted")
    assert not failures, "\n".join(failures)


run(d.self_check, every_body_item_covers_the_upper_arms)
