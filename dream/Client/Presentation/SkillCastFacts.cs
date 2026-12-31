using Dream.Simulation.World;

namespace Dream.Client.Presentation;

internal static class SkillCastFacts
{
    public static string? KeyOf(in CastEventDelta cast) => null;

    public static ReadOnlyMemory<float> MarksOf(string skillKey) => default;

    public static bool NeedsCombat(string skillKey) => false;
}
