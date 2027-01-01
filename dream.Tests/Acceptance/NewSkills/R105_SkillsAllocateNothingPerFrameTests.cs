using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Cost;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R105: the new skills allocate nothing per frame. Measured on the scene as it runs: a frame of a running cast or of
// aiming allocates no more on the drawing thread than a frame without one. The frames of a cast that allocate more than
// the usual frame without one are counted, and a few are let through for what happens once, as when the message of a
// cast arrives.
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

    // How many frames of one cast, or of one time of aiming, may allocate more than a frame without a cast: one-off work
    // such as an arriving message. Own reading; Cleave at the base has at most one such frame.
    private const int OneOffFrames = 4;

    [NewSkillsAcceptanceFact(Id)]
    public void ARunningCastAndAimingAllocateNothingPerFrame()
    {
        long[] quiet = [.. Enumerable.Repeat(100L, 9)];
        Assert.True(Allocates(quiet, [100, 100, 100, 5000, 100]) is null, $"{Id}: the measure counted a single allocation");
        Assert.True(Allocates(quiet, [164, 164, 164, 164, 164]) is not null, $"{Id}: the measure missed an allocation of every frame");
        long[] everyThird = [.. Enumerable.Range(0, 24).Select(i => i % 3 == 0 ? 4196L : 100L)];
        Assert.True(Allocates(quiet, everyThird) is not null, $"{Id}: the measure missed an allocation of every third frame");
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

    // What is wrong with the frames of a cast beside those without one; null when nothing is.
    private static string? Allocates(IReadOnlyList<long> idle, IReadOnlyList<long> busy)
    {
        long usual = idle.Order().ElementAt(idle.Count / 2);
        long[] over = [.. busy.Where(bytes => bytes > usual).Select(bytes => bytes - usual)];
        return over.Length > OneOffFrames
            ? $"{over.Length} of {busy.Count} frames allocate up to {over.Max()} bytes more than the {usual} of a frame without a cast"
            : null;
    }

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
            if (Allocates(idle, busy) is { } fault)
            {
                faults?.Add($"{what}: {fault}");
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
