using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// Which damage belongs to which cast, so that a skill's hits sound as its own. Only Whirlwind, Dash Strike and
// Multishot have such a sound. A strike counts 0.2 s to both sides, since another's cast may be shown later than
// its damage arrives, and sounds once however many it hits. A wrong match costs one wrong sound.
public sealed class SkillHitSounds
{
    private const float Window = 0.2f;
    private const float Slack = 0.5f;
    private const float Volume = 0.7f;
    private const float EyeAboveFeet = 0.85f;
    private const float EyeAboveBody = 0.35f;
    private const int Remembered = 4 * RunningCast.MaxCasts;

    private readonly ISkillFxStage _stage;
    private readonly ISkillFxWorld _world;
    private readonly ContentCatalog _content;

    // The strikes that have sounded, the oldest forgotten first. A serial is never 0.
    private readonly (int Serial, int Strike)[] _sounded = new (int, int)[Remembered];
    private int _next;

    public SkillHitSounds(ISkillFxStage stage, ISkillFxWorld world)
        : this(stage, world, ContentCatalog.Shipped)
    {
    }

    internal SkillHitSounds(ISkillFxStage stage, ISkillFxWorld world, ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        _stage = stage;
        _world = world;
        _content = content;
    }

    // The index of the cast the damage belongs to, else -1. The youngest of those that fit.
    public int OnDamage(ReadOnlySpan<CastView> casts, int targetActorId, Vector3 place)
    {
        int found = -1;
        int foundStrike = 0;
        SkillSound foundSound = default;
        for (int i = 0; i < casts.Length; i++)
        {
            CastView cast = casts[i];
            if (cast.CasterActorId != targetActorId &&
                (found < 0 || cast.AgeSeconds < casts[found].AgeSeconds) &&
                TryMatch(in cast, place, out int strike, out SkillSound sound))
            {
                (found, foundStrike, foundSound) = (i, strike, sound);
            }
        }

        if (found >= 0)
        {
            Play(casts[found], foundStrike, foundSound, place);
        }

        return found;
    }

    // On a join.
    internal void Clear()
    {
        Array.Clear(_sounded);
        _next = 0;
    }

    private void Play(in CastView cast, int strike, SkillSound sound, Vector3 place)
    {
        (int, int) key = (cast.Serial, strike);
        if (Array.IndexOf(_sounded, key) >= 0)
        {
            return;
        }

        _sounded[_next] = key;
        _next = (_next + 1) % Remembered;
        _stage.Sound(sound, place, Volume, new LookFrame { Cast = cast }.Pitch);
    }

    private bool TryMatch(in CastView cast, Vector3 place, out int strike, out SkillSound sound)
    {
        strike = 0;
        sound = default;
        SkillLook look = SkillLooks.Of(cast.SkillKey);
        if (look is not (SkillLook.Whirlwind or SkillLook.DashStrike or SkillLook.Multishot) ||
            !_content.TryGetSkill(cast.SkillKey, out SkillDefinition skill) ||
            !TryStrike(skill, look, in cast, out strike))
        {
            return false;
        }

        Vector3 eye = cast.Feet + new Vector3(0f, EyeAboveFeet, 0f);
        if (look == SkillLook.Whirlwind)
        {
            // It turns around the body as it is now.
            if (!_world.TryBody(cast.CasterActorId, out Vector3 body))
            {
                return false;
            }

            eye = body + new Vector3(0f, EyeAboveBody, 0f);
        }

        sound = look switch
        {
            SkillLook.Whirlwind => SkillSound.WhirlwindHit,
            SkillLook.DashStrike => SkillSound.DashStrikeHit,
            _ => SkillSound.MultishotHit
        };
        StrikePlace from = new(eye, eye, cast.Direction, cast.Target ?? default);
        return SkillShapes.TryWhole(skill, in from, out StrikeShape shape) && SkillShapes.Contains(in shape, place, Slack);
    }

    // The strike whose window holds the age of the cast; of two, the nearer one. None after an early end.
    private static bool TryStrike(SkillDefinition skill, SkillLook look, in CastView cast, out int strike)
    {
        strike = -1;
        float nearest = float.PositiveInfinity;
        ReadOnlySpan<SkillMark> kinds = skill.Timing.Marks.Span;
        ReadOnlySpan<float> marks = cast.Marks.Span;
        SkillMarkKind opens = look switch
        {
            SkillLook.Whirlwind => SkillMarkKind.Strike,
            SkillLook.DashStrike => SkillMarkKind.Depart,
            _ => SkillMarkKind.Release
        };
        for (int i = 0; i < kinds.Length && i < marks.Length; i++)
        {
            if (kinds[i].Kind != opens)
            {
                continue;
            }

            float from = marks[i];
            float to = look switch
            {
                SkillLook.DashStrike => MarkOf(kinds, marks, SkillMarkKind.Arrive),
                SkillLook.Multishot => from + (skill.FlightTicks / (float)SimulationClock.AuthoritativeTicksPerSecond),
                _ => from
            };
            float age = cast.AgeSeconds;
            // EndedAtSeconds is infinite while nothing has cut the cast short.
            if (!(from <= cast.EndedAtSeconds && age >= from - Window && age <= to + Window &&
                  age <= cast.EndedAtSeconds))
            {
                continue;
            }

            float away = MathF.Max(0f, MathF.Max(from - age, age - to));
            if (away < nearest)
            {
                (strike, nearest) = (i, away);
            }
        }

        return strike >= 0;
    }

    // The first mark of a kind; NaN when the cast has none, so that no age lies before it.
    private static float MarkOf(ReadOnlySpan<SkillMark> kinds, ReadOnlySpan<float> marks, SkillMarkKind kind)
    {
        for (int i = 0; i < kinds.Length && i < marks.Length; i++)
        {
            if (kinds[i].Kind == kind)
            {
                return marks[i];
            }
        }

        return float.NaN;
    }
}
