using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Stances;

/// <summary>What contracts/clip_format.json asks of a clip, read from the GLB alone.</summary>
internal static class ClipRules
{
    /// <summary>The broken rules; <paramref name="group"/> is swing, skill or hold.</summary>
    public static List<string> Problems(byte[] glb, JsonNode format, string group)
    {
        List<string> problems = [];
        int textLength = BitConverter.ToInt32(glb, 12);
        JsonNode document = JsonNode.Parse(glb.AsSpan(20, textLength))!;
        byte[] binary = glb[(20 + textLength + 8)..];
        JsonNode animation = document["animations"]![0]!;
        JsonNode meta = animation["extras"]![(string)format["extrasKey"]!]!;

        if (!Regex.IsMatch((string)animation["name"]!, (string)format["namePattern"]!)) problems.Add("name");
        if (glb.Length > (int)format["limits"]!["bytes"]!) problems.Add("bytes");
        foreach ((string field, JsonNode? rule) in format["fields"]!.AsObject())
        {
            bool applies = rule!["for"]!.AsArray().Any(f => (string)f! == group);
            if (meta[field] is not { } value)
            {
                if (applies && (bool)rule["required"]!) problems.Add($"{field} is missing");
            }
            else if (!applies)
            {
                problems.Add($"{field} is not for a {group}");
            }
            else if (rule["values"] is JsonArray values && !values.Any(v => (string)v! == (string)value!))
            {
                problems.Add($"{field} has no such value");
            }
        }

        foreach (string field in meta.AsObject().Select(p => p.Key).Where(k => format["fields"]![k] is null)) problems.Add($"{field} is no field");

        float[] Values(int accessor)
        {
            JsonNode entry = document["accessors"]![accessor]!;
            int width = (string)entry["type"]! switch { "SCALAR" => 1, "VEC3" => 3, _ => 4 };
            int offset = (int)document["bufferViews"]![(int)entry["bufferView"]!]!["byteOffset"]!;
            float[] values = new float[(int)entry["count"]! * width];
            for (int i = 0; i < values.Length; i++) values[i] = BitConverter.ToSingle(binary, offset + (i * 4));
            return values;
        }

        JsonArray samplers = animation["samplers"]!.AsArray();
        float[] times = Values((int)samplers[0]!["input"]!);
        float step = times[^1] / (times.Length - 1);
        if (times.Length > (int)format["limits"]!["keys"]!) problems.Add("keys");
        if (times[^1] > (float)format["limits"]!["seconds"]!) problems.Add("seconds");
        if (times.Select((t, i) => MathF.Abs(t - (i * step))).Max() > 1e-4f) problems.Add("the time grid is not uniform");
        if (samplers.Any(s => (int)s!["input"]! != (int)samplers[0]!["input"]!)) problems.Add("more than one time accessor");

        JsonNode ranges = RangesOf((string)animation["name"]!, format);
        bool loop = (string?)meta["kind"] == "loop";
        foreach (JsonNode? channel in animation["channels"]!.AsArray())
        {
            string joint = HumanJoints.Names[(int)channel!["target"]!["node"]!];
            string path = (string)channel["target"]!["path"]!;
            JsonNode sampler = samplers[(int)channel["sampler"]!]!;
            if ((string)sampler["interpolation"]! != "LINEAR") problems.Add($"{joint}: not LINEAR");
            float[] values = Values((int)sampler["output"]!);
            int width = path == "rotation" ? 4 : 3;
            if (values.Length != times.Length * width) problems.Add($"{joint}: {path} has another number of keys");
            if (loop && !values.Take(width).SequenceEqual(values.Skip(values.Length - width))) problems.Add($"{joint}: the loop does not repeat");
            if (format["tracks"]!["neverKeyed"]!.AsArray().Any(n => joint.StartsWith((string)n!, StringComparison.Ordinal)))
            {
                problems.Add($"{joint} is never keyed");
            }

            if (joint == HumanJoints.Root && meta["marks"] is null) problems.Add("root needs marks");
            if (path == "translation")
            {
                if (!format["tracks"]!["translation"]!.AsArray().Any(j => (string)j! == joint)) problems.Add($"{joint}: no translation");
                if (joint == HumanJoints.Root) CheckRootWay(values, format["root"]!, problems);
                continue;
            }

            Quaternion[] turns = [.. Enumerable.Range(0, values.Length / 4)
                .Select(i => new Quaternion(values[4 * i], values[(4 * i) + 1], values[(4 * i) + 2], values[(4 * i) + 3]))];
            if (turns.Any(q => MathF.Abs(q.Length - 1f) > 1e-4f)) problems.Add($"{joint}: not a unit quaternion");
            if (turns.Zip(turns.Skip(1)).Any(p => Dot(p.First, p.Second) < 0f)) problems.Add($"{joint}: neighbours of opposite sign");
            if (joint == HumanJoints.Root) CheckRootTurn(turns, format["root"]!, problems);
            else CheckRange(joint, turns, ranges, problems);
        }

        return problems;
    }

