"""R210: the gate that refused a skin on the player is changed on purpose: the skin is now required, with at most
64 joints, and a check can fail on it."""
from pathlib import Path

import _numbers as n
from _accept import run

REQUIREMENTS = ("R210",)

PLAYER = "dream/animations/players/human.glb"
JOINTS = 65    # one over limits.joints of actor_asset.json
FOLDERS = (n.FIGURE, n.EQUIPMENT)    # the gate judges the player's model, wherever its check lies


def _player(change=None):
    return lambda root: n.edit_glb(root, PLAYER, change)


def the_skin_gate_of_the_player_is_turned_round_and_can_fail():
    n.Judged(n.missing_checks(n.ROOT, FOLDERS) + n.missing_files(PLAYER)).report("R210")
    cases = [n.Case("human.glb without a skin", _player(n.drop_skin), True, r"skin|joint", ("human",)),
             n.Case(f"human.glb with {JOINTS} joints", _player(lambda glb: n.grow_joints(glb, JOINTS)), True,
                    r"joint", ("human",))]
    # "with its skin passes": judge() fails a new check that refuses the untouched player
    n.judge(cases, _player(), (n.OLD_CHAR,)).report("R210")


run(n.self_check, the_skin_gate_of_the_player_is_turned_round_and_can_fail)
