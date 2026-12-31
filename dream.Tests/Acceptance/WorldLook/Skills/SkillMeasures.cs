using System.Buffers.Binary;
using System.Text;
using Dream.Client.Audio;
using Dream.Rendering.Effects;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Skills;

// The measures of the eight skill requirements, on plain data. Every bar is the author's own lenient reading unless
// its comment says otherwise.
internal static class SkillMeasures
{
    // A flash and two motes: the smallest thing that reads as an effect rather than a stray mote of dust.
    public const int Instances = 3;

    // Metres. A particle this close to one of the same cell in the quiet stretch is that one, drifted.
    private const float SamePlace = 0.5f;

    // Metres. A light this close to one of the quiet stretch is that one, flickering.
    private const float SameLight = 0.5f;

    // Metres round the caster or the target in which an effect is "on" them; a wolf is about 1.2 m long.
    public const float CasterRadius = 2f;
    public const float TargetRadius = 1.2f;

    // Degrees across the aim that a swing's trail has to cover: a third of Cleave's arc of 120 (skills.json).
    public const float SweepDegrees = 40f;

    // Metres the front of a bolt has to move on from where it is first seen: a sixth of its range of 18 (skills.json).
    public const float TravelMetres = 3f;

    // Metres from the caster beyond which something of a heal would be travelling away.
    public const float MendReach = 2.5f;

    // Peak of a 16 bit sample, as a part of full scale, below which a file counts as silent (-40 dB).
    private const float AudiblePeak = 0.01f;

    // What a cast adds: the instances that the quiet stretch does not have, leaving out the air's dust, whose motes drift
    // and come anew all the time. An effect made of the dust cells alone is not seen.
    public static FxInstance[] New(IReadOnlyList<FxInstance[]> quiet, FxInstance[] frame) =>
        [.. frame.Where(one => !IsDust(one) && !quiet.Any(before => before.Any(other =>
            (int)other.Frame == (int)one.Frame && Vector3.Distance(other.Position, one.Position) < SamePlace)))];

    // The four variants of the dust cell (FxFrame).
    private static bool IsDust(FxInstance one) => (int)one.Frame is >= (int)FxFrame.Dust0 and < (int)FxFrame.Dust0 + 4;

    // The most new instances that one frame has within a radius (on the ground plane) of a spot.
    public static int Most(IReadOnlyList<FxInstance[]> quiet, IReadOnlyList<FxInstance[]> frames, Vector3 spot, float radius) =>
        frames.Count == 0 ? 0 : frames.Max(frame => New(quiet, frame).Count(one => Flat(one.Position, spot) <= radius));

    // A light that burns near the spot and did not in the quiet stretch.
    public static bool NewLight(IReadOnlyList<Vector3[]> quiet, IReadOnlyList<Vector3[]> frames, Vector3 spot, float radius) =>
        frames.Any(frame => frame.Any(light => Flat(light, spot) <= radius
            && !quiet.Any(before => before.Any(other => Vector3.Distance(other, light) < SameLight))));

    // The span of bearings, in degrees from the aim, of everything new in front of the caster over all frames.
    public static float Spread(IReadOnlyList<FxInstance[]> quiet, IReadOnlyList<FxInstance[]> frames, Vector3 caster, Vector3 aim)
    {
        float low = float.MaxValue;
        float high = float.MinValue;
        foreach (FxInstance one in frames.SelectMany(frame => New(quiet, frame)))
        {
            (float along, float across) = OnAim(one.Position, caster, aim);
            // From half a metre to just past Cleave's range of 3.5 m.
            if (along > 0f && Flat(one.Position, caster) is >= 0.5f and <= 4f)
            {
                float bearing = MathHelper.RadiansToDegrees(MathF.Atan2(across, along));
                low = MathF.Min(low, bearing);
                high = MathF.Max(high, bearing);
            }
        }

        return high >= low ? high - low : 0f;
    }

    // How far the front of what flies along the aim moves on after it is first seen, in metres.
    public static float Advance(IReadOnlyList<FxInstance[]> quiet, IReadOnlyList<FxInstance[]> frames, Vector3 caster, Vector3 aim)
    {
        float? first = null;
        float most = 0f;
        foreach (FxInstance[] frame in frames)
        {
            float front = float.MinValue;
            foreach (FxInstance one in New(quiet, frame))
            {
                (float along, float across) = OnAim(one.Position, caster, aim);
                // A lane of 1.5 m to either side holds a bolt and its sparks.
                if (along > 0f && MathF.Abs(across) <= 1.5f)
                {
                    front = MathF.Max(front, along);
                }
            }

            if (front > float.MinValue)
            {
                first ??= front;
                most = MathF.Max(most, front - first.Value);
            }
        }

        return most;
    }

    // The farthest new instance from the caster on the ground plane.
    public static float Farthest(IReadOnlyList<FxInstance[]> quiet, IReadOnlyList<FxInstance[]> frames, Vector3 caster) =>
        frames.SelectMany(frame => New(quiet, frame)).Select(one => Flat(one.Position, caster)).DefaultIfEmpty(0f).Max();

    // The sounds that are a take's own: not an enemy's or a player's voice, not a moment of another requirement, not
    // heard in any of the other takes. The two sounds of a plain blow count as one, as which of them plays is chance.
    public static SoundId[] Own(IEnumerable<SoundId> heard, params IEnumerable<SoundId>[] others)
    {
        HashSet<SoundId> elsewhere = [.. others.SelectMany(sounds => sounds).Select(Same)];
        return [.. heard.Select(Same).Where(sound => !IsVoiceOrMoment(sound) && !elsewhere.Contains(sound)).Distinct().Order()];
    }

