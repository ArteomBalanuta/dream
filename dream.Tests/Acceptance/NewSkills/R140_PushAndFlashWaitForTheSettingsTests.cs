using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R140 and D-27: without the LookSettings of world-look the new skills neither push the picture nor flash. With them the
// push obeys 'shake' and the lights that peak within 0.1 s obey 'flashes'; marks on the ground and the aura stay.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R140_PushAndFlashWaitForTheSettingsTests
{
    private const string Id = "R140";

    // A pixel has changed when its colour is this far from what it was, and a mark or an aura covers at least this many
    // more pixels than the picture changes by itself. Own reading, lenient.
    private const float Changed = 0.06f;
    private const int Pixels = 250;

    [NewSkillsAcceptanceFact(Id)]
    public void PushAndFlashFollowTheSettingsAndMarksAndAuraStay()
    {
        PictureShift.CheckMeasure(Id);
        Flashes.CheckMeasure(Id);
        Type? settings = Late.Find("LookSettings");
        string[] skills = settings == null ? Skills.All : [.. Skills.Heavy, Skills.WarCry];
        Skills.RequireCasts(Id, skills);

        Stage.Run(Id, stage =>
        {
            PushRecording.Settle(stage);
            List<string> faults = [];
            if (settings == null)
            {
                foreach (string skill in skills)
                {
                    Quiet(skill, PushRecording.ByKey(stage, Id, skill), "without LookSettings");
                }
            }
            else
            {
                try
                {
                    // Something must move with the settings full, or the quiet of the settings at 0 says nothing.
                    Publish(stage, settings, 1f);
                    Cast full = PushRecording.ByKey(stage, Id, Skills.LeapSlam);
                    Assert.True(full.Start >= 0 && Push.Most(full.Shift) >= Push.Pixels,
                        $"{Id}: looked for a push with shake at 1, the picture moved {Push.Most(full.Shift):0.00} pixels");

                    Publish(stage, settings, 0f);
                    foreach (string skill in Skills.Heavy)
                    {
                        Quiet(skill, PushRecording.ByKey(stage, Id, skill), "with shake and flashes at 0");
                    }

                    StarMarkStays(stage, faults);
                    AuraStays(stage, faults);
                }
                finally
                {
                    stage.Late.Call(settings, "Reset");
                }
            }

            Assert.True(faults.Count == 0, $"{Id}: {string.Join("; ", faults)}");

            void Quiet(string skill, Cast cast, string when)
            {
                if (cast.Start < 0)
                {
                    faults.Add($"{skill}: the key started no cast");
                    return;
                }

                if (Push.Most(cast.Shift) >= Push.Pixels)
                {
                    faults.Add($"{skill} moved the picture {Push.Most(cast.Shift):0.00} pixels {when}");
                }

                int flashes = Flashes.Count(cast.LightsBefore, cast.Lights);
                if (flashes > 0)
                {
                    faults.Add($"{skill} flashed {flashes} lights {when}");
                }
            }
        });
    }

    private static void Publish(Stage stage, Type settings, float strength)
    {
        Type passes = stage.Late.Type("LookPass");
        object value = stage.Late.Call(settings, "Create", strength, strength, 0f, Enum.ToObject(passes, 0), false)!;
        stage.Late.Call(settings, "Publish", value);
    }

    // The mark lies from the cast to the impact (D-21): it is looked at 12 ticks before the impact.
    private static void StarMarkStays(Stage stage, List<string> faults)
    {
        int age = Skills.ImpactTick(Id, Skills.FallingStar) - 12;
        Vector3 place = new(PushRecording.Home.X, 1f, PushRecording.Home.Z + 4f);
        Drawn(stage, faults, "the mark of the Falling Star", Skills.FallingStar, age, stage.ToPixel(place));
    }

    private static void AuraStays(Stage stage, List<string> faults) =>
        Drawn(stage, faults, "the aura of War Cry", Skills.WarCry, Skills.EndTick(Id, Skills.WarCry) + 64,
            stage.ToPixel(PushRecording.Home));

    private static void Drawn(Stage stage, List<string> faults, string what, string skill, int age, Vector2 at)
    {
        stage.Place(PushRecording.Home);
        stage.Refresh();
        stage.Bind(0, skill);
        Vector2 pointer = stage.ToPixel(new Vector3(PushRecording.Home.X, 1f, PushRecording.Home.Z + 4f));
        stage.Point(pointer.X, pointer.Y);
        stage.Step(200);
        Shot before = stage.Picture();
        stage.Step(age);
        int idle = ChangedAround(before, stage.Picture(), at);
        stage.Press(1, OpenTK.Windowing.GraphicsLibraryFramework.Keys.D1);
        stage.StepUntil($"the cooldown of {skill}", () => !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!, 60);
        stage.Step(age);
        int cast = ChangedAround(before, stage.Picture(), at);
        if (cast < idle + Pixels)
        {
            faults.Add($"looked for {what} with the settings at 0: {cast} pixels changed there, {idle} without a cast");
        }
    }

    private static int ChangedAround(Shot before, Shot after, Vector2 at)
    {
        int count = 0;
        for (int y = Math.Max((int)at.Y - 90, 0); y < Math.Min((int)at.Y + 60, before.Height); y++)
        {
            for (int x = Math.Max((int)at.X - 90, 0); x < Math.Min((int)at.X + 90, before.Width); x++)
            {
                if ((after[x, y] - before[x, y]).Length > Changed)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
