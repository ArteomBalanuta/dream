using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Hits;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R061_AKillIsStrongerThanAHitTests
{
    [WorldLookFact("R061")]
    public void Flash_Recoil_Or_Particles_Of_A_Kill_Exceed_Those_Of_A_Hit_And_None_Is_Weaker()
    {
        Assert.True(Stronger((0.2f, 3f, 20), (0.1f, 3f, 10)), "R061: the measure does not take a made-up stronger kill");
        Assert.False(Stronger((0.1f, 3f, 10), (0.1f, 3f, 10)), "R061: the measure takes a kill like a hit for a stronger one");
        Assert.False(Stronger((0.3f, 1f, 40), (0.1f, 3f, 10)), "R061: the measure takes a kill with a weaker recoil");

        HitRun run = HitRun.For("R061");
        var hit = Of(run.Hit);
        var kill = Of(run.Kill);
        Assert.True(Stronger(kill, hit),
            $"R061: looked for a kill stronger than a hit in the first 6 frames; flash {kill.Flash:F3} against {hit.Flash:F3}, recoil {kill.Recoil:F2} against {hit.Recoil:F2} pixels, particles {kill.Particles} against {hit.Particles}");
    }

    private static (float Flash, float Recoil, int Particles) Of(Reaction r) =>
        (MathF.Max(r.Rise, r.LaterRise), MathF.Max(Known(r.Shift), Known(r.LaterShift)), r.Particles);

    // A body hidden by its own burst shows no recoil.
    private static float Known(float shift) => float.IsNaN(shift) ? 0f : shift;

    // Exceeds: 5 of 255 brighter, a pixel further or 3 particles more. Weaker: less by as much. Own reading.
    private static bool Stronger((float Flash, float Recoil, int Particles) kill, (float Flash, float Recoil, int Particles) hit) =>
        (kill.Flash > hit.Flash + 0.02f || kill.Recoil > hit.Recoil + 1f || kill.Particles >= hit.Particles + 3)
        && kill.Flash >= hit.Flash - 0.02f && kill.Recoil >= hit.Recoil - 1f && kill.Particles >= hit.Particles;
}
