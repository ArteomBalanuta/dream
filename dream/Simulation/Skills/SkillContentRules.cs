using System.Globalization;
using System.Text;
using System.Text.Json;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using static Dream.Simulation.Content.ContentCatalog;

namespace Dream.Simulation.Skills;

// What a row of skills.json must hold for its kind: the marks of its timeline and its measures.
internal static class SkillContentRules
{
    private const float MaxExtent = 16f;    // width, height and clearAbove, in metres
    private const int MaxBolts = 8;
    private const float MaxSpreadDegrees = 180f;
    private const int MaxFlightTicks = 64;
    private const int MaxStrengthenPercent = 500;
    private const int MaxStrengthenTicks = 6400;
    private const int MaxSpinStrikes = 6;

    // The property names this class reads; ParseSkill allows them as optional.
    public static readonly string[] Properties =
    [
        "marks", "lockTicks", "radius", "width", "height", "bolts", "spreadDegrees", "flightTicks", "clearAbove",
        "strengthenPercent", "strengthenTicks"
    ];

    // The properties older than the timeline that measure something. The kinds with a timeline of their own take
    // only those they demand; MeleeArc takes all of them.
    private static readonly string[] OlderMeasures = ["range", "arcDegrees", "damagePercent", "healAmount"];

    // skill: what ParseSkill read from the older properties. Returns it with timing and measures, or throws
    // ContentValidationException.
    public static SkillDefinition Apply(string path, SkillDefinition skill, IReadOnlyDictionary<string, JsonElement> properties)
    {
        RefuseUnwanted(path, skill.Kind, properties);
        if (skill.Kind is SkillKind.RangedBolt or SkillKind.SelfHeal)
        {
            return skill;
        }

        if (!properties.TryGetValue("marks", out JsonElement marksElement))
        {
            throw Refuse($"{path}.marks", $"a {skill.Kind} skill needs marks");
        }

        SkillMark[] marks = ReadMarks($"{path}.marks", skill.Kind, marksElement);
        SkillDefinition measured = skill with
        {
            Radius = Float(path, properties, "radius", MaxSkillRange),
            Width = Float(path, properties, "width", MaxExtent),
            Height = Float(path, properties, "height", MaxExtent),
            Bolts = Int(path, properties, "bolts", 1, MaxBolts),
            SpreadDegrees = Float(path, properties, "spreadDegrees", MaxSpreadDegrees),
            FlightTicks = Int(path, properties, "flightTicks", 1, MaxFlightTicks),
            ClearAbove = Float(path, properties, "clearAbove", MaxExtent),
            StrengthenPercent = Int(path, properties, "strengthenPercent", 1, MaxStrengthenPercent),
            StrengthenTicks = Int(path, properties, "strengthenTicks", 1, MaxStrengthenTicks)
        };
        RequireDemanded(path, measured);

        int lockTicks = Int(path, properties, "lockTicks", 0, SkillTiming.MaxTicks);
        if (lockTicks != 0 && lockTicks != marks[0].Tick && lockTicks != marks[^2].Tick)
        {
            throw Refuse($"{path}.lockTicks", $"{lockTicks} must be 0, the first mark or the last but one");
        }

        int end = marks[^1].Tick;
        if (measured.CooldownTicks < end)
        {
            throw Refuse($"{path}.cooldownTicks", $"{measured.CooldownTicks} is below the last mark, {end}");
        }

        // A BoltFan has its release first.
        if (measured.Kind == SkillKind.BoltFan && marks[0].Tick + measured.FlightTicks > end)
        {
            throw Refuse($"{path}.flightTicks", $"the last bolt would arrive after the End mark, {end}");
        }

        // Everything Create refuses is refused above, so no author sees its ArgumentException.
        SkillTiming timing = SkillTiming.Create(measured.Kind, marks, lockTicks, measured.Range);
        if (timing.Motion is { IsValid: false })
        {
            throw Refuse(
                $"{path}.marks",
                "the marks, lockTicks and range make no valid motion: the way must end at least 3 ticks after HoldEnd and no later "
                    + $"than lockTicks, at most {SkillMotionSpec.MaxMetresPerTick.ToString(CultureInfo.InvariantCulture)} m a tick");
        }

        return measured with { Timing = timing };
    }

