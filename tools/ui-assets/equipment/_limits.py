"""The limits that the equipment checks hold items to. A pair is (lowest, highest) unless its line says more."""

# the two plain items: the rules on form and paint do not bind them
SAMPLES = ("held.weapon.sword", "worn.body.plate-cuirass")

# manifests and files
BYTES_BODY = 800_000
BYTES_OTHER = 500_000
BYTES_TOGETHER = 30_000_000
MANIFEST_BYTES = 16_000
LENGTH_TOLERANCE = .02               # share of the length of HeldItemScale
MAX_DRAWS = 2
MAX_VERTICES = 40_000

# fit and surfaces
FIT_TOLERANCE = .002
GRIP_RADIUS = (.022, .030)
OPEN_EDGES = 0
MAX_WEIGHTS = 4
WEIGHT_SUM_TOLERANCE = .01
EDGE_THICKNESS = (.010, .016)        # of edges that are worn and seen

# clipping: shares of the figure's pixels, drawn at SUPERSAMPLE times the real size
SHOW_THROUGH = .005
SHOW_THROUGH_GOAL = .002             # reported, not held
CROSSINGS = .0015
CROSSING_DEPTH = .004
PATCH_PIXELS = 2                     # no patch of either is larger, at real size
DISTORTION = ((60, .04), (115, .125))  # (up to this bend in degrees, 99th percentile of the change of edge length)
SUPERSAMPLE = 4

# forms
FLAT_PATCH = .12                     # share of a plate's area
OUTLINE_DIFFERENCE = .12             # between two items of a slot, at least
LAMES = 3
LAME_OVERLAP = .012
RIM_SHARE = .80                      # of the edges that can be seen
BLADE_TIP_WIDTH = .60                # width at the second place of BLADE_TIP_AT, of the width at the first, at most
BLADE_TIP_AT = (.10, .90)
BLADE_EDGE = .004
FULLER_DEPTH = .003
AXE_ARC = .12                        # rise of the bit's arc over its chord, at least
BOW_THINNING = .40
SHIELD_RISE = .06                    # of its width, at least
SHIELD_RIM = .010
TAPER_EXEMPT = ("held.weapon.iron-blade",)

# sets
SET_OUTLINE_SHARED = .88
PIXELS_PER_UNIT = 40
PLATE_SET_TRIANGLES = (9000, 13000)  # the five pieces without the back piece
SET_TRIANGLES = 13_000

# plates and triangles of an item
PLATES = (2, 24)
WISP_PLATES = (2, 6)
TRIANGLES_MIN = 300
TRIANGLES = {"MainHand": 1500, "OffHand": 1200, "Head": 2000, "Body": 4500, "Hands": 2400, "Feet": 1900,
             "Legs": 2200, "Back": 1800, "Companion": 600}

# drops
DROP_TRIANGLES = 1200
DROP_BYTES = 90_000
DROP_BYTES_TOGETHER = 3_000_000
DROP_PIXELS = 128
DROP_DENSITY = .5                    # of the item's plates, at most
DROP_SIZE_TOLERANCE = .15            # of the longest side that the item shows today
DROP_RADIUS = .7
DROP_HEIGHT = .45
DROP_SATURATION_P95 = .80
DROP_CHROME = (.60, .002)            # (value above this, share of texels at most)
DROP_VALUE_P99 = (.10, .40)
DROP_VALUE_MEAN = (.05, .28)

# interface and icons
UI_BYTES = 22_000_000
ICON_P99 = (.30, .58)
ICON_P999 = .62
ICON_SATURATION_P90 = .75
ICON_GRADE_CEILING = .54

# textures
TEXTURE_PIXELS = 256
TEXTURE_PIXELS_BODY = 512            # for a body item that misses TEXELS_PER_UNIT at TEXTURE_PIXELS
TEXTURE_PIXELS_WISP = 128
TEXELS_PER_UNIT = 48                 # on surfaces that can be seen, at least

# colour and paint
ALBEDO_CEILING = .42
DROP_ALBEDO = .40
ALBEDO_PERCENTILE = 99.9
ALBEDO_MEAN_MIN = .03
GLOW_ABOVE = .2
GLOW_SHARE = .02                     # of a worn item's surface
PLATE_VALUE_SPREAD = .18             # around the material table
PLATE_MEAN_TOLERANCE = .25
ROUGHNESS_SPREAD = .10
GOLD_SHARE = .12
GOLD_SHARE_OF = {"worn.head.sorcerer-crown": .42, "held.gear.ward-lantern": .88}
GOLD_BONE_UP = .05
TRIM_SHARE = (.05, .25)              # of the surface with a trim of TRIM_TEXEL or more
TRIM_TOLERANCE = .03
TRIM_TEXEL = .5
SLOT_LAB = 8                         # two items of a slot differ by this or by what they differ by today

# the gates
ART_SECONDS = 180
PART_SECONDS = 900

