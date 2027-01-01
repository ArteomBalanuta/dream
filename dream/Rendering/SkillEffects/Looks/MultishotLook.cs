using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of Multishot. Nothing of it is drawn yet.
public static class MultishotLook
{
    internal static int MarksNeeded() => 0;

    internal static int CueCount() => 0;

    internal static float CueSeconds(int cue, in LookFrame frame) => float.PositiveInfinity;

    internal static void Cue(int cue, in LookFrame frame, ISkillFxStage stage)
    {
    }

    internal static void WriteCore(in LookFrame frame, HeldQuads into)
    {
    }

    internal static void WriteExtras(in LookFrame frame, HeldQuads into)
    {
    }

    internal static bool TryLight(in LookFrame frame, out LookLight light)
    {
        light = default;
        return false;
    }

    // An arrow has hit its target; target counts the targets of the cast, 0 to 5.
    internal static void Struck(in LookFrame frame, Vector3 place, int target, ISkillFxStage stage)
    {
    }
}
