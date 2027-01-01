using System.Text.Json;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R120_BodyClipsAreMadeForTheNewSkeletonTests
{
    // The clip format of graphics-overhaul.
    private const string Format = "tools/ui-assets/contracts/clip_format.json";

    [NewSkillsAcceptanceFact("R120")]
    public void Every_skill_has_a_body_clip_of_its_own_in_the_new_clip_format()
    {
        using (JsonDocument made = JsonDocument.Parse("""{"good":{"version":1,"layer":"body"},"upper":{"version":1,"layer":"upper"}}"""))
        {
            Assert.True(NotABodyClip(made.RootElement.GetProperty("good"), 1) == null,
                "R120: the measure refuses a body clip of the format");
            Assert.True(NotABodyClip(made.RootElement.GetProperty("upper"), 1) != null && NotABodyClip(null, 1) != null,
                "R120: the measure accepts a clip of the upper body or one without the format's data");
        }

        int? version = null;
        Dictionary<string, string> owner = [];
        SkillClipTable.CheckClips("R120", SkillClipTable.Eight, (skill, name) =>
        {
            version ??= SkillClipTable.Json("R120", Format).GetProperty("version").GetInt32();
            List<string> wrong = [];
            // A clip borrowed from another skill, or from the attacks and casts of today, is not one that was added.
            if (!owner.TryAdd(name, skill))
            {
                wrong.Add($"it is the clip of {owner[name]} too");
            }

            if (Borrowed("R120").Contains(name))
            {
                wrong.Add("it is a clip of an attack or of one of the old skills");
            }

            string? not = NotABodyClip(ClipGlb.Read("R120", SkillClipTable.ClipPath(name)).Meta, version.Value);
            if (not != null)
            {
                wrong.Add(not);
            }

            return wrong;
        });
    }

    // The clips the table names for the kinds of weapons and for the old three.
    private static HashSet<string> Borrowed(string id)
    {
        JsonElement table = SkillClipTable.Json(id, SkillClipTable.Table);
        HashSet<string> borrowed = [.. SkillClipTable.Rows(table)
            .Where(row => !SkillClipTable.Eight.Contains(row.Key)).SelectMany(row => row.Value)];
        if (table.TryGetProperty("kinds", out JsonElement kinds))
        {
            foreach (JsonProperty kind in kinds.EnumerateObject())
            {
                if (kind.Value.TryGetProperty("swings", out JsonElement swings))
                {
                    borrowed.UnionWith(swings.EnumerateArray().Select(swing => swing.GetString()!));
                }
            }
        }

        return borrowed;
    }

    private static string? NotABodyClip(JsonElement? meta, int version)
    {
        if (meta is not { } data)
        {
            return "it carries no dreamClip data of the clip format";
        }

        if (!data.TryGetProperty("version", out JsonElement found) || !found.TryGetInt32(out int number) || number != version)
        {
            return $"it is not of version {version} of the clip format";
        }

        return data.TryGetProperty("layer", out JsonElement layer) && layer.GetString() == "body"
            ? null
            : "it is not a clip of the whole body";
    }
}
