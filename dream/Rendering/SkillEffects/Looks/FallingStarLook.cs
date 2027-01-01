namespace Dream.Rendering.SkillEffects.Looks;

// The look of Falling Star. Nothing of it is drawn yet.
public static class FallingStarLook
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
}
