using Dream.Client.Skills;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Client.CameraControl;

// The camera controls a player can rebind.
public enum CameraBindingAction : byte
{
    RotateLeft,
    RotateRight,
    RotateDrag
}

// One keyboard key or one mouse button (middle, 4 or 5) bound to a camera action. default is unbound and
// never allowed. Left and right mouse and every key the game already reads are reserved.
public readonly record struct CameraBinding(Keys Key, MouseButton? Mouse)
{
    public static CameraBinding Of(Keys key) => new(key, null);

    public static CameraBinding Of(MouseButton button) => new(default, button);

    public static CameraBinding DefaultFor(CameraBindingAction action) => action switch
    {
        CameraBindingAction.RotateLeft => Of(Keys.Comma),
        CameraBindingAction.RotateRight => Of(Keys.Period),
        _ => Of(MouseButton.Middle)
    };

    public static string ActionName(CameraBindingAction action) => action switch
    {
        CameraBindingAction.RotateLeft => "Rotate camera left",
        CameraBindingAction.RotateRight => "Rotate camera right",
        _ => "Rotate camera (hold + drag)"
    };

    public bool IsMouse => Mouse.HasValue;

    public bool IsAllowed => Mouse is { } button
        ? button is MouseButton.Middle or MouseButton.Button4 or MouseButton.Button5
        : Key != Keys.Unknown && Enum.IsDefined(Key)
            // K became the skills window's key later: one stored before stays, and that window moves aside.
            && (Key == Keys.K || ReservedFor(this) is null);

    public bool IsDown(KeyboardState keys, MouseState mouse) =>
        Mouse is { } button ? mouse.IsButtonDown(button) : keys.IsKeyDown(Key);

    // What the game already does with this input, or null when a camera action may take it. A key a
    // resolver starts reading belongs here too.
    public static string? ReservedFor(CameraBinding input)
    {
        if (input.Mouse is { } button)
        {
            return button switch
            {
                MouseButton.Left => "Move / attack",
                MouseButton.Right => "Combat / build",
                _ => null
            };
        }

        return input.Key switch
        {
            Keys.W or Keys.A or Keys.S or Keys.D => "Movement",
            >= Keys.D1 and <= Keys.D6 => "Quickbar",
            Keys.D0 or Keys.D7 or Keys.D8 or Keys.D9 => "the number keys",
            Keys.Space => "Jump",
            Keys.LeftShift or Keys.RightShift => "Sprint",
            Keys.LeftControl or Keys.RightControl => "Move down and shortcuts",
            Keys.LeftAlt or Keys.RightAlt => "Alt + Enter (fullscreen)",
            Keys.Enter or Keys.KeyPadEnter => "Chat",
            Keys.Tab => "Who is online",
            Keys.Escape => "Menu",
            Keys.F3 => "Admin HUD",
            Keys.F11 => "Fullscreen",
            Keys.F => "Freeze",
            Keys.Home => "Recentre camera",
            Keys.Y => "Free / follow camera",
            Keys.Up or Keys.Down or Keys.Left or Keys.Right => "Pan camera",
            Keys.B => "Build mode",
            Keys.G => "Combat mode",
            Keys.Q => "Health potion",
            Keys.R => "Mana potion",
            Keys.E => "Interact / pick up",
            Keys.V => "Inventory and character",
            Keys.Z => "Walk",
            Keys.K => SkillsKey.Effect,
            // Windows reports Print Screen only as it comes up, so a polled binding on it would never fire.
            Keys.LeftSuper or Keys.RightSuper or Keys.Menu or Keys.PrintScreen => "the system",
            _ => null
        };
    }

    // The name stored in desktop-client.txt.
    public string Serialize() => Mouse switch
    {
        MouseButton.Middle => "mouse_middle",
        MouseButton.Button4 => "mouse4",
        MouseButton.Button5 => "mouse5",
        _ => Key.ToString().ToLowerInvariant()
    };

    // default (unbound) for anything that is not a known, allowed name; never throws.
    public static CameraBinding Parse(string? value)
    {
        string name = value?.Trim() ?? string.Empty;
        CameraBinding binding = name.ToLowerInvariant() switch
        {
            "mouse_middle" => Of(MouseButton.Middle),
            "mouse4" => Of(MouseButton.Button4),
            "mouse5" => Of(MouseButton.Button5),
            // Enum.TryParse also takes numbers and comma lists, so only a plain name reaches it.
            _ => name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(char.IsAsciiLetterOrDigit)
                && Enum.TryParse(name, ignoreCase: true, out Keys key)
                    ? Of(key)
                    : default
        };
        return binding.IsAllowed ? binding : default;
    }

    // The short name shown on the Key Bindings screen and in its messages.
    public string DisplayName => Mouse switch
    {
        MouseButton.Left => "Left mouse",
        MouseButton.Right => "Right mouse",
        MouseButton.Middle => "Middle mouse",
        MouseButton.Button4 => "Mouse 4",
        MouseButton.Button5 => "Mouse 5",
        { } other => $"Mouse {(int)other + 1}",
        null => Key switch
        {
            Keys.Comma => "Comma (,)",
            Keys.Period => "Period (.)",
            Keys.Slash => "/",
            Keys.Backslash => "\\",
            Keys.Semicolon => ";",
            Keys.Apostrophe => "'",
            Keys.LeftBracket => "[",
            Keys.RightBracket => "]",
            Keys.Minus => "-",
            Keys.Equal => "=",
            Keys.GraveAccent => "`",
            >= Keys.D0 and <= Keys.D9 => ((char)('0' + (Key - Keys.D0))).ToString(),
            >= Keys.KeyPad0 and <= Keys.KeyPad9 => $"Num {Key - Keys.KeyPad0}",
            _ => Key.ToString()
        }
    };
}