    private static float Dot(Quaternion a, Quaternion b) => Vector3.Dot(a.Xyz, b.Xyz) + (a.W * b.W);

    private static void CheckRootWay(float[] values, JsonNode root, List<string> problems)
    {
        for (int i = 0; i < values.Length; i += 3)
        {
            if (MathF.Abs(values[i]) > (float)root["side"]! || values[i + 1] > (float)root["up"]! || values[i + 1] < (float)root["min"]!)
            {
                problems.Add("root leaves its room");
                return;
            }
        }
    }

    // Root turns are about the vertical here; each end is rest or whole turns, so there w is 1 or -1.
    private static void CheckRootTurn(Quaternion[] turns, JsonNode root, List<string> problems)
    {
        if (turns.Zip(turns.Skip(1)).Any(p => Degrees(p.First, p.Second) > (float)root["turnPerKey"]! + .1f)) problems.Add("root turns too fast");
        if (new[] { turns[0], turns[^1] }.Any(q => MathF.Abs(MathF.Abs(q.W) - 1f) > 1e-4f)) problems.Add("root does not end at rest");
    }

    private static float Degrees(Quaternion a, Quaternion b) =>
        MathHelper.RadiansToDegrees(2f * MathF.Acos(Math.Min(MathF.Abs(Dot(a, b)), 1f)));

    // jointRange, with the limits of the exceptions that hold for a clip of this name.
    private static JsonNode RangesOf(string name, JsonNode format)
    {
        JsonNode ranges = format["jointRange"]!.DeepClone();
        foreach (JsonNode? exception in format["jointRangeExceptions"]?.AsArray() ?? [])
        {
            if (!Regex.IsMatch(name, (string)exception!["names"]!)) continue;
            foreach ((string joint, JsonNode? parts) in exception["jointRange"]!.AsObject())
            {
                foreach ((string part, JsonNode? limits) in parts!.AsObject()) ranges[joint]![part] = limits!.DeepClone();
            }
        }

        return ranges;
    }

    // Swing after twist about the joint's own Y; flex and side are the X and Z of the swing's rotation vector.
    private static void CheckRange(string joint, Quaternion[] turns, JsonNode ranges, List<string> problems)
    {
        bool right = joint.EndsWith("-r", StringComparison.Ordinal);
        string name = joint.EndsWith("-l", StringComparison.Ordinal) || right ? joint[..^2] : joint;
        if (ranges[name] is not { } range)
        {
            problems.Add($"{joint} has no range");
            return;
        }

        float mirror = right ? -1f : 1f;
        foreach (Quaternion turn in turns)
        {
            Quaternion q = turn.W < 0f ? new Quaternion(-turn.X, -turn.Y, -turn.Z, -turn.W) : turn;
            Quaternion twist = new Quaternion(0f, q.Y, 0f, q.W).Normalized();
            Quaternion swing = q * twist.Inverted();
            float angle = 2f * MathF.Atan2(swing.Xyz.Length, swing.W);
            Vector3 vector = swing.Xyz.Length < 1e-6f ? Vector3.Zero : swing.Xyz.Normalized() * MathHelper.RadiansToDegrees(angle);
            float twisted = MathHelper.RadiansToDegrees(2f * MathF.Atan2(twist.Y, twist.W));
            foreach ((string part, float value) in new[] { ("flex", vector.X), ("side", vector.Z * mirror), ("twist", twisted * mirror) })
            {
                if (value < (float)range[part]![0]! - .1f || value > (float)range[part]![1]! + .1f)
                {
                    problems.Add($"{joint}: {part} {value:0} is out of range");
                    return;
                }
            }
        }
    }
}
