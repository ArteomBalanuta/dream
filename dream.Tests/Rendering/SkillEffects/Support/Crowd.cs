using Dream.Rendering.SkillContracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// Casters on a spiral from 3 to 12 m around the view centre, each farther out than the one before. The first is
// the local player. A target lies outwards of its caster, so that the caster is the nearer of the two.
internal static class Crowd
{
    public static readonly string[] Keys =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike", "skill.multishot",
        "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    public static Vector3 Place(int index, int count)
    {
        float radius = 3f + (9f * index / Math.Max(count - 1, 1));
        (float sin, float cos) = MathF.SinCos(index * 2.399963f);
        return new Vector3(cos * radius, 0f, sin * radius);
    }

    // marks: one array a key, made once, where nothing may be allocated.
    public static void Fill(DirectorRig rig, int count, Func<int, string> key, float[][]? marks = null)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 place = Place(i, count);
            Vector3 outwards = place.Normalized();
            string skill = key(i);
            rig.World.Bodies[i + 1] = place + new Vector3(0f, 0.5f, 0f);
            rig.Casts.Add(
                skill, actor: i + 1, local: i == 0, origin: place, direction: outwards,
                target: place + (outwards * 3f), marks: marks?[i]);
        }
    }

    public static void Strengthen(DirectorRig rig, int count)
    {
        for (int i = 0; i < count; i++)
        {
            rig.Casts.Strengthen(i + 1, 1f, 10f, local: i == 0);
        }
    }

    public static AimPreview Aim =>
        new(true, "skill.falling-star", new Vector3(2f, 0f, 2f), 3f, AimVerdict.Blocked, null);
}
