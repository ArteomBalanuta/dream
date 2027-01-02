using System.Text.Json;
using Dream.Application;
using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Rendering.Sky;
using Dream.Rendering.Ui.Gl;
using Dream.Simulation.Players;
using Dream.Tests.Integration;
using Dream.Tests.Support;
using Dream.Tests.Support.Figure;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// Steel by day in the game's own pictures: dark, nearly neutral and with bright highlights, over the pixels of
// cuirass and sword in the six views of FigureViews, at both distances. With DREAM_FIGURE_PICTURES it also writes
// steel.txt ("-close" at the nearest distance): per view and for all six the number of steel pixels, the 20th
// percentile, median and 95th percentile of luma and the median b* (CIE Lab, D65), then the median luma of skin,
// hair, trousers and boots; <view>-steel.png shows the pixels counted as steel.
//
// It brings its own clips and renderer, because Render has none while DREAM_NEW_FIGURE is off: every view would
// show the rest pose.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureEyeSteelGlTests
{
    private const int Width = FigureViews.Width;
    private const int Height = FigureViews.Height;

    // Materials other than steel are told by their roughness. Cloth and leather are also worn elsewhere, so trousers
    // are the cloth below the middle of the figure and boots the leather of its lowest quarter.
    private static readonly (string Name, string Material, float Below)[] Others =
        [("skin", "skin", 1f), ("hair", "hair", 1f), ("trousers", "cloth", .5f), ("boots", "leather", .25f)];

    public static TheoryData<float> Distances
    {
        get
        {
            TheoryData<float> data = [];
            foreach (float distance in FigureViews.Distances)
            {
                data.Add(distance);
            }

            return data;
        }
    }

    [GlTheory]
    [MemberData(nameof(Distances))]
    public void TheSteelOfTheSixViews_IsThatOfD75(float distance)
    {
        string? folder = FigurePicturesFactAttribute.Folder;
        folder = string.IsNullOrWhiteSpace(folder) ? null : folder;
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
        }

        List<double> steelLuma = [], steelBlue = [];
        List<string> lines = [];
        Dictionary<string, List<double>> others = Others.ToDictionary(kind => kind.Name, _ => new List<double>());
        HiddenGlContext.Run(() =>
        {
            try
            {
                using Render render = new(new GameSettings(new Vector2i(Width, Height)));
                using FigureViews.Target target = new();
                using Shader mask = FigureEyeSteelMask.Load();
                foreach ((string view, Vector3 facing, bool walking) in FigureViews.All())
                {
                    (byte[] told, byte[] picture) = Take(render, target, mask, facing, walking, distance);
                    (List<double> luma, List<double> blue) = Steel(told, picture);
                    Assert.True(luma.Count > 0, $"{view}: no steel");
                    steelLuma.AddRange(luma);
                    steelBlue.AddRange(blue);
                    lines.Add(Line(view, luma, blue));
                    if (folder is not null)
                    {
                        AddOthers(others, told, picture);
                        SaveCounted(Path.Combine(folder, $"{view}{FigureViews.Suffix(distance)}-steel.png"), told);
                    }
                }
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });

        string all = Line("all", steelLuma, steelBlue);
        lines.Add(all);
        if (folder is not null)
        {
            lines.Add("luma " + string.Join(", ", others.Select(kind => FormattableString.Invariant(
                $"{kind.Key} {(kind.Value.Count > 0 ? At(kind.Value, .5) : double.NaN):0.000} ({kind.Value.Count} pixels)"))));
            File.WriteAllLines(Path.Combine(folder, $"steel{FigureViews.Suffix(distance)}.txt"), lines);
        }

        // steelLuma and steelBlue are sorted by Line.
        double p20 = At(steelLuma, .2), median = At(steelLuma, .5), p95 = At(steelLuma, .95), b = At(steelBlue, .5);
        Assert.True(
            median is >= .38 and <= .44 && p95 >= 2 * p20 && p95 <= .90 && b >= -7.3,
            $"At {distance} m steel should have a median of .38 to .44, a p95 of at least twice p20 and at most .90, " +
            $"and a b* of -7.3 or nearer to 0. {all}");
    }

    // The figure in one view: told apart by material, and as the screen shows it.
    private static (byte[] Told, byte[] Picture) Take(
        Render render, FigureViews.Target target, Shader mask, Vector3 facing, bool walking, float distance)
    {
        string animations = Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!;
        ActorMotionSystem motion = new(animations, Assert.Fail);
        using FigureRenderer renderer = new(EquipmentCatalog.Shipped, motion, Assert.Fail);
        SkyState sky = FigureViews.Target.Noon;
        render.SetFrameLighting(in sky.Lighting);
        Camera camera = FigureViews.CameraAt(distance);

        ActorKey key = new(ActorKind.LocalPlayer, 0);
        FigureRequest request = FigureStage.Request(
            key, new PlayerEquipmentVisuals(MainHand: FigureStage.Sword, Body: FigureStage.Cuirass), identity: "pictures", owner: -1);
        Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        for (int frame = 0; frame <= FigureViews.Frames; frame++)
        {
            motion.Advance([FigureViews.Motion(key, facing, walking, frame)], FigureViews.Frame);
        }

        void Draw(Shader shader)
        {
            renderer.BeginFrame();
            render.UploadFrameLighting(camera);
            Assert.True(renderer.Draw(shader, camera.GetViewMatrix(), render.ProjectionMatrix, camera.Position, in request));
        }

        void Mask()
        {
            target.Begin(Vector3.Zero);
            Draw(mask);
        }

        Mask();
        for (int i = 0; ModelAssets.PendingCount > 0 || renderer.LastDrawCalls != 3; i++)
        {
            Assert.True(i < 20_000, "the files still load");
            ModelAssets.PumpUploads(4);
            Thread.Sleep(1);
            Mask();
        }

        byte[] told = target.Drawn();
        target.BeginNoon();
        Draw(render.GetShader("enemy"));
        byte[] picture = target.Shown();
        Assert.Equal(ErrorCode.NoError, GL.GetError());
        return (told, picture);
    }

    private static (List<double> Luma, List<double> Blue) Steel(byte[] told, byte[] picture)
    {
        List<double> luma = [], blue = [];
        for (int from = 0; from < told.Length; from += 4)
        {
            // Only pixels that are steel in every sample.
            if (told[from] < 253)
            {
                continue;
            }

            double r = picture[from] / 255d, g = picture[from + 1] / 255d, b = picture[from + 2] / 255d;
            luma.Add(Luma(picture, from));
            blue.Add(LabB(r, g, b));
        }

        return (luma, blue);
    }

    private static double Luma(byte[] picture, int from) =>
        ((.2126 * picture[from]) + (.7152 * picture[from + 1]) + (.0722 * picture[from + 2])) / 255d;

    private static void AddOthers(Dictionary<string, List<double>> others, byte[] told, byte[] picture)
    {
        using JsonDocument contract = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", "actor_asset.json")));
        JsonElement materials = contract.RootElement.GetProperty("materials");

        // The figure's rows, bottom first: every pixel of it has a roughness.
        int low = Height, high = -1;
        for (int from = 0; from < told.Length; from += 4)
        {
            if (told[from + 1] > 0)
            {
                int y = from / 4 / Width;
                (low, high) = (Math.Min(low, y), Math.Max(high, y));
            }
        }

        foreach ((string name, string material, float below) in Others)
        {
            double roughness = materials.GetProperty(material).GetProperty("roughness").GetDouble() * 255;
            double metal = materials.GetProperty(material).GetProperty("metal").GetDouble() * 255;
            int top = low + (int)((high - low) * below);
            for (int from = 0; from < told.Length; from += 4)
            {
                if (from / 4 / Width <= top && Math.Abs(told[from + 1] - roughness) <= 2 && Math.Abs(told[from + 2] - metal) <= 2)
                {
                    others[name].Add(Luma(picture, from));
                }
            }
        }
    }

    private static void SaveCounted(string path, byte[] told)
    {
        byte[] shown = new byte[told.Length];
        for (int from = 0; from < told.Length; from += 4)
        {
            shown[from] = shown[from + 1] = shown[from + 2] = told[from];
        }

        UiFramebufferCapture.SavePng(path, Width, Height, FigureViews.TopDown(shown));
    }

    private static string Line(string view, List<double> luma, List<double> blue)
    {
        luma.Sort();
        blue.Sort();
        return FormattableString.Invariant(
            $"{view}: {luma.Count} pixels, p20 {At(luma, .2):0.000}, median {At(luma, .5):0.000}, p95 {At(luma, .95):0.000}, b* {At(blue, .5):0.0}");
    }

    private static double At(List<double> values, double share)
    {
        values.Sort();
        return values[(int)(share * (values.Count - 1))];
    }

    private static double LabB(double r, double g, double b)
    {
        static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        static double F(double t) => t > .008856 ? Math.Cbrt(t) : (7.787 * t) + (16d / 116d);
        (r, g, b) = (Linear(r), Linear(g), Linear(b));
        return 200 * (F((.2126 * r) + (.7152 * g) + (.0722 * b)) - F(((.0193 * r) + (.1192 * g) + (.9505 * b)) / 1.08883));
    }
}
