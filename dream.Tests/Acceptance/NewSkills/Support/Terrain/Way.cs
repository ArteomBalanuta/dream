using Dream.Multiplayer.Protocol;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Terrain;

// One cast that moves the body, watched tick by tick. Path holds the body's centre before the cast and after every
// tick up to 16 ticks past the last mark.
internal sealed record Way(Answer Answer, ulong Start, IReadOnlyList<Vector3> Path)
{
    public Vector3 From => Path[0];

    public Vector3 To => Path[^1];

    // Casts and watches. A target is a place on the ground. during: runs before each tick with the way so far.
    public static Way Cast(Arena arena, Fighter caster, string skill, Vector3 aim, Vector3? target = null, Action<IReadOnlyList<Vector3>>? during = null)
    {
        List<Vector3> path = [caster.Position];
        caster.Facing = aim.Normalized();
        arena.BeforeTick = () =>
        {
            path.Add(caster.Position);
            during?.Invoke(path);
        };
        Answer answer = caster.Cast(skill, caster.Facing, target);
        ulong start = answer.Accepted ? answer.Start : arena.Tick;
        ulong last = start + (ulong)SkillTiming.Of(skill).EndTick + 16;
        while (arena.Tick < last)
        {
            arena.Step();
        }

        arena.BeforeTick = null;
        path.Add(caster.Position);
        return new Way(answer, start, path);
    }

    // The same for a cast the server has to accept.
    public static Way MustCast(Arena arena, Fighter caster, string skill, Vector3 aim, Vector3? target = null, Action<IReadOnlyList<Vector3>>? during = null)
    {
        Way way = Cast(arena, caster, skill, aim, target, during);
        Assert.True(way.Answer.Accepted, $"{arena.Late.Id}: the server refused {skill}: {(way.Answer.Raw == null ? "no answer" : way.Answer.Reason)}");
        Assert.True(way.Answer.Start > 0, $"{arena.Late.Id}: {skill} was accepted and started no cooldown");
        return way;
    }

    // Where the server last told this client that its own body is.
    public static Vector3 SeenByClient(Arena arena, Fighter fighter) =>
        fighter.Received<ServerSnapshotMessage>()
            .Last(m => m.Snapshot.Actors.Any(a => a.SessionId == fighter.Session.Value))
            .Snapshot.Actors.Single(a => a.SessionId == fighter.Session.Value).Position;

    // The places the client was told of its own body from this tick on.
    public static IReadOnlyList<Vector3> PathSeenByClient(Fighter fighter, ulong from) =>
        [.. fighter.Received<ServerSnapshotMessage>()
            .Where(m => m.Snapshot.ServerTick >= from)
            .SelectMany(m => m.Snapshot.Actors.Where(a => a.SessionId == fighter.Session.Value))
            .Select(a => a.Position)];

    // How high the body's centre rises in a jump from where it stands.
    public static float JumpHeight(Arena arena, Fighter fighter)
    {
        float ground = fighter.Position.Y;
        float top = ground;
        fighter.Move = new PlayerMoveIntent(0f, 0f, JumpPressed: true);
        for (int i = 0; i < 96; i++)
        {
            arena.Step();
            fighter.Move = PlayerMoveIntent.None;
            top = Math.Max(top, fighter.Position.Y);
        }

        Assert.True(top - ground > 0.5f, $"{arena.Late.Id}: the jump the height is measured by rose only {top - ground:0.00} m");
        return top - ground;
    }

    // The longest way of one tick at a sprint.
    public static float SprintPerTick(Arena arena, Fighter fighter)
    {
        fighter.Facing = Vector3.UnitZ;
        fighter.Move = new PlayerMoveIntent(1f, 0f, SprintHeld: true);
        List<Vector3> path = [fighter.Position];
        for (int i = 0; i < 64; i++)
        {
            arena.Step();
            path.Add(fighter.Position);
        }

        fighter.Move = PlayerMoveIntent.None;
        arena.Step(32);
        float step = Measure.LongestStep(path);
        Assert.True(step > 0.03f, $"{arena.Late.Id}: the sprint the speed is measured by made only {step:0.000} m in a tick");
        return step;
    }
}
