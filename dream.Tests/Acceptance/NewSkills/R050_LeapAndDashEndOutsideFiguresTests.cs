using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Terrain;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R050_LeapAndDashEndOutsideFiguresTests
{
    [NewSkillsAcceptanceFact("R050")]
    public void LeapAndDashLeaveNobodyInAnotherFigure()
    {
        Assert.True(Measure.InEnemy(Site.Body(44.5f, 46.3f), Site.Ground(44.5f, 46f)), "R050: the measure does not see a body in an enemy");
        Assert.False(Measure.InEnemy(Site.Body(44.5f, 45f), Site.Ground(44.5f, 46f)), "R050: the measure calls a body beside an enemy inside it");
        Assert.True(Measure.InPlayer(Site.Body(44.9f, 46.4f), Site.Body(44.5f, 46f)), "R050: the measure does not see a body in a player");
        Assert.False(Measure.InPlayer(Site.Body(44.5f, 45f), Site.Body(44.5f, 46f)), "R050: the measure calls a body beside a player inside it");

        List<string> wrong = [];
        foreach (string skill in new[] { Site.Leap, Site.Dash })
        {
            // The figure stands where the way would end: an enemy, another player, or an enemy that steps there while
            // the body is under way.
            foreach (string figure in new[] { "an enemy", "a player", "an enemy that steps in" })
            {
                Arena.Run("R050", arena =>
                {
                    Fighter caster = Site.Caster(arena, 44.5f, 40f);
                    float end = skill == Site.Leap ? 46f : 45f;
                    Vector3? target = skill == Site.Leap ? Site.Ground(44.5f, end) : null;
                    // A way on open ground first: the skill is there and moves the body.
                    Way open = Way.MustCast(arena, caster, skill, Vector3.UnitZ, target);
                    // At least 4 m on open ground: under both "about 5 m" of the dash and the point 6 m away (the author's own).
                    Assert.True(Measure.Flat(open.From, open.To) >= 4f, $"R050: {skill} moved the body only {Measure.Flat(open.From, open.To):0.00} m on open ground");
                    Site.Again(arena, caster, 44.5f, 40f);

                    Fighter? other = figure == "a player" ? arena.Join("other", Site.Body(44.5f, end)) : null;
                    Dream.Simulation.Enemies.EnemyActor? enemy = other == null
                        ? arena.Enemy(Site.Ground(figure == "an enemy" ? 44.5f : 50f, end))
                        : null;
                    arena.Step(8);
                    bool stepped = false;

                    // The server may refuse a place where somebody stands.
                    Way way = Way.Cast(arena, caster, skill, Vector3.UnitZ, target, path =>
                    {
                        if (figure == "an enemy that steps in" && !stepped && path[^1].Z > 40.2f)
                        {
                            arena.Hold(enemy!, Site.Ground(44.5f, end));
                            stepped = true;
                        }
                    });
                    if (figure == "an enemy that steps in" && !stepped)
                    {
                        wrong.Add($"{skill}, {figure}: the body never set out");
                    }
                    else if (other != null ? Measure.InPlayer(way.To, other.Position) : Measure.InEnemy(way.To, enemy!.Position))
                    {
                        wrong.Add($"{skill}, {figure}: ended at {way.To}, the figure is at {other?.Position ?? enemy!.Position}");
                    }
                });
            }
        }

        Assert.True(wrong.Count == 0, $"R050: a way left the body inside a figure: {string.Join("; ", wrong)}");
    }
}
