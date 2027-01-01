using Dream.Rendering.SkillContracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of the aura of a strengthening. Nothing of it is drawn yet.
public static class AuraLook
{
    // strength: how much of the aura is shown, 0..1.
    internal static void Write(in Strengthening held, float strength, Vector3 feet, in SkillFxFrame frame, HeldQuads into)
    {
    }

    internal static bool TryLight(in Strengthening held, float strength, Vector3 feet, in SkillFxFrame frame, out LookLight light)
    {
        light = default;
        return false;
    }
}
