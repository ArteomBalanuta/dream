"""Three wolves on one skeleton: the grey wolf (lean, pale mane like a wedge), the dire wolf (a hump of muscle and fur,
bone breaking through), the ashen prowler (starved, charcoal under ash, a burning crest).

The models carry no movements: the game's wolf clips move the nodes of the same names. The tail joints stand up in
every movement; the tail here HANGS and is bound to Tail1-3 only.
"""
import math

import numpy as np

from enemies import _atlas
from enemies._form import Flesh, blade, curve, fbm, mix, noise, smoothstep, soft, solid, strands, tube, vec
from enemies._rig import unit
from enemies._skins import DEEP, OLD, shaft

AUTHORED = 3.191
HEIGHT = 0.6
LEAVE_OUT = ("Cube",)          # an emptied mesh node that the clip file still holds
JOINTS = ("Back", "Torso", "Torso2", "Torso3", "Neck1", "Neck2", "Neck3", "Head", "Tail1", "Tail2", "Tail3",
          *(f"{part}.{side}" for side in ("L", "R")
            for part in ("FrontShoulder", "FrontUpperLeg", "FrontLowerLeg", "FF", "BackLeg", "BackUpperLeg",
                         "BackLowerLeg", "FFB")))
NAMES = dict(grey="greywolf", dire="direwolf", ash="ashen-prowler")
AMBER = vec(1.0, 0.5, 0.05)
EMBER = vec(1.0, 0.27, 0.035)
HOT = vec(1.0, 0.56, 0.16)
# width, hump, neck, head and leg are factors of the build; ear is (length, width, torn); lean: starved
KIND = dict(
    grey=dict(back=vec(0.04, 0.037, 0.034), flank=vec(0.3, 0.282, 0.252), pale=vec(0.4, 0.376, 0.332),
              leg=vec(0.3, 0.276, 0.24), tip=vec(0.4, 0.385, 0.35), eye=AMBER, width=0.9, hump=0.0, neck=0.92,
              head=1.02, legs=0.94, ear=(0.088, 0.046, 0), lean=0.0),
    dire=dict(back=vec(0.03, 0.027, 0.03), flank=vec(0.07, 0.06, 0.06), pale=vec(0.15, 0.122, 0.1),
              leg=vec(0.046, 0.038, 0.037), tip=vec(0.3, 0.28, 0.262), eye=AMBER, width=1.16, hump=1.6, neck=1.26,
              head=1.13, legs=1.24, ear=(0.04, 0.038, 0), lean=0.0),
    ash=dict(back=vec(0.36, 0.345, 0.335), flank=vec(0.11, 0.098, 0.096), pale=vec(0.04, 0.033, 0.033),
             leg=vec(0.03, 0.025, 0.026), tip=vec(0.4, 0.388, 0.376), eye=EMBER * 1.0, width=0.78, hump=0.15,
             neck=0.74, head=0.95, legs=0.8, ear=(0.158, 0.044, 1), lean=1.0))
AXIS = [(0, 0.345, -0.185), (0, 0.33, -0.13), (0, 0.322, -0.04), (0, 0.318, 0.05), (0, 0.33, 0.14),
        (0, 0.362, 0.205), (0, 0.398, 0.265), (0, 0.43, 0.32)]
TAILS = dict(
    grey=[(0, 0.345, -0.18), (0, 0.35, -0.262), (0, 0.334, -0.385), (0, 0.3, -0.5)],       # a brush streaming out
    dire=[(0, 0.335, -0.17), (0, 0.3, -0.205), (0, 0.255, -0.225), (0, 0.215, -0.232)],    # a stump, lost in the fur
    ash=[(0, 0.345, -0.18), (0, 0.318, -0.225), (0, 0.262, -0.262), (0, 0.205, -0.282)])   # burnt short
TAIL_FLOW = dict(grey=(0, -0.22, -1), dire=(0, -1, -0.45), ash=(0, -1, -0.75))
EYE_SIZE = dict(ash=1.25, grey=1.45, dire=1.25)
EYE_AFTERGLOW = dict(grey=0.52, dire=0.36, ash=0.24)


