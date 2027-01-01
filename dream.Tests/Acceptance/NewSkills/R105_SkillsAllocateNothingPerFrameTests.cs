using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R105: the new skills allocate nothing per frame. Measured on the scene as it runs: a frame of a running cast or of
// aiming allocates no more on the drawing thread than a frame without one. The median of the frames is taken, so what
// happens once, as when the message of a cast arrives, does not count.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R105_SkillsAllocateNothingPerFrameTests
{
    private const string Id = "R105";
    private const int IdleFrames = 64;

    // Frames after which the cooldown and the pictures of the last cast are gone from the screen.
    private const int SettleFrames = 100;

    // How long a key is held to aim.
    private const int AimFrames = 48;

    // Frames until the scene has learnt what the server changed.
    private const int Told = 4;

    [NewSkillsAcceptanceFact(Id)]
    public void ARunningCastAndAimingAllocateNothingPerFrame()
    {
        long[] quiet = [.. Enumerable.Repeat(100L, 9)];
        Assert.True(Extra(quiet, [100, 100, 100, 5000, 100]) == 0, $"{Id}: the measure counted a single allocation");
        Assert.True(Extra(quiet, [164, 164, 164, 100, 164]) == 64, $"{Id}: the measure missed an allocation of every frame");
        Skills.RequireCasts(Id, Skills.All);

        Stage.Run(Id, stage =>
        {
            PushRecording.Settle(stage);
            Vector2 pointer = stage.ToPixel(new Vector3(PushRecording.Home.X, 1f, PushRecording.Home.Z + 4f));
            stage.Point(pointer.X, pointer.Y);
            List<string> faults = [];

            // One round to warm up, one to measure.
            Round(stage, faults: null);
            Round(stage, faults);

            Assert.True(faults.Count == 0, $"{Id}: looked for frames of casting that allocate nothing. {string.Join("; ", faults)}");
        });
    }

    private static long Extra(IReadOnlyList<long> idle, IReadOnlyList<long> busy) =>
        Math.Max(0, busy.Order().ElementAt(busy.Count / 2) - idle.Order().ElementAt(idle.Count / 2));

    private static void Round(Stage stage, List<string>? faults)
    {
        foreach (string skill in Skills.All)
        {
            stage.Place(PushRecording.Home);
            stage.Refresh();
            stage.Bind(0, skill);
            // The warm-up round only has to run everything once, so it does not wait for a still screen.
            stage.Step(faults == null ? Told : SettleFrames);
            long[] idle = Frames(stage, faults == null ? 1 : IdleFrames);
            if (Skills.IsAimed(skill))
            {
                stage.Keys = TestKeyboard.Down(Keys.D1);
                stage.Step(4);
                Judge($"aiming {skill}", idle, Frames(stage, AimFrames));
                stage.Keys = TestKeyboard.Down();
                stage.Step();
            }
            else
            {
                stage.Press(1, Keys.D1);
            }

            stage.StepUntil($"the cooldown of {skill}", () => !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!, 60);
            // The HUD of today allocates while mana is below its most, which every cast of a new skill makes it: the mana is
            // given back, so that only the running cast is measured.
            stage.Body.Combatant.SetMana(stage.Body.Combatant.MaxMana);
            stage.Step(Told);
            Judge(skill, idle, Frames(stage, Skills.EndTick(Id, skill) - Told));
        }

        void Judge(string what, long[] idle, long[] busy)
        {
            long extra = Extra(idle, busy);
            if (extra > 0)
            {
                faults?.Add($"{what}: {extra} bytes more in each frame than the {idle.Order().ElementAt(idle.Length / 2)} of a frame without a cast");
            }
        }
    }

    // What the scene's update and drawing allocate in each frame; the server's tick between them is not counted.
    private static long[] Frames(Stage stage, int count)
    {
        long[] bytes = new long[count];
        FrameEventArgs args = new(1d / 64d);
        Action<Vector2i> size = _ => { };
        object[] update = [args, stage.Keys, stage.Mouse];
        object[] render = [args, true, stage.Mouse, size];
        for (int i = 0; i < count; i++)
        {
            stage.Arena.Step();
            long before = GC.GetAllocatedBytesForCurrentThread();
            stage.Late.Call(stage.Scene, "Update", update);
            stage.Late.Call(stage.Scene, "Render", render);
            bytes[i] = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        return bytes;
    }
}
