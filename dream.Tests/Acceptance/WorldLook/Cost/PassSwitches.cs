using System.Reflection;
using Dream.Application;
using Dream.Client.Menu;
using Dream.Configuration;
using Dream.Rendering.Core;
using Dream.Rendering.LookContracts;
using Dream.Rendering.Ui.Menu;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// What the tests of the switchable passes share: which passes the game has, their rows in Options, and what the scene
// draws with each of them on and off.
internal static class PassSwitches
{
    // Draw calls of one frame with the pass on and off. For the ambient life, which shares the particles' one draw call,
    // the mean number of particle instances instead.
    internal sealed record Amount(double On, double Off);

    internal sealed record Drawn(IReadOnlyDictionary<LookPass, Amount>? Passes, string? Error);

    // Reading: ambient life is "sparse" (R084 to R087), so only a few instances more than without it are asked for. Above
    // the change of the mean that embers and flames make on their own between two half minutes.
    public const double AmbientInstances = 3d;

    public static readonly LookPass[] All = [.. Enum.GetValues<LookPass>().Where(pass => pass != LookPass.None)];

    private static readonly Lazy<Drawn> Scene = new(Measure);

    public static Drawn InTheScene => Scene.Value;

    // The passes LookPassSupport (named by the slices' `done`) does not yet call supported.
    public static IReadOnlyList<LookPass> Unsupported(Type? support) =>
        [.. All.Where(pass => !IsTrue(support, pass.ToString()))];

    // Whether a pass issues no draw of its own once it is off.
    public static bool IsGone(LookPass pass, Amount amount) =>
        pass == LookPass.AmbientLife ? amount.On - amount.Off >= AmbientInstances : amount.Off < amount.On;

    // Every row any Create... method of MenuOptionRows gives, as a later slice may move rows to a page of their own.
    public static IReadOnlyList<MenuOptionRow> Rows(string id)
    {
        DesktopClientConfig config = new();
        object settings = new Late(id, config).Make(typeof(GameSettings), new Vector2i(1440, 1024));
        Late late = new(id, settings, config);
        Action nothing = () => { };
        List<MenuOptionRow> rows = [];
        foreach (string method in typeof(MenuOptionRows).GetMethods(BindingFlags.Public | BindingFlags.Static)
                     .Where(m => m.ReturnType == typeof(List<MenuOptionRow>))
                     .Select(m => m.Name)
                     .Distinct())
        {
            // The standard rows take two callbacks, the camera rows one.
            object?[] callbacks = method == "CreateCameraRows" ? [nothing] : [nothing, nothing];
            rows.AddRange((List<MenuOptionRow>)late.Call(typeof(MenuOptionRows), method, callbacks)!);
        }

        return rows;
    }

    // The row of a pass, by the words of its label. Lenient: any usual name of the pass will do.
    public static MenuOptionRow? RowOf(LookPass pass, IEnumerable<MenuOptionRow> rows)
    {
        string[] words = pass switch
        {
            LookPass.AmbientLife => ["ambient", "particle", "atmosphere", "dust"],
            LookPass.WarMist => ["warmist", "mist", "fogofwar"],
            LookPass.Shadows => ["shadow"],
            LookPass.Bloom => ["bloom", "glow"],
            LookPass.EdgeSmoke => ["edgesmoke", "smoke"],
            _ => [pass.ToString().ToLowerInvariant()]
        };
        return rows.FirstOrDefault(row =>
        {
            string label = new([.. row.Label.ToLowerInvariant().Where(char.IsLetter)]);
            return row.Kind != MenuOptionKind.Header && words.Any(label.Contains);
        });
    }

    private static bool IsTrue(Type? type, string member)
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        object? value = type?.GetField(member, Static) is { } field
            ? field.GetValue(null)
            : type?.GetProperty(member, Static)?.GetValue(null);
        return value is true;
    }

    private static Drawn Measure()
    {
        try
        {
            Dictionary<LookPass, Amount> passes = [];
            Stage.Run("R128", stage =>
            {
                stage.Dev("clear");
                stage.ShowHour(12f);
                stage.Step(120);
                foreach (LookPass pass in All.Where(pass => pass != LookPass.AmbientLife))
                {
                    double before = DrawCalls(stage);
                    Publish(pass);
                    double off = DrawCalls(stage);
                    LookSettings.Reset();
                    double after = DrawCalls(stage);
                    passes[pass] = new Amount(Math.Min(before, after), off);
                }

                double with = Instances(stage);
                Publish(LookPass.AmbientLife);
                passes[LookPass.AmbientLife] = new Amount(with, Instances(stage));
            });
            return new Drawn(passes, null);
        }
        catch (Exception exception)
        {
            return new Drawn(null, exception.Message);
        }
    }

    private static void Publish(LookPass off) => LookSettings.Publish(LookSettings.Create(1f, 1f, 0f, off, false));

    // Frames of next to no length: nothing moves or flickers, so two frames differ only by what was switched. Never
    // zero: ImGui asserts a positive frame time, and its assertion opens a message box that stops the run.
    private static double DrawCalls(Stage stage)
    {
        stage.Step(3, 0.000001d);
        return RenderCounters.DrawCalls;
    }

    // Half a minute to let particles come or go, then the mean over another half minute.
    private static double Instances(Stage stage)
    {
        stage.Step(300, 0.1d);
        long sum = 0;
        for (int frame = 0; frame < 300; frame++)
        {
            stage.Step(1, 0.1d);
            sum += stage.Effects.Length;
        }

        return sum / 300d;
    }
}
