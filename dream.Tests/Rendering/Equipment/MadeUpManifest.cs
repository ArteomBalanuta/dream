using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dream.Tests.Rendering.Equipment;

// Manifests a test writes: every field of item_manifest.json with a value inside its range, for the slot the id names.
internal static class MadeUpManifest
{
    public static JsonObject For(string id)
    {
        string prefix = id[..id.LastIndexOf('.')];
        string slot = prefix switch
        {
            "worn.head" => "Head",
            "worn.body" => "Body",
            "worn.hands" => "Hands",
            "worn.legs" => "Legs",
            "worn.feet" => "Feet",
            "worn.back" => "Back",
            "worn.companion" => "Companion",
            "held.shield" => "OffHand",
            _ => "MainHand",
        };
        bool held = slot is "MainHand" or "OffHand";
        string design = new('a', 64);
        JsonObject manifest = new()
        {
            ["schema"] = "dream.equipment/1",
            ["id"] = id,
            ["slot"] = slot,
            ["set"] = null,
            ["tier"] = "Common",
            ["design"] = design,
            ["model"] = new JsonObject
            {
                ["bytes"] = 1000,
                ["triangles"] = 300,
                ["vertices"] = 600,
                ["plates"] = 2,
                ["draws"] = 1,
                ["texturePixels"] = 128,
                ["min"] = Point(-0.1f, -0.2f, -0.3f),
                ["max"] = Point(0.1f, 0.2f, 0.3f),
            },
            ["hides"] = new JsonArray(),
            ["drop"] = new JsonObject
            {
                ["bytes"] = 500,
                ["triangles"] = 100,
                ["radius"] = 0.3,
                ["height"] = 0.1,
                ["from"] = design,
            },
            ["icon"] = new JsonObject { ["yaw"] = 0, ["pitch"] = 0, ["roll"] = 0, ["omit"] = new JsonArray() },
        };
        if (held)
        {
            bool shield = slot == "OffHand";
            manifest["held"] = new JsonObject
            {
                ["grip"] = shield ? "Shield" : "Hand",
                ["kind"] = shield ? "shield" : "one-hand-blade",
                ["ranged"] = false,
                ["lengthMetres"] = 0.95,
                ["socket"] = shield ? "shield" : "grip",
                ["gripRadius"] = 0.026,
                ["secondHand"] = null,
                ["flame"] = null,
            };
        }

        return manifest;
    }

    public static JsonArray Point(float x, float y, float z) => [x, y, z];

    // The manifest and, unless told otherwise, a file in the place of the model. The catalogue never opens it.
    public static void Write(string folder, JsonObject manifest, bool model = true)
    {
        string id = manifest["id"]!.GetValue<string>();
        WriteText(folder, id, manifest.ToJsonString(), model);
    }

    public static void WriteText(string folder, string id, string text, bool model = true)
    {
        File.WriteAllText(Path.Combine(folder, id + ".json"), text);
        if (model)
        {
            File.WriteAllText(Path.Combine(folder, id + ".glb"), "not a model");
        }
    }
}
