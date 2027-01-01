using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Terrain;

// What is measured of a way, as functions of plain places.
internal static class Measure
{
    // A player's body is a box of 1 m (PhysicsFactory at the base), so its centre is this far above its ground.
    public const float BodyHalf = 0.5f;

    // How far a body may reach into a block before it counts as inside: the author's own, for contact and rounding.
    private const float Contact = 0.15f;

    public static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length;

    // block: the lower corner of a solid cell of 1 m.
    public static bool Inside(Vector3 body, Vector3 block)
    {
        Vector3 apart = body - (block + new Vector3(0.5f));
        float reach = BodyHalf + 0.5f - Contact;
        return Math.Abs(apart.X) < reach && Math.Abs(apart.Y) < reach && Math.Abs(apart.Z) < reach;
    }

    public static bool InsideAny(Vector3 body, IEnumerable<Vector3> blocks) => blocks.Any(block => Inside(body, block));

    // Two players are boxes of 1 m; the bar of 0.9 m is the author's own leniency.
    public static bool InPlayer(Vector3 body, Vector3 other) =>
        Math.Max(Math.Abs(body.X - other.X), Math.Abs(body.Z - other.Z)) < 0.9f && Math.Abs(body.Y - other.Y) < 0.9f;

    // The base keeps a player 0.95 m from an enemy (WolfDefinition.PlayerSeparationDistance); 0.85 m is lenient.
    public static bool InEnemy(Vector3 body, Vector3 enemyFeet) =>
        Flat(body, enemyFeet) < 0.85f && Math.Abs(body.Y - BodyHalf - enemyFeet.Y) < 0.9f;

    public static float Rise(IReadOnlyList<Vector3> path) => path.Max(p => p.Y) - path[0].Y;

    public static float LongestStep(IReadOnlyList<Vector3> path) =>
        path.Zip(path.Skip(1), (a, b) => Flat(a, b)).DefaultIfEmpty(0f).Max();

    // The mean way of a tick from the first tick that moves to the last one.
    public static float SpeedPerTick(IReadOnlyList<Vector3> path)
    {
        int[] moving = [.. Enumerable.Range(1, path.Count - 1).Where(i => Flat(path[i - 1], path[i]) > 0.005f)];
        return moving.Length == 0 ? 0f : Flat(path[moving[0] - 1], path[moving[^1]]) / (moving[^1] - moving[0] + 1);
    }

    // How far to the side of the aim, and how far along it, the end lies.
    public static (float Along, float Beside) FromAim(Vector3 from, Vector3 to, Vector3 aim)
    {
        Vector2 way = new(to.X - from.X, to.Z - from.Z);
        Vector2 ahead = Vector2.Normalize(new Vector2(aim.X, aim.Z));
        float along = Vector2.Dot(way, ahead);
        return (along, (way - (ahead * along)).Length);
    }
}
