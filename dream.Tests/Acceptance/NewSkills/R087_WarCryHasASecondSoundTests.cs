using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Files;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R087_WarCryHasASecondSoundTests
{
    private const string Id = "R087";

    // Ticks around the strike in which the client may play the sound of the strengthening (own reading).
    private const ulong Before = 3;
    private const ulong After = 12;

    // D-25: beside the shout, a short sound when the strengthening takes hold, as Mend has one when the healing arrives.
    [NewSkillsAcceptanceFact(Id)]
    public void WarCryIsHeardAgainWhenTheStrengtheningTakesHold()
    {
        SkillDefinition row = Eight.Row(Id, Eight.WarCry);
        SkillMark[] strikes = [.. row.Timing.Marks.Span.ToArray().Where(mark => mark.Kind == SkillMarkKind.Strike)];
        Assert.True(strikes.Length > 0, $"{Id}: War Cry has no strike mark in the content");

        Stage.Run(Id, stage =>
        {
            Cast cast = Casting.ByKey(stage, row);
            Assert.True(cast.Start > 0, $"{Id}: {cast.Nothing(row)}");

            ulong strike = cast.Start + (ulong)strikes[0].Tick;
            Heard[] heard = [.. cast.Sounds.Where(sound => sound.Tick <= strike + After && Casting.OfASkill(sound.Id))];
            string list = string.Join(", ", heard.Select(sound => $"{sound.Id} at tick {(long)sound.Tick - (long)cast.Start}"));
            Assert.True(heard.Select(sound => sound.Id).Distinct().Count() >= 2 && heard.Any(sound => sound.Tick + Before >= strike),
                $"{Id}: War Cry needs a shout and a second sound at its strike ({strikes[0].Tick} ticks); heard: {(list.Length == 0 ? "nothing" : list)}");
            Eight.NoneFails(Id, [.. heard.Select(sound => SoundFiles.Fault(sound.Id)).OfType<string>().Distinct()]);
        });
    }
}
