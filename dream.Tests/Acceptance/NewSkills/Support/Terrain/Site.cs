using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Terrain;

// Places on the flat ground of the shipped map around (44.5, 44.5), and what the tests build there. The top of that
// ground is at height 1.
internal static class Site
{
    public const string Leap = "skill.leap-slam";

    public const string Dash = "skill.dash-strike";

    // Where a standing body's centre is.
    public static Vector3 Body(float x, float z) => new(x, 1.5f, z);

    public static Vector3 Ground(float x, float z) => new(x, 1f, z);

    // Blocks across a way along +Z: seven wide around x 44.5, from the ground up.
    public static Vector3[] Across(int z, int high, int deep = 1) =>
        [.. from x in Enumerable.Range(41, 7)
            from y in Enumerable.Range(1, high)
            from row in Enumerable.Range(z, deep)
            select new Vector3(x, y, row)];

    public static Fighter Caster(Arena arena, float x, float z)
    {
        Fighter caster = arena.Join("caster", Body(x, z));
        arena.Step(32);
        Stands(arena, caster, x, z);
        return caster;
    }

    // Puts the caster back, rested.
    public static void Again(Arena arena, Fighter caster, float x, float z)
    {
        caster.Place(Body(x, z));
        arena.Step(32);
        caster.Refresh();
        Stands(arena, caster, x, z);
    }

    private static void Stands(Arena arena, Fighter caster, float x, float z) =>
        Assert.True(Vector3.Distance(caster.Position, Body(x, z)) < 0.2f,
            $"{arena.Late.Id}: the ground at ({x}, {z}) is not the flat ground the test was made for: the body is at {caster.Position}");
}
