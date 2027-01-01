using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Equipment;

internal sealed record HeldManifest(
    HeldGrip Grip, string Kind, bool Ranged, float LengthMetres, string Socket, Vector3? SecondHand, Vector3? Flame);

internal sealed record EquipmentManifest(
    string Id, EquipmentSlot Slot, string? SetId, EquipmentTier Tier, int Draws, Vector3 Min, Vector3 Max, string[] Hides,
    HeldManifest? Held);

// Reads one manifest of dream/animations/equipment and checks every field against
// tools/ui-assets/contracts/item_manifest.json, whose limits are repeated here because the game does not ship it.
// A field the contract does not name is ignored.
internal static partial class EquipmentManifestReader
{
    private const string Schema = "dream.equipment/1";
    private const int MaxBytes = 16_000;
    private const int MaxIdLength = 64;

    // False with the reason for a file that cannot be read or breaks a rule. Never throws.
    internal static bool TryRead(string path, [NotNullWhen(true)] out EquipmentManifest? manifest, out string why)
    {
        manifest = null;
        try
        {
            byte[] buffer = new byte[MaxBytes + 1];
            int length;
            using (FileStream stream = File.OpenRead(path))
            {
                length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            }

            if (length > MaxBytes)
            {
                why = $"larger than {MaxBytes} bytes";
                return false;
            }

            using JsonDocument document = JsonDocument.Parse(buffer.AsMemory(0, length));
            manifest = Read(document.RootElement, Path.GetFileNameWithoutExtension(path));
            why = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception
            is Fault or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            why = exception.Message;
            return false;
        }
    }

    private static EquipmentManifest Read(JsonElement root, string fileName)
    {
        Require(root.ValueKind == JsonValueKind.Object, "no JSON object");
        Require(Text(root, "schema") == Schema, $"schema is not {Schema}");
        string id = Text(root, "id");
        Require(id == fileName, "id differs from the file name");
        Require(id.Length <= MaxIdLength && IdPattern().IsMatch(id), "id is not of the pattern of an item");

        string slotName = Text(root, "slot");
        EquipmentSlot slot = SlotOf(id);
        Require(slotName == slot.ToString(), $"slot of this id is {slot}");
        bool held = slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand;

        JsonElement set = Member(root, "set");
        string? setId = set.ValueKind == JsonValueKind.Null ? null : OneOf(root, "set", "leather", "iron", "plate", "sorcerer");

        EquipmentTier tier = Enum.Parse<EquipmentTier>(OneOf(root, "tier", Enum.GetNames<EquipmentTier>()));
        Require(!EquipmentTintCatalog.Tiers.TryGetValue(id, out EquipmentTier known) || known == tier,
            "tier differs from the one the game gives this id");

        string design = Text(root, "design");
        Require(DesignPattern().IsMatch(design), "design is not 64 hex digits");

        JsonElement model = Object(root, "model");
        Integer(model, "bytes", 0, slot == EquipmentSlot.Body ? 800_000 : 500_000);
        Integer(model, "triangles", 300, slot switch
        {
            EquipmentSlot.Body => 4500,
            EquipmentSlot.Hands => 2400,
            EquipmentSlot.Legs => 2200,
            EquipmentSlot.Head => 2000,
            EquipmentSlot.Feet => 1900,
            EquipmentSlot.Back => 1800,
            EquipmentSlot.Companion => 600,
            EquipmentSlot.OffHand => 1200,
            _ => 1500,
        });
        Integer(model, "vertices", 0, 40_000);
        if (held)
        {
            Integer(model, "plates", int.MinValue, int.MaxValue);
        }
        else
        {
            Integer(model, "plates", 2, slot == EquipmentSlot.Companion ? 6 : 24);
        }

        int draws = Integer(model, "draws", 1, 2);
        Integer(model, "texturePixels", 128, slot switch
        {
            EquipmentSlot.Body => 512,
            EquipmentSlot.Companion => 128,
            _ => 256,
        });
        Vector3 min = Point(model, "min");
        Vector3 max = Point(model, "max");
        Require(min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z, "min lies beyond max");

        string[] hides = Strings(root, "hides");
        Require(!held || hides.Length == 0, "a held item hides nothing");
        foreach (string region in hides)
        {
            Require(HumanJoints.TryParseRegion(region, out _), "hides names an unknown region");
        }

        JsonElement drop = Object(root, "drop");
        Integer(drop, "bytes", 0, 90_000);
        Integer(drop, "triangles", 0, 1200);
        Number(drop, "radius", 0, 0.7);
        Number(drop, "height", 0, 0.45);
        Require(Text(drop, "from") == design, "drop.from differs from design");

        JsonElement icon = Object(root, "icon");
        Number(icon, "yaw");
        Number(icon, "pitch");
        Number(icon, "roll");
        Strings(icon, "omit");

        Require(held || !root.TryGetProperty("held", out _), "only a held item says how it is held");
        return new EquipmentManifest(id, slot, setId, tier, draws, min, max, hides, held ? Held(root, slot) : null);
    }

