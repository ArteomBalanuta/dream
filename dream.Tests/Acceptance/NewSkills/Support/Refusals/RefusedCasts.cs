using Dream.Simulation.Players;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Refusals;

// One cast that the server has to refuse. Setup says why the situation could not be made, null when it was.
// CooldownKept: the cooldown of the skill is as it was before, and one that was running ends when it would have.
internal sealed record Refusal(
    string Case, string? Setup, bool Accepted, string Reason, int ManaBefore, int ManaAfter, bool CooldownKept);

// The refusals of scenario 3 of the specification's architecture, each with Falling Star on a server of its own.
internal static class RefusedCasts
{
    public const string Mana = "too little mana";
    public const string Running = "a running cast";
    public const string Cooldown = "on cooldown";
    public const string Mode = "outside Combat mode";
    public const string Place = "a place out of range";

    private const string Star = "skill.falling-star";

    private static readonly Vector3 Stand = new(44.5f, 1.5f, 44.5f);
    private static readonly Vector3 Free = new(44.5f, 1f, 52.5f);

    public static string UnknownSkill => CastChecks.Say(CastRefusal.UnknownSkill);

    // One server for all five. The refusals that need no earlier cast come first.
    public static List<Refusal> All(string id)
    {
        if (!ContentCatalog.Shipped.TryGetSkill(Star, out SkillDefinition skill))
        {
            return [new Refusal("Falling Star", "the content does not have it", false, "", 0, 0, false)];
        }

        List<Refusal> refusals = [];
        Arena.Run(id, arena =>
        {
            Fighter caster = arena.Join("caster", Stand);
            caster.Refresh();

            // 5 short, so that what regenerates in a tick does not make it enough.
            caster.Combatant.SetMana(skill.ManaCost - 5);
            refusals.Add(Ask(Mana, caster, Free));

            caster.Refresh();
            refusals.Add(Ask(Place, caster, Stand with { Y = 1f, Z = Stand.Z - (skill.Range * 2f) }));

            caster.Refresh();
            caster.Mode = PlayerInteractionMode.Building;
            arena.Step(2);
            refusals.Add(Ask(Mode, caster, Free));
            caster.Mode = PlayerInteractionMode.Combat;
            arena.Step(2);

            caster.Refresh();
            refusals.Add(DuringACast(arena, caster));

            // Past whatever the running case started.
            arena.Step(128);
            caster.Refresh();
            refusals.Add(OnItsCooldown(arena, caster, skill));
        });
        return refusals;
    }

    private static Refusal DuringACast(Arena arena, Fighter caster)
    {
        Answer spin = caster.Cast("skill.whirlwind", Vector3.UnitZ);
        if (!spin.Accepted)
        {
            return NotMade(Running, "Whirlwind", spin);
        }

        caster.Combatant.SetMana(caster.Combatant.MaxMana);
        return Ask(Running, caster, Free);
    }

    private static Refusal OnItsCooldown(Arena arena, Fighter caster, SkillDefinition skill)
    {
        Answer first = caster.Cast(Star, Vector3.UnitZ, Free);
        if (!first.Accepted)
        {
            return NotMade(Cooldown, "the first Falling Star", first);
        }

        arena.Step(skill.Timing.EndTick + 8);
        caster.Combatant.SetMana(caster.Combatant.MaxMana);
        Refusal second = Ask(Cooldown, caster, Free);
        ulong ready = first.Start + (ulong)skill.CooldownTicks;
        while (arena.Tick < ready - 2)
        {
            arena.Step();
        }

        bool early = caster.IsReady(Star);
        arena.Step(4);
        return second with { CooldownKept = second.CooldownKept && !early && caster.IsReady(Star) };
    }

    private static Refusal NotMade(string name, string what, Answer answer) =>
        new(name, $"the server refused {what}: {(answer.Raw == null ? "no answer" : answer.Reason)}", false, "", 0, 0, false);

    private static Refusal Ask(string name, Fighter caster, Vector3 target)
    {
        int mana = caster.Combatant.CurrentMana;
        bool ready = caster.IsReady(Star);
        Answer answer = caster.Cast(Star, Vector3.UnitZ, target);
        return new Refusal(
            name, answer.Raw == null ? "no answer" : null, answer.Accepted, answer.Reason,
            mana, caster.Combatant.CurrentMana, caster.IsReady(Star) == ready);
    }
}
