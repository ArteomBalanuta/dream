using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// R130: after warm-up, 1,000 frames of the client (update, then draw with effects, HUD and look) allocate 0 bytes on the
// render thread. The server's tick is not part of a client's frame and stays out.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R130_NothingAllocatesPerFrameTests
{
    private const int Frames = 1000;
    private const int WarmUp = 300;
    private const int Rounds = 3;

    private static byte[]? _sink;

    [WorldLookFact("R130")]
    public void A_Frame_Allocates_Nothing()
    {
        // The measure accepts what allocates nothing and refuses one small array a frame.
        Assert.True(Allocated(static () => { }) == 0, "R130: the measure counts bytes where nothing was allocated");
        Assert.True(Allocated(static () => _sink = new byte[1]) >= Frames, "R130: the measure misses one small array a frame");

        long update = 0;
        long draw = 0;
        Stage.Run("R130", stage =>
        {
            // Bound once: a call by reflection would allocate in every frame.
            Action<FrameEventArgs, KeyboardState, MouseState> updateFrame =
                Bind<Action<FrameEventArgs, KeyboardState, MouseState>>(stage, "Update");
            Action<FrameEventArgs, bool, MouseState, Action<Vector2i>> drawFrame =
                Bind<Action<FrameEventArgs, bool, MouseState, Action<Vector2i>>>(stage, "Render");
            FrameEventArgs args = new(1d / 60d);
            KeyboardState keys = stage.Keys;
            MouseState mouse = stage.Mouse;
            Action<Vector2i> resize = static _ => { };
            Action updates = () => updateFrame(args, keys, mouse);
            Action draws = () => drawFrame(args, true, mouse, resize);
            for (int i = 0; i < WarmUp; i++)
            {
                updates();
                draws();
            }

            (update, draw) = Measure(updates, draws);
        });

        Assert.True(
            update + draw == 0,
            $"R130: looked for 0 bytes in {Frames} frames after warm-up; measured {update + draw} " +
            $"({update} in update, {draw} in drawing with the HUD)");
    }

    private static T Bind<T>(Stage stage, string method)
        where T : Delegate
    {
        T? bound = null;
        try
        {
            bound = stage.Scene.GetType().GetMethod(method)?.CreateDelegate<T>(stage.Scene);
        }
        catch (Exception ex) when (ex is ArgumentException or System.Reflection.AmbiguousMatchException)
        {
        }

        Assert.True(bound != null, $"R130: looked for PlayScene.{method} as a frame calls it; its parameters are not the ones measured");
        return bound!;
    }

    private static long Allocated(Action frame) => Measure(frame, static () => { }).First;

    // The bytes of each half over 1,000 frames, the least of a few rounds: what the runtime allocates when it compiles
    // a method again only ever adds to a round.
    private static (long First, long Second) Measure(Action first, Action second)
    {
        (long First, long Second) least = (long.MaxValue, long.MaxValue);
        for (int round = 0; round < Rounds; round++)
        {
            long one = 0;
            long two = 0;
            for (int i = 0; i < Frames; i++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                first();
                long between = GC.GetAllocatedBytesForCurrentThread();
                second();
                one += between - start;
                two += GC.GetAllocatedBytesForCurrentThread() - between;
            }

            if (one + two < least.First + least.Second || round == 0)
            {
                least = (one, two);
            }
        }

        return least;
    }
}