    // The "timing|" line of a skill with marks; nothing without.
    public static void AppendDigest(StringBuilder text, SkillDefinition skill)
    {
        if (!skill.Timing.HasMarks)
        {
            return;
        }

        CultureInfo c = CultureInfo.InvariantCulture;
        text.Append("timing|");
        foreach (SkillMark mark in skill.Timing.Marks.Span)
        {
            text.Append(mark.Kind.ToString()).Append('@').Append(mark.Tick.ToString(c)).Append(',');
        }

        text.Append('|').Append(skill.Timing.LockTicks.ToString(c))
            .Append('|').Append(skill.Radius.ToString("R", c))
            .Append('|').Append(skill.Width.ToString("R", c))
            .Append('|').Append(skill.Height.ToString("R", c))
            .Append('|').Append(skill.Bolts.ToString(c))
            .Append('|').Append(skill.SpreadDegrees.ToString("R", c))
            .Append('|').Append(skill.FlightTicks.ToString(c))
            .Append('|').Append(skill.ClearAbove.ToString("R", c))
            .Append('|').Append(skill.StrengthenPercent.ToString(c))
            .Append('|').Append(skill.StrengthenTicks.ToString(c))
            .Append('\n');
    }

    // Presence counts, also with 0. A RangedBolt and a SelfHeal take nothing of the timeline, a MeleeArc only its
    // marks, and they keep loading the older properties they do not use.
    private static void RefuseUnwanted(string path, SkillKind kind, IReadOnlyDictionary<string, JsonElement> properties)
    {
        foreach (string name in properties.Keys)
        {
            bool isTimelineProperty = Array.IndexOf(Properties, name) >= 0;
            bool taken = kind switch
            {
                SkillKind.RangedBolt or SkillKind.SelfHeal => !isTimelineProperty,
                SkillKind.MeleeArc => !isTimelineProperty || name == "marks",
                _ => name is "marks" or "lockTicks"
                    || (name == "spreadDegrees" && kind == SkillKind.BoltFan)
                    || (!isTimelineProperty && Array.IndexOf(OlderMeasures, name) < 0)
                    || Array.IndexOf(Demanded(kind), name) >= 0
            };
            if (!taken)
            {
                throw Refuse($"{path}.{name}", $"a {kind} skill does not take it");
            }
        }
    }

    // The measures a kind with a timeline of its own needs above 0. MeleeArc is checked with the older kinds.
    private static string[] Demanded(SkillKind kind) => kind switch
    {
        SkillKind.MeleeSpin => ["radius", "damagePercent"],
        SkillKind.LeapStrike => ["range", "radius", "damagePercent"],
        SkillKind.GroundWave or SkillKind.DashStrike => ["range", "width", "height", "damagePercent"],
        SkillKind.BoltFan => ["range", "width", "height", "bolts", "flightTicks", "damagePercent"],
        SkillKind.FallingStar => ["range", "radius", "clearAbove", "damagePercent"],
        SkillKind.RingBurst => ["radius", "damagePercent"],
        SkillKind.Shout => ["strengthenPercent", "strengthenTicks"],
        _ => []
    };

    private static void RequireDemanded(string path, SkillDefinition skill)
    {
        foreach (string name in Demanded(skill.Kind))
        {
            float value = name switch
            {
                "range" => skill.Range,
                "damagePercent" => skill.DamagePercent,
                "radius" => skill.Radius,
                "width" => skill.Width,
                "height" => skill.Height,
                "bolts" => skill.Bolts,
                "flightTicks" => skill.FlightTicks,
                "clearAbove" => skill.ClearAbove,
                "strengthenPercent" => skill.StrengthenPercent,
                "strengthenTicks" => skill.StrengthenTicks,
                _ => throw new InvalidOperationException($"No value for the demanded property '{name}'.")
            };
            if (value <= 0f)
            {
                throw Refuse($"{path}.{name}", $"a {skill.Kind} skill needs it above 0");
            }
        }
    }

