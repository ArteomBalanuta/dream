using Dream.Rendering.Contracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Changes;

/// <summary>The figure answers in the frame of the change (R159), and a frame of animation allocates nothing (R259).</summary>
public sealed class ResponseTests
{
    private static readonly (string Name, Action<Walker> Change)[] Changes =
    [
        ("start", w => w.Move(MoveStates.SprintSpeed)),
        ("stop", w => w.Move(0f)),
        ("reversal", w => w.Move(MoveStates.RunSpeed, 180f)),
        ("sideways", w => w.Move(MoveStates.RunSpeed, 90f)),
        ("facing by 90 degrees", w => w.Facts = w.Facts with { Facing = Vector3.UnitX }),
        ("facing by 180 degrees", w => w.Facts = w.Facts with { Facing = -Vector3.UnitZ }),
        ("position", w => w.Facts = w.Facts with { Position = w.Facts.Position + new Vector3(.3f, 0f, .3f) }),
    ];

    /// <summary>
    /// The facts come in a read-only span of values, so motion has no way back to the simulation through them; that it
    /// also leaves input and the camera alone is not seen here. The user feels the controls in a game of their own.
    /// </summary>
    [AcceptanceFact("R159")]
    public void R159_TheFigureStandsAndFacesWhereTheFactsSayInTheSameFrame()
    {
        MotionStage stage = MotionStage.Open();
        List<string> wrong = [];
        foreach (MoveState state in new[] { MoveStates.Idle, MoveStates.Named("run"), MoveStates.Named("attack"), MoveStates.Named("cleave") })
        {
            foreach ((string name, Action<Walker> change) in Changes)
            {
                Course course = new(stage);
                course.Tick(30);
                course.Enter(state);
                course.Tick(20);
                Vector3 before = course.Walker.Facts.Facing;
                change(course.Walker);
                ActorMotionInputs[] facts = [course.Walker.Facts];
                ActorMotionInputs given = facts[0];
                stage.Advance(facts, MotionStage.Frame);
                Figure drawn = stage.Read(given.Actor);

                Assert.Equal(given, facts[0]);
                string? lags = ChangeMeasures.Lags(drawn, given.Position, given.Facing);
                if (lags is null && given.Facing != before
                    && Vector3.Dot(ChangeMeasures.HeadForward(drawn), given.Facing) <= Vector3.Dot(ChangeMeasures.HeadForward(drawn), before))
                {
                    lags = "its head still faces nearer the old facing than the new one";
                }

                if (lags is not null) wrong.Add($"{name} in {state}: {lags}");
            }
        }

        Assert.True(wrong.Count == 0, $"in the frame of the change: {string.Join("; ", wrong.Take(8))} ({wrong.Count} cases)");
    }

    [AcceptanceFact("R259")]
    public void R259_AFrameOfEightGearedPlayersInActionAndTwentyEnemiesAllocatesNothing()
    {
        MotionStage stage = MotionStage.Open();
        ActorMotionInputs[] actors = Crowd();
        int frame = 0;
        void Fight()
        {
            frame++;
            for (int i = 0; i < actors.Length; i++)
            {
                ref ActorMotionInputs facts = ref actors[i];
                // Back and forth over two seconds, so that nobody leaves the field and everybody turns.
                float way = ((frame + (i * 7)) / 120 % 2 == 0) ? 1f : -1f;
                Vector3 velocity = new(0f, 0f, way * (i % 3 == 0 ? MoveStates.SprintSpeed : MoveStates.RunSpeed));
                bool attacks = (frame + (i * 5)) % 44 == 0, casts = (frame + (i * 11)) % 90 == 0, hit = (frame + i) % 70 == 0;
                facts = facts with
                {
                    Position = facts.Position + (velocity * MotionStage.Frame),
                    Velocity = velocity,
                    Facing = velocity,
                    AttackSerial = facts.AttackSerial + (attacks ? 1 : 0),
                    SkillSerial = facts.SkillSerial + (casts ? 1 : 0),
                    SkillAgeSeconds = casts ? 0f : facts.SkillAgeSeconds + MotionStage.Frame,
                    HitSerial = facts.HitSerial + (hit ? 1 : 0),
                };
            }

            stage.Advance(actors, MotionStage.Frame);
        }

        for (int i = 0; i < 600; i++) Fight();

        foreach (ActorMotionInputs player in actors.Where(a => a.Actor.Kind != ActorKind.Enemy)) stage.Read(player.Actor);
        AllocationAssert.AtMost(0, Fight, iterations: 600, warmupIterations: 600);
    }

    // Eight players with a sword, a shield and cloth, and twenty enemies, whose look the facts do not carry.
    private static ActorMotionInputs[] Crowd() =>
    [
        .. Enumerable.Range(0, 28).Select(i =>
        {
            bool player = i < 8;
            ActorKey key = new(i == 0 ? ActorKind.LocalPlayer : player ? ActorKind.RemotePlayer : ActorKind.Enemy, i);
            return new Walker().Facts with
            {
                Actor = key,
                Identity = $"acceptance-{i}",
                Position = new Vector3(i % 7, Walker.BodyCentre, i / 7),
                MoveIntent = true,
                MainHand = player ? "held.weapon.sword" : null,
                OffHand = player ? "held.shield.kite" : null,
                WearsCloth = player,
                AttackIntervalSeconds = .74f,
                SkillKey = "skill.cleave",
                SkillDirection = Vector3.UnitZ,
            };
        }),
    ];
}
