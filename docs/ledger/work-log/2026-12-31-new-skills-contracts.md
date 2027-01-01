# Work log: contracts and data for the eight new skills

- Purpose: give the parts of the new skills (rules, movement, client, clips, effects) shared types and content to
  build against side by side.
- Status: on `feat/skill-contracts-as-data`, not merged.

## What landed

- Contracts in `dream/Simulation/SkillContracts/`: the timeline (`SkillTiming`), the struck areas (`SkillShapes`), the
  reasons a cast is refused (`CastChecks`), the cast messages (`CastMessages`, types only), the movement of the body
  (`SkillMotion`, types only) and where a leap may land (`LandingCheck`).
- Contracts in `dream/Rendering/SkillContracts/`: what clips and effects read of running casts (`RunningCasts`,
  `AimPreview`, types only).
- `LeapRoute` in `dream/Simulation/SkillMovement/` is a simple first version: it shortens nothing and ignores the map.
- `skills.json` holds all eleven skills. `SkillContentRules` checks each one at load. The content digest section is
  now `skills.v2`.
- The server reads Cleave's striking window and length from its marks. Fights play as before.
- For tests: `ScriptedRunningCasts`, and `NewSkillsAcceptanceFact`.

## Not yet

- The eight cannot be cast: the server answers as for an unknown skill, and `defaultQuickbar` is unchanged.
- Nothing implements `ISkillMotion` or `IRunningCasts`.

## For hosts

A `skills.json` you edited needs `marks` on every `MeleeArc`, or the server will not start. The shipped Cleave has
`StrikeBegin` 8, `StrikeEnd` 14 and `End` 30; `cooldownTicks` must be at least the `End` tick. The fields are in
`docs/configuration.md`, Skills and quickbar.

## Acceptance tests

Mark a test `[NewSkillsAcceptanceFact("R023")]` with its requirement id. It is skipped unless `DREAM_ACCEPTANCE=1`;
select one requirement with `--filter "NewSkills=R023"`.

## Checked

- Automated tests only. No game window was opened and no capture or golden scene was run.
