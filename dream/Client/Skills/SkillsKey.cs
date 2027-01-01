using Dream.Client.CameraControl;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Client.Skills;

// Which key opens the skills window.
public static class SkillsKey
{
    // What the key does, in the list of controls.
    public const string Effect = "Skills";

    // The name of For's key, for the list of controls. Allocates nothing.
    public static string NameFor(CameraBindingEditor bindings) => First(
        bindings.BindingFor(CameraBindingAction.RotateLeft),
        bindings.BindingFor(CameraBindingAction.RotateRight),
        bindings.BindingFor(CameraBindingAction.RotateDrag)) switch
    {
        Keys.K => "K",
        Keys.L => "L",
        Keys.O => "O",
        _ => "J"
    };

    // K, or the first of L, O and J when a camera control the player has bound holds it.
    public static Keys For(TacticalCameraSettings settings) =>
        First(settings.RotateLeftBinding, settings.RotateRightBinding, settings.RotateDragBinding);

    private static Keys First(CameraBinding left, CameraBinding right, CameraBinding drag)
    {
        // Three controls hold at most three of the four.
        foreach (Keys key in (ReadOnlySpan<Keys>)[Keys.K, Keys.L, Keys.O])
        {
            CameraBinding binding = CameraBinding.Of(key);
            if (left != binding && right != binding && drag != binding)
            {
                return key;
            }
        }

        return Keys.J;
    }
}
