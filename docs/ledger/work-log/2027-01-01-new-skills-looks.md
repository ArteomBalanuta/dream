# Work log: the looks of the eight skills and their stand-ins

- Date: 2027-01-01.
- Purpose: the finished look of each new skill, ready to be connected to the screen, and until then the nearest effect,
  sound and swing the game already has.
- Status: on `feat/skill-effect-looks`, not merged.

## What works

In the game, for your own casts and for those of others:

- Each of the eight skills has a stand-in effect made of the existing swings, bolts and rings, and an existing sound.
  The effect strikes on the tick of the hits. A cast that ends early sends out nothing more.
- Your own figure swings on that tick: twice for Whirlwind, a shot for Multishot with a bow, and a cut in place of a
  blow while you hold a bow.
- Cleave, Bolt and Mend look and sound as before.

Proven by tests only, against a stand-in for the scene, and not yet called by the game:

- The eight looks, the aura, the mark while aiming and the sounds of hits. Edges and moments follow the skill data.
- At most 512 quads and 700 m2, no allocation per frame after warm-up. In a crowd the farther casts get cheaper forms,
  down to beads on the edge; your own cast and both rings of every Falling Star mark keep their size and place.

## Not visible yet

- The looks themselves: marks on the ground, wave, aura, light, cracks and the push of the picture.
- The swings of other players.
- On this branch alone the server still answers six of the eight with "unknown skill" (all but Dash Strike and Leap
  Slam), so their stand-ins do not play. `new-skills` has since gained the casting of all eight.
- In a crowd some stand-in crescents are missing, since the effects system holds 8 waiting ones and drops more.

## Requests that can be handed over

- RQ-effects-1: two calls in the effects pass, and room for 512 quads.
- RQ-effects-2: a particle and a light from outside.
- RQ-effects-3: a push of the picture for a skill.
- RQ-effects-4: names and files for the 17 sounds.
- RQ-clips-2: the stand-in swings of other players.

## Merging with the casting from the skill bar

Both stand-in files of the scene (`PlayScene.CastEffects.cs`, `PlayScene.CastStandIns.cs`) read the cast list as
`_castBook`. `new-skills` still has that field, and a trial merge with it reported no conflict. The merged tree was not
built or tested.

## Checked

- Automated tests only.
- No game window was opened, no sound was heard and no capture or golden scene was run. The look is not verified.
- Writing the held quads took 0.18 ms a frame at 25 casts and 0.37 ms at 64, in a test build; the design's budget is
  0.25 ms at 25 players. Not measured in a release build, and not in the game.

## For the eye

Of the stand-ins, now: each of the eight with a sword and with a bow in the hand, War Cry on flat ground, and Falling
Star on a place away from the caster.

Of the looks, once they are connected:

- Every skill by day (`tod:12`) and by night (`tod:0`), on flat ground and on a slope, with a weapon, a bow and bare
  hands.
- Both states of the aiming mark, and two auras.
- Multishot with a bow: whether the streaks read as arrows in flight, also straight up and straight down the screen.
- War Cry at night: whether the figure stands out.
- The two reduced levels of detail, which no preview has shown.
- A full fight with 25 and with 64 casts (`DREAM_CAST_CROWD`, which comes with the connection): whether beads read as
  the edge of a hit, and whether forms change calmly.
- Dust and clods: the effects system tints them, so they will be darker than in the chosen pictures, and reddish at
  first.
- A pushed picture and the sounds cannot be judged from a still: somebody has to play and listen.
