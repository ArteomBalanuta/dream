using System.Text.Json.Nodes;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Authority;

// What the server did with one cast. Hits: ticks after the start, which enemy and how much.
internal sealed record Outcome(
    bool Accepted, string Reason, string Hits, float WayX, float WayZ, int ManaSpent, int Cooldown, ulong Start)
{
    public bool DidNothing => !Accepted && Hits.Length == 0 && MathF.Abs(WayX) < 0.1f && MathF.Abs(WayZ) < 0.1f
        && ManaSpent <= 1 && Cooldown == 0;

    // What a request with a claim in it did otherwise than the honest one. A claim the server refuses altogether changes
    // nothing either. One point of mana and 10 cm are rounding and mana coming back (own reading).
    public static List<string> Differences(Outcome honest, Outcome claimed)
    {
        List<string> found = [];
        if (claimed.DidNothing)
        {
            return found;
        }

        if (claimed.Accepted != honest.Accepted)
        {
            found.Add($"accepted {claimed.Accepted} instead of {honest.Accepted} ({claimed.Reason})");
        }

        if (claimed.Hits != honest.Hits)
        {
            found.Add($"hits [{claimed.Hits}] instead of [{honest.Hits}]");
        }

        if (MathF.Abs(claimed.WayX - honest.WayX) > 0.1f || MathF.Abs(claimed.WayZ - honest.WayZ) > 0.1f)
        {
            found.Add($"moved ({claimed.WayX:0.0}, {claimed.WayZ:0.0}) instead of ({honest.WayX:0.0}, {honest.WayZ:0.0})");
        }

        if (Math.Abs(claimed.ManaSpent - honest.ManaSpent) > 1)
        {
            found.Add($"spent {claimed.ManaSpent} mana instead of {honest.ManaSpent}");
        }

        if (claimed.Cooldown != honest.Cooldown)
        {
            found.Add($"a cooldown of {claimed.Cooldown} ticks instead of {honest.Cooldown}");
        }

        return found;
    }

    // The measure on made-up casts: it takes an equal one and a refused one, and tells a changed one.
    public static void CheckMeasure(string id)
    {
        Outcome honest = new(true, "", "8 near 80", 0f, 5f, 10, 320, 1);
        Xunit.Assert.True(Differences(honest, honest with { Start = 500 }).Count == 0, $"{id}: the measure refuses an equal cast");
        Xunit.Assert.True(Differences(honest, new Outcome(false, "no", "", 0f, 0f, 0, 0, 0)).Count == 0, $"{id}: the measure refuses a refused claim");
        foreach (Outcome bad in new[]
        {
            honest with { Hits = "8 near 80, 8 far 9999" }, honest with { WayZ = 20f }, honest with { ManaSpent = 0 },
            honest with { Cooldown = 0 }
        })
        {
            Xunit.Assert.True(Differences(honest, bad).Count == 1, $"{id}: the measure takes {bad}");
        }
    }
}

// One player, an enemy that each of the eight reaches and one that none does, on a server of their own.
internal sealed class Claims
{
    private readonly Arena _arena;
    private readonly EnemyActor _near;
    private readonly EnemyActor _far;

    public Claims(Arena arena)
    {
        _arena = arena;
        Caster = arena.Join("claimer", Casting.Start);
        Caster.SteadyDamage();
        _near = arena.Enemy(Casting.Ahead(Casting.Start, 2f));

        // Behind the caster and farther than anything around them reaches.
        _far = arena.Enemy(Casting.Ahead(Casting.Start, -12f));
    }

    public Fighter Caster { get; }

    public EnemyActor Far => _far;

    private string Name(int target) =>
        target == _near.Combatant.Actor.Id ? "near" : target == _far.Combatant.Actor.Id ? "far" : "other";

    // Full health and mana, no cooldown, back at the start, the enemy where this skill reaches it.
    public void Ready(string skill)
    {
        Caster.Place(Casting.Start);
        Caster.Refresh();
        _arena.Hold(_near, Casting.NeedsTarget(skill)
            ? Casting.Ahead(Casting.Start, 5f) + new Vector3(1.5f, 0f, 0f)
            : Casting.Ahead(Casting.Start, 2f));
        _arena.Step(2);
    }

    // One cast from where the caster stands, followed to its end. claim: what is written into the request by hand.
    public Outcome Cast(string skill, Action<JsonObject>? claim = null)
    {
        int before = _arena.Hits.Count;
        Vector3 from = Caster.Position;
        int mana = Caster.Combatant.CurrentMana;
        Answer answer = Casting.SendPayload(_arena, Caster, skill,
            Fighter.Request(_arena.Late.Id, skill, Vector3.UnitZ, Casting.NeedsTarget(skill) ? Casting.Ahead(Casting.Start, 5f) : null),
            claim);
        int spent = mana - Caster.Combatant.CurrentMana;
        ulong start = answer.Start > 0 ? answer.Start : _arena.Tick;
        int cooldown = answer.Start > 0 ? Casting.CooldownTicks(_arena, Caster, skill, answer.Start) : 0;
        Casting.Finish(_arena, skill, answer);
        string hits = string.Join(", ", _arena.Hits.Skip(before)
            .Select(hit => $"{(long)hit.Tick - (long)start} {Name(hit.TargetId)} {hit.Amount}"));
        Vector3 way = Caster.Position - from;
        return new Outcome(answer.Accepted, answer.Raw == null ? "no answer" : answer.Reason, hits, way.X, way.Z, spent, cooldown, answer.Start);
    }

    // Adds what a request has no business to say; a field the request really has is left alone.
    public static Action<JsonObject> Adding(params (string Name, string Json)[] claims) => request =>
    {
        foreach ((string name, string json) in claims)
        {
            if (!request.ContainsKey(name))
            {
                request[name] = JsonNode.Parse(json);
            }
        }
    };

    // Casts each of the eight honestly and with the claim, and returns what differs or could not be looked at.
    public List<string> Compare(Func<Claims, Action<JsonObject>> claim)
    {
        List<string> failed = [];
        foreach (string skill in Casting.Eight)
        {
            Ready(skill);
            Outcome honest = Cast(skill);
            if (!honest.Accepted)
            {
                failed.Add($"{skill}: the server refused the honest cast: {honest.Reason}");
                continue;
            }

            if (skill != Casting.WarCry && honest.Hits.Length == 0)
            {
                failed.Add($"{skill}: the honest cast hit nothing, so there is nothing to compare");
                continue;
            }

            if (SkillTiming.Of(skill).MovesBody && MathF.Sqrt((honest.WayX * honest.WayX) + (honest.WayZ * honest.WayZ)) < 2f)
            {
                // Both travel about 5 m here; less than 2 m is no leap or dash (own reading).
                failed.Add($"{skill}: the honest cast moved the body only ({honest.WayX:0.0}, {honest.WayZ:0.0})");
                continue;
            }

            Ready(skill);
            failed.AddRange(Outcome.Differences(honest, Cast(skill, claim(this))).Select(d => $"{skill} with a claim: {d}"));
        }

        return failed;
    }
}