class Wolf:
    """One wolf's forms, made on building it. Its random generator is used in the order the forms are made."""

    def __init__(self, rig, kind):
        self.rig = rig
        self.kind = kind
        self.look = KIND[kind]
        self.tail = TAILS[kind]
        self.random = np.random.default_rng(len(kind) * 7)
        self.flesh = Flesh(rig, 0.022)
        self.head_centre = vec(0, 0.44 - 0.012 * self.look["hump"], 0.358)
        self.forms = []
        self._body()
        self._face()
        self._fur()

    # coat ---------------------------------------------------------------------------------------------

    def flow(self, points):
        """The way the fur lies."""
        leg = smoothstep(0.25, 0.17, points[:, 1])
        tail = (smoothstep(-0.18, -0.21, points[:, 2]) * smoothstep(0.13, 0.16, points[:, 1])
                * (np.abs(points[:, 0]) < 0.045))
        head = smoothstep(0.33, 0.36, points[:, 2])
        d = np.stack([0 * leg, -0.3 * (1 - head) + 0.1 * head, -np.ones(len(points))], 1)
        d = mix(d, vec(0, -1, -0.15), leg)
        return unit(mix(d, vec(*TAIL_FLOW[self.kind]), tail))

    def zone(self, points, normals):
        """Colour of the coat by place: dark saddle, flank, pale belly and face, legs."""
        look = self.look
        blot = fbm(points * vec(1, 1, 0.45), 24, 1)
        height = (points[:, 1] - 0.3 - 0.55 * np.clip(points[:, 2] - 0.15, 0, 0.2)) / 0.13
        colour = mix(look["pale"], look["flank"], smoothstep(-0.55, 0.0, height + (blot - 0.5) * 0.7))
        colour = mix(colour, look["back"], smoothstep(0.25, 0.72, height + (blot - 0.5) * 0.9))
        colour = mix(colour, look["leg"], smoothstep(0.235, 0.17, points[:, 1]))
        colour = mix(colour, look["back"], smoothstep(0.055, 0.02, points[:, 1]) * 0.45 * (self.kind != "ash"))
        if self.kind == "grey":
            saddle = (smoothstep(-0.19, -0.23, points[:, 2]) * (np.abs(points[:, 0]) < 0.045)
                      * (points[:, 1] > 0.24) * 0.85)
            colour = mix(colour, look["back"] * 1.8, saddle)
        q = points - self.head_centre
        face = q[:, 1] + 0.3 * q[:, 2] - 0.01
        on_head = smoothstep(-0.03, -0.005, q[:, 2]) * smoothstep(-0.07, -0.05, q[:, 1])
        if self.kind == "ash":
            mask = mix(look["pale"], look["back"], smoothstep(0.0, 0.026, face))
        else:
            mask = mix(look["pale"], look["flank"], smoothstep(0.0, 0.02, face))
            mask = mix(mask, look["back"], smoothstep(0.016, 0.034, face - 0.5 * np.abs(q[:, 0])) * 0.9)
        colour = mix(colour, mask, on_head)
        nose = smoothstep(0.086, 0.092, q[:, 2] / look["head"]) * smoothstep(-0.04, -0.03, q[:, 1])
        return mix(colour, vec(0.018, 0.016, 0.017), nose)

    def coat(self, texel):
        """The paint of the body."""
        position, normal = texel.position, texel.normal
        ridge = texel.ridge(0.006)
        d = self.flow(position)
        d = unit(d - normal * (d * normal).sum(1, keepdims=True))
        fine = strands(position, d, 340, 1, 0.045, 9)
        middle = strands(position, d, 170, 2, 0.07, 13)
        coarse = strands(position, d, 85, 3, 0.09, 11)
        moved = position + normal * 0 - d * (0.03 * (coarse - 0.5))[:, None]
        colour = self.zone(moved, normal)
        tuft = smoothstep(0.36, 0.64, middle * 0.6 + coarse * 0.4)
        colour = colour * (0.5 + 0.36 * tuft + 0.42 * smoothstep(0.25, 0.75, fine))[:, None]
        tips = (smoothstep(0.56, 0.74, fine * 0.5 + middle * 0.5) * 0.25
                * smoothstep(0.1, 0.16, position[:, 1]))
        colour = mix(colour, self.look["tip"], tips)
        colour = mix(colour, colour * 0.3, smoothstep(-0.02, -0.36, ridge))
        painted = dict(c=colour, r=0.84 - 0.1 * tuft, m=0.0)
        if self.kind == "ash":
            self._burnt(painted, position, colour)
        if self.kind == "dire":
            ahead = position[:, 2] - self.head_centre[2]
            scar = (smoothstep(0.0035, 0.001, np.abs(position[:, 0] + 0.35 * (position[:, 1] - 0.44) - 0.012))
                    * smoothstep(0.005, 0.02, ahead) * smoothstep(0.09, 0.07, ahead) * (position[:, 0] > 0))
            painted["c"] = mix(painted["c"], vec(0.34, 0.25, 0.21), scar)
        return painted

    def _burnt(self, painted, position, colour):
        """Burnt skin: cracks that glow from within, brightest along the flank and up the legs."""
        wobble = np.stack([noise(position, 60, 31 + i) for i in range(3)], 1)
        veins = np.abs(fbm(position + 0.012 * wobble, 18, 11, 2) - 0.5)
        _, y, z = position.T
        flank = smoothstep(0.4, 0.34, y) * smoothstep(0.2, 0.27, y) * smoothstep(0.24, 0.16, z)
        legs = 0.75 * smoothstep(0.17, 0.05, y)
        chest = 0.7 * smoothstep(0.19, 0.26, z) * smoothstep(0.38, 0.33, y)
        where = np.clip(flank + legs + chest, 0, 1) * smoothstep(0.38, 0.62, noise(position, 11, 12) + 0.08)
        glow = (smoothstep(0.036 + 0.016 * noise(position, 17, 14), 0.004, veins) * where
                * (0.55 + 0.6 * noise(position, 31, 15)))
        painted["c"] = mix(colour, vec(0.012, 0.009, 0.009), smoothstep(0.12, 0.03, veins) * where * 0.8)
        painted["glow"] = mix(EMBER, HOT, smoothstep(0.7, 1, glow)) * glow[:, None]

    # body ---------------------------------------------------------------------------------------------

    def _head_place(self, x, y, z):
        return self.head_centre + vec(x, y, z) * self.look["head"]

    def _trunk(self):
        add = self.flesh.add
        w, hump, neck = self.look["width"], self.look["hump"], self.look["neck"]
        waist = 1 - 0.22 * self.look["lean"] - 0.12 * (self.kind == "grey")
        add("Back", (0, 0.318, -0.15), (0, 0.322, -0.09), 0.057 * w, 0.056 * w * waist)
        add("Torso", (0, 0.324, -0.09), (0, 0.326, -0.01), 0.052 * w * waist, 0.05 * w * waist)
        add("Torso2", (0, 0.326, -0.01), (0, 0.318, 0.08), 0.05 * w * waist, 0.072 * w, flat=0.88)
        add("Torso3", (0, 0.316, 0.09), (0, 0.318, 0.175), 0.078 * w, 0.08 * w, flat=0.86)
        add("Torso3", (0, 0.372, 0.1), (0, 0.385, 0.185), 0.04 + 0.018 * hump, 0.046 + 0.014 * hump)
        add("Torso3", (0, 0.28, 0.18), (0, 0.33, 0.235), 0.046 * w, 0.056 * w)
        if hump > 0.5:
            add("Torso3", (0, 0.395, 0.115), (0, 0.402, 0.17), 0.046, 0.052)
            add("Torso2", (0, 0.36, 0.03), (0, 0.385, 0.1), 0.04, 0.05)
        add("Neck1", (0, 0.365, 0.2), (0, 0.393, 0.258), 0.064 * neck, 0.058 * neck)
        add("Neck2", (0, 0.393, 0.258), (0, 0.418, 0.3), 0.058 * neck, 0.05 * neck)
        add("Neck3", (0, 0.418, 0.3), (0, 0.436, 0.335), 0.05 * neck, 0.044 * (1 + (neck - 1) * 0.6))

    def _skull(self):
        size = self.look["head"]
        h = self._head_place

        def add(start, end, start_radius, end_radius, **shape):
            self.flesh.add("Head", h(*start), h(*end), start_radius * size, end_radius * size, **shape)

        # skull, crown, muzzle, nose, lower jaw
        add((0, 0.002, -0.02), (0, -0.002, 0.006), 0.0395, 0.037, blend=0.014)
        add((0, 0.024, -0.018), (0, 0.024, 0.004), 0.015, 0.014, blend=0.014)
        add((0, -0.01, 0.016), (0, -0.021, 0.07), 0.026, 0.0178, blend=0.01)
        add((0, -0.01, 0.03), (0, -0.014, 0.07), 0.013, 0.011, blend=0.01)
        add((0, -0.016, 0.07), (0, -0.0185, 0.086), 0.015, 0.0118, blend=0.006)
        add((0, -0.036, 0.01), (0, -0.053, 0.068), 0.018, 0.0108, blend=0.006)
        for k in (1, -1):                               # cheek, brow, lip
            add((0.022 * k, -0.016, -0.014), (0.018 * k, -0.018, 0.016), 0.0215, 0.014, blend=0.012)
            add((0.011 * k, 0.024, 0.004), (0.0255 * k, 0.0155, 0.03), 0.0115, 0.008, blend=0.008)
            add((0.011 * k, -0.026, 0.034), (0.0085 * k, -0.029, 0.076), 0.0115, 0.0092, blend=0.007)
            # eye, the gape of the mouth
            self.flesh.cut(h(0.026 * k, 0.006, 0.0375), h(0.017 * k, 0.0045, 0.026), 0.0078 * size, 0.0045 * size,
                           0.003)
            self.flesh.cut(h(0.025 * k, -0.04, 0.072), h(0.021 * k, -0.036, 0.03), 0.006 * size, 0.0035 * size,
                           0.003)

    def _front_leg(self, side, k):
        add = self.flesh.add
        w, hump, lg = self.look["width"], self.look["hump"], self.look["legs"]
        x = 0.056 * k * (1 + (w - 1) * 0.8)
        upper, lower = f"FrontUpperLeg.{side}", f"FrontLowerLeg.{side}"
        shoulder, foot = f"FrontShoulder.{side}", f"FF.{side}"
        add(shoulder, (0.034 * k * w, 0.378 + 0.012 * hump, 0.15), (x * 0.98, 0.275, 0.2), 0.038 * lg, 0.038 * lg,
            flat=0.72, blend=0.016)
        add(shoulder, (0.04 * k * w, 0.352, 0.118), (x * 1.0, 0.262, 0.168), 0.032 * lg, 0.03 * lg, flat=0.75,
            blend=0.014)
        add(upper, (x * 0.98, 0.275, 0.195), (x, 0.203, 0.157), 0.035 * lg, 0.0215 * lg, blend=0.012)
        add(upper, (x, 0.215, 0.142), (x, 0.198, 0.136), 0.0125 * lg, 0.009 * lg, blend=0.008)
        add(lower, (x, 0.203, 0.157), (x, 0.13, 0.18), 0.021 * lg, 0.015 * lg, blend=0.01)
        add(lower, (x, 0.13, 0.18), (x, 0.062, 0.194), 0.0148 * lg, 0.0118 * lg, blend=0.008)
        add(foot, (x, 0.048, 0.197), (x, 0.026, 0.209), 0.0132 * lg, 0.0155 * lg, blend=0.01)
        for i in range(4):
            a = (i - 1.5) * lg
            add(foot, (x + a * 0.0072, 0.0205, 0.212), (x + a * 0.0095, 0.0125, 0.238 - 0.003 * abs(a)), 0.009 * lg,
                0.0084 * lg, blend=0.004)

    def _hind_leg(self, side, k):
        add = self.flesh.add
        w, lg = self.look["width"], self.look["legs"]
        x = 0.07 * k * (1 + (w - 1) * 0.5)
        thigh, upper, lower = f"BackLeg.{side}", f"BackUpperLeg.{side}", f"BackLowerLeg.{side}"
        foot = f"FFB.{side}"
        add(thigh, (x * 0.62, 0.322, -0.13), (x * 0.95, 0.262, -0.085), 0.05 * lg, 0.047 * lg, flat=0.7, blend=0.02)
        add(thigh, (x * 0.95, 0.266, -0.088), (x, 0.222, -0.066), 0.047 * lg, 0.03 * lg, blend=0.014)
        add(upper, (x, 0.222, -0.066), (x, 0.165, -0.142), 0.029 * lg, 0.0205 * lg, blend=0.01)
        add(upper, (x, 0.165, -0.142), (x, 0.113, -0.222), 0.019 * lg, 0.012 * lg, blend=0.008)
        add(upper, (x, 0.2, -0.12), (x, 0.122, -0.232), 0.013 * lg, 0.007, blend=0.01)
        add(lower, (x, 0.12, -0.234), (x, 0.108, -0.232), 0.0095 * lg, 0.0095 * lg, blend=0.006)
        add(lower, (x, 0.108, -0.221), (x, 0.045, -0.192), 0.013 * lg, 0.0118 * lg, blend=0.007)
        add(foot, (x, 0.036, -0.19), (x, 0.021, -0.176), 0.013 * lg, 0.014 * lg, blend=0.009)
        for i in range(4):
            a = (i - 1.5) * lg
            add(foot, (x + a * 0.0068, 0.019, -0.176), (x + a * 0.009, 0.012, -0.15 - 0.003 * abs(a)), 0.0086 * lg,
                0.008 * lg, blend=0.004)

    def _starved(self, k):
        """Ribs and hip stand out."""
        for z in (-0.005, 0.025, 0.055, 0.085, 0.115, 0.145):
            angles = np.radians([30, 70, 110, 140])
            arc = [vec(k * np.interp(z, [0, 0.1], [0.05, 0.068]) * math.sin(t),
                       0.322 + np.interp(z, [0, 0.1], [0.045, 0.068]) * math.cos(t), z - 0.02 * t / np.pi)
                   for t in angles]
            for start, end in zip(arc, arc[1:]):
                self.flesh.add("Torso3" if z > 0.08 else "Torso2", start, end, 0.0068, 0.0068, blend=0.013)
        self.flesh.add("Back", (0.03 * k, 0.372, -0.1), (0.042 * k, 0.36, -0.15), 0.014, 0.013, blend=0.012)

    def _spine_and_tail(self):
        add = self.flesh.add
        if self.look["lean"]:
            for z in np.linspace(-0.16, 0.24, 13):
                y = np.interp(z, [-0.16, -0.08, 0.0, 0.1, 0.18, 0.24], [0.378, 0.378, 0.378, 0.41, 0.43, 0.438])
                joint = ("Neck1" if z > 0.21 else "Torso3" if z > 0.11 else "Torso2" if z > 0
                         else "Torso" if z > -0.09 else "Back")
                add(joint, (0, y - 0.012, z - 0.006), (0, y - 0.009, z + 0.006), 0.01, 0.0095, blend=0.01)
        thick = 0.8 - 0.25 * self.look["lean"]
        t0, t1, t2, t3 = self.tail
        add("Tail1", t0, t1, 0.024 * thick, 0.022 * thick)
        add("Tail2", t1, t2, 0.022 * thick, 0.02 * thick)
        add("Tail3", t2, t3, 0.019 * thick, 0.006)

    def _sleeves(self):
        flesh, h = self.flesh, self._head_place
        flesh.sleeve(["Back", "Torso", "Torso2", "Torso3", "Neck1", "Neck2", "Neck3"], AXIS, (0, -1, 0))
        flesh.sleeve(["Head"], [h(0, 0, -0.05), h(0, -0.008, 0.01), h(0, -0.025, 0.055), h(0, -0.026, 0.094)],
                     (0, -1, 0))
        flesh.sleeve(["Tail1", "Tail2", "Tail3"], self.tail, (0, -1, 0.1) if self.kind == "grey" else (0, -0.6, 1))
        for side, k in (("L", 1), ("R", -1)):
            x, y = 0.056 * k, 0.07 * k
            flesh.sleeve([f"FrontShoulder.{side}"], [(x * 0.7, 0.39, 0.14), (x * 0.95, 0.25, 0.19)], (-k, 0, 0))
            flesh.sleeve([f"FrontUpperLeg.{side}", f"FrontLowerLeg.{side}", f"FF.{side}"],
                         [(x, 0.27, 0.192), (x, 0.203, 0.157), (x, 0.13, 0.18), (x, 0.058, 0.195), (x, 0.02, 0.215),
                          (x, 0.012, 0.245)], (-k, 0, -0.8))
            flesh.sleeve([f"BackLeg.{side}"], [(y * 0.7, 0.335, -0.13), (y * 0.95, 0.262, -0.085), (y, 0.215, -0.068)],
                         (-k, 0, 0))
            flesh.sleeve([f"BackUpperLeg.{side}", f"BackLowerLeg.{side}", f"FFB.{side}"],
                         [(y, 0.222, -0.066), (y, 0.165, -0.142), (y, 0.113, -0.216), (y, 0.045, -0.192),
                          (y, 0.018, -0.17), (y, 0.012, -0.143)], (-k, 0, -0.8))

    def _body(self):
        self._trunk()
        self._skull()
        for side, k in (("L", 1), ("R", -1)):
            self._front_leg(side, k)
            self._hind_leg(side, k)
            if self.look["lean"]:
                self._starved(k)
        self._spine_and_tail()
        self._sleeves()
        form = self.flesh.mesh(0.0064, 3300 if self.look["lean"] else 2600, self.coat, 0.018,
                               keep=lambda p: 1 + 2.5 * (p[:, 2] > 0.33) + 1.2 * (p[:, 1] < 0.06))
        form["size"] = 1.0
        self.forms.append(form)

    # face ---------------------------------------------------------------------------------------------

    def _ear_paint(self, texel):
        inner = smoothstep(0.25, 0.5, np.cos(2 * np.pi * (texel.v - 0.25)))
        outside = self.look["back"] * 0.9 if self.kind != "ash" else self.look["flank"]
        lining = mix(vec(0.09, 0.05, 0.042), self.look["pale"], 0.25)
        grain = noise(np.stack([texel.v * 20, texel.u * 2, 0 * texel.u], 1), 1.0, 77)
        colour = mix(outside, lining, inner * smoothstep(1.0, 0.6, texel.u)) * (0.6 + 0.7 * grain)[:, None]
        return dict(c=colour, r=0.85, ao=0.55 + 0.45 * smoothstep(0, 0.4, texel.u))

    def _eye_paint(self, texel):
        eye = self.look["eye"]
        fade = (1.0 - 0.86 * smoothstep(0.3, 0.46, texel.u)
                + EYE_AFTERGLOW[self.kind] * smoothstep(0.62, 0.74, texel.u))
        glow = mix(mix(eye, vec(1.0, 0.8, 0.35), 0.55), eye, smoothstep(0.0, 0.24, texel.u)) * fade[:, None]
        return dict(c=DEEP, r=0.5, glow=glow)

    def _ear_and_eye(self, k):
        rig, h = self.rig, self._head_place
        length, width, torn = self.look["ear"]
        size = self.look["head"]
        owner = {"Head": 1.0}
        shape = blade(h(0.025 * k, 0.024, -0.016), ((0.34 + 0.62 * torn) * k, 1 - 0.15 * torn, -0.32 - 0.62 * torn),
                      (1, 0.0, 0.45 * k), length * size, width * size, 0.3,
                      (0.01 * k, -0.03 * torn, 0.006 - 0.03 * torn), 6, 6,
                      ((0, 0.72), (0.28, 1.0), (0.62, 0.7), (0.85, 0.3)))
        self.forms.append(solid(rig, shape, owner, self._ear_paint, "ear"))
        r = EYE_SIZE[self.kind]
        up = 0.006 * (self.kind == "grey")
        streak = [(*h(0.0225 * k, 0.0035, 0.04), 0.005 * r, 0.0042),
                  (*h(0.03 * k, 0.0125, 0.0375), 0.0058 * r, 0.0044),
                  (*h(0.035 * k, 0.026, 0.02), 0.005 * r, 0.0042),
                  (*h(0.0415 * k, 0.039, -0.004), 0.003 * r, 0.003),
                  (*h(0.0475 * k, 0.053 + up, -0.028), 0.0046 * r, 0.0044),
                  (*h(0.051 * k, 0.066 + 1.5 * up, -0.052), 0.0042 * r, 0.0042),
                  (*h(0.052 * k, 0.073 + 1.5 * up, -0.066), 0.001, 0.001)]
        shape = tube(streak, 10, 6, up=(0, 1, 0.5), point=True)
        self.forms.append(solid(rig, shape, owner, self._eye_paint, "eye"))

    def _teeth(self, k):
        rig, h = self.rig, self._head_place
        size = self.look["head"]
        owner = {"Head": 1.0}
        for z, length, width in ((0.073, 0.017, 0.0064), (0.062, 0.007, 0.005), (0.052, 0.0075, 0.0055),
                                 (0.042, 0.007, 0.0055)):
            shape = blade(h(0.0125 * k, -0.031, z), (0.1 * k, -1, 0.05), (0, 0, 1),
                          length * size * (1.35 if self.kind == "dire" else 1.0), width * size, 0.8, (0, 0, -0.002), 3,
                          3, ((0, 1.0), (0.4, 0.85)))
            self.forms.append(solid(rig, shape, owner, shaft(60, 0.0), "tooth"))
        for z, length in ((0.066, 0.0125), (0.052, 0.006), (0.04, 0.006)):
            shape = blade(h(0.01 * k, -0.046 + (0.066 - z) * 0.3, z), (0.05 * k, 1, 0.05), (0, 0, 1), length * size,
                          0.005 * size, 0.8, (0, 0, -0.001), 3, 3, ((0, 1.0), (0.4, 0.85)))
            self.forms.append(solid(rig, shape, owner, shaft(60, 0.0), "tooth"))

    def _claws(self, k):
        look = self.look
        side = "L" if k > 0 else "R"

        def paint(texel):
            return dict(c=mix(OLD * 0.45, OLD * 0.16, texel.u), r=0.4)

        for joint, x, y, z, grown in (("FF", 0.056 * (1 + (look["width"] - 1) * 0.8), 0.0125, 0.244, 1.0),
                                      ("FFB", 0.07 * (1 + (look["width"] - 1) * 0.5), 0.012, -0.144, 0.9)):
            for i in range(4):
                a = (i - 1.5) * look["legs"]
                shape = blade((x * k + a * 0.0098, y + 0.002, z - 0.003 * abs(a) - 0.001), (a * 0.06, -0.38, 1),
                              (1, 0, 0), 0.0165 * grown * (1.25 if self.kind != "grey" else 1.0), 0.007, 1.1,
                              (0, -0.003, 0), 3, 4, ((0, 1.0), (0.4, 0.8)))
                self.forms.append(solid(self.rig, shape, f"{joint}.{side}", paint, "claw"))

    def _face(self):
        size = self.look["head"]
        for k in (1, -1):
            self._ear_and_eye(k)
            self._teeth(k)
            for i in range(3):                          # the ruff of the cheek
                length = (0.05, 0.05, 0.03)[i] * (0.55 if self.kind == "ash" else 1.0) * size
                self.lock(self._head_place(0.036 * k, -0.006 - 0.014 * i, -0.012 - 0.006 * i), length, 0.024, 0.5,
                          0.35, zone="pale" if i or self.kind == "ash" else None, flow=(0.6 * k, -0.35, -1))
            self._claws(k)

    # fur ----------------------------------------------------------------------------------------------

    def _shares(self, point):
        """The joints that move the skin at the point."""
        distances = self.flesh.distances(vec(*point)[None])
        joints, weights = soft(self.rig, self.flesh.joints(), distances, 0.018)
        return {self.rig.names[j]: w for j, w in zip(joints[0], weights[0]) if w > 0}

    def _on_skin(self, points, out=-0.005):
        points = np.atleast_2d(np.array(points, float))
        for _ in range(5):
            outward = self.flesh.gradient(points)
            points = points - outward * (self.flesh.field(points) - out)[:, None] * 0.9
        return points, self.flesh.gradient(points)

    def _hair_paint(self, zone, shade, flat=False):
        look = self.look
        colours = dict(back=look["back"], flank=look["flank"], pale=look["pale"], leg=look["leg"],
                       ember=vec(0.05, 0.03, 0.028))
        base = colours[zone] * (0.82, 1.0, 1.22)[shade]
        pale_share = dict(back=0.62 if self.kind != "grey" else 0.34, flank=0.5, pale=0.55, leg=0.25, ember=0.0)[zone]
        grown = 1.45 if self.kind == "dire" and zone != "leg" else 1.0
        tip = mix(base, look["tip"], pale_share * grown) * (0.9, 1.0, 1.1)[shade]
        seed = 200 + shade + 10 * len(zone)

        def paint(texel):
            a = noise(np.stack([texel.v * 22, texel.u * 0.9, 0 * texel.u + shade], 1), 1.0, seed)
            b = noise(np.stack([texel.v * 46, texel.u * 1.5, 0 * texel.u + shade], 1), 1.0, seed + 1)
            u = np.clip(texel.u + 0.3 * (a - 0.5), 0, 1)
            root = 0.8 if flat else 0.38
            colour = mix(base * root, base, smoothstep(0.0, 0.4, u))
            colour = mix(colour, tip * (0.8 if flat else 1.0), smoothstep(0.4, 1.0, u) * (0.45 if flat else 1.0))
            painted = dict(c=colour * (0.58 + 0.5 * a + 0.38 * b)[:, None], r=0.82,
                           ao=(0.78 if flat else 0.4) + (0.22 if flat else 0.6) * smoothstep(0, 0.45, texel.u))
            if zone == "ember":
                glow = smoothstep(0.72, 0.1, u) * (0.25 + 1.0 * smoothstep(0.3, 0.7, a)) * 0.95
                painted["glow"] = mix(EMBER, HOT, smoothstep(0.55, 1.05, glow)) * np.clip(glow, 0, 1)[:, None]
                burnt = look["tip"] * (0.35 + 0.75 * b)[:, None]
                painted["c"] = mix(vec(0.05, 0.02, 0.015), burnt, smoothstep(0.35, 0.8, u))
            return painted

        return paint

    def _zone_at(self, point, normal):
        """The name of the coat's zone nearest in colour to the skin here, and whether it would clash."""
        look = self.look
        colour = self.zone(point[None], normal[None])[0]
        near = [(np.abs(colour - look[k]).sum(), k) for k in ("back", "flank", "pale", "leg")
                if (k != "pale" or normal[1] < -0.35 or point[2] > 0.3)
                and (not (k == "flank" and normal[1] > 0.5 and (self.kind != "ash")))
                and (not (k == "leg" and point[1] > 0.22))]
        zone = min(near)[1]
        clash = max(colour.mean(), look[zone].mean()) > 2.2 * min(colour.mean(), look[zone].mean())
        return zone, clash

    def lock(self, at, length, width, lift=0.35, down=0.0, zone=None, curl=-0.12, thick=0.34, side=0.0, rows=4,
             flow=None, out=-0.006):
        """One clump of fur on the skin nearest to `at`: lies along the coat, raised by `lift`."""
        points, normals = self._on_skin(at, out)
        point, normal = points[0], normals[0]
        d = self.flow(point[None])[0] if flow is None else unit(vec(*flow))
        d = unit(d - normal * (d @ normal))
        across = np.cross(d, normal)
        direction = unit(d + normal * lift + across * side + vec(0, -down, 0))
        shade = int(self.random.integers(3))
        clash = False
        if zone is None:
            zone, clash = self._zone_at(point, normal)
        if clash and self.kind != "ash" and (lift < 0.4):          # no dark clump on pale skin
            return
        flat = lift < 0.26 and zone != "ember"
        shape = blade(point, direction, across, length, width, thick,
                      tuple(normal * length * curl + vec(0, -0.1 * length, 0)), rows, 4,
                      ((0, 0.7), (0.26, 1.0), (0.62, 0.58)))
        self.forms.append(solid(self.rig, shape, self._shares(point), self._hair_paint(zone, shade, flat),
                                f"{zone}{shade}{lift < 0.26}", soften=(unit(normal + 0.25 * direction), 0.62)))

    def ring(self, t, count, length, width, lift, first=0, last=180, jitter=0.1, **options):
        """Clumps round the trunk at the place t (0 tail .. 1 head) between the angles `first` (the spine) and `last`
        (the belly), on both sides. A value that is a function is asked with the angle."""
        centre = curve(AXIS, 101)[int(t * 100)]
        d = unit(curve(AXIS, 101)[min(int(t * 100) + 2, 100)] - centre + 1e-09)
        up = unit(vec(0, 1, 0) - d * d[1])
        angles = np.linspace(first, last, count)
        for sign in (1, -1):
            for a in angles:
                if sign < 0 and a in (0, 180):
                    continue
                r = math.radians(a) + self.random.uniform(-jitter, jitter)
                grown = self.random.uniform(0.82, 1.18)

                def at_angle(value, a=a):
                    return value(a) if callable(value) else value

                around = centre + 0.06 * (vec(sign, 0, 0) * math.sin(r) + up * math.cos(r))
                at = around + d * self.random.uniform(-0.008, 0.008)
                self.lock(at, at_angle(length) * grown, width, at_angle(lift),
                          **{name: at_angle(value) for name, value in options.items()})

    def brush(self, count, length, width, lift, per=5):
        """The fur of the tail."""
        for i, centre in enumerate(curve(self.tail, count)):
            d = unit(curve(self.tail, count)[min(i + 1, count - 1)] - curve(self.tail, count)[max(i - 1, 0)])
            for k in range(per if i < count - 1 else 3):
                a = 2 * np.pi * (k + 0.5 * (i % 2)) / per
                y = np.cross(d, vec(1, 0, 0))
                off = vec(1, 0, 0) * math.cos(a) + y * math.sin(a)
                on_top = off[1] > -0.3 if self.kind == "grey" else y[2] * math.sin(a) < 0
                at = centre - d * (0.022 if i == count - 1 else 0) + off * 0.012
                grown = length * self.random.uniform(0.8, 1.2) * np.interp(i / (count - 1), [0, 0.55, 1],
                                                                           [1.0, 1.0, 0.42])
                self.lock(at, grown, width, lift * (0.3 if i == count - 1 else 1),
                          zone="back" if on_top or i > count - 3 else "flank", flow=d, curl=0.0)

    def legs(self, length, width, count=4, front=3, lift=0.25):
        """The feathering of the legs."""
        for _, k in (("L", 1), ("R", -1)):
            for i in range(count):
                t = i / max(count - 1, 1)
                self.lock((0.07 * k, 0.3 - 0.125 * t, -0.165 - 0.005 * math.sin(t * 3)), length * (1 - 0.25 * t),
                          width, lift, 0.35)
            for i in range(front):
                self.lock((0.056 * k, 0.25 - 0.032 * i, 0.135), length * 0.72, width * 0.8, lift, 0.3)
            self.lock((0.1 * k, 0.285, -0.12), length * 0.9, width, 0.1, 0.5)

    def _grey_fur(self):
        up = _towards_spine
        for t, count, length, width, lift in ((0.985, 8, 0.056, 0.025, 0.75), (0.93, 10, 0.07, 0.028, 0.8),
                                              (0.87, 11, 0.08, 0.03, 0.78), (0.81, 11, 0.082, 0.031, 0.62),
                                              (0.745, 10, 0.074, 0.03, 0.4), (0.68, 9, 0.066, 0.03, 0.26)):
            self.ring(t, count, up(length * 1.35, length), width, up(lift + 0.25, lift * 0.95), zone=None)
        for t, count in ((0.53, 5), (0.44, 5), (0.35, 5), (0.26, 5), (0.17, 5), (0.08, 5)):
            self.ring(t, count, up(0.062, 0.048), 0.028, up(0.42, 0.1), 0, 95)
        for t in (0.5, 0.4, 0.3):
            self.ring(t, 3, 0.048, 0.026, 0.2, 125, 165)
        self.brush(10, 0.108, 0.036, 0.6)
        self.legs(0.062, 0.024)
        for i in range(4):
            self.lock((0, 0.262 + 0.018 * i, 0.225 + 0.01 * i), 0.068, 0.04, 0.25, 0.6, zone="pale")

    def _spine_blade(self, point, direction, side, length, width, bend, number):
        shape = blade(point, direction, side, length, width, 0.62, bend, 5, 5, ((0, 1.0), (0.25, 0.92), (0.6, 0.52)))
        self.forms.append(solid(self.rig, shape, self._shares(point), shaft(90, 0.25, 0.6), "spine%d" % (number % 2)))

    def _dire_fur(self):
        up = _towards_spine
        for t, count, length, width, lift in ((0.97, 8, 0.07, 0.038, 0.85), (0.89, 9, 0.096, 0.044, 0.9),
                                              (0.8, 10, 0.122, 0.05, 0.9), (0.7, 10, 0.13, 0.054, 0.78),
                                              (0.6, 10, 0.116, 0.052, 0.55), (0.5, 8, 0.088, 0.048, 0.36)):
            def mane(a, lift=lift):
                if a < 40:
                    return lift + 0.3
                return lift * (0.85 - 0.5 * math.sin(math.radians(min(max(a - 30, 0) * 1.5, 180))))

            self.ring(t, count, up(length * 1.2, length), width, mane)
        for t, count in ((0.4, 6), (0.3, 6), (0.2, 6), (0.11, 6), (0.03, 5)):
            self.ring(t, count, up(0.07, 0.058), 0.04, up(0.42, 0.2), last=150)
        self.brush(5, 0.05, 0.038, 0.25)
        self.legs(0.066, 0.036, 4, 4)
        for i in range(5):
            self.lock((0, 0.245 + 0.02 * i, 0.215 + 0.012 * i), 0.092, 0.048, 0.25, 0.8, zone="pale")
        bones = ((0.265, 0.055), (0.222, 0.082), (0.178, 0.108), (0.132, 0.112), (0.088, 0.09), (0.042, 0.066),
                 (-0.006, 0.05), (-0.054, 0.038), (-0.1, 0.03))
        for i, (z, length) in enumerate(bones):
            points, _ = self._on_skin((0, 0.47, z), -0.012)
            self._spine_blade(points[0], (0.16 * (-1) ** i, 1, -0.7), (0, 0.5, 1), length + 0.014, 0.03,
                              (0, 0.003, -0.03), i)
        for k in (1, -1):
            for i in range(3):
                points, normals = self._on_skin((0.075 * k, 0.405 - 0.032 * i, 0.165 - 0.03 * i), -0.01)
                self._spine_blade(points[0], unit(normals[0] + vec(0.1 * k, 0.25, -0.8)), (0, 0.6, 1),
                                  0.072 - 0.01 * i, 0.024, (0, 0.004, -0.018), i)

    def _ash_fur(self):
        # the burning crest: thin, high, torn by the wind
        for i, z in enumerate(np.linspace(0.315, -0.155, 34)):
            height = ((0.052 + 0.066 * math.exp(-((z - 0.17) / 0.1) ** 2)) * (1, 0.62, 1.14, 0.8, 0.95, 0.55)[i % 6]
                      * self.random.uniform(0.9, 1.1))
            self.lock((0.01 * (-1) ** i, 0.48, z), height, 0.0185, 1.15 + 0.5 * self.random.uniform(), zone="ember",
                      curl=-0.1, thick=0.55, side=0.16 * (-1) ** i, out=-0.006)
        for k in (1, -1):
            for z, length in ((0.135, 0.085), (0.1, 0.062), (-0.12, 0.06), (-0.15, 0.045)):
                self.lock((0.06 * k, 0.44, z), length, 0.026, 0.62, zone="ember" if z > 0 else "back",
                          flow=(0.75 * k, 0.45, -1), thick=0.5)
        for t, count, length in ((0.93, 5, 0.04), (0.82, 5, 0.046), (0.7, 5, 0.046), (0.56, 4, 0.038)):
            self.ring(t, count, length, 0.026, 0.3, 28, 150)
        for t in (0.4, 0.25, 0.1):
            self.ring(t, 3, 0.036, 0.024, 0.22, 30, 90)
        self.brush(6, 0.062, 0.022, 0.28, 3)
        self.legs(0.052, 0.02, 4, 3, 0.3)
        for z in (-0.03, 0.03, 0.09):
            self.lock((0.01, 0.24, z), 0.046, 0.022, 0.5, 0.4, zone="pale")

    def _fur(self):
        dict(grey=self._grey_fur, dire=self._dire_fur, ash=self._ash_fur)[self.kind]()


