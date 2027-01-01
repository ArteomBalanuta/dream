using System.Text.Json;
using Dream.Assets;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// Section 6.2: feet neither float above flat ground nor sink into it, in gaits, idles, stances, actions and landings.
// A course is named by what the figure does: "gait 4 180", "idle", "stance bow", "attack spear", "cast skill.bolt",
// "land 1.72". The kinds and their items are those of actions.json.
public sealed class GroundTests
{
    private const float Seconds = 1f / 120f;

    // Below this a foot of a standing figure counts as still, in units a second.
    private const float Still = .1f;

    public static TheoryData<string> Courses()
    {
        TheoryData<string> courses = [];
        foreach (float speed in new[] { .64f, 1f, 1.72f, 2.5f, 4f })
        {
            foreach (int degrees in new[] { 0, 90, -90, 180 }) courses.Add(FormattableString.Invariant($"gait {speed} {degrees}"));
        }

        courses.Add("idle");
        foreach ((string kind, string[] swings) in Kinds())
        {
            courses.Add($"stance {kind}");
            if (swings.Length > 0) courses.Add($"attack {kind}");
        }

        foreach (string skill in new[] { "skill.bolt", "skill.mend", "skill.cleave" }) courses.Add($"cast {skill}");
        courses.Add("land 0");
        courses.Add("land 1.72");
        return courses;
    }

    [AcceptanceTheory("R141")]
    [MemberData(nameof(Courses))]
    public void R141_FeetDoNotFloat(string course)
    {
        (List<Figure> frames, int from) = Run(course, out float speed);
        List<Figure> judged = frames[from..];
        List<string> faults = course.Split(' ')[0] switch
        {
            "gait" => Ground.Floats(judged, Seconds, .2f * speed, course),
            "idle" or "stance" => Ground.Rests(judged, course),
            "attack" or "cast" => [.. Ground.Supported(judged, course), .. Ground.Floats(judged, Seconds, Still, course),
                .. Ground.Rests([frames[from], frames[^1]], $"{course}, before and after")],
            // Landing while running is judged like the gait; a standing landing has a tenth of a second to blend in.
            _ => speed > 0f ? Ground.Floats(judged, Seconds, .2f * speed, course) : Ground.Rests(judged[12..], course),
        };
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    }

    [AcceptanceTheory("R142")]
    [MemberData(nameof(Courses))]
    public void R142_FeetDoNotSink(string course)
    {
        (List<Figure> frames, _) = Run(course, out _);
        List<string> faults = Ground.Sinks(frames, course);
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    }

    /// <summary>The frames of a course, and the one from which on it is what the course names.</summary>
    private static (List<Figure> Frames, int From) Run(string course, out float speed)
    {
        string[] part = course.Split(' ');
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        speed = part[0] is "gait" or "land" ? float.Parse(part[1], System.Globalization.CultureInfo.InvariantCulture) : 0f;
        walker.Move(speed, part[0] == "gait" ? int.Parse(part[2], System.Globalization.CultureInfo.InvariantCulture) : 0f);
        switch (part[0])
        {
            case "gait":
                walker.Run(stage, 1f, Seconds);
                return (walker.Run(stage, 4f, Seconds), 0);
            case "idle":
                walker.Run(stage, 1f, Seconds);
                return (walker.Run(stage, 30f, Seconds), 0);
            case "stance":
                Hold(walker, part[1]);
                walker.Run(stage, 1f, Seconds);
                return (walker.Run(stage, 4f, Seconds), 0);
            case "attack":
                Hold(walker, part[1]);
                return Act(stage, walker, course, facts => facts with { AttackSerial = 1, AttackIntervalSeconds = .74f });
            case "cast":
                Hold(walker, "one-hand-blade");
                return Act(stage, walker, course, facts => facts with
                {
                    SkillSerial = 1, SkillKey = part[1], SkillAgeSeconds = 0f, SkillDirection = Vector3.UnitZ,
                });
            default:
                return Jump(stage, walker);
        }
    }

    // An action that is not drawn would pass unseen, so the figure must move visibly from where it stood.
    private static (List<Figure>, int) Act(MotionStage stage, Walker walker, string course, Func<ActorMotionInputs, ActorMotionInputs> start)
    {
        List<Figure> frames = walker.Run(stage, 1f, Seconds);
        int from = frames.Count - 1;
        walker.Facts = start(walker.Facts);
        frames.AddRange(walker.Run(stage, 2.5f, Seconds));
        Assert.True(frames[from..].Any(f => HumanJoints.Names.Any(j => (f.At(j) - frames[from].At(j)).Length >= Figure.Visible)),
            $"{course}: nothing of the figure moves by 2 px, the action is not drawn");
        return (frames, from);
    }

    // A jump of .6 units that lasts .6 s; the frames are judged from the one in which the figure is down again.
    private static (List<Figure>, int) Jump(MotionStage stage, Walker walker)
    {
        const float height = .6f, air = .6f;
        List<Figure> frames = walker.Run(stage, 1f, Seconds);
        int steps = (int)MathF.Round(air / Seconds);
        Vector3 along = walker.Facts.Velocity;
        for (int i = 1; i <= steps; i++)
        {
            float part = (float)i / steps;
            float up = (4f * height * part * (1f - part)) + Walker.BodyCentre - walker.Facts.Position.Y;
            walker.Facts = walker.Facts with { Velocity = along + new Vector3(0f, up / Seconds, 0f), Grounded = i == steps };
            frames.Add(walker.Step(stage, Seconds));
        }

        int landed = frames.Count - 1;
        walker.Facts = walker.Facts with { Velocity = along };
        frames.AddRange(walker.Run(stage, 1f, Seconds));
        return (frames, landed);
    }

    // The first item of the kind in actions.json, in the off hand for what is held there. No item is unarmed only.
    private static void Hold(Walker walker, string kind)
    {
        using JsonDocument actions = JsonDocument.Parse(File.ReadAllText(AssetPaths.Animation("actions.json")));
        string? item = actions.RootElement.GetProperty("items").EnumerateObject()
            .Where(i => i.Value.GetString() == kind).Select(i => i.Name).FirstOrDefault();
        Assert.True(item is not null || kind == "unarmed", $"actions.json has no item of the kind {kind}");
        walker.Facts = kind is "shield" or "light"
            ? walker.Facts with { OffHand = item }
            : walker.Facts with { MainHand = item };
    }

    private static IEnumerable<(string Kind, string[] Swings)> Kinds()
    {
        using JsonDocument actions = JsonDocument.Parse(File.ReadAllText(AssetPaths.Animation("actions.json")));
        return [.. actions.RootElement.GetProperty("kinds").EnumerateObject().Select(k =>
            (k.Name, k.Value.GetProperty("swings").EnumerateArray().Select(s => s.GetString()!).ToArray()))];
    }
}
