using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R131_SkillsHitWhatCleaveHitsTests
{
    private const float Line = 44.5f;

    private static readonly Vector3 Stand = new(Line, 1.5f, 44.5f);
    private static readonly Vector3 Away = new(30.5f, 1.5f, 44.5f);
    private static readonly Vector3 NoEnemy = new(50f, 1f, 50f);

    // Metres ahead of the caster: the chosen place, the victim, and the near side of the cell row that the wall fills.
    // War Cry hits nothing and is not here.
    private static readonly (string Key, float Place, float Victim, float Wall)[] Skills =
    [
        ("skill.whirlwind", 2f, 2.5f, 0.5f),
        ("skill.leap-slam", 3f, 5f, 3.5f),
        ("skill.ground-slam", 4f, 4f, 1.5f),
        ("skill.dash-strike", 5f, 3f, 1.5f),
        ("skill.multishot", 4f, 4f, 1.5f),
        ("skill.falling-star", 6f, 8f, 6.5f),
        ("skill.frost-nova", 3f, 3.5f, 1.5f),
    ];

    // Hits on the one victim of each situation.
    private readonly record struct Hits(
        int Enemy, int Player, int ProtectedPlayer, int PeacefulPlayer, int EnemyBehindWall, int PlayerBehindWall, int BlocksLost);

    private static string? Judge(Hits h)
    {
        List<string> problems = [];
        if (h.Enemy == 0)
        {
            problems.Add("an enemy in the open was not hit");
        }

        if (h.Player == 0)
        {
            problems.Add("a player was not hit where the host allows it");
        }

        if (h.ProtectedPlayer > 0)
        {
            problems.Add("a protected player was hit");
        }

        if (h.PeacefulPlayer > 0)
        {
            problems.Add("a player was hit where the host forbids it");
        }

        if (h.EnemyBehindWall > 0 || h.PlayerBehindWall > 0)
        {
            problems.Add("a wall did not shield");
        }

        if (h.BlocksLost > 0)
        {
            problems.Add("blocks were damaged");
        }

        return problems.Count == 0 ? null : string.Join(", ", problems);
    }

    [NewSkillsAcceptanceFact("R131")]
    public void EverySkill_HitsEnemiesAndAllowedPlayers_AndNotThroughWalls()
    {
        Assert.True(Judge(new Hits(1, 1, 0, 0, 0, 0, 0)) == null, "R131: the measure refuses a good example");
        Assert.True(Judge(new Hits(1, 1, 0, 0, 1, 0, 0)) != null, "R131: the measure accepts a hit through a wall");

        List<string> problems = [];
        foreach ((string key, float place, float victim, float wall) in Skills)
        {
            if (!ContentCatalog.Shipped.TryGetSkill(key, out SkillDefinition skill))
            {
                problems.Add($"{key}: not in the content");
                continue;
            }

            Hits hits = default;
            string? refused = null;
            Arena.Run("R131", arena =>
            {
                Fighter caster = arena.Join("caster", Stand);
                Fighter other = arena.Join("other", Away);
                caster.SteadyDamage(10);
                EnemyActor enemy = arena.Enemy(NoEnemy);
                Vector3 ahead = new(Line, 1.5f, Stand.Z + victim);

                // Casts once with the victim in place and counts the hits on it.
                int Cast(int targetId)
                {
                    caster.Place(Stand);
                    caster.Refresh();
                    other.Refresh();
                    int before = arena.Hits.Count;
                    Answer answer = caster.Cast(key, Vector3.UnitZ, new Vector3(Line, 1f, Stand.Z + place));
                    if (!answer.Accepted)
                    {
                        refused = answer.Raw == null ? "no answer" : answer.Reason;
                        return 0;
                    }

                    arena.Step(skill.Timing.EndTick + skill.FlightTicks + 8);
                    return arena.Hits.Skip(before).Count(hit => hit.TargetId == targetId);
                }

                int OnEnemy()
                {
                    arena.Hold(enemy, ahead with { Y = 1f });
                    int count = Cast(enemy.Combatant.Actor.Id);
                    arena.Hold(enemy, NoEnemy);
                    return count;
                }

                int OnPlayer(bool isProtected)
                {
                    other.Protected = isProtected;
                    other.Seat.ProtectedThroughTick = isProtected ? ulong.MaxValue : 0;
                    other.Place(ahead);
                    int count = Cast(other.ActorId);
                    other.Protected = true;
                    other.Place(Away);
                    return count;
                }

                int open = OnEnemy();
                if (refused != null)
                {
                    return;
                }

                int player = OnPlayer(isProtected: false);
                int shielded = OnPlayer(isProtected: true);

                // A wall six cells wide and three high across the way.
                Vector3[] cells = [.. from x in Enumerable.Range(42, 6) from y in Enumerable.Range(1, 3)
                    select new Vector3(x, y, (int)(Stand.Z + wall))];
                arena.Block(cells);
                int beforeWall = arena.Hits.Count;
                int walledEnemy = OnEnemy();
                int walledPlayer = OnPlayer(isProtected: false);

                // A cell that takes a new block has lost its own.
                int lost = cells.Count(cell => arena.World.Map.AddCube(cell));
                lost += arena.Hits.Skip(beforeWall).Count(hit => hit.TargetId != enemy.Combatant.Actor.Id && hit.TargetId != other.ActorId);
                hits = new Hits(open, player, shielded, 0, walledEnemy, walledPlayer, lost);
            }, pvp: true);

            if (refused == null)
            {
                Arena.Run("R131", arena =>
                {
                    Fighter caster = arena.Join("caster", Stand);
                    Fighter other = arena.Join("other", new Vector3(Line, 1.5f, Stand.Z + victim));
                    other.Protected = false;
                    other.Seat.ProtectedThroughTick = 0;
                    caster.SteadyDamage(10);
                    caster.Refresh();
                    Answer answer = caster.Cast(key, Vector3.UnitZ, new Vector3(Line, 1f, Stand.Z + place));
                    if (!answer.Accepted)
                    {
                        refused = answer.Reason;
                        return;
                    }

                    arena.Step(skill.Timing.EndTick + skill.FlightTicks + 8);
                    hits = hits with { PeacefulPlayer = arena.HitsOn(other).Count() };
                });
            }

            if (refused != null)
            {
                problems.Add($"{skill.DisplayName}: the server refused it: {refused}");
            }
            else if (Judge(hits) is string problem)
            {
                problems.Add($"{skill.DisplayName}: {problem}");
            }
        }

        Assert.True(problems.Count == 0, $"R131: {string.Join("; ", problems)}");
    }
}
