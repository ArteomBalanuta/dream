using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Prediction;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R132 with D-17: a leap to a place where nobody can stand is refused with a reason; with something in the way it ends
// before it.
public sealed class R132_LeapToABlockedPlaceIsRefusedOrShortenedTests
{
    private const string Leap = "skill.leap-slam";

    private static readonly Vector3 Home = new(44.5f, 1.5f, 44.5f);

    [NewSkillsAcceptanceFact("R132")]
    public void A_place_where_nobody_can_stand_is_refused_with_a_reason()
    {
        Assert.True(Refused(new Answer(false, "Skill rejected: that place is too high.", 0, null), 0f, 0), "R132: the measure refuses a good refusal");
        Assert.False(Refused(new Answer(true, "", 1, null), 5f, 15), "R132: the measure lets an accepted cast pass");
        Assert.False(Refused(new Answer(false, CastChecks.Say(CastRefusal.UnknownSkill), 0, null), 0f, 0), "R132: the measure passes an unknown skill");
        Assert.False(Refused(new Answer(false, "", 0, null), 0f, 0), "R132: the measure passes a refusal without a reason");

        Arena.Run("R132", arena =>
        {
            Fighter fighter = arena.Join("leaper", Home);

            // A free place is accepted: the refusals below are about their places.
            fighter.MustCast(Leap, target: new Vector3(49.5f, 1f, 44.5f));
            arena.Step(SkillTiming.Of(Leap).EndTick + 1);

            // A pillar of three blocks: its top is 3 m up, its foot is inside it.
            arena.Block(new Vector3(49, 1, 40), new Vector3(49, 2, 40), new Vector3(49, 3, 40));
            (string Name, Vector3 From, Vector3 To)[] places =
            [
                ("beyond the edge of the map", new Vector3(52.5f, 1.5f, 44.5f), new Vector3(57.5f, 1f, 44.5f)),
                ("inside a block", new Vector3(44.5f, 1.5f, 40.5f), new Vector3(49.5f, 1f, 40.5f)),
                ("on top of a pillar 3 m up", new Vector3(44.5f, 1.5f, 40.5f), new Vector3(49.5f, 4f, 40.5f))
            ];

            List<string> wrong = [];
            foreach ((string name, Vector3 from, Vector3 to) in places)
            {
                fighter.Place(from);
                fighter.Refresh();
                Vector3 stood = fighter.Position;
                int mana = fighter.Combatant.CurrentMana;
                Answer answer = fighter.Cast(Leap, target: to);
                arena.Step(SkillTiming.Of(Leap).EndTick + 1);
                float moved = Measures.Flat(stood, fighter.Position);
                int spent = mana - fighter.Combatant.CurrentMana;
                if (!Refused(answer, moved, spent))
                {
                    wrong.Add($"{name}: accepted {answer.Accepted}, reason '{answer.Reason}', the body moved {moved:0.00} m, {spent} mana spent");
                }
            }

            Assert.True(wrong.Count == 0, $"R132: a leap to a place where nobody can stand is not refused: {string.Join("; ", wrong)}");
        });
    }

    [NewSkillsAcceptanceFact("R132")]
    public void A_leap_with_a_wall_in_the_way_ends_before_it()
    {
        Assert.True(EndsBefore(new Vector3(46.4f, 1.5f, 44.5f)), "R132: the measure refuses a leap that ends before the wall");
        Assert.False(EndsBefore(new Vector3(50.5f, 1.5f, 44.5f)), "R132: the measure lets a leap through the wall pass");
        Assert.False(EndsBefore(new Vector3(47.2f, 4.5f, 44.5f)), "R132: the measure lets a leap onto the wall pass");
        Assert.False(EndsBefore(Home), "R132: the measure passes a body that did not leap");

        Arena.Run("R132", arena =>
        {
            Fighter fighter = arena.Join("leaper", Home);

            // A wall three blocks high across the way, cells x 47 to 48.
            arena.Block([.. from z in Enumerable.Range(41, 7) from y in Enumerable.Range(1, 3) select new Vector3(47, y, z)]);
            fighter.MustCast(Leap, target: new Vector3(50.5f, 1f, 44.5f));
            arena.Step(SkillTiming.Of(Leap).EndTick + 32);

            Assert.True(EndsBefore(fighter.Position),
                $"R132: a leap over a wall from x 47 ended at {fighter.Position}, not at the last free place before the wall");
        });
    }

    private static bool Refused(Answer answer, float moved, int spent) =>
        !answer.Accepted && answer.Reason.Length > 0 && answer.Reason != CastChecks.Say(CastRefusal.UnknownSkill)
        && moved <= Measures.Moved && spent <= 0;

    // The wall's near side is x 47 and a player is 1 m wide. At least 1 m gone, not through and not up (own readings).
    private static bool EndsBefore(Vector3 end) =>
        end.X >= Home.X + 1f && end.X <= 46.55f && MathF.Abs(end.Z - Home.Z) <= 0.5f && end.Y <= Home.Y + 0.2f;
}
