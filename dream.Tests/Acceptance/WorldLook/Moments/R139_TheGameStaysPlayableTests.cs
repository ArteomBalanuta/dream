using System.Collections;
using Dream.Application;
using Dream.Rendering.Core;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using ErrorCode = OpenTK.Graphics.OpenGL4.ErrorCode;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// R139: the game stays playable. The shipped content validates, every shader program compiles, and a scene without a
// window joins, moves, fights and leaves without an error.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R139_TheGameStaysPlayableTests
{
    private const int FightFrames = 900;

    private sealed record Played(List<string> Shaders, float Walked, int DamageDone, int RenderFaults, ErrorCode Gl, string? Lost, int StillConnected);

    [WorldLookFact("R139")]
    public void Content_Validates_Shaders_Compile_And_A_Round_Of_Play_Ends_Cleanly()
    {
        ProveTheMeasures();
        (int code, string errors) = Validate([]);
        Assert.True(code == 0, $"R139: looked for content that validates; the validator answered {code}: {errors}");

        Played? played = null;
        Stage.Run("R139", stage => played = Play(stage));

        List<string> wrong = Problems(played!);
        Assert.True(wrong.Count == 0, $"R139: looked for a round of play without an error; measured {string.Join("; ", wrong)}");
    }

    private static List<string> Problems(Played played)
    {
        List<string> wrong = [.. played.Shaders];
        if (played.Walked < 0.5f)
        {
            wrong.Add($"the player moved {played.Walked:0.00} m");
        }

        if (played.DamageDone <= 0)
        {
            wrong.Add("no damage was done to the enemy");
        }

        if (played.RenderFaults != 0)
        {
            wrong.Add($"{played.RenderFaults} render faults");
        }

        if (played.Gl != ErrorCode.NoError)
        {
            wrong.Add($"OpenGL error {played.Gl}");
        }

        if (played.Lost != null)
        {
            wrong.Add($"the connection was lost: {played.Lost}");
        }

        if (played.StillConnected != 0)
        {
            wrong.Add($"{played.StillConnected} connections left after leaving");
        }

        return wrong;
    }

    // Each measure refuses a bad example: content that is not there, a shader that does not parse, a round gone wrong.
    private static void ProveTheMeasures()
    {
        Played good = new([], 2f, 5, 0, ErrorCode.NoError, null, 0);
        Assert.True(Problems(good).Count == 0, "R139: the measure refuses a good round");
        Played bad = new(["broken"], 0f, 0, 1, ErrorCode.InvalidOperation, "gone", 1);
        Assert.True(Problems(bad).Count == 7, "R139: the measure misses a fault of a bad round");

        DirectoryInfo empty = Directory.CreateTempSubdirectory("dream-r139-");
        try
        {
            Assert.True(Validate(["--dir", empty.FullName]).Code != 0, "R139: the validator accepts a folder without content");
        }
        finally
        {
            empty.Delete(recursive: true);
        }
    }

    private static (int Code, string Errors) Validate(string[] args)
    {
        using StringWriter output = new();
        using StringWriter errors = new();
        int code = ContentValidateCli.Run(args, output, errors);
        return (code, errors.ToString().Trim());
    }

    private static Played Play(Stage stage)
    {
        int faults = RenderFaultLog.Shared.FaultCount;
        List<string> shaders = CompileShaders();

        // Input is held back after a join until a key has gone down and up.
        stage.Keys = TestKeyboard.Down(Keys.LeftShift);
        stage.Step(3);
        stage.Keys = TestKeyboard.Down();
        stage.Step(3);

        Vector3 start = stage.Player;
        float walked = 0f;
        foreach (Keys key in new[] { Keys.W, Keys.D, Keys.S })
        {
            stage.Keys = TestKeyboard.Down(key);
            stage.Step(60);
            walked = Math.Max(walked, Vector2.Distance(start.Xz, stage.Player.Xz));
            if (walked >= 0.5f)
            {
                break;
            }
        }

        stage.Keys = TestKeyboard.Down();
        stage.Step(30);

        HashSet<int> before = [.. stage.World.Enemies.ActiveActors.Select(e => e.Combatant.Actor.Id)];
        stage.Dev("spawn wolf 1 2");
        EnemyActor wolf = stage.World.Enemies.ActiveActors.First(e => !before.Contains(e.Combatant.Actor.Id));
        int damage = 0;
        using (stage.Events.Subscribe<DamageAppliedEvent>(hit =>
        {
            if (hit.Actor.Id == wolf.Combatant.Actor.Id)
            {
                damage += hit.Amount;
            }
        }))
        {
            for (int i = 0; i < FightFrames && damage == 0; i++)
            {
                Vector2 at = stage.ToPixel(wolf.Position + new Vector3(0f, 0.3f, 0f));
                stage.Point(at.X, at.Y, i % 30 < 20 ? [MouseButton.Left] : []);
                stage.Step();
                Thread.Sleep(1);
            }
        }

        stage.Point(0f, 0f);
        stage.Step(30);

        string? lost = stage.Late.Get(stage.Late.Get(stage.Scene, "_remoteClient")!, "DisconnectReason") as string;
        ErrorCode gl = GL.GetError();
        WireLoopbackServer server = (WireLoopbackServer)stage.Late.Get(stage, "_server")!;
        stage.Scene.Dispose();
        for (int i = 0; i < 300 && server.Service.ConnectionCount > 0; i++)
        {
            server.TickAsync().GetAwaiter().GetResult();
            Thread.Sleep(2);
        }

        return new Played(shaders, walked, damage, RenderFaultLog.Shared.FaultCount - faults, gl, lost, server.Service.ConnectionCount);
    }

    // The programs the game creates, from the table the shader tests keep complete; what fails to compile is returned.
    private static List<string> CompileShaders()
    {
        Type? tests = Type.GetType("Dream.Tests.Rendering.Core.ShaderCompileTests");
        const System.Reflection.BindingFlags Any =
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        object? table = tests?.GetField("Programs", Any)?.GetValue(null);
        Assert.True(table is IEnumerable, "R139: looked for the table of shader programs of the shader tests; not found");
        Late late = new("R139");
        string directory = Path.Combine(RepoRoot.Find(), "dream", "shaders");
        List<string> failures = [];
        int compiled = 0;
        foreach (object program in (IEnumerable)table!)
        {
            string name = late.Get<string>(program, "Name");
            try
            {
                using Shader shader = new(
                    Path.Combine(directory, late.Get<string>(program, "Vertex")),
                    Path.Combine(directory, late.Get<string>(program, "Fragment")),
                    late.Get(program, "Define") as string);
                compiled++;
            }
            catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
            {
                failures.Add($"shader {name}: {ex.Message}");
            }
        }

        Assert.True(compiled + failures.Count > 0, "R139: looked for shader programs; the table is empty");

        // A fragment shader given as the vertex shader has to fail, or compiling proves nothing.
        bool refused = false;
        try
        {
            using Shader broken = new(
                Path.Combine(directory, "fragmentShader.glsl"), Path.Combine(directory, "vertexShader.glsl"), null);
        }
        catch (Exception)
        {
            refused = true;
        }

        Assert.True(refused, "R139: the measure accepts a program with its two shaders swapped");
        while (GL.GetError() != ErrorCode.NoError)
        {
        }

        return failures;
    }
}
