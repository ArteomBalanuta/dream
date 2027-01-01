using System.Diagnostics;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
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
// cast arrives. The usual frame of the scene moves by itself for stretches of many frames, so it is measured before and
// after each cast: a measurement counts only when both agree, and it is taken again when they do not or when it refuses.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R105_SkillsAllocateNothingPerFrameTests
{
    private const string Id = "R105";
    // As many as the longest stretch that is measured beside them, or a shorter set would pass too easily.
    private const int IdleFrames = 71;

    // How often a measurement is taken before it is believed.
    private const int Tries = 3;

    // How long into the test a measurement is still taken again, so that it ends in time when every skill is at fault.
    // One that a scene on the move spoilt says nothing, so it is taken again for longer than one that refused.
    private static readonly TimeSpan RetryRefusedWithin = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryUnsteadyWithin = TimeSpan.FromSeconds(50);

    // Frames after which the cooldown and the pictures of the last cast are gone from the screen.
    private const int SettleFrames = 100;

    // How long a key is held to aim.
    private const int AimFrames = 48;

    // Frames until the scene has learnt what the server changed.
    private const int Told = 4;

    // How many frames of one cast, or of one time of aiming, may allocate more than a frame without a cast: one-off work
    // such as an arriving message, or a rare count of the scene's own. Own reading: at the base up to 7 were seen without any cast.
    // An allocation of every third frame is over it in a stretch of 24 frames.
    private const int OneOffFrames = 7;

    [NewSkillsAcceptanceFact(Id)]
    public void ARunningCastAndAimingAllocateNothingPerFrame()
    {
        Stopwatch clock = Stopwatch.StartNew();
        long[] quiet = [.. Enumerable.Repeat(100L, 9)];
        Assert.True(Allocates(quiet, [100, 100, 100, 5000, 100]) is null, $"{Id}: the measure counted a single allocation");
        Assert.True(Allocates(quiet, [.. Enumerable.Repeat(164L, 24)]) is not null, $"{Id}: the measure missed an allocation of every frame");
        long[] everyThird = [.. Enumerable.Range(0, 24).Select(i => i % 3 == 0 ? 4196L : 100L)];
        Assert.True(Allocates(quiet, everyThird) is not null, $"{Id}: the measure missed an allocation of every third frame");
        CheckTheChoiceAmongTries(quiet);
        Skills.RequireCasts(Id, Skills.All);

        Stage.Run(Id, stage =>
        {
            PushRecording.Settle(stage);
            Vector2 pointer = stage.ToPixel(new Vector3(PushRecording.Home.X, 1f, PushRecording.Home.Z + 4f));
            stage.Point(pointer.X, pointer.Y);
            List<string> faults = [];

            // One round to warm up, so that only what happens on every cast is measured.
            foreach (string skill in Skills.All)
            {
                Reset(stage, skill, Told);
                if (Skills.IsAimed(skill))
                {
                    Aim(stage, frames: 4);
                }

                Cast(stage, skill);
            }

            stage.Step(Skills.All.Max(Strengthening));

            foreach (string skill in Skills.All)
            {
                if (Skills.IsAimed(skill))
                {
                    Add(Measure(stage, $"aiming {skill}", skill, clock, () => Aim(stage, AimFrames)));
                }

                Add(Measure(stage, skill, skill, clock, () =>
                {
                    if (Skills.IsAimed(skill))
                    {
                        Aim(stage, frames: 4);
                    }

                    return Cast(stage, skill);
                }));
            }

            Assert.True(faults.Count == 0, $"{Id}: looked for frames of casting that allocate nothing. {string.Join("; ", faults)}");

            void Add(string? fault)
            {
                if (fault != null)
                {
                    faults.Add(fault);
                }
            }
        });
    }

    // What is wrong with the frames of a cast beside those without one; null when nothing is.
    private static string? Allocates(IReadOnlyList<long> idle, IReadOnlyList<long> busy)
    {
        long usual = Usual(idle);
        long[] over = [.. busy.Where(bytes => bytes > usual).Select(bytes => bytes - usual)];
        return over.Length > OneOffFrames
            ? $"{over.Length} of {busy.Count} frames allocate up to {over.Max()} bytes more than the {usual} of a frame without a cast"
            : null;
    }

    private static long Usual(IReadOnlyList<long> idle) => idle.Order().ElementAt(idle.Count / 2);

    // Whether the scene held still from the frames before to those after: only then do they say what a frame without a cast
    // allocates.
    private static bool HeldStill(long[] before, long[] after) =>
        Usual(before) == Usual(after) && Allocates(before, before) == null && Allocates(before, after) == null;

    // The first measurement during which the scene held still and that is not refused clears the cast. Null when one does;
    // otherwise what the last valid one found, or that there was none. again: whether there is time for another, after one during which the
    // scene held still or not.
    private static string? Judge(string what, Func<bool, bool> again, Func<(long[] Before, long[] Busy, long[] After)> measure)
    {
        string? refused = null;
        int taken = 0;
        bool held = false;
        while (taken == 0 || (taken < Tries && again(held)))
        {
            taken++;
            (long[] before, long[] busy, long[] after) = measure();
            held = HeldStill(before, after);
            if (!held)
            {
                continue;
            }

            if (Allocates(before, busy) is not { } fault)
            {
                return null;
            }

            refused = $"{what}: {fault}";
        }

        return refused ?? $"{what}: the scene never held still in {taken} tries";
    }

    private static void CheckTheChoiceAmongTries(long[] quiet)
    {
        long[] moved = [.. Enumerable.Repeat(11072L, 9)];
        long[] still = [.. Enumerable.Repeat(10808L, 9)];
        (long[], long[], long[]) unsteady = (still, moved, moved);
        (long[], long[], long[]) allocating = (quiet, [.. Enumerable.Repeat(164L, 24)], quiet);
        (long[], long[], long[]) clean = (quiet, quiet, quiet);

        Assert.True(!HeldStill(still, moved), $"{Id}: the measure took a scene that moved for one that held still");
        Assert.True(Of(unsteady, clean, clean) == null, $"{Id}: the measure did not take a cast again while the scene moved");
        Assert.True(Of(allocating, clean, clean) == null, $"{Id}: the measure did not clear a cast that one measurement clears");
        Assert.True(Of(allocating, unsteady, allocating) != null, $"{Id}: the measure cleared a cast that every valid measurement refuses");
        Assert.True(Of(unsteady, unsteady, unsteady) != null, $"{Id}: the measure passed a cast without a valid measurement");
        Assert.True(Judge("a made-up cast", _ => false, () => unsteady) != null, $"{Id}: the measure passed a cast it had no time to take again");

        static string? Of(params (long[], long[], long[])[] measurements) =>
            Judge("a made-up cast", _ => true, new Queue<(long[], long[], long[])>(measurements).Dequeue);
    }

    // The frames of one stretch of casting, each try between frames without a cast. The idle frames after one try are those
    // before the next: the screen is the same then.
    private static string? Measure(Stage stage, string what, string skill, Stopwatch clock, Func<long[]> busy)
    {
        Reset(stage, skill, SettleFrames);
        long[] idle = Frames(stage, IdleFrames);
        return Judge(what, held => clock.Elapsed < (held ? RetryRefusedWithin : RetryUnsteadyWithin), () =>
        {
            long[] before = idle;
            long[] frames = busy();
            // A strengthening outlasts its cast, and what it allocates must not count as the frame without a cast.
            Reset(stage, skill, SettleFrames + Strengthening(skill));
            idle = Frames(stage, IdleFrames);
            return (before, frames, idle);
        });
    }

    private static int Strengthening(string skill) =>
        ContentCatalog.Shipped.TryGetSkill(skill, out SkillDefinition row) ? row.StrengthenTicks : 0;

    private static void Reset(Stage stage, string skill, int settle)
    {
        stage.Place(PushRecording.Home);
        stage.Refresh();
        stage.Bind(0, skill);
        stage.Step(settle);
    }

    // Holds the key of the aimed skill; letting go casts it. The frames while it is held, after the first four.
    private static long[] Aim(Stage stage, int frames)
    {
        stage.Keys = TestKeyboard.Down(Keys.D1);
        stage.Step(4);
        long[] bytes = Frames(stage, frames);
        stage.Keys = TestKeyboard.Down();
        stage.Step();
        return bytes;
    }

    // The frames of the running cast. An aimed skill has already been cast by letting its key go.
    private static long[] Cast(Stage stage, string skill)
    {
        if (!Skills.IsAimed(skill))
        {
            stage.Press(1, Keys.D1);
        }

        stage.StepUntil($"the cooldown of {skill}", () => !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!, 60);
        // The HUD of today allocates while mana is below its most, which every cast of a new skill makes it: the mana is
        // given back, so that only the running cast is measured.
        stage.Body.Combatant.SetMana(stage.Body.Combatant.MaxMana);
        stage.Step(Told);
        return Frames(stage, Skills.EndTick(Id, skill) - Told);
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