def _towards_spine(top, low, power=2.0):
    """A value by the angle round the trunk: `top` at the spine, `low` from the flank on."""
    return lambda a: low + (top - low) * max(0.0, math.cos(math.radians(min(a, 90)))) ** power


def _calm(rig, form):
    """The long tail swings with its three joints, but the hips hold more of it towards the tip: on its joints alone
    it beat 78 mm into the ground."""
    hip = rig.names.index("Back")
    joints, weights = form["J"].copy(), form["W"].astype(float).copy()
    given = np.zeros(joints.shape)
    for name, share in (("Tail1", 0.25), ("Tail2", 0.5), ("Tail3", 0.62)):
        given[(joints == rig.names.index(name)) & (weights > 0)] = share
    moved = (weights * given).sum(1)
    weights = weights * (1 - given)
    for i in np.flatnonzero(moved > 0):
        slot = np.flatnonzero((joints[i] == hip) & (weights[i] > 0))
        slot = slot[0] if len(slot) else weights[i].argmin()
        joints[i, slot] = hip
        held = weights[i, slot] > 0 and len(np.flatnonzero(joints[i] == hip)) and (given[i, slot] == 0)
        weights[i, slot] = moved[i] + (weights[i, slot] if held else 0)
    form["J"], form["W"] = joints, (weights / weights.sum(1, keepdims=True)).astype(form["W"].dtype)


def build(rig, kind):
    """The model's bytes; `kind` is "grey", "dire" or "ash". `rig` is on the wolf's clip file."""
    forms = Wolf(rig, kind).forms
    if kind == "grey":
        for form in forms:
            _calm(rig, form)
    for form in forms:
        form["P"][:, 1] = np.maximum(form["P"][:, 1], 0)
    out, texels = _atlas.assemble(dict(body=forms))
    textures = _atlas.paint(out, texels, directions=48)
    return _atlas.write(rig, "wolf", out, textures, [], (128, 64, 48))
