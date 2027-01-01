using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.World;

namespace Dream.Client.Presentation;

// Turns what the game knows about a cast into what motion is told. The one place to change when the
// content carries a skill's timing and the protocol its key.
internal static class SkillCastFacts
{
    private static readonly float[] MeleeArcMarks =
        [MeleeArcSwing.WindupSeconds, MeleeArcSwing.ActiveEndSeconds, MeleeArcSwing.TotalSeconds];

    // A cast event carries the kind only, so it is read as the first shipped skill of that kind.
    public static string? KeyOf(in CastEventDelta cast)
    {
        IReadOnlyList<SkillDefinition> skills = ContentCatalog.Shipped.Skills;
        for (int i = 0; i < skills.Count; i++)
        {
            if (skills[i].Kind == cast.Kind)
            {
                return skills[i].Key;
            }
        }

        return null;
    }

    // Seconds after the cast at which its marks fall; empty leaves the times to the clip.
    public static ReadOnlyMemory<float> MarksOf(string skillKey) =>
        ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition? skill) && skill.Kind == SkillKind.MeleeArc
            ? MeleeArcMarks
            : default(ReadOnlyMemory<float>);

    // The server refuses every skill but a heal outside Combat.
    public static bool NeedsCombat(string skillKey) =>
        ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition? skill) && skill.Kind != SkillKind.SelfHeal;
}
