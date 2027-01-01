using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Files;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R011_EachSkillHasACastSoundTests
{
    private const string Id = "R011";

    // Ticks past the first mark in which the cast's sound may still arrive at the client (own reading).
    private const ulong Lag = 6;

    [NewSkillsAcceptanceFact(Id)]
    public void EachNewSkillIsHeardWhenItIsCast()
    {
        List<string> failures = [];
        Stage.Run(Id, stage =>
        {
            // No enemy stands near, so nothing but the cast can be heard.
            foreach (SkillDefinition row in Eight.Rows(Id))
            {
                Cast cast = Casting.ByKey(stage, row);
                if (cast.Start == 0)
                {
                    failures.Add(cast.Nothing(row));
                    continue;
                }

                ulong until = Casting.FirstMark(Id, row, cast) + Lag;
                Heard[] heard = [.. cast.Sounds.Where(sound => sound.Tick <= until && Casting.OfASkill(sound.Id))];
                if (heard.Length == 0)
                {
                    failures.Add($"no sound was heard when {row.Key} was cast");
                    continue;
                }

                failures.AddRange(heard.Select(sound => SoundFiles.Fault(sound.Id)).OfType<string>().Distinct());
            }
        });
        Eight.NoneFails(Id, failures);
    }
}
