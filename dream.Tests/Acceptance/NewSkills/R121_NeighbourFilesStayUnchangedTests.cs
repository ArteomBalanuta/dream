using Dream.Tests.Acceptance.NewSkills.Support.Order;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R121_NeighbourFilesStayUnchangedTests
{
    // What graphics-overhaul lets others change (D-01). Clips are new files, which the measure lets pass anyway.
    private static readonly string[] Allowed = ["dream/animations/actions.json", "dream/Client/Presentation/SkillCastFacts.cs"];

    [NewSkillsAcceptanceFact("R121")]
    public void OwnCommitsChangeNoFileOfGraphicsOverhaul()
    {
        TheMeasureTellsOwnWorkFromTheNeighboursWork();

        List<Commit> commits = History.SinceStart("R121");
        Assert.True(History.Own(commits).Count > 0, "R121: no commit of this system was found");
        List<string> trespasses = Trespasses(commits);
        Assert.True(trespasses.Count == 0,
            $"R121: files of graphics-overhaul changed by this system's own commits: {string.Join("; ", trespasses)}");
    }

    // A change (or removal) of a file of the neighbour by an own commit. A file this system added itself is its own. A file
    // that a merge of a neighbour brought or changed before the commit counts as released by the Mayor (D-01).
    private static List<string> Trespasses(IReadOnlyList<Commit> commits)
    {
        Dictionary<string, Commit> byHash = commits.ToDictionary(c => c.Hash);
        List<Commit> own = History.Own(commits);
        HashSet<string> ours = [.. own.SelectMany(c => c.Changes).Where(c => c.Status == 'A').Select(c => c.Path)];
        List<string> found = [];
        foreach (Commit commit in own)
        {
            List<Change> touched = [.. commit.Changes.Where(c => c.Status != 'A' && NeighbourFiles.Holds(c.Path)
                && !ours.Contains(c.Path) && !Allowed.Contains(c.Path))];
            if (touched.Count == 0)
            {
                continue;
            }

            HashSet<string> released = [.. History.Reachable(byHash, commit.Hash).Select(hash => byHash[hash])
                .Where(History.IsNeighbourMerge).SelectMany(m => m.Changes).Select(c => c.Path)];
            found.AddRange(touched.Where(c => !released.Contains(c.Path)).Select(c => $"{c.Path} in {commit.Hash[..Math.Min(8, commit.Hash.Length)]}"));
        }

        return found;
    }

    // A made-up history: a slice lands as a merge, a neighbour is merged in, then another slice works on.
    private static void TheMeasureTellsOwnWorkFromTheNeighboursWork()
    {
        const string Theirs = "dream/Rendering/Animation/PoseBlender.cs";
        const string AlsoTheirs = "dream/Client/Scenes/PlayScene.Motion.cs";
        Commit slice = new("slice", ["start"], "Change their blender", [new Change('M', Theirs)]);
        Commit landed = new("landed", ["start", "slice"], "Merge branch 'feat/slice' into new-skills", [new Change('M', Theirs)]);
        Commit neighbour = new("theirs", ["start"], "Move their scene", [new Change('M', AlsoTheirs)]);
        Commit merged = new("merged", ["landed", "theirs"], "Merge branch 'graphics-overhaul' into new-skills", [new Change('M', AlsoTheirs)]);
        Commit after = new("after", ["merged"], "Use the released file and add ours",
        [
            new Change('M', AlsoTheirs), new Change('A', "dream/Rendering/Animation/SkillBlend.cs"), new Change('M', Allowed[0])
        ]);
        List<string> found = Trespasses([after, merged, neighbour, landed, slice]);
        Assert.True(found.Count == 1 && found[0].StartsWith(Theirs, StringComparison.Ordinal),
            $"R121: on a made-up history the measure found [{string.Join("; ", found)}] and not the one change of {Theirs}");
    }
}