    private static HeldManifest Held(JsonElement root, EquipmentSlot slot)
    {
        JsonElement held = Object(root, "held");
        HeldGrip grip = Enum.Parse<HeldGrip>(OneOf(held, "grip", "Hand", "Shield", "Hanging"));
        Require((grip == HeldGrip.Shield) == (slot == EquipmentSlot.OffHand), "the grip Shield is that of a shield");
        string kind = Text(held, "kind");
        Require(kind.Length > 0, "kind is empty");
        bool ranged = Boolean(held, "ranged");
        float length = Number(held, "lengthMetres", 0, 2.5);
        string socket = OneOf(held, "socket", "grip", "shield");
        Require(socket == (grip == HeldGrip.Shield ? "shield" : "grip"), "socket does not fit the grip");
        Number(held, "gripRadius", 0.022, 0.03);
        return new HeldManifest(grip, kind, ranged, length, socket, PointOrNull(held, "secondHand"), PointOrNull(held, "flame"));
    }

    // The id has passed IdPattern.
    private static EquipmentSlot SlotOf(string id)
    {
        string[] parts = id.Split('.');
        return parts[0] == "held"
            ? parts[1] == "shield" ? EquipmentSlot.OffHand : EquipmentSlot.MainHand
            : Enum.Parse<EquipmentSlot>(parts[1], ignoreCase: true);
    }

    private static void Require(bool met, string why)
    {
        if (!met)
        {
            throw new Fault(why);
        }
    }

    private static JsonElement Member(JsonElement from, string name)
    {
        Require(from.TryGetProperty(name, out JsonElement value), $"{name} is missing");
        return value;
    }

    private static JsonElement Of(JsonElement from, string name, JsonValueKind kind)
    {
        JsonElement value = Member(from, name);
        Require(value.ValueKind == kind, $"{name} is no {kind}");
        return value;
    }

    private static JsonElement Object(JsonElement from, string name) => Of(from, name, JsonValueKind.Object);

    private static string Text(JsonElement from, string name) => Of(from, name, JsonValueKind.String).GetString()!;

    private static string OneOf(JsonElement from, string name, params string[] values)
    {
        string value = Text(from, name);
        Require(Array.IndexOf(values, value) >= 0, $"{name} is none of {string.Join(", ", values)}");
        return value;
    }

    private static bool Boolean(JsonElement from, string name)
    {
        JsonElement value = Member(from, name);
        Require(value.ValueKind is JsonValueKind.True or JsonValueKind.False, $"{name} is no boolean");
        return value.GetBoolean();
    }

    private static int Integer(JsonElement from, string name, int low, int high)
    {
        Require(Of(from, name, JsonValueKind.Number).TryGetInt32(out int value), $"{name} is no integer");
        Require(value >= low && value <= high, $"{name} is outside {low} to {high}");
        return value;
    }

    private static float Number(JsonElement from, string name, double low = -float.MaxValue, double high = float.MaxValue)
    {
        double value = Of(from, name, JsonValueKind.Number).GetDouble();
        Require(value >= low && value <= high, $"{name} is outside {low} to {high}");
        return (float)value;
    }

    private static Vector3 Point(JsonElement from, string name)
    {
        JsonElement value = Of(from, name, JsonValueKind.Array);
        Require(value.GetArrayLength() == 3, $"{name} is no point");
        Vector3 point = default;
        for (int i = 0; i < 3; i++)
        {
            Require(value[i].ValueKind == JsonValueKind.Number, $"{name} is no point");
            float part = (float)value[i].GetDouble();
            Require(float.IsFinite(part), $"{name} is not finite");
            point[i] = part;
        }

        return point;
    }

    private static Vector3? PointOrNull(JsonElement from, string name) =>
        Member(from, name).ValueKind == JsonValueKind.Null ? null : Point(from, name);

    private static string[] Strings(JsonElement from, string name)
    {
        JsonElement value = Of(from, name, JsonValueKind.Array);
        string[] strings = new string[value.GetArrayLength()];
        for (int i = 0; i < strings.Length; i++)
        {
            Require(value[i].ValueKind == JsonValueKind.String, $"{name} holds something that is no string");
            strings[i] = value[i].GetString()!;
        }

        return strings;
    }

    [GeneratedRegex(@"^(worn\.(head|body|hands|legs|feet|back|companion)|held\.(weapon|shield|tool|gear))\.[a-z0-9-]+\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex DesignPattern();

    private sealed class Fault(string why) : Exception(why);
}
