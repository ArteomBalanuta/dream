using System.Reflection;
using System.Runtime.CompilerServices;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Scenes;
using Dream.Client.Presentation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Ui;
using Dream.Server;
using Dream.Server.Hosting;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Acceptance.Toolkit.Captures;

/// <summary>Asks for the new figure in an acceptance run, unless the caller set the switch already.</summary>
internal static class NewFigure
{
    [ModuleInitializer]
    internal static void Ask()
    {
        if (Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE") == "1"
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DREAM_NEW_FIGURE")))
        {
            Environment.SetEnvironmentVariable("DREAM_NEW_FIGURE", "1");
        }
    }
}

/// <summary>The console is one per process, so the tests that read it run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CaptureConsole
{
    public const string Name = "captures-console";
}

/// <summary>One capture step as the game took it.</summary>
internal sealed record StepRun(bool Read, string Log, string? Error)
{
    public string Describe(string step) =>
        $"step '{step}': {(Read ? "read" : "not read by the capture's parser")}; error: {Error ?? "none"}; log: {(Log.Length == 0 ? "nothing" : Log.Trim())}";
}

/// <summary>
/// A joined scene without a window that runs capture steps one at a time, as the frame loop would begin them.
/// Its Render has only what a step or the actor box may read without a GL context.
/// </summary>
internal sealed class CaptureScene : IAsyncDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Vector2i Window = new(1440, 1024);

    private readonly MigrationTestDatabase _database;
    private readonly WireLoopbackServer _server;
    private readonly HeadlessPlayScene _client;

    private CaptureScene(MigrationTestDatabase database, WireLoopbackServer server, HeadlessPlayScene client)
    {
        _database = database;
        _server = server;
        _client = client;
    }

    public GearPreview Preview => (GearPreview)Field(typeof(PlayScene), "_gearPreview").GetValue(_client.Scene)!;

    public PlayerInventorySnapshot Inventory => _client.Inventory
        ?? throw new InvalidOperationException("the scene has no inventory");

    public static async Task<CaptureScene> OpenAsync()
    {
        MigrationTestDatabase database = new();
        DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            database.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
        WireLoopbackServer server = await WireLoopbackServer.StartAsync(host);
        HeadlessPlayScene client = await HeadlessPlayScene.JoinAsync(server, "captures");
        CaptureScene scene = new(database, server, client);
        await scene.StepServerAsync();
        await client.PumpUntilAsync(c => c.Inventory is not null, "the inventory");
        scene.Prepare();
        return scene;
    }

    /// <summary>One server tick and what it sends, applied to the scene.</summary>
    public async Task StepServerAsync()
    {
        await _server.TickAsync();
        Assert.True(await _client.FlushAsync());
        await _client.PumpToSnapshotAsync(
            _server.Runtime.CurrentServerTick + 1 - (ulong)_server.Service.SnapshotIntervalTicks);
    }

    /// <summary>Parses one step with the capture's own reader and, when it is read, begins it.</summary>
    public StepRun Run(string step)
    {
        bool read = false;
        (string log, string? error) = Listen(() =>
        {
            HudCaptureScript script = HudCaptureScript.Parse("captures-out", step)!;
            read = script.Steps.Contains(step.ToLowerInvariant());
            if (!read)
            {
                return;
            }

            Set("_hudCapture", script);
            Set("_hudCaptureStep", 0);
            UiLayout layout = UiLayout.Create(Window.X, Window.Y, 0);
            Invoke("BeginHudCaptureStep", script, script.Specs[0], layout);
        });
        return new StepRun(read, log, error);
    }

    /// <summary>Runs a step that has to work, and fails with what the capture said when it does not.</summary>
    public void Take(string step)
    {
        StepRun run = Run(step);
        Assert.True(run.Read && run.Error is null, run.Describe(step));
    }

    /// <summary>What the capture logs for the local player's box, with a camera looking at the player.</summary>
    public string LogActorBox()
    {
        Render render = (Render)Field(typeof(PlayScene), "_render").GetValue(_client.Scene)!;
        Vector3 eye = new(0f, 6f, 6f);
        Vector3 at = _client.World.LocalRenderPose.Position;
        Camera camera = new(at + eye);
        camera.SetFacing(-eye.Normalized());
        render.LastWorldCamera = camera;
        (string log, string? error) = Listen(() => Invoke("LogCaptureActorBox"));
        Assert.True(error is null, $"logging the actor box failed: {error}");
        return log;
    }

