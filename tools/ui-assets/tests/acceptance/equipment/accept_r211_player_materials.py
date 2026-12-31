"""R211: the limit of 2 materials on the player is changed on purpose to one primitive, and a check can fail on it."""
import _numbers as n
from _accept import run

REQUIREMENTS = ("R211",)

PLAYER = "dream/animations/players/human.glb"
MAX_PRIMITIVES = 1    # actor_asset.json, kinds.body.maxPrimitives
FOLDERS = (n.FIGURE, n.EQUIPMENT)    # the gate judges the player's model, wherever its check lies


def _player(change=None):
    return lambda root: n.edit_glb(root, PLAYER, change)


def the_material_limit_of_the_player_has_a_new_number_that_can_fail():
    n.Judged(n.missing_checks(n.ROOT, FOLDERS) + n.missing_files(PLAYER)).report("R211")
    cases = [n.Case(f"human.glb with {parts} primitives and materials (at most {MAX_PRIMITIVES})",
                    _player(lambda glb, parts=parts: n.split_primitives(glb, parts)), True,
                    r"primitive|material", ("human",))
             for parts in (2, 3)]
    n.judge(cases, _player(), (n.OLD_CHAR,)).report("R211")


run(n.self_check, the_material_limit_of_the_player_has_a_new_number_that_can_fail)
