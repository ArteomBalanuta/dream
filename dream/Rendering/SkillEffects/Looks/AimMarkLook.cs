using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects.Looks;

// The look of the mark on the ground while aiming: a ring of eight cuts with gaps, each on its own ground, so that
// a slope can be read. A place that will do has a small star in its middle; one that will not is dull red and
// carries a cross, so that it does not rest on colour alone. Range and place are what AimPreview says.
public static class AimMarkLook
{
    private const int Cuts = 8;
    private const float FirstCut = MathF.PI / Cuts;             // as the mark of Falling Star
    private const float Fill = 0.92f;
    private const float StarHalf = 0.16f, StarTurn = MathF.PI / 4f, StarStrength = 0.9f, StarLift = 0.02f;
    private const float CrossArm = 0.45f;                       // of the radius, to each side
    private const float ProbeFrom = 0.85f;                      // above the place

    // Nothing of a skill is this large or this far away.
    private const float MaxRadius = 1000f, MaxPlace = 1e6f;

    private static readonly Vector3 Bone = new(0.48f, 0.45f, 0.37f);
    private static readonly Vector3 Red = new(0.53f, 0.10f, 0.07f);
    private static readonly Vector3 CrossRed = new(0.45f, 0.09f, 0.06f);

    // Probes the ground at its middle and under each cut, every time: its place moves with the pointer.
    internal static void Write(in AimPreview aim, ISkillFxWorld world, float night, HeldQuads into)
    {
        Vector3 place = aim.Place;
        float radius = aim.RadiusMetres;
        if (!aim.Visible || !(radius > 0f && radius <= MaxRadius) ||
            !(MathF.Abs(place.X) <= MaxPlace && MathF.Abs(place.Y) <= MaxPlace && MathF.Abs(place.Z) <= MaxPlace))
        {
            return;
        }

        bool blocked = aim.Verdict == AimVerdict.Blocked;
        Span<FxInstance> cuts = stackalloc FxInstance[Cuts];
        int written = GroundFigures.CutRing(place, radius, Cuts, FirstCut, Fill, cuts);
        for (int i = 0; i < written; i++)
        {
            (float sin, float cos) = MathF.SinCos(FirstCut + (i * MathF.Tau / Cuts));
            float y = Ground(world, place + new Vector3(cos * radius, 0f, sin * radius));
            cuts[i].Position.Y = y + GroundFigures.Lift;
            cuts[i].Color = Packed((blocked ? Red : Bone) * GroundFigures.Shade(i));
            into.TryAdd(in cuts[i]);
        }

        Vector3 middle = new(place.X, Ground(world, place), place.Z);
        if (!blocked)
        {
            FxInstance star = LeapSlamLook.Flat(
                middle + new Vector3(0f, GroundFigures.Lift + StarLift, 0f), StarHalf, GroundFigures.StarCell,
                Bone * StarStrength, 0f);
            star.Rotation = StarTurn;
            into.TryAdd(in star);
            return;
        }

        float arm = CrossArm * radius;
        GroundFigures.AddCut(into, middle - new Vector3(arm, 0f, 0f), middle + new Vector3(arm, 0f, 0f), false, CrossRed);
        GroundFigures.AddCut(into, middle - new Vector3(0f, 0f, arm), middle + new Vector3(0f, 0f, arm), false, CrossRed);
    }

    // The ground at or below a point of the mark; without one, the height of the place.
    private static float Ground(ISkillFxWorld world, Vector3 at) =>
        world.TryGround(at + new Vector3(0f, ProbeFrom, 0f), out float y) && float.IsFinite(y) ? y : at.Y;

    private static uint Packed(Vector3 colour) => FxInstance.PackColor(colour.X, colour.Y, colour.Z, 0f);
}
