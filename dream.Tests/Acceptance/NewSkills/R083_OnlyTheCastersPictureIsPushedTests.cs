using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R083 and D-24: only the three heavy skills push, and only the picture of the player who casts them.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R083_OnlyTheCastersPictureIsPushedTests
{
    private const string Id = "R083";

    [NewSkillsAcceptanceFact(Id)]
    public void NoOtherSkillAndNoOtherPlayerMovesThePicture()
    {
        PictureShift.CheckMeasure(Id);
        Skills.RequireCasts(Id, Skills.All);

        Fighter? other = null;
        Stage.Run(Id, stage =>
        {
            PushRecording.Settle(stage);
            List<string> faults = [];
            foreach (string skill in Skills.Light)
            {
                Judge($"own {skill}", PushRecording.ByKey(stage, Id, skill));
            }

            foreach (string skill in Skills.Heavy)
            {
                Judge($"another player's {skill}", PushRecording.ByOther(stage, Id, other!, skill));
            }

            Assert.True(faults.Count == 0, $"{Id}: looked for a picture that stays still. {string.Join("; ", faults)}");

            void Judge(string what, Cast cast)
            {
                if (cast.Start < 0)
                {
                    faults.Add($"{what}: no cast started, so there was nothing to look at");
                }
                else if (Push.Most(cast.Shift) >= Push.Pixels)
                {
                    faults.Add($"{what}: the picture moved {Push.Most(cast.Shift):0.00} pixels");
                }
            }
        }, before: arena => other = arena.Join("other", new Vector3(44.5f, 1.5f, 40.5f)));
    }
}
