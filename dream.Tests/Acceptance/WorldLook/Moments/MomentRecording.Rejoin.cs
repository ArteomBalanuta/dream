using Dream.Application;
using Dream.Client.Networking;
using Dream.Client.Scenes;
using Dream.Client.World;
using Dream.Configuration;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Server;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

internal sealed partial class MomentRecording
{
    // The kit joins once; this leaves and joins the same server again as the same character, into a world where an item
    // already lies, and records from the first frame the world is shown.
    private void Rejoin(Stage stage, Vector3 item)
    {
        WireLoopbackServer server = (WireLoopbackServer)stage.Late.Get(stage, "_server")!;
        stage.Scene.Dispose();
        for (int i = 0; server.Service.ConnectionCount > 0; i++)
        {
            Assert.True(i < WaitFrames, $"{Id}: looked for the server to drop the player who left; still connected");
            server.TickAsync().GetAwaiter().GetResult();
            Thread.Sleep(2);
        }

        Task<ServerConnection> accept = server.Service.AcceptOnThreadPoolAsync();
        const string Name = "look-stage";
        RemoteClientSession session = RemoteClientSession.ConnectAsync(
            new RemoteClientOptions("127.0.0.1", server.Port, Name, Name, Name, TestAccountTokens.For(Name)),
            timeProvider: SlowedTestClock.Instance).GetAwaiter().GetResult();
        accept.WaitAsync(WireLoopbackServer.Timeout).GetAwaiter().GetResult();
        DesktopClientConfig config = new() { AudioEnabled = false };
        GameSettings settings = (GameSettings)new Late(Id, config).Make(typeof(GameSettings), stage.Render.ViewportSize);
        using PlayScene scene = (PlayScene)new Late(Id, config).Make(typeof(PlayScene), settings, session);
        Late late = new(Id, scene, settings);
        Render render = late.Get<Render>(scene, "_render");
        render.TimeOfDayOverride.Enabled = true;
        render.TimeOfDayOverride.Hours = 0f;
        FxInstance[] buffer = new FxInstance[FxLimits.MaxInstances];
        FrameEventArgs args = new(FrameSeconds);
        int settled = 0;
        for (int frame = 0; settled < 180; frame++)
        {
            Assert.True(frame < WaitFrames * 2, $"{Id}: looked for the second join to be ready; it was not");
            server.TickAsync().GetAwaiter().GetResult();
            late.Call(scene, "Update", args, stage.Keys, stage.Mouse);
            late.Call(scene, "Render", args, true, stage.Mouse, (Action<Vector2i>)(_ => { }));
            // Behind the loading screen nothing is seen, and the client does not stand at its own place yet.
            if (late.Get<WorldReadiness>(scene, "_readiness").Ready)
            {
                int count = (int)late.Call(late.Get(scene, "_fxSimulation")!, "WriteInstances", buffer)!;
                Vector3 player = late.Get<ClientWorldSession>(scene, "_runtime").Player.GetWorldPosition();
                RejoinAtPlayer.Add(At(buffer[..count], render.Lights.Lights.ToArray(), player, 0f));
                RejoinAtItem.Add(At(buffer[..count], render.Lights.Lights.ToArray(), item, 0f));
                if (ModelAssets.PendingCount == 0)
                {
                    settled++;
                }
            }

            Thread.Sleep(1);
        }

        int level = late.Get<ClientWorldSession>(scene, "_runtime").Player.Combatant.Level;
        Assert.True(level == LevelAfter, $"{Id}: looked for the character to come back at level {LevelAfter}; it came at {level}");
        Assert.True(late.Get<int>(late.Get(scene, "_groundItems")!, "Count") == 1, $"{Id}: looked for the item still lying after the join");
    }
}
