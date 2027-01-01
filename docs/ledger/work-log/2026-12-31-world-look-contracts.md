# Work log: world look contracts

- Purpose: light, world, feel and screen work is to be built side by side, so the types they exchange for one frame come
  first.
- Status: on `feat/world-look-contracts`, not merged.

## What landed

- In `dream/Rendering/LookContracts`: `LookSettings` (the player's look choices), `CombatFocus` (the actor being fought
  or pointed at), `DayLook` (the mix of dawn, noon, dusk and night), `FirePoints` (where a flame and its light stand),
  `ScreenKick` (the shift of the finished picture), `FeelMoments` (level and loot events) and `ContactShades` (the soft
  ground spots).
- Holders: `PlayScene` has a `ScreenKick` and a `CombatFocus` field, `PropRenderer` a `ContactShades` property.
- Nothing in the game fills or reads any of them yet, so the player sees no change.
- `WorldLookFact` marks an acceptance test of one requirement. Such a test is skipped unless `DREAM_ACCEPTANCE=1`.
  To run one by id: set that variable and pass `--filter "WorldLook=R034"` to `dotnet test`. The filter follows from the
  trait the attribute offers; it has not been run.

## Checked

- Unit tests cover the contracts and the attribute.
- No game window was opened and no picture was taken.
