using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// ChangedContent exchanges the content of the whole process, so this runs alone.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R045_CleaveWindowComesFromTheContentTests
{
    private const string Id = "R045";
    private const string Cleave = "skill.cleave";
    private const int Later = 12;

    private static readonly Vector3 Near = new(44.5f, 1f, 42f);
    private static readonly Vector3 Far = new(44.5f, 1f, 47f);

    // The window at the base, in ticks from the cast (skills.json and MeleeArcSwing there): the first hit at 8, a
    // target that steps in at 13 is still hit, one at 14 is not.
    private static readonly Window Base = new(FirstHit: 8, HitAtLast: true, HitAfter: false);

    [NewSkillsAcceptanceFact(Id)]
    public void TheShippedContentGivesTheWindowOfTheBaseAndAChangedOneMovesIt()
    {
        SkillTiming timing = Eight.Row(Id, Cleave).Timing;
        Assert.True(timing.TickOf(SkillMarkKind.StrikeBegin) == 8 && timing.TickOf(SkillMarkKind.StrikeEnd) == 14,
            $"{Id}: the content gives Cleave the window {timing.TickOf(SkillMarkKind.StrikeBegin)} to {timing.TickOf(SkillMarkKind.StrikeEnd)}, not 8 to 14");

        Window shipped = Measure(end: 14);
        Assert.True(shipped == Base, $"{Id}: with the shipped content Cleave measured {shipped}, the base has {Base}");

        Window moved = null!;
        ChangedContent.Run(Id, rows => Eight.Later(rows[Cleave], Later), () => moved = Measure(14 + Later));

        // The moved window is also the bad example: the comparison with the base refuses it.
        Assert.True(moved != Base, $"{Id}: with marks {Later} ticks later Cleave still hits in the window of the base");
        Assert.True(moved == Base with { FirstHit = 8 + Later },
            $"{Id}: with marks {Later} ticks later Cleave measured {moved}");
    }

    // end: where the window is expected to end, to know when a target has to step in.
    private static Window Measure(int end)
    {
        Window measured = null!;
        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", new Vector3(44.5f, 1.5f, 40f));
            EnemyActor enemy = arena.Enemy(Near);
            int endTick = Eight.Row(Id, Cleave).Timing.EndTick;

            ulong start = caster.MustCast(Cleave, Vector3.UnitZ);
            arena.Step(endTick);
            Hit[] hits = [.. arena.HitsOn(enemy).Where(hit => hit.Tick >= start)];
            Assert.True(hits.Length > 0, $"{Id}: Cleave did not hit an enemy 2 m ahead");

            bool StepsIn(int age)
            {
                caster.Refresh();
                arena.Hold(enemy, Far);
                arena.Step(2);
                ulong cast = caster.MustCast(Cleave, Vector3.UnitZ);
                while (arena.Tick < cast + (ulong)age - 1)
                {
                    arena.Step();
                }

                arena.Hold(enemy, Near);
                arena.Step(endTick);
                return arena.HitsOn(enemy).Any(hit => hit.Tick >= cast);
            }

            measured = new Window((int)(hits[0].Tick - start), StepsIn(end - 1), StepsIn(end));
        });
        return measured;
    }

    private sealed record Window(int FirstHit, bool HitAtLast, bool HitAfter);
}
