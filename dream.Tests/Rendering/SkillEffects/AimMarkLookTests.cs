using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Rendering.SkillEffects.Looks;
using Dream.Tests.Rendering.SkillEffects.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The mark on the ground while aiming: a ring of 8 cuts with gaps, and a star or a cross in its middle.
public class AimMarkLookTests
{
    private const float Radius = 3f;
    private const float StarCell = 28f, SlashCell = 29f;

    private static AimPreview Aim(AimVerdict verdict, Vector3 place = default, float radius = Radius) =>
        new(true, "skill.falling-star", place, radius, verdict, null);

    private static FxInstance[] Write(AimPreview aim, FakeWorld? world = null)
    {
        FxInstance[] quads = new FxInstance[SkillFxDirector.HeldBudget];
        HeldQuads held = new();
        held.Begin(quads, 0);
        AimMarkLook.Write(in aim, world ?? new FakeWorld(), 0f, held);
        return quads[..held.Count];
    }

    // The angle of cut i of the ring, and the point of its radius there.
    private static Vector3 OnRing(int cut, float radius = Radius)
    {
        float angle = (MathF.PI / 8f) + (cut * MathF.Tau / 8f);
        return new Vector3(MathF.Cos(angle) * radius, 0f, MathF.Sin(angle) * radius);
    }

    [Fact]
    public void Each_Verdict_Has_Its_Form()
    {
        Assert.Empty(Write(AimPreview.None));

        Vector3 place = new(5f, 1f, -2f);
        FakeWorld world = new() { Ground = _ => 1f };
        FxInstance[] possible = Write(Aim(AimVerdict.Possible, place), world);
        Assert.Equal(9, possible.Length);
        for (int i = 0; i < 8; i++)
        {
            FxInstance cut = possible[i];
            Assert.Equal(SlashCell, cut.Frame);
            Assert.True(cut.Stretch < 0f);
            Assert.Equal(0u, cut.Color >> 24);
            Assert.InRange(DirectorRig.Red(cut), (byte)(0.62f * 0.48f * 255f), (byte)123);

            // The bright line lies on the radius, and the gaps stay open.
            Assert.InRange(LookRules.Across(place, LookRules.Bow(in cut)), Radius - 0.1f, Radius + 0.02f);
            float chord = 1.5f * cut.HalfSize;
            Assert.InRange(chord / (2f * Radius * MathF.Sin(MathF.PI / 8f)), 0.91f, 0.93f);
        }

        FxInstance star = possible[8];
        Assert.Equal((StarCell, 0.16f), (star.Frame, star.HalfSize));
        Assert.InRange((star.Position - place).Length, 0f, 0.1f);
        Assert.InRange(DirectorRig.Red(star), 105, 123);

        // The player can land at the shortened place.
        Assert.Equal(possible, Write(Aim(AimVerdict.Shortened, place), world));

        // Dull red, no star and a cross: not by colour alone.
        FxInstance[] blocked = Write(Aim(AimVerdict.Blocked, place), world);
        Assert.Equal(10, blocked.Length);
        Assert.DoesNotContain(blocked, quad => quad.Frame == StarCell);
        Assert.All(blocked, quad => Assert.True(((quad.Color >> 8) & 255u) < 0.25f * (quad.Color & 255u)));
        FxInstance[] cross = blocked[8..];
        Assert.Equal([0f, MathF.PI / 2f], cross.Select(cut => cut.Rotation).Order());
        Assert.All(cross, cut =>
        {
            Assert.Equal(SlashCell, cut.Frame);
            Assert.Equal(0.9f * Radius, 1.5f * cut.HalfSize, 3);
            Assert.InRange((cut.Position - place).Length, 0f, 0.1f);
            Assert.InRange(DirectorRig.Red(cut), 114, 116);
        });

        foreach (AimPreview nonsense in new[]
        {
            Aim(AimVerdict.Possible, radius: float.NaN), Aim(AimVerdict.Possible, radius: 0f),
            Aim(AimVerdict.Blocked, radius: 1e30f), Aim(AimVerdict.Blocked, new Vector3(float.NaN, 0f, 0f)),
            Aim(AimVerdict.Possible, new Vector3(0f, 1e30f, 0f))
        })
        {
            Assert.Empty(Write(nonsense));
        }
    }

    [Fact]
    public void The_Cuts_Follow_The_Ground()
    {
        static float Slope(Vector3 near) => (0.2f * near.X) - (0.1f * near.Z);

        FakeWorld world = new() { Ground = near => Slope(near) };
        FxInstance[] quads = Write(Aim(AimVerdict.Possible), world);

        Assert.Equal(9, world.GroundProbes);
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(Slope(OnRing(i)) + 0.04f, quads[i].Position.Y, 3);
        }

        Assert.InRange(quads[8].Position.Y, 0.04f, 0.08f);

        // Where there is no ground a cut lies at the height of the place.
        world = new FakeWorld { Ground = near => near.X > 0f ? null : 0.5f };
        quads = Write(Aim(AimVerdict.Blocked), world);
        Assert.All(quads[..8], cut => Assert.Equal(cut.Position.X > 0f ? 0.04f : 0.54f, cut.Position.Y, 3));
    }

    [Fact]
    public void The_Cast_Takes_The_Mark_Over()
    {
        Vector3 place = new(5f, 0f, 0f);
        DirectorRig rig = new(new LookTable());
        rig.World.Bodies[1] = new Vector3(0f, 0.5f, 0f);
        SkillFxFrame frame = new(0f, Vector3.Zero, DirectorRig.Basis, 0f, 1f, false, 1d);

        rig.Director.Advance(rig.Casts, in frame);
        int end = rig.Director.WriteHeld(rig.Quads, 0, Aim(AimVerdict.Possible, place));
        FxInstance[] aimed = rig.Quads[..end].Where(quad => quad.Frame == SlashCell).ToArray();
        Assert.Equal(8, aimed.Length);

        rig.Casts.Add("skill.falling-star", local: true, target: place);
        rig.Director.Advance(rig.Casts, in frame);
        end = rig.Director.WriteHeld(rig.Quads, 0, AimPreview.None);
        FxInstance[] cast = rig.Quads[..end].Where(quad => quad.Frame == SlashCell).ToArray();

        Assert.All(aimed, cut => Assert.Contains(cast, other =>
            (other.Position - cut.Position).Length < 0.05f && MathF.Abs(other.Rotation - cut.Rotation) < 0.001f));
    }
}