    private static SkillMark[] ReadMarks(string path, SkillKind kind, JsonElement element)
    {
        ExpectArray(SkillsFileName, path, element);
        int count = element.GetArrayLength();
        if (count < 2 || count > SkillTiming.MaxMarks)
        {
            throw Refuse(path, $"a timeline has 2 to {SkillTiming.MaxMarks} marks, not {count}");
        }

        SkillMark[] marks = new SkillMark[count];
        int previous = -1;
        for (int i = 0; i < count; i++)
        {
            string entryPath = $"{path}[{i}]";
            JsonElement entry = element[i];
            ExpectObject(SkillsFileName, entryPath, entry);
            Dictionary<string, JsonElement> mark = ReadProperties(SkillsFileName, entryPath, entry, ["at", "is"]);
            int tick = ReadInt(SkillsFileName, $"{entryPath}.at", mark["at"], 0, SkillTiming.MaxTicks);
            if (tick <= previous)
            {
                throw Refuse($"{entryPath}.at", $"{tick} is not above the mark before, {previous}");
            }

            // By name only: Enum.TryParse would take a number too.
            string name = ReadString(SkillsFileName, $"{entryPath}.is", mark["is"]);
            if (!Enum.TryParse(name, ignoreCase: false, out SkillMarkKind markKind)
                || !string.Equals(markKind.ToString(), name, StringComparison.Ordinal))
            {
                throw Refuse($"{entryPath}.is", $"unknown mark '{Truncate(name)}' ({string.Join(", ", Enum.GetNames<SkillMarkKind>())})");
            }

            marks[i] = new SkillMark(markKind, tick);
            previous = tick;
        }

        RequireSequence(path, kind, marks);
        return marks;
    }

    private static void RequireSequence(string path, SkillKind kind, SkillMark[] marks)
    {
        SkillMarkKind[] expected = kind switch
        {
            SkillKind.MeleeArc => [SkillMarkKind.StrikeBegin, SkillMarkKind.StrikeEnd],
            SkillKind.MeleeSpin => Spin(marks.Length),
            SkillKind.LeapStrike or SkillKind.DashStrike =>
                [SkillMarkKind.Depart, SkillMarkKind.HoldBegin, SkillMarkKind.HoldEnd, SkillMarkKind.Arrive],
            SkillKind.GroundWave => [SkillMarkKind.Strike, SkillMarkKind.WaveEnd],
            SkillKind.BoltFan => [SkillMarkKind.Release],
            SkillKind.FallingStar => [SkillMarkKind.Release, SkillMarkKind.Impact],
            SkillKind.RingBurst => [SkillMarkKind.Strike, SkillMarkKind.RingFull],
            SkillKind.Shout => [SkillMarkKind.Strike],
            _ => throw new InvalidOperationException($"No marks for the skill kind {kind}.")
        };

        bool matches = marks.Length == expected.Length + 1 && marks[^1].Kind == SkillMarkKind.End;
        for (int i = 0; matches && i < expected.Length; i++)
        {
            matches = marks[i].Kind == expected[i];
        }

        if (!matches)
        {
            string wanted = kind == SkillKind.MeleeSpin
                ? $"1 to {MaxSpinStrikes} Strike, SpinEnd"
                : string.Join(", ", expected);
            throw Refuse(path, $"a {kind} skill needs the marks {wanted}, End");
        }
    }

    // As many strikes as the row has room for before SpinEnd and End, 1 to 6.
    private static SkillMarkKind[] Spin(int count)
    {
        int strikes = Math.Clamp(count - 2, 1, MaxSpinStrikes);
        SkillMarkKind[] expected = new SkillMarkKind[strikes + 1];
        expected[strikes] = SkillMarkKind.SpinEnd;      // the others stay Strike, the first value
        return expected;
    }

    // A measure that is absent is 0.
    private static float Float(string path, IReadOnlyDictionary<string, JsonElement> properties, string name, float max) =>
        properties.TryGetValue(name, out JsonElement element)
            ? ReadFloat(SkillsFileName, $"{path}.{name}", element, 0f, max)
            : 0f;

    private static int Int(string path, IReadOnlyDictionary<string, JsonElement> properties, string name, int min, int max) =>
        properties.TryGetValue(name, out JsonElement element)
            ? ReadInt(SkillsFileName, $"{path}.{name}", element, min, max)
            : 0;

    private static ContentValidationException Refuse(string path, string problem) => Fail(SkillsFileName, path, problem);
}
