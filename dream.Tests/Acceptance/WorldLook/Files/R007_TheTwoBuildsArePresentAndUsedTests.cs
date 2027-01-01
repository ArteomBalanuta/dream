using System.Text.Json;
using System.Text.RegularExpressions;
using Dream.Rendering.Ui;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

// The two builds the slices have to stand on, seen in the running scene: the icons of Bolt and Mend, and the labels
// over the world (a health bar over a hurt enemy instead of its health in words, a pick-up hint on one item, on its line).
[Collection(RenderThreadAffinityCollection.Name)]
public partial class R007_TheTwoBuildsArePresentAndUsedTests
{
    private static readonly string[] Icons = ["skill.bolt", "skill.mend"];

    [WorldLookFact("R007")]
    public void The_Icons_And_The_World_Labels_Ship_And_Are_What_The_Scene_Draws()
    {
        List<string> sheets = [.. Repository.Files("dream/ui")
            .Where(file => file.EndsWith(".json", StringComparison.Ordinal))
            .SelectMany(file => SpriteNames(Repository.Read(file)))];
        Assert.True(sheets.Count > 0, "R007: looked for the sprite sheets of dream/ui, found no sprite");
        List<string> problems = [.. Icons
            .Where(icon => sheets.Count(name => name == icon) != 1)
            .Select(icon => $"looked for one sprite {icon} on the shipped sheets, measured {sheets.Count(name => name == icon)}")];

        Stage.Run("R007", stage =>
        {
            HashSet<string> drawn = [.. stage.ReadHud().Sprites().Select(piece => piece.Name)];
            problems.AddRange(Icons.Where(icon => !drawn.Contains(icon))
                .Select(icon => $"looked for {icon} on the quickbar, it is not drawn"));

            stage.Dev("spawn wolf 1 3");
            stage.Dev("drop tool.torch");
            stage.Dev("drop potion.health");
            // The shipped content has camps of its own, so the spawned wolf is the one beside the player.
            var wolf = stage.World.Enemies.ActiveActors.MinBy(enemy => Vector3.DistanceSquared(enemy.Position, stage.Player));
            Assert.True(wolf != null && Vector3.Distance(wolf.Position, stage.Player) < 8f,
                "R007: looked for the spawned wolf beside the player, found none");
            wolf.Combatant.Health.ApplyDamage(wolf.Combatant.Health.MaxHealth / 3);
            int frames = 0;
            stage.StepUntil("the labels of the wolf and the drops", () => ++frames > 90);

            HudReader hud = stage.ReadHud();
            List<(string Text, UiRect Box)> lines = [.. hud.Lines().Select(line => (line.Text, line.Rect))];
            Vector2 head = stage.ToPixel(wolf.Position + new Vector3(0f, wolf.CollisionHeight + 0.25f, 0f));
            Assert.True(lines.Count > 0, "R007: looked for the words of the HUD, found none");
            problems.AddRange(LabelProblems(lines, [.. hud.Quads.Select(quad => quad.Rect)], head));
        });

        Assert.True(problems.Count == 0, $"R007: {string.Join("; ", problems)}");
    }

    [WorldLookFact("R007")]
    public void The_Measure_Accepts_The_New_Labels_And_Refuses_The_Old_Ones()
    {
        Vector2 head = new(400f, 200f);
        UiRect bar = new(386f, 190f, 28f, 3f);
        // The player's own numbers, far from the wolf, are no plate.
        Assert.Empty(LabelProblems([("55/55", new(32f, 620f, 40f, 8f)), ("Torch", new(100f, 300f, 40f, 12f)), ("[E]Pickup", new(146f, 300f, 60f, 12f))], [bar], head));

        List<string> old = LabelProblems(
            [("Lv1", new(360f, 205f, 26f, 8f)), ("67/100", new(402f, 204f, 40f, 10f)), ("Torch", new(100f, 300f, 40f, 12f)), ("[E]Pickup", new(90f, 314f, 60f, 12f))],
            [new(398f, 188f, 9f, 12f)], head);
        Assert.Equal(3, old.Count);
    }

    // head: where the hurt enemy's head is in the picture. A bar is a flat piece near it, much wider than high.
    private static List<string> LabelProblems(IReadOnlyList<(string Text, UiRect Box)> lines, IReadOnlyList<UiRect> quads, Vector2 head)
    {
        List<string> problems = [];
        // Sizes in pixels at 960x640: wider than a letter, far narrower than a panel. The author's own, lenient bars.
        bool hasBar = quads.Any(q => q.W is >= 14f and <= 90f && q.H <= 10f && q.W >= 3f * q.H
            && Math.Abs(q.X + (q.W * 0.5f) - head.X) <= 40f && q.Y >= head.Y - 70f && q.Y <= head.Y + 25f);
        if (!hasBar)
        {
            problems.Add($"looked for a health bar over the hurt wolf near {head.X:0},{head.Y:0}, found none");
        }

        // Only beside the hurt wolf: the player's own bar has numbers of its own.
        string[] inWords = [.. lines
            .Where(line => Math.Abs(line.Box.X + (line.Box.W * 0.5f) - head.X) <= 60f && Math.Abs(line.Box.Y - head.Y) <= 60f)
            .Select(line => line.Text)
            .Where(text => HealthInWords().IsMatch(text))];
        if (inWords.Length > 0)
        {
            problems.Add($"looked for no health in words on a plate, measured {string.Join(' ', inWords)}");
        }

        var hints = lines.Where(line => line.Text.Contains("[E]", StringComparison.Ordinal)).ToList();
        // The name stands left of the hint, a space apart, at the same height.
        bool oneLine = hints.Count == 1 && lines.Any(name =>
            Math.Abs(name.Box.Y + (name.Box.H * 0.5f) - hints[0].Box.Y - (hints[0].Box.H * 0.5f)) < hints[0].Box.H * 0.5f
            && hints[0].Box.X - name.Box.Right is > -2f and < 24f);
        if (!oneLine)
        {
            problems.Add($"looked for one pick-up hint on the line of its item's name, measured {hints.Count} hints"
                + (hints.Count == 1 ? " on a line of its own" : ""));
        }

        return problems;
    }

    // The old plate's "Lv 1  67/100": the reader gives words without spaces and splits a line at a wide one.
    [GeneratedRegex(@"\d+/\d+$")]
    private static partial Regex HealthInWords();

    private static IEnumerable<string> SpriteNames(string manifest)
    {
        using JsonDocument document = JsonDocument.Parse(manifest);
        return document.RootElement.TryGetProperty("sprites", out JsonElement sprites) && sprites.ValueKind == JsonValueKind.Object
            ? [.. sprites.EnumerateObject().Select(sprite => sprite.Name)]
            : [];
    }
}
