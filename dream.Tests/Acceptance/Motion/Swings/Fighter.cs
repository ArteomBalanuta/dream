using System.Text.Json;
using Dream.Assets;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Swings;

/// <summary>The kinds of weapon, their items and their swings, as <c>animations/actions.json</c> lists them.</summary>
internal static class Arsenal
{
    /// <summary>The nine kinds that attack in a way of their own.</summary>
    public static readonly string[] Kinds =
    [
        "unarmed", "dagger", "one-hand-blade", "one-hand-heavy", "two-hand-blade", "two-hand-heavy", "spear", "staff", "bow",
    ];

    private static JsonElement Table()
    {
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(AssetPaths.Animation("actions.json")));
        return table.RootElement.Clone();
    }

    public static string[] Swings(string kind) =>
        [.. Table().GetProperty("kinds").GetProperty(kind).GetProperty("swings").EnumerateArray().Select(s => s.GetString()!)];

    /// <summary>The items of a kind; empty hands for <c>unarmed</c>. A kind without an item is red.</summary>
    public static string?[] Items(string kind)
    {
        if (kind == "unarmed") return [null];
        string?[] items =
        [
            .. Table().GetProperty("items").EnumerateObject().Where(i => i.Value.GetString() == kind).Select(i => i.Name),
        ];
        Assert.True(items.Length > 0, $"actions.json has no item of the kind {kind}");
        return items;
    }

    public static string? Item(string kind) => Items(kind)[0];
}

/// <summary>A player who has settled into a stance or a gait, and then attacks and casts.</summary>
internal sealed class Fighter
{
    /// <summary>The longest interval a swing has to fit.</summary>
    public const float Interval = .74f;

    private readonly MotionStage _stage = MotionStage.Open();
    private readonly Walker _walker = new();

    public Fighter(string? item, float speed = 0f, float degrees = 0f, ActorKind kind = ActorKind.LocalPlayer)
    {
        if (kind != ActorKind.LocalPlayer)
        {
            _walker.Facts = _walker.Facts with { Actor = new ActorKey(kind, 7), Identity = "other" };
        }

        _walker.Facts = _walker.Facts with { MainHand = item };
        _walker.Move(speed, degrees);
        Record(1.5f);
    }

    public void Attack(float interval = Interval, float strikeIn = 0f) => _walker.Facts = _walker.Facts with
    {
        AttackSerial = _walker.Facts.AttackSerial + 1,
        AttackIntervalSeconds = interval,
        StrikeInSeconds = strikeIn,
    };

    public void Cast(string skill) => _walker.Facts = _walker.Facts with
    {
        SkillSerial = _walker.Facts.SkillSerial + 1,
        SkillKey = skill,
        SkillAgeSeconds = 0f,
        SkillDirection = Vector3.UnitZ,
    };

    /// <summary>One frame of 1/60 s. A remote player's strike comes nearer with it.</summary>
    public Figure Step()
    {
        Figure drawn = _walker.Step(_stage);
        _walker.Facts = _walker.Facts with
        {
            StrikeInSeconds = MathF.Max(0f, _walker.Facts.StrikeInSeconds - MotionStage.Frame),
        };
        return drawn;
    }

    public List<Figure> Record(float seconds) =>
        [.. Enumerable.Range(0, (int)MathF.Round(seconds / MotionStage.Frame)).Select(_ => Step())];
}
