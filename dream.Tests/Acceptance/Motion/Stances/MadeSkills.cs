using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Stances;

/// <summary>The made-up clips: a weapon's hold and swing, and one clip for each body type a later skill needs.</summary>
internal static class MadeSkills
{
    public const float Seconds = 1.5f;
    public const float Mark = .5f;

    public const string Spin = "spin", Leap = "leap", Slam = "slam", Dash = "dash", Volley = "volley", Area = "area", Burst = "burst",
        Shout = "shout";

    public static readonly string[] All = [Spin, Leap, Slam, Dash, Volley, Area, Burst, Shout];

    /// <summary>The turns of the spin, and the way of the leap and of the dash in model units.</summary>
    public const float SpinTurns = 3f, LeapUp = 1f, DashForward = 1.2f;

    /// <summary>The joints a clip is known by, each with the degrees it turns at the mark.</summary>
    public static (string Joint, float Degrees)[] Probes(string type) => type switch
    {
        Spin => [(HumanJoints.UpperarmL, 70f)],
        Leap => [(HumanJoints.ThighL, 60f)],
        Slam => [(HumanJoints.UpperarmL, 140f)],
        Dash => [(HumanJoints.UpperarmR, 80f)],
        Volley => [(HumanJoints.ForearmR, 100f)],
        Area => [(HumanJoints.UpperarmL, 80f)],
        Burst => [(HumanJoints.ForearmL, 110f)],
        Shout => [(HumanJoints.Head, 25f)],
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "no such body type"),
    };

    public static string Key(string type) => $"skill.made-up-{type}";

    public static string Name(string type) => $"made-up-{type}";

    public static MadeClip Clip(string type)
    {
        static float At(float time) => MadeClip.Peak(time, Mark, Seconds);
        MadeClip clip = MadeClip.Skill(Name(type), Seconds, Mark, type is Leap or Dash ? "clip" : "gait");
        foreach ((string joint, float degrees) in Probes(type))
        {
            clip.Turn(joint, joint switch
            {
                // The area cast spreads its arms sideways, the rest bend forward; a head nods down.
                _ when type == Area => t => MadeClip.Side(degrees * At(t)),
                HumanJoints.Head => t => MadeClip.Flex(degrees * At(t)),
                _ => t => MadeClip.Flex(-degrees * At(t)),
            });
        }

        return type switch
        {
            Spin => clip.Turn(HumanJoints.Root, t => MadeClip.Yaw(360f * SpinTurns * t / Seconds)),
            Leap => clip.Root(t => new Vector3(0f, LeapUp * At(t), 0f)),
            Dash => clip.Root(t => new Vector3(0f, 0f, DashForward * At(t))),
            _ => clip,
        };
    }

    /// <summary>The right arm straight up: no hold of a shipped one-handed kind comes near.</summary>
    public static MadeClip Hold() => MadeClip.Hold("made-up-hold").Turn(HumanJoints.UpperarmR, _ => MadeClip.Flex(-150f));

    /// <summary>A swing that throws the left arm straight up, which no swing of a one-handed kind does.</summary>
    public static MadeClip Swing(string name) =>
        MadeClip.Swing(name, 1f).Turn(HumanJoints.UpperarmL, t => MadeClip.Flex(-150f * MadeClip.Peak(t, .25f, 1f)));
}
