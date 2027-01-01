using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R009_ClipsWindUpStrikeAndFollowThroughTests
{
    [NewSkillsAcceptanceFact("R009")]
    public void Every_clip_winds_up_strikes_at_its_mark_and_follows_through()
    {
        TryTheMeasure();
        SkillClipTable.CheckClips("R009", SkillClipTable.Eight, (skill, name) =>
        {
            ClipFile clip = SkillClipTable.Open("R009", name);
            (float From, float To)[] strikes = SkillClipTable.Strikes(skill, ClipGlb.Read("R009", SkillClipTable.ClipPath(name)).Marks);
            Vector3 FromPelvis(Part part, float t) => clip.At(part, t) - clip.At(Part.Pelvis, t);

            // The hand that strikes, or the head for a shout: one of them has to show all three.
            string?[] lacks = [.. new[] { Part.RightHand, Part.LeftHand, Part.Head }.Select(part => ClipMotion.StrikeLacks(
                t => FromPelvis(part, t), t => FromPelvis(Part.Chest, t), t => clip.At(Part.Pelvis, t).Y,
                clip.Seconds, strikes, clip.Height))];
            return lacks.Contains(null) ? [] : [$"right hand: {lacks[0]}, left hand: {lacks[1]}, head: {lacks[2]}"];
        });
    }

    // A hand that winds back, strikes forward around 0.5 s and swings out passes; one that moves at one speed, stops
    // dead at the strike or is fastest afterwards does not.
    private static void TryTheMeasure()
    {
        static Vector3 Keys(float t, params (float At, float Z)[] keys)
        {
            int next = Array.FindIndex(keys, key => key.At >= t);
            if (next <= 0)
            {
                return new Vector3(0.4f, 0f, keys[next == 0 ? 0 : keys.Length - 1].Z);
            }

            (float at, float z) = keys[next - 1];
            return new Vector3(0.4f, 0f, MathHelper.Lerp(z, keys[next].Z, (t - at) / (keys[next].At - at)));
        }

        static string? Lacks(params (float At, float Z)[] keys) => ClipMotion.StrikeLacks(
            t => Keys(t, keys), _ => Vector3.Zero, _ => 1f, 1f, [(0.5f, 0.5f)], 2f);

        Assert.True(Lacks((0f, 0f), (0.35f, -0.5f), (0.45f, -0.5f), (0.55f, 0.8f), (1f, 1f)) == null,
            "R009: the measure refuses a wind-up, a strike and a follow-through");
        Assert.True(Lacks((0f, 0f), (1f, 1.5f)) != null, "R009: the measure accepts a hand that only drifts");
        Assert.True(Lacks((0f, 0f), (0.35f, -0.5f), (0.45f, -0.5f), (0.55f, 0.8f), (1f, 0.8f)) != null,
            "R009: the measure accepts a strike that nothing follows");
        Assert.True(Lacks((0f, 0f), (0.35f, -0.2f), (0.55f, 0f), (0.8f, 0f), (0.85f, 1f), (1f, 1.2f)) != null,
            "R009: the measure accepts a fastest movement long after the strike");
    }
}
