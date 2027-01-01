using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R016, with D-09: during Whirlwind the player walks, runs and turns as usual, but does not jump.
public sealed class R016_WhirlwindLetsThePlayerWalkTests
{
    private const string Id = "R016";

    private static readonly Vector3 From = new(44.5f, 1.5f, 40.5f);

    [NewSkillsAcceptanceFact(Id)]
    public void TheCasterWalksRunsAndTurnsWhileWhirlwindRuns()
    {
        Measures.Proves(Id, Measures.WalkTooShort("walking", 3.4f, 3.6f), Measures.WalkTooShort("walking", 0.2f, 3.6f));

        Arena.Run(Id, arena =>
        {
            SkillDefinition whirlwind = Casts.Row(Id, "skill.whirlwind");
            Fighter caster = arena.Join("caster", From);
            List<string> wrong = [];
            foreach ((string how, PlayerMoveIntent move, Vector3 facing) in new[]
            {
                ("walking", new PlayerMoveIntent(1f, 0f), Vector3.UnitZ),
                ("running", new PlayerMoveIntent(1f, 0f, SprintHeld: true), Vector3.UnitZ),
                ("walking after a turn", new PlayerMoveIntent(1f, 0f), Vector3.UnitX)
            })
            {
                Reset(arena, caster, whirlwind);
                ulong start = caster.MustCast(whirlwind.Key, Vector3.UnitZ);
                int ticks = (int)(start + (ulong)whirlwind.Timing.LockTicks - arena.Tick);
                float casting = Way(arena, caster, move, facing, ticks);

                Reset(arena, caster, whirlwind);
                float free = Way(arena, caster, move, facing, ticks);
                if (Measures.WalkTooShort(how, casting, free) is string fault)
                {
                    wrong.Add(fault);
                }
            }

            PlayerMoveIntent jump = new(0f, 0f, JumpPressed: true);
            Reset(arena, caster, whirlwind);
            float freeRise = Rise(arena, caster, jump, 30);
            Assert.True(freeRise > 0.3f, $"{Id}: nothing to look at, a jump without a cast rose {freeRise:0.00} m");
            Reset(arena, caster, whirlwind);
            ulong cast = caster.MustCast(whirlwind.Key, Vector3.UnitZ);
            float rise = Rise(arena, caster, jump, (int)(cast + (ulong)whirlwind.Timing.LockTicks - arena.Tick));
            // A jump rises far more; 0.15 m is the author's own, lenient.
            if (rise > 0.15f)
            {
                wrong.Add($"the caster jumped {rise:0.00} m during Whirlwind (D-09)");
            }

            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }

    // Lets the last cast run out, then stands the caster at the start, ready to cast.
    private static void Reset(Arena arena, Fighter caster, SkillDefinition skill)
    {
        caster.Move = PlayerMoveIntent.None;
        caster.Facing = Vector3.UnitZ;
        arena.Step(skill.Timing.EndTick + 8);
        caster.Refresh();
        caster.Place(From);
    }

    // Metres covered towards the facing.
    private static float Way(Arena arena, Fighter caster, PlayerMoveIntent move, Vector3 facing, int ticks)
    {
        Vector3 before = caster.Position;
        caster.Move = move;
        caster.Facing = facing;
        arena.Step(ticks);
        caster.Move = PlayerMoveIntent.None;
        return Vector3.Dot(caster.Position - before, facing);
    }

    private static float Rise(Arena arena, Fighter caster, PlayerMoveIntent move, int ticks)
    {
        float ground = caster.Position.Y;
        float highest = ground;
        caster.Move = move;
        for (int i = 0; i < ticks; i++)
        {
            arena.Step();
            highest = Math.Max(highest, caster.Position.Y);
        }

        caster.Move = PlayerMoveIntent.None;
        return highest - ground;
    }
}
