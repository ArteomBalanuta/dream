using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>What the tests of this folder do with the figure: stand, move, jump, be hit and die.</summary>
internal static class StateScenes
{
    // The jump of the simulation: PlayerTuning.JumpVelocity and PlayerMotor's gravity, at 1fbfac0d.
    private const float JumpVelocity = 5f, Gravity = 9.81f;

    /// <summary>A jump is in the air this long on flat ground: about 1.02 s.</summary>
    public const float AirSeconds = 2f * JumpVelocity / Gravity;

    // A test here draws a few seconds of one figure, or two minutes of frames without a window: a minute is ample.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static Task Timed(Action test) => Task.Run(test).WaitAsync(Limit);

    public static void Holds(string? verdict) => Assert.True(verdict is null, verdict);

    /// <summary>A walker that has stood or moved for two seconds.</summary>
    public static (MotionStage Stage, Walker Walker, Figure Last) Settled(float speed)
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        walker.Move(speed);
        return (stage, walker, walker.Run(stage, 2f)[^1]);
    }

    /// <summary>
    /// One jump along the simulation's own height curve: the frames in the air with the body position of each, then
    /// 1.2 s from touchdown on.
    /// </summary>
    public static (Figure Before, List<(float Time, Figure Figure, Vector3 Body)> Air, List<Figure> Landing) Jump(float speed)
    {
        (MotionStage stage, Walker walker, Figure before) = Settled(speed);
        float ground = walker.Facts.Position.Y;
        List<(float, Figure, Vector3)> air = [];
        for (int i = 1; i * MotionStage.Frame < AirSeconds; i++)
        {
            float t = i * MotionStage.Frame;
            Vector3 at = walker.Facts.Position + (walker.Facts.Velocity * MotionStage.Frame);
            at.Y = ground + (JumpVelocity * t) - (.5f * Gravity * t * t);
            Vector3 velocity = walker.Facts.Velocity;
            velocity.Y = JumpVelocity - (Gravity * t);
            walker.Facts = walker.Facts with { Position = at, Velocity = velocity, Grounded = false };
            air.Add((t, stage.Draw(in walker.Facts, MotionStage.Frame), at));
        }

        walker.Facts = walker.Facts with
        {
            Position = new Vector3(walker.Facts.Position.X, ground, walker.Facts.Position.Z),
            Velocity = new Vector3(walker.Facts.Velocity.X, 0f, walker.Facts.Velocity.Z),
            Grounded = true,
        };
        return (before, air, walker.Run(stage, 1.2f));
    }

    /// <summary>
    /// The same actor twice, each in a motion system of its own, with the same facts; one of them is hit after
    /// <paramref name="hitAfter"/> seconds. The frames returned are those from the hit on.
    /// </summary>
    public static (List<Figure> Calm, List<Figure> Hit) Twins(
        float speed, Vector3 from, float seconds, float hitAfter = 0f,
        Func<ActorMotionInputs, ActorMotionInputs>? action = null)
    {
        (MotionStage calmStage, Walker calm, Figure a) = Settled(speed);
        (MotionStage hitStage, Walker hit, Figure b) = Settled(speed);
        AssertAlike(a, b);
        if (action is not null)
        {
            calm.Facts = action(calm.Facts);
            hit.Facts = action(hit.Facts);
        }

        if (hitAfter > 0f)
        {
            foreach ((Figure x, Figure y) in calm.Run(calmStage, hitAfter).Zip(hit.Run(hitStage, hitAfter))) AssertAlike(x, y);
        }

        hit.Facts = hit.Facts with { HitSerial = hit.Facts.HitSerial + 1, HitFrom = from };
        return (calm.Run(calmStage, seconds), hit.Run(hitStage, seconds));
    }

    // Without this, a figure that moves by chance would pass for one that reacts.
    private static void AssertAlike(Figure a, Figure b) => Assert.True(
        StateMeasures.Body.Concat(StateMeasures.Upper).All(j => (a.At(j) - b.At(j)).Length < Figure.Pixel),
        "two figures with the same facts differ before the hit, so a hit cannot be told apart");

    /// <summary>The last living frame and four seconds of death.</summary>
    public static List<Figure> Die(float speed)
    {
        (MotionStage stage, Walker walker, Figure alive) = Settled(speed);
        walker.Move(0f);
        walker.Facts = walker.Facts with { IsAlive = false };
        return [alive, .. walker.Run(stage, 4f)];
    }
}
