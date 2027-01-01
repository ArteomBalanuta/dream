using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Cost;

// Players on a grid round the middle of the flat ground, who cast without the arena stepping for each answer, so that
// the scene keeps its pace.
internal static class Crowd
{
    public static Vector3 Place(int i) => new(40.5f + (2f * (i % 5)), 1.5f, 40.5f + (2f * (i / 5)));

    // Sends one cast. The next tick reads it; cooldown, mana and health are filled first, so that it is accepted.
    public static void Cast(string id, Fighter caster, string skill)
    {
        caster.Refresh();
        Vector3 at = caster.Position;
        caster.Wire.SendActionAsync(Fighter.Request(id, skill, Vector3.UnitZ, Skills.IsAimed(skill) ? new Vector3(at.X, 1f, at.Z + 3f) : null))
            .GetAwaiter().GetResult();
    }
}
