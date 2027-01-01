# Work log: Dash Strike and Leap Slam, from the key to a second client

- Purpose: one thin path through every layer for the new skills, shown on the two that move their caster, before the
  other skills are built on it.
- Status: on `feat/new-skills-dash-strike-leap-slam`, not merged.

## What works

- Protocol 24, so client and server must both be updated.
- A key with Dash Strike or Leap Slam sends the request with its aim and starts the own movement and cast at once.
- The server starts the cast with the movement command the request names, charges mana and cooldown once, moves the
  body, hits each target once and holds other attacks until the lock ends. Death, leaving Combat mode and disconnecting
  end it without a refund.
- A refused cast is taken back on the client, and the reason shows.
- A second client sees the caster move, with a stand-in effect and sound.
- Cleave is a cast like the new ones and plays as before. Bolt and Mend are unchanged.
- The other six new skills are still answered with "unknown skill".

Neither skill is on the default bar. With the inventory open, click a quickbar tile until it shows the skill.

## Not visible or not right yet

- A second client sees no swing of the caster's arm.
- A player who joins during a cast receives it but does not see it.
- A leap or dash is only right on free ground: it passes through walls and can end inside a block.
- A dash that ends within 0.95 m of an enemy is pushed out by the server only, so a small correction follows.
- Aiming by holding the key, the mark on the ground, the skills window, the icons and the real looks are not built. The
  stand-ins are existing swings, effects and sounds.
- A press in the last moments of a cooldown can be refused by the client.
- Delayed or missing ticks during a cast can end in a correction.

## Checked

- Automated tests only, among them both skills over a real connection with two clients, without added latency.
- No game window was opened, no sound was heard and no capture or golden scene was run. The look is not verified.

## Captures to look at

Each from the caster and from a second client:

- a Dash Strike through two wolves;
- a Leap Slam of 7 m.
