using System.Reflection;
using System.Text.Json.Nodes;
using Dream.Simulation.Content;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Covered;

// The game with other numbers in its skills.json, for as long as act runs. The shipped content is one object for the whole
// process, so the test class belongs in RenderThreadAffinityCollection, which runs alone. Start the server inside act.
internal static class ChangedContent
{
    // change gets the rows of the skills by their key.
    public static void Run(string id, Action<IReadOnlyDictionary<string, JsonObject>> change, Action act)
    {
        string folder = ContentCatalog.ShippedDirectory;
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name));
        JsonNode skills = JsonNode.Parse(Read("skills.json"))!;
        change(skills["skills"]!.AsArray().ToDictionary(row => (string)row!["key"]!, row => row!.AsObject()));
        ContentCatalog changed = ContentCatalog.Load(
            Read("items.json"), Read("enemies.json"), Read("loot.json"), Read("spawns.json"), Read("npcs.json"), skills.ToJsonString(), Read("quests.json"));

        ContentCatalog shipped = ContentCatalog.Shipped;
        object holder = typeof(ContentCatalog).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            .Select(field => field.GetValue(null)).OfType<Lazy<ContentCatalog>>().Single();
        FieldInfo value = typeof(Lazy<ContentCatalog>).GetField("_value", BindingFlags.Instance | BindingFlags.NonPublic)!;
        try
        {
            value.SetValue(holder, changed);
            Assert.True(ReferenceEquals(ContentCatalog.Shipped, changed), $"{id}: the content could not be exchanged");
            act();
        }
        finally
        {
            value.SetValue(holder, shipped);
        }
    }
}
