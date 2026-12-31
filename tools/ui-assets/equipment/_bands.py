"""The clearance table: distances from the body in rig units, along its normal in the rest pose.

A Band is (inner, outer). `_T` values are places along a bone, 0 at its joint and 1 at the next; `_X` values are shares
of the x of the upper-arm joint. A pair of those gives the two ends of a range.
"""
from typing import NamedTuple


class Band(NamedTuple):
    inner: float
    outer: float


# between layers that overlap, and what a measured distance may miss by
LAYER_GAP = .004
TOLERANCE = .002

# head
HEAD = Band(.012, .075)
HEAD_CREST_HALF_WIDTH = .26          # a crest may leave the band above the brow
HEAD_CREST_HEIGHT = .55              # above the skull
HEAD_CREST_Z = (-.32, .24)
HEAD_BRIM = .12                      # the brim of head.iron-helm, beyond the skull

# neck
BODY_COLLAR = Band(.008, .036)
BODY_COLLAR_END_T = .55
HEAD_SKIRT_TOP = .050
HEAD_SKIRT_EDGE = Band(.080, .110)   # its lower edge
HEAD_SKIRT_END_T = (.10, .30)
BACK_COLLAR = Band(.120, .200)
BACK_COLLAR_OPEN_DEGREES = 140       # open over the front

# shoulder
BODY_SLEEVE = Band(.008, .022)
PAULDRON = Band(.024, .120)
PAULDRON_INNER = .070                # its outer limit over PAULDRON_INNER_X
PAULDRON_INNER_X = (.60, .72)
BACK_YOKE = Band(.080, .175)         # lies between the pauldrons
BACK_YOKE_X = .72

# chest and back
BODY_CHEST = Band(.008, .075)
BODY_KEEL = .095                     # a front keel
BODY_BACK = Band(.008, .070)
BACK_PIECE_MIN = .080

# waist and upper thigh
LEGS_WAIST = Band(.008, .016)        # up to the spine joint
BODY_WAIST = Band(.020, .120)
BODY_WAIST_BELOW_HIP = .10           # at least this far below the hip joint
THIGH_UPPER_T = .55
LEGS_THIGH = Band(.008, .034)
BODY_SKIRT = Band(.042, .130)
BODY_SKIRT_END_T = .55
BODY_TABARD_END_T = .95
BACK_CLOTH_MIN = .140

# lower thigh and knee
LEGS_HOSE = Band(.008, .020)
LEGS_PLATE = Band(.026, .100)

# arm and hand
UPPER_ARM_LOWEST = .15               # the share of the upper arm, above the elbow, that the next two hold for
BODY_ARM_PLATE = Band(.024, .034)
HANDS_PLATE = Band(.040, .085)
BODY_SLEEVE_END_T = .45
HANDS_CUFF_FROM_T = .30
HANDS_CUFF = Band(.030, .085)
HANDS_CUFF_LOW_INNER = .008          # below BODY_SLEEVE_END_T a cuff may start here
HANDS_HAND = Band(.004, .030)
HANDS_GRIP_SIDE_MAX = .008

# shin, ankle and foot
LEGS_HOSE_END_T = .86                # at least this far
FEET_SHAFT = Band(.024, .036)
FEET_SHAFT_TURNED_MAX = .046         # where its top is turned down or a tongue lies on it
FEET_SHAFT_TOP_T = (.55, .70)
LEGS_GREAVE = Band(.042, .085)
LEGS_GREAVE_END_T = (.86, .93)
FEET_FOOT = Band(.008, .070)
SOLE_TOLERANCE = .003                # the sole stands on y = 0

# around the wisp and the shield arm
WISP_CLEAR = .10                     # of the companion socket, for head, body and back
SHIELD_ARM_CLEAR = .100              # the back of a shield and its straps, from the forearm
