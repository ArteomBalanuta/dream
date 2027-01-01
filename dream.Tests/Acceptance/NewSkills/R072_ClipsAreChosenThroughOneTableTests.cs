using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R072_ClipsAreChosenThroughOneTableTests
{
    // The maps of the stand-ins that the slices before the new clips bring for the figure of today.
    private static readonly string[] StandIns = ["StandIn", "OldFigureSwing"];

    [NewSkillsAcceptanceFact("R072")]
    public void Every_skill_has_its_row_and_no_second_map_from_skill_to_clip_exists()
    {
        string[] clips = ["skill-a", "skill-b"];
        Assert.True(IsSecondMap("""{ ["skill.whirlwind"] = "skill-a", [SkillKind.Shout] = "skill-b" }""", clips),
            "R072: the measure does not see a second map from skills to clips");
        Assert.True(!IsSecondMap("""Sounds("skill.whirlwind"); Sounds("skill.war-cry");""", clips)
            && !IsSecondMap("""Load("skill-a"); Load("skill-b");""", clips),
            "R072: the measure takes skill keys or clip names alone for a map");

        HashSet<string> named = [];
        SkillClipTable.CheckClips("R072", SkillClipTable.Eight, (_, name) =>
        {
            named.Add(name);
            return File.Exists(SkillClipTable.ClipPath(name)) ? [] : [$"there is no {SkillClipTable.ClipFolder}/{name}.glb"];
        });

        string game = Path.Combine(SkillClipTable.Root, "dream");
        string[] second =
        [
            .. Directory.EnumerateFiles(game, "*.*", SearchOption.AllDirectories)
                .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".json", StringComparison.Ordinal))
                .Select(file => Path.GetRelativePath(SkillClipTable.Root, file).Replace('\\', '/'))
                .Where(file => file != SkillClipTable.Table && !file.StartsWith("dream/bin/", StringComparison.Ordinal)
                    && !file.StartsWith("dream/obj/", StringComparison.Ordinal)
                    && !StandIns.Any(name => Path.GetFileName(file).Contains(name, StringComparison.Ordinal)))
                .Where(file => IsSecondMap(File.ReadAllText(Path.Combine(SkillClipTable.Root, file)), named))
        ];
        Assert.True(second.Length == 0,
            $"R072: beside {SkillClipTable.Table}, skills are mapped to clips in {string.Join(", ", second)}");
    }

    // A text maps skills to clips when it names two of the eight, by key or by kind, and two of their clips.
    private static bool IsSecondMap(string text, IReadOnlyCollection<string> clips) =>
        SkillClipTable.Eight.Count(key => text.Contains($"\"{key}\"", StringComparison.Ordinal)
            || (ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill)
                && text.Contains($"SkillKind.{skill.Kind}", StringComparison.Ordinal))) >= 2
        && clips.Count(clip => text.Contains($"\"{clip}\"", StringComparison.Ordinal)) >= 2;
}
