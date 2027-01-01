using Dream.Rendering.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Aiming;

// What the aiming tests ask of one aim.
internal static class AimChecks
{
    // How far the place the aim names may lie from the one it means. Own reading, lenient: half a figure's width more
    // than D-08's 0.25 m of rounding.
    public const float PlaceTolerance = 0.6f;

    // The aim is shown with this verdict, a blocked one with words, and nothing was sent while the key was held.
    public static void Says(string id, Aimed aimed, string what, params AimVerdict[] verdicts)
    {
        PreviewReader.ProveOnExamples(id);
        Assert.True(aimed.Held, $"{id}: {what}: nothing behind the scene holds an AimPreview");
        AimPreview preview = aimed.Preview;
        Assert.True(preview.Visible, $"{id}: {what}: no aim was shown while the key of {aimed.Skill} was held");
        Assert.True(preview.SkillKey == aimed.Skill, $"{id}: {what}: the aim is for {preview.SkillKey}, not for {aimed.Skill}");
        Assert.True(verdicts.Contains(preview.Verdict), $"{id}: {what}: the aim says {preview.Verdict}, not {string.Join(" or ", verdicts)}");
        Assert.True(preview.Verdict != AimVerdict.Blocked || !string.IsNullOrWhiteSpace(preview.Reason), $"{id}: {what}: blocked and no reason in words");
        Assert.False(aimed.SentWhileHeld, $"{id}: {what}: the skill was cast while its key was still held");
    }

    public static void Names(string id, Aimed aimed, string what, Vector3 place) =>
        Assert.True((aimed.Preview.Place - place).Xz.Length <= PlaceTolerance,
            $"{id}: {what}: the aim names {aimed.Preview.Place}, the place is {place}");

    // Letting go does what the aim said.
    public static void ServerAgrees(string id, Aimed aimed, string what, bool accepted) =>
        Assert.True(aimed.Accepted == accepted,
            $"{id}: {what}: the key was let go and {(aimed.Accepted ? "the server cast" : "nothing was cast")}, against what the aim says");

    public static void Draws(string id, string what, Mark at, Mark beside) =>
        Assert.True(MarkMeasure.Drawn(at, beside),
            $"{id}: {what}: no mark on the ground: {at.Share:P1} of the patch at the place changed, {beside.Share:P1} of the patch beside it");
}
