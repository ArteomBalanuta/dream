using Dream.Client.CameraControl;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Client.Skills;

// Which key opens the skills window.
public static class SkillsKey
{
    // What the key does, in the list of controls.
    public const string Effect = "";

    public static string NameFor(CameraBindingEditor bindings) => string.Empty;

    // K, or the first of L, O and J when a camera control the player has bound holds it.
    public static Keys For(TacticalCameraSettings settings)
    {
        // Three controls hold at most three of the four.
        foreach (Keys key in (ReadOnlySpan<Keys>)[Keys.K, Keys.L, Keys.O])
        {
            CameraBinding binding = CameraBinding.Of(key);
            if (settings.RotateLeftBinding != binding && settings.RotateRightBinding != binding
                && settings.RotateDragBinding != binding)
            {
                return key;
            }
        }

        return Keys.J;
    }
}
