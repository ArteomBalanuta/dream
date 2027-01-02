using System.Diagnostics;
using System.Globalization;
using System.Text;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Tests.Support;
using Dream.Tests.Support.Figure;
using OpenTK.Graphics.OpenGL4;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// What eight geared players cost the render thread in a full camp, written to cost.txt for a person to hold beside
// the limits. It asserts no time: the numbers are of the machine that ran it. Only members that existed before
// stand-ins were built early are used, so the same file measures the code before and after.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureCostGlTests
{
    private const int Runs = 5;
    private const int Frames = 200;

    [FigurePicturesFact]
    public void EightGearedPlayersInAFullCamp_AreTimed()
    {
        StringBuilder text = new();
        HiddenGlContext.Run(() =>
        {
            try
            {
                Heading(text);
                Passes(text);
                FirstSight(text);
                Assert.Equal(ErrorCode.NoError, GL.GetError());
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });

        Directory.CreateDirectory(FigurePicturesFactAttribute.Folder!);
        File.WriteAllText(Path.Combine(FigurePicturesFactAttribute.Folder!, "cost.txt"), text.ToString());
    }

    private static void Heading(StringBuilder text)
    {
#if DEBUG
        const string Build = "Debug";
#else
        const string Build = "Release";
#endif
        text.AppendLine("Cost of 8 geared players (plate, sword, kite shield; 9 draws each) on the render thread.");
        text.AppendLine(Line($"{Build} build, {GL.GetString(StringName.Renderer)}, {Environment.ProcessorCount} logical processors."));
        text.AppendLine(Line($"Figure switch {(FigureSwitch.UseNew ? "on (posed from the shipped clips)" : "off (rest pose)")}."));
        text.AppendLine("Times are wall-clock ms of the calls that submit the work; GL.Finish runs between frames, outside the time.");
        text.AppendLine(Line($"Each pass time: {Runs} runs of {Frames} frames; median of the runs' medians (lowest and highest run)."));
    }

    // The visible pass, the shadow views, and the state reads each of them makes, with and without gear.
    private static void Passes(StringBuilder text)
    {
        using FigureCamp camp = new();
        Render render = camp.Render;
        ShadowMapTargets targets = render.ShadowTargets!;
        Shader depth = render.GetShader(Render.ShadowDepthShaderName);

        foreach ((string name, PlayerEquipmentVisuals gear, int pieces) in
            new[] { ("full gear", FigureCamp.Plate, FigureCamp.Pieces), ("bare body", default(PlayerEquipmentVisuals), 1) })
        {
            for (int i = 0; i < camp.Requests.Length; i++)
            {
                camp.Requests[i] = FigureCamp.Request(i, gear);
            }

            camp.Load(camp.DrawPlayers);
            Assert.Equal(pieces, render.Figures.LastDrawCalls);

            // One silhouette pass of the local player besides the eight visible ones.
            int visiblePasses = camp.Requests.Length + 1;
            int casterDraws = Enumerable.Range(0, camp.Views.Length).Sum(camp.FigureCasterDraws);
            targets.End();
            Assert.True(casterDraws > 0 && casterDraws % pieces == 0, $"{casterDraws} caster draws of {pieces} pieces");
            int shadowPasses = casterDraws / pieces;

            void Visible()
            {
                render.Figures.BeginFrame();
                for (int i = 0; i < camp.Requests.Length; i++)
                {
                    render.DrawFigure(camp.Camera, in camp.Requests[i]);
                }
            }

            void Shadows()
            {
                for (int view = 0; view < camp.Views.Length; view++)
                {
                    FigureCamp.Bind(targets, view);
                    render.Figures.DrawCasters(depth, in camp.Views[view]);
                }

                targets.End();
            }

            camp.Advance();
            text.AppendLine();
            text.AppendLine(Line($"{name}:"));
            text.AppendLine(Line($"  visible pass, {visiblePasses} passes (8 players and 1 silhouette): {Time(Visible)}"));
            text.AppendLine(Line($"  figure shadows, {camp.Views.Length} views (sun and 4 fires x 4 faces), {shadowPasses} passes, target binding included: {Time(Shadows)}"));
            text.AppendLine(Line($"  GL state reads alone of the visible pass ({visiblePasses} x 8 states and 3 textures): {Time(() => Reads(visiblePasses, textures: true))}"));
            text.AppendLine(Line($"  GL state reads alone of the shadow views ({shadowPasses} x 8 states): {Time(() => Reads(shadowPasses, textures: false))}"));
        }

        text.AppendLine();
        text.AppendLine("The limits of D-13: 1.5 ms for drawing, 1.0 ms more for equipment shadows");
        text.AppendLine("(the shadow time with full gear less the one with bare bodies).");
    }

    // What ActorPass reads before each pass, so that their share can be told.
    private static void Reads(int passes, bool textures)
    {
        for (int pass = 0; pass < passes; pass++)
        {
            GL.IsEnabled(EnableCap.DepthTest);
            GL.IsEnabled(EnableCap.CullFace);
            GL.GetInteger(GetPName.CullFaceMode);
            GL.GetInteger(GetPName.DepthFunc);
            GL.GetBoolean(GetPName.DepthWritemask);
            GL.GetInteger(GetPName.CurrentProgram);
            GL.GetInteger(GetPName.VertexArrayBinding);
            GL.GetInteger(GetPName.ActiveTexture);
            if (textures)
            {
                for (int unit = 0; unit < 3; unit++)
                {
                    GL.ActiveTexture(TextureUnit.Texture0 + (unit == 0 ? 0 : unit + 2));
                    GL.GetInteger(GetPName.TextureBinding2D);
                }
            }
        }

        GL.ActiveTexture(TextureUnit.Texture0);
    }

    private static string Time(Action frame)
    {
        double[] medians = new double[Runs];
        double[] times = new double[Frames];
        for (int i = 0; i < 60; i++)
        {
            frame();
        }

        for (int run = 0; run < Runs; run++)
        {
            for (int i = 0; i < Frames; i++)
            {
                GL.Finish();
                long start = Stopwatch.GetTimestamp();
                frame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }

            Array.Sort(times);
            medians[run] = times[Frames / 2];
        }

        Array.Sort(medians);
        return Line($"{medians[Runs / 2]:F3} ms ({medians[0]:F3} to {medians[^1]:F3})");
    }

    // The longest frame when a fully geared player comes into view of a player who is already on screen. Each run
    // has a Render of its own, so nothing of the newcomer is kept from the run before.
    private static void FirstSight(StringBuilder text)
    {
        text.AppendLine();
        text.AppendLine("First sight of a fully geared player, after Preload and uploads until none for 100 ms, beside a bare");
        text.AppendLine("local player. A frame is the uploads, both draws and GL.Finish; frames run until nothing is uploaded");
        text.AppendLine(Line($"for 100 ms. {Runs} runs, each with a new Render; the first also pays for the runtime's compiling."));

        double[] longest = new double[Runs];
        for (int run = 0; run < Runs; run++)
        {
            using FigureCamp camp = new(players: 2);
            Render render = camp.Render;
            camp.Requests[0] = FigureCamp.Request(0, default);
            camp.Advance();

            void Draw(int players)
            {
                render.Figures.BeginFrame();
                for (int i = 0; i < players; i++)
                {
                    render.DrawFigure(camp.Camera, in camp.Requests[i]);
                }

                GL.Finish();
            }

            UntilIdle(static () => { });
            UntilIdle(() => Draw(1));
            Assert.Equal(1, render.Figures.LastDrawCalls);

            (double first, longest[run], int frames) = UntilIdle(() => Draw(2));
            Assert.Equal(FigureCamp.Pieces, render.Figures.LastDrawCalls);
            text.AppendLine(Line($"  run {run + 1}: longest {longest[run]:F2} ms, first {first:F2} ms, {frames} frames"));
        }

        Array.Sort(longest);
        text.AppendLine(Line($"  median of the longest frames: {longest[Runs / 2]:F2} ms"));
    }

    private static (double First, double Longest, int Frames) UntilIdle(Action draw)
    {
        double first = 0, longest = 0;
        int frames = 0;
        Stopwatch all = Stopwatch.StartNew();
        Stopwatch idle = Stopwatch.StartNew();
        while (idle.ElapsedMilliseconds < 100 || ModelAssets.PendingCount > 0)
        {
            Assert.True(all.Elapsed < TimeSpan.FromSeconds(20), "the files still load");
            long start = Stopwatch.GetTimestamp();
            int uploaded = ModelAssets.PumpUploads(4);
            draw();
            double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (uploaded > 0)
            {
                idle.Restart();
            }

            first = frames++ == 0 ? time : first;
            longest = Math.Max(longest, time);
            Thread.Sleep(1);
        }

        return (first, longest, frames);
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