    // Those of the sounds whose files ship in audio/sfx and can be heard.
    public static SoundId[] Shipped(string id, IEnumerable<SoundId> sounds)
    {
        Late late = new(id);
        string folder = Path.Combine(RepoRoot.Find(), "dream", "audio", "sfx");
        return [.. sounds.Where(sound =>
        {
            string stem = (string)late.Call(typeof(SoundIds), "FileStem", sound)!;
            string[] files = [.. Directory.GetFiles(folder, $"{stem}*.wav").Where(file =>
            {
                string rest = Path.GetFileNameWithoutExtension(file)[stem.Length..];
                return rest.Length == 0 || (rest[0] == '_' && int.TryParse(rest.AsSpan(1), out _));
            })];
            return files.Length > 0 && files.All(file => IsAudible(File.ReadAllBytes(file)));
        })];
    }

    public static bool IsAudible(byte[] wav)
    {
        // The chunks of a RIFF file follow its twelve byte head; "data" holds the samples, which the game ships as
        // 16 bit.
        for (int at = 12; at + 8 <= wav.Length;)
        {
            int length = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(at + 4));
            if (Encoding.ASCII.GetString(wav, at, 4) == "data")
            {
                for (int i = at + 8; i + 2 <= Math.Min(at + 8 + length, wav.Length); i += 2)
                {
                    if (Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(i))) >= AudiblePeak * short.MaxValue)
                    {
                        return true;
                    }
                }

                return false;
            }

            at += 8 + length + (length & 1);
        }

        return false;
    }

    // Shows that the effect and sound measures can turn green and can refuse, on made-up data.
    public static void Check(string id)
    {
        Vector3 spot = new(10f, 1f, 10f);
        FxInstance Mote(float x, float z) => new() { Position = spot + new Vector3(x, 0f, z), Frame = (float)FxFrame.Spark0 };
        FxInstance[][] empty = [[]];
        FxInstance[] burst = [Mote(0f, 0f), Mote(0.2f, 0f), Mote(0f, 0.2f)];
        Assert.True(Most(empty, [burst], spot, TargetRadius) >= Instances, $"{id}: the measure refuses a burst of three motes");
        Assert.True(Most([burst], [burst], spot, TargetRadius) == 0, $"{id}: the measure takes what was there before for an effect");
        Vector3 aim = Vector3.UnitX;
        Assert.True(Spread(empty, [[Mote(1f, -1f), Mote(1f, 1f)]], spot, aim) >= SweepDegrees, $"{id}: the measure refuses a wide trail");
        Assert.True(Spread(empty, [[Mote(1f, 0f), Mote(2f, 0f)]], spot, aim) < SweepDegrees, $"{id}: the measure takes a straight line for a sweep");
        Assert.True(Advance(empty, [[Mote(1f, 0f)], [Mote(6f, 0f)]], spot, aim) >= TravelMetres, $"{id}: the measure refuses a mote flying 5 m");
        Assert.True(Advance(empty, [[Mote(1f, 0f)], [Mote(1f, 0f)]], spot, aim) < TravelMetres, $"{id}: the measure takes a still mote for a bolt");
        Assert.True(Farthest(empty, [burst], spot) <= MendReach, $"{id}: the measure refuses a heal that stays on the caster");
        Assert.True(Farthest(empty, [[Mote(6f, 0f)]], spot) > MendReach, $"{id}: the measure misses a mote 6 m away");
        Assert.True(Own([SoundId.Jump], [SoundId.Land]).SequenceEqual([SoundId.Jump]), $"{id}: the measure refuses a sound of its own");
        Assert.True(Own([SoundId.Hit, SoundId.WolfHurt], [SoundId.HitCritical]).Length == 0,
            $"{id}: the measure takes the plain blow or a voice for a sound of the skill");
        Assert.True(Shipped(id, [SoundId.Swing]).Length == 1, $"{id}: the measure refuses the shipped swing sound");
        byte[] silence = [.. "RIFF\0\0\0\0WAVEdata"u8, 4, 0, 0, 0, 0, 0, 0, 0];
        Assert.False(IsAudible(silence), $"{id}: the measure takes a silent file for a sound");
    }

    // The sound part of a requirement: the take must have at least this many sounds of its own that ship.
    public static void Sounds(string id, string stage, int wanted, IEnumerable<SoundId> heard, params IEnumerable<SoundId>[] others)
    {
        SoundId[] all = [.. heard];
        SoundId[] own = Shipped(id, Own(all, others));
        Assert.True(
            own.Length >= wanted,
            $"{id}: looked for {wanted} shipped, audible sound(s) that no other skill plays, for {stage}; "
            + $"found {own.Length} [{string.Join(", ", own)}] among what was heard [{string.Join(", ", all.Order())}]");
    }

    public static void Effect(string id, string what, int measured) =>
        Assert.True(measured >= Instances, $"{id}: looked for {what}: at least {Instances} new particles in one frame, measured {measured}");

    private static SoundId Same(SoundId sound) => sound == SoundId.HitCritical ? SoundId.Hit : sound;

    private static bool IsVoiceOrMoment(SoundId sound)
    {
        string name = sound.ToString();
        return name.EndsWith("Hurt", StringComparison.Ordinal) || name.EndsWith("Death", StringComparison.Ordinal)
            || name.EndsWith("Growl", StringComparison.Ordinal) || name.EndsWith("Howl", StringComparison.Ordinal)
            || sound is SoundId.LevelUp or SoundId.LootPickup;
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length;

    private static (float Along, float Across) OnAim(Vector3 point, Vector3 caster, Vector3 aim)
    {
        Vector3 to = point - caster;
        return ((to.X * aim.X) + (to.Z * aim.Z), (to.Z * aim.X) - (to.X * aim.Z));
    }
}
