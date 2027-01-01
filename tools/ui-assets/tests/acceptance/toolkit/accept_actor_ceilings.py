"""The byte ceilings of the villagers, the hound and the skeleton are new numbers, and refuse a file above them.

check_actors.py runs in a temporary copy of the repository, where the actor files and the generators' output are
padded to the size in question; see _limits_copy.py for what counts as a refusal.
"""
from pathlib import Path

from _accept import run
from _limits_copy import ACTOR_ABSURD, acted, actors, refused_actors, room

REQUIREMENTS = ("R217",)


def r217_each_actor_has_a_new_ceiling_that_refuses_a_file_above_it():
    ceilings = actors()
    absurd = refused_actors({name: ACTOR_ABSURD for name in ceilings})
    assert absurd == set(ceilings), (f"check_actors.py lets {ACTOR_ABSURD} bytes pass for "
                                   f"{sorted(set(ceilings) - absurd)}{acted()}")
    # A ceiling is still the old one when a file of exactly that size passes and 4 bytes more are refused. A file
    # that is already larger than the old ceiling and passes shows a new one by itself.
    small = {name: old for name, old in ceilings.items() if room(name) <= old}
    if not small:
        return
    at = refused_actors(small)
    above = refused_actors({name: old + 4 for name, old in small.items()})
    same = sorted(f"{Path(name).stem} {small[name]}" for name in above - at)
    assert not same, f"check_actors.py still has the old byte ceilings: {', '.join(same)}{acted()}"


run(r217_each_actor_has_a_new_ceiling_that_refuses_a_file_above_it)
