# Work log: rebindable camera rotation keys

- Purpose: the player could not find how to rotate the camera and asked for a key they can set themselves.
- Status: on `feat/camera-keybinds`, not merged.

## What landed

- Options -> Key Bindings has a camera column. Rotate left, rotate right and hold + drag are rebindable there, from the
  title screen and the pause menu; the other camera controls are listed. Until now the screen named none of them.
- `CameraBinding` is the input and the list of inputs the game already uses (`ReservedFor`). A new hotkey must be added
  to that list by hand; no test finds a missing one.
- `CameraBindingEditor` is the capture state. `Game.OnKeyDown` and `OnMouseDown` feed it first; `PlayScene` polls the
  keyboard itself, so it asks `MenuClaimsKeyboard` before it reads Esc, V or F3.
- Saved as `camera_key_rotate_left`, `_right` and `_drag` in `desktop-client.txt`.

## Checked

- In a running game, from the pause menu: bind, refuse, Esc, step both ways, hold + drag on a key.
- Not in a running game: side mouse buttons, Reset to defaults, focus loss while listening, the title screen. The logic
  has unit tests; the `Game` window hooks that feed it have none.
