using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R017, as D-09 decides it: from the cast to the last strike the player of the other seven skills stands fast, apart from
// the way of leap and dash, and cannot jump; in the follow-through they walk again.
public sealed class R017_OtherSkillsHoldThePlayerTests
{
    private const string Id = "R017";

    private static readonly Vector3 From = new(44.5f, 1.5f, 40.5f);

    private static readonly string[] Others =
    [
        "skill.leap-slam", "skill.ground-slam", "skill.dash-strike", "skill.multishot", "skill.falling-star",
        "skill.frost-nova", "skill.war-cry"
    ];

    [NewSkillsAcceptanceFact(Id)]
    public void TheOtherSevenHoldTheCasterUntilTheLastStrike()
    {
        Dictionary<int, Vector3> stands = new() { [1] = Vector3.Zero, [2] = Vector3.Zero, [10] = Vector3.UnitZ };
        Dictionary<int, Vector3> strays = new() { [1] = Vector3.Zero, [2] = Vector3.UnitX, [10] = Vector3.UnitZ };
        Measures.Proves(Id, Measures.NotHeld("made up", stands, stands, 2), Measures.NotHeld("made up", stands, strays, 2));

        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", From);
            List<string> wrong = [];
            foreach (string key in Others)
            {
                SkillDefinition skill = Casts.Row(Id, key);
                // The way of leap and dash is the same in both casts, so only what the input adds shows.
                if (Watch(arena, caster, skill, PlayerMoveIntent.None) is not { } idle
                    || Watch(arena, caster, skill, new PlayerMoveIntent(1f, 1f, JumpPressed: true)) is not { } pushed)
                {
                    wrong.Add($"{key}: the server refused it");
                }
                else if (Measures.NotHeld(key, idle, pushed, skill.Timing.LockTicks) is string fault)
                {
                    wrong.Add(fault);
                }
            }

            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }

    // The body by tick after the start, with this input held from the answer until 8 ticks past the lock. Null: refused.
    private static Dictionary<int, Vector3>? Watch(Arena arena, Fighter caster, SkillDefinition skill, PlayerMoveIntent input)
    {
        caster.Move = PlayerMoveIntent.None;
        caster.Refresh();
        caster.Place(From);
        // A place 4 m ahead on the flat ground, for the two skills that take one.
        Answer answer = caster.Cast(skill.Key, Vector3.UnitZ, new Vector3(From.X, 1f, From.Z + 4f));
        if (!answer.Accepted)
        {
            return null;
        }

        Dictionary<int, Vector3> path = [];
        caster.Move = input;
        while (arena.Tick < answer.Start + (ulong)skill.Timing.LockTicks + 8)
        {
            arena.Step();
            path[(int)(arena.Tick - answer.Start)] = caster.Position;
        }

        caster.Move = PlayerMoveIntent.None;
        Casts.StepTo(arena, answer.Start, skill.Timing.EndTick + 8);
        return path;
    }
}