# Today's part models as the game tints them: (mean colour, colour of the parts that take the accent most), weighted by
# the surface of each part's box. Computed once from WeaponMeshCatalog, ArmourMeshCatalog, EquipmentTintCatalog and
# EquipmentSurface; the old models do not change.
TODAY_COLOURS = {
    "held.gear.ward-lantern": ((0.236, 0.123, 0.119), (0.245, 0.124, 0.118)),
    "held.shield.buckler": ((0.159, 0.130, 0.117), (0.320, 0.230, 0.090)),
    "held.shield.kite": ((0.194, 0.142, 0.103), (0.147, 0.061, 0.037)),
    "held.shield.tower": ((0.143, 0.119, 0.114), (0.182, 0.119, 0.073)),
    "held.tool.blade": ((0.264, 0.253, 0.252), (0.320, 0.230, 0.090)),
    "held.tool.builder": ((0.232, 0.198, 0.182), (0.130, 0.080, 0.060)),
    "held.tool.lantern": ((0.151, 0.100, 0.083), (0.252, 0.086, 0.023)),
    "held.tool.maul": ((0.200, 0.182, 0.182), (0.130, 0.080, 0.060)),
    "held.tool.torch": ((0.174, 0.101, 0.063), (0.252, 0.086, 0.023)),
    "held.weapon.axe": ((0.209, 0.200, 0.190), (0.117, 0.080, 0.055)),
    "held.weapon.bone-staff": ((0.302, 0.241, 0.245), (0.092, 0.040, 0.184)),
    "held.weapon.bow": ((0.206, 0.159, 0.093), (0.230, 0.225, 0.072)),
    "held.weapon.dagger": ((0.239, 0.230, 0.234), (0.130, 0.080, 0.060)),
    "held.weapon.greatsword": ((0.202, 0.203, 0.223), (0.186, 0.143, 0.079)),
    "held.weapon.hammer": ((0.177, 0.163, 0.172), (0.113, 0.075, 0.063)),
    "held.weapon.hand-axe": ((0.211, 0.188, 0.183), (0.130, 0.080, 0.060)),
    "held.weapon.iron-blade": ((0.225, 0.236, 0.242), (0.117, 0.080, 0.055)),
    "held.weapon.mace": ((0.210, 0.199, 0.175), (0.230, 0.225, 0.072)),
    "held.weapon.short-bow": ((0.234, 0.172, 0.119), (0.130, 0.080, 0.060)),
    "held.weapon.short-sword": ((0.247, 0.252, 0.224), (0.230, 0.225, 0.072)),
    "held.weapon.spear": ((0.188, 0.155, 0.127), (0.144, 0.054, 0.036)),
    "held.weapon.staff": ((0.147, 0.095, 0.102), (0.092, 0.040, 0.184)),
    "held.weapon.sword": ((0.226, 0.232, 0.209), (0.230, 0.225, 0.072)),
    "worn.back.gossamer-wings": ((0.107, 0.072, 0.164), (0.087, 0.042, 0.170)),
    "worn.back.grave-mantle": ((0.104, 0.078, 0.130), (0.093, 0.068, 0.123)),
    "worn.back.hooded-cloak": ((0.109, 0.142, 0.110), (0.105, 0.139, 0.107)),
    "worn.back.sorcerer-mantle": ((0.089, 0.062, 0.142), (0.085, 0.058, 0.138)),
    "worn.back.travel-cloak": ((0.147, 0.138, 0.129), (0.146, 0.141, 0.133)),
    "worn.body.chain-hauberk": ((0.113, 0.119, 0.129), (0.050, 0.076, 0.080)),
    "worn.body.leather-vest": ((0.162, 0.119, 0.090), (0.200, 0.173, 0.127)),
    "worn.body.plate-cuirass": ((0.170, 0.177, 0.201), (0.200, 0.168, 0.088)),
    "worn.body.sorcerer-regalia": ((0.142, 0.079, 0.173), (0.142, 0.079, 0.173)),
    "worn.companion.ember-wisp": ((0.219, 0.092, 0.044), (0.252, 0.086, 0.023)),
    "worn.feet.iron-boots": ((0.137, 0.139, 0.132), (0.230, 0.225, 0.072)),
    "worn.feet.leather-boots": ((0.158, 0.125, 0.109), (0.175, 0.164, 0.143)),
    "worn.feet.plate-sabatons": ((0.134, 0.139, 0.161), (0.211, 0.189, 0.095)),
    "worn.feet.sorcerer-sabatons": ((0.141, 0.080, 0.175), (0.140, 0.078, 0.174)),
    "worn.hands.iron-gauntlets": ((0.147, 0.154, 0.151), (0.230, 0.225, 0.072)),
    "worn.hands.leather-gloves": ((0.157, 0.124, 0.106), (0.138, 0.135, 0.131)),
    "worn.hands.plate-gauntlets": ((0.177, 0.185, 0.210), (0.211, 0.189, 0.095)),
    "worn.hands.sorcerer-gauntlets": ((0.224, 0.120, 0.136), (0.223, 0.118, 0.133)),
    "worn.head.greathelm": ((0.148, 0.151, 0.178), (0.157, 0.091, 0.062)),
    "worn.head.iron-helm": ((0.131, 0.139, 0.141), (0.123, 0.136, 0.077)),
    "worn.head.leather-cap": ((0.140, 0.098, 0.077), (0.151, 0.137, 0.117)),
    "worn.head.sorcerer-crown": ((0.188, 0.102, 0.146), (0.191, 0.102, 0.149)),
    "worn.legs.chain-chausses": ((0.132, 0.139, 0.136), (0.189, 0.200, 0.089)),
    "worn.legs.leather-leggings": ((0.123, 0.087, 0.078), (0.070, 0.078, 0.100)),
    "worn.legs.plate-greaves": ((0.137, 0.140, 0.158), (0.211, 0.189, 0.095)),
    "worn.legs.plated-leggings": ((0.112, 0.123, 0.121), (0.085, 0.105, 0.078)),
    "worn.legs.sorcerer-greaves": ((0.120, 0.074, 0.159), (0.118, 0.070, 0.156)),
}
