using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

// The ground around someone's feet as numbers: the colour in eight directions, the first towards the camera, at radii
// from 0.4 m to 1.4 m.
internal sealed class Ring
{
    public const int Sectors = 8;
    public const int Radii = 21;
    public const float FirstRadius = 0.4f;
    public const float RadiusStep = 0.05f;

    // The directions in which a standing body does not cover the ground: towards the camera and to both sides of that.
    public static readonly int[] Front = [6, 7, 0, 1, 2];

    private readonly Vector3[] _colour = new Vector3[Sectors * Radii];

    public Vector3 this[int sector, int radius]
    {
        get => _colour[(sector * Radii) + radius];
        set => _colour[(sector * Radii) + radius] = value;
    }

    public static Ring Filled(Vector3 colour)
    {
        Ring ring = new();
        Array.Fill(ring._colour, colour);
        return ring;
    }

    // This ground with a band of the colour added at a radius.
    public Ring Painted(Vector3 colour, int radius)
    {
        Ring ring = new();
        _colour.CopyTo(ring._colour, 0);
        for (int s = 0; s < Sectors; s++)
        {
            ring[s, radius] += colour;
        }

        return ring;
    }
}

// A mark is light or colour added to the ground: at least one channel rises. What only darkens is a shadow or a contact
// shade (R036), which marks nobody. The bars are the author's reading.
internal static class MarkMeasures
{
    // Of 1: a rise that the eye sees on the ground.
    private const float Seen = 0.03f;

    private static float Rise(Vector3 with, Vector3 without) =>
        MathF.Max(0f, MathF.Max(with.X - without.X, MathF.Max(with.Y - without.Y, with.Z - without.Z)));

    private static float Best(Ring with, Ring without, int sector) =>
        Enumerable.Range(0, Ring.Radii).Max(r => Rise(with[sector, r], without[sector, r]));

    // How many of the front directions are brighter than without, by more than two moments of the same ground differ.
    public static int MarkedSectors(Ring with, Ring without, Ring withoutLater) =>
        Ring.Front.Count(s => Best(with, without, s) > Seen + (2f * MathF.Max(Best(without, withoutLater, s), Best(withoutLater, without, s))));

    public static bool IsMarked(Ring with, Ring without, Ring withoutLater) => MarkedSectors(with, without, withoutLater) >= 4;

    // For two pictures of one moment: how many directions differ at all. A body may hide part of a ring, so three will do.
    public static int ChangedSectors(Ring with, Ring without) =>
        Enumerable.Range(0, Ring.Sectors).Count(s => Enumerable.Range(0, Ring.Radii).Any(r =>
        {
            Vector3 d = with[s, r] - without[s, r];
            return MathF.Max(MathF.Abs(d.X), MathF.Max(MathF.Abs(d.Y), MathF.Abs(d.Z))) > Seen;
        }));

    // What a mark adds: its mean colour change, and the radius at which it lies.
    public static (Vector3 Colour, float Radius) Look(Ring with, Ring without)
    {
        Vector3 sum = Vector3.Zero;
        float radius = 0f, weight = 0f;
        for (int s = 0; s < Ring.Sectors; s++)
        {
            for (int r = 0; r < Ring.Radii; r++)
            {
                Vector3 d = with[s, r] - without[s, r];
                if (d.Length > Seen)
                {
                    sum += d;
                    radius += d.Length * (Ring.FirstRadius + (r * Ring.RadiusStep));
                    weight += d.Length;
                }
            }
        }

        return weight == 0f ? (Vector3.Zero, 0f) : (sum.Normalized(), radius / weight);
    }

    // Another colour or another size. A difference of shape alone is not seen by this.
    public static bool Differ((Vector3 Colour, float Radius) one, (Vector3 Colour, float Radius) other) =>
        (one.Colour - other.Colour).Length > 0.15f || MathF.Abs(one.Radius - other.Radius) > 0.15f;
}
