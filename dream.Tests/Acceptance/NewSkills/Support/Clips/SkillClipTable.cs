using System.Text.Json;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Clips;

// The one table from skill to clip and the files it names, as graphics-overhaul lays them out: rows of
// dream/animations/actions.json, one skeleton-only .glb per clip and one generator module of the same name.
internal static class SkillClipTable
{
    public static readonly string[] Eight =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    public const string Table = "dream/animations/actions.json";
    public const string ClipFolder = "dream/animations/clips/human";
    public const string ToolFolder = "tools/ui-assets/clips/human";

    public static string Root => Dream.Tests.Integration.RepoRoot.Find();

    public static string ClipPath(string clip) => Path.Combine(Root, ClipFolder, clip + ".glb");

    // A JSON file of the repository; a missing one is what the requirement lacks.
    public static JsonElement Json(string id, string file)
    {
        string path = Path.Combine(Root, file);
        Assert.True(File.Exists(path), $"{id}: there is no {file}");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    // The clips each row of the table names, by skill key. A row holds one clip per kind of weapon; what is not a
    // text in it says how the clip is played.
    public static IReadOnlyDictionary<string, string[]> Rows(JsonElement table) =>
        table.TryGetProperty("skills", out JsonElement skills)
            ? skills.EnumerateObject().ToDictionary(row => row.Name, row => Texts(row.Value).Distinct().ToArray())
            : new Dictionary<string, string[]>();

    // Every clip of every one of the given skills is looked at; all that is wrong is told in one message.
    public static void CheckClips(string id, IEnumerable<string> skills, Func<string, string, IEnumerable<string>> problems)
    {
        IReadOnlyDictionary<string, string[]> rows = Rows(Json(id, Table));
        List<string> wrong = [];
        foreach (string skill in skills)
        {
            if (!rows.TryGetValue(skill, out string[]? clips) || clips.Length == 0)
            {
                wrong.Add($"{skill} has no row with a clip in {Table}");
                continue;
            }

            foreach (string clip in clips)
            {
                try
                {
                    wrong.AddRange(problems(skill, clip).Select(problem => $"{skill}, clip {clip}: {problem}"));
                }
                catch (Xunit.Sdk.XunitException ex)
                {
                    wrong.Add($"{skill}: {ex.Message[(ex.Message.IndexOf(": ", StringComparison.Ordinal) + 2)..]}");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"{id}: {string.Join("; ", wrong)}");
    }

    public static ClipFile Open(string id, string clip) => new(id, ClipPath(clip));

    // The times at which the clip of a skill strikes, in seconds of the clip: from the marks of the content, or from
    // the clip's own marks where it has one for each of them. A dash strikes all along its way.
    public static (float From, float To)[] Strikes(string skill, IReadOnlyList<float>? clipMarks = null)
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill(skill, out SkillDefinition definition), $"the content has no {skill}");
        SkillMark[] marks = definition.Timing.Marks.ToArray();
        float[] seconds = definition.Timing.MarkSeconds.ToArray();
        if (clipMarks != null && (clipMarks.Count == marks.Length || clipMarks.Count == marks.Length - 1))
        {
            for (int i = 0; i < clipMarks.Count; i++)
            {
                seconds[i] = clipMarks[i];
            }
        }

        float At(SkillMarkKind kind) => seconds[Array.FindIndex(marks, mark => mark.Kind == kind)];
        if (definition.Kind == SkillKind.DashStrike)
        {
            return [(At(SkillMarkKind.Depart), At(SkillMarkKind.Arrive))];
        }

        if (definition.Kind == SkillKind.LeapStrike)
        {
            return [(At(SkillMarkKind.Arrive), At(SkillMarkKind.Arrive))];
        }

        SkillMarkKind struck = marks.Any(mark => mark.Kind == SkillMarkKind.Strike) ? SkillMarkKind.Strike : SkillMarkKind.Release;
        return [.. marks.Select((mark, i) => (mark, i)).Where(p => p.mark.Kind == struck).Select(p => (seconds[p.i], seconds[p.i]))];
    }

    private static IEnumerable<string> Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString()!],
        JsonValueKind.Object => value.EnumerateObject().SelectMany(p => Texts(p.Value)),
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Texts),
        _ => []
    };
}