    /// <summary>Turns on the debug mode that draws figures beside the local player.</summary>
    public void TurnOnLoopbackFigures() => Set("_enableLoopbackRemotePlayers", true);

    /// <summary>The figures of other players the next frame would draw.</summary>
    public async Task<int> RemoteFiguresAsync()
    {
        Invoke("UpdateLoopbackRemotePlayerDebugState");
        await StepServerAsync();
        Invoke("UpdateLoopbackRemotePlayerDebugState");
        ClientScenePresenter presenter = (ClientScenePresenter)Field(typeof(PlayScene), "_scenePresenter").GetValue(_client.Scene)!;
        return presenter.BuildRemotePlayerStates(double.MaxValue / 2).Count;
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _server.DisposeAsync();
        _database.Dispose();
    }

    // What a scene built without its constructor lacks: the capture's own fields, and a Render without GL.
    private void Prepare()
    {
        FillEmpty(_client.Scene, field => field.Name.StartsWith("_capture", StringComparison.Ordinal)
            || field.Name.StartsWith("_gear", StringComparison.Ordinal)
            || field.FieldType.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true);
        Render render = (Render)RuntimeHelpers.GetUninitializedObject(typeof(Render));
        Field(typeof(Render), "_currentSize").SetValue(render, Window);
        Field(typeof(Render), "_projection").SetValue(render, Matrix4.CreatePerspectiveFieldOfView(
            MathHelper.DegreesToRadians(35f), (float)Window.X / Window.Y, .1f, 100f));
        FieldInfo motion = Field(typeof(Render), "<ActorMotion>k__BackingField");
        motion.SetValue(render, Activator.CreateInstance(motion.FieldType));

        // Both renderers answer "nothing was drawn" without GL once their collections exist.
        foreach (string name in new[] { "_localPlayerRenderer", "_figureRenderer" })
        {
            FieldInfo field = Field(typeof(Render), name);
            object renderer = RuntimeHelpers.GetUninitializedObject(field.FieldType);
            FillEmpty(renderer, f => f.FieldType.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true);
            field.SetValue(render, renderer);
        }

        Set("_render", render);
    }

    private static void FillEmpty(object target, Func<FieldInfo, bool> wanted)
    {
        foreach (FieldInfo field in target.GetType().GetFields(Members))
        {
            if (!field.IsStatic && field.FieldType.IsClass && !field.FieldType.IsAbstract && field.GetValue(target) is null
                && wanted(field)
                && Array.Find(field.FieldType.GetConstructors(), c => c.GetParameters().All(p => p.IsOptional)) is { } make)
            {
                field.SetValue(target, make.Invoke([.. make.GetParameters().Select(p => p.DefaultValue)]));
            }
        }
    }

    private static FieldInfo Field(Type type, string name) => type.GetField(name, Members)
        ?? throw new InvalidOperationException($"{type.Name} has no field {name} that the capture test relies on");

    private void Set(string name, object value) => Field(typeof(PlayScene), name).SetValue(_client.Scene, value);

    private void Invoke(string name, params object[] arguments)
    {
        MethodInfo method = typeof(PlayScene).GetMethod(name, Members)
            ?? throw new InvalidOperationException($"PlayScene has no method {name} that the capture test relies on");
        method.Invoke(_client.Scene, arguments);
    }

    // What an action writes to the console, and what it throws.
    private static (string Log, string? Error) Listen(Action action)
    {
        TextWriter output = Console.Out;
        TextWriter errors = Console.Error;
        using StringWriter log = new();
        string? error = null;
        try
        {
            Console.SetOut(log);
            Console.SetError(log);
            action();
        }
        catch (Exception thrown)
        {
            Exception cause = thrown is TargetInvocationException { InnerException: { } inner } ? inner : thrown;
            error = $"{cause.GetType().Name}: {cause.Message}";
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(errors);
        }

        return (log.ToString(), error);
    }
}
