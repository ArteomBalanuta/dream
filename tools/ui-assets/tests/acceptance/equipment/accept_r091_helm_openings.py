"""R091: every helm has a face opening or a visor (spec 3.1).

R093 leaves open whether the leather cap and the sorcerer crown are helms under that rule. Until it is answered
the iron helm and the greathelm are judged, and the cap and the crown are only required to exist.
"""
import numpy as np

import _surfaces as surfaces
from _accept import run

REQUIREMENTS = ("R091", "R093")

HELMS = ("worn.head.iron-helm", "worn.head.greathelm")
# The face, from the rig: the head joint stands at 2.25, the crown at 2.6805, the eyes about midway.
FACE_X = np.arange(-0.08, 0.0801, 0.005)
FACE_Y = np.arange(2.30, 2.5001, 0.005)
# Chosen: half a pixel row of a face 8 px high, the thinnest eye slit that shows.
MIN_OPENING = 0.08
# Chosen: a visor stands a whole pixel from the shell around it, and its edge crosses half the face.
VISOR_STEP = 0.025
MIN_EDGE_SHARE = 0.5


def the_two_helms_have_a_face_opening_or_a_visor():
    surfaces.require("R091", HELMS, body=True)
    head = surfaces.body()
    problems = []
    for item in HELMS:
        helm = surfaces.model(item)
        opening = surfaces.face_opening(helm, head, FACE_X, FACE_Y)
        edge = surfaces.steps_across(helm, FACE_X, FACE_Y, VISOR_STEP)
        if opening < MIN_OPENING and edge < MIN_EDGE_SHARE:
            problems.append(f"{item}: {opening:.0%} of the face shows (at least {MIN_OPENING:.0%}), and no visor: "
                            f"a step of {VISOR_STEP} crosses {edge:.0%} of the face (at least {MIN_EDGE_SHARE:.0%})")
    surfaces.report("R091", problems)


def all_four_head_items_exist():
    heads = surfaces.WORN["Head"]
    assert len(heads) == 4, f"R093: 4 head items expected, {len(heads)} listed"
    surfaces.require("R093", heads)


run(surfaces.self_check, the_two_helms_have_a_face_opening_or_a_visor, all_four_head_items_exist)
