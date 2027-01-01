using System.Diagnostics;
using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Models;
using Dream.Rendering.Outfit;
using Dream.Rendering.Shadows;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// Every form of a figure's pieces in every pass, on the shipped files and shaders. The renderer dresses the actor
// in all five pieces at once; only the piece under test reaches the target, so an empty picture names a piece that
// a pass left out.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigurePassesGlTests
{
    private const int Size = 256;

    // A piece has to cover this many pixels to count as drawn.
    private const int Shown = 20;

    private const string Cuirass = "worn.body.plate-cuirass";   // a new model, worn
    private const string Sword = "held.weapon.sword";           // a new model, held
    private const string Leggings = "worn.legs.leather-leggings"; // a stand-in, worn
    private const string Torch = "held.tool.torch";             // a stand-in, held

    private static readonly ActorKey Actor = new(ActorKind.RemotePlayer, 3);
    private static readonly PlayerEquipmentVisuals Dressed =
        new(MainHand: Sword, OffHand: Torch, Body: Cuirass, Legs: Leggings);

    private static readonly Vector3 Centre = new(0f, .6f, 0f);
    private static readonly Vector3 Eye = new(2f, 1.6f, 2f);
    private static readonly Matrix4 View = Matrix4.LookAt(Eye, Centre, Vector3.UnitY);
    private static readonly Matrix4 Projection = Matrix4.CreateOrthographic(2.4f, 2.4f, .1f, 10f);

    // Null is the body.
    [GlTheory]
    [InlineData("the body", null, EquipmentSlot.Body, EquipmentForm.Model)]
    [InlineData("the worn new model", Cuirass, EquipmentSlot.Body, EquipmentForm.Model)]
    [InlineData("the held new model", Sword, EquipmentSlot.MainHand, EquipmentForm.Model)]
    [InlineData("the worn stand-in", Leggings, EquipmentSlot.Legs, EquipmentForm.Parts)]
    [InlineData("the held stand-in", Torch, EquipmentSlot.OffHand, EquipmentForm.Parts)]
    public void EveryForm_IsInEveryPass(string piece, string? id, EquipmentSlot slot, EquipmentForm form) => Run(stage =>
    {
        if (id is not null)
        {
            // A piece that gets its new model later would leave the stand-in case without a stand-in.
            Assert.Equal(form, EquipmentCatalog.Shipped.Resolve(slot, id).Form);
        }

        using Figure figure = stage.Figure(EquipmentCatalog.Shipped, slot, id);
        FigureRequest plain = new(Actor, null, HumanFigure.PlayerModelPath, Dressed, -1, Silhouette: false, Vector3.Zero, Vector3.Zero);

        byte[] visible = stage.Picture(figure, plain, wall: false);
        int[] pixels = Lit(visible);
        Assert.True(pixels.Length > Shown, $"{piece} is not in the visible pass: {pixels.Length} pixels");

        stage.Flash(1f);
        byte[] flashed = stage.Picture(figure, plain, wall: false);
        stage.Flash(0f);
        double redder = Mean(flashed, pixels, Redness) - Mean(visible, pixels, Redness);
        Assert.True(redder > 10d, $"{piece} does not get the hit flash: redder by {redder:F1}");

        byte[] rimmed = stage.Picture(figure, plain with { Rim = ActorHighlight.Rim, RimEye = Eye }, wall: false);
        double brighter = Mean(rimmed, pixels, Brightness) - Mean(visible, pixels, Brightness);
        Assert.True(brighter > 5d, $"{piece} does not get the rim: brighter by {brighter:F1}");

        // Behind a wall only the silhouette shows. Without it, and without a wall, nothing of it does.
        Assert.Empty(Lit(stage.Picture(figure, plain, wall: true)));
        FigureRequest outlined = plain with { Silhouette = true };
        byte[] through = stage.Picture(figure, outlined, wall: true);
        int[] outline = Lit(through);
        Assert.True(outline.Length > Shown, $"{piece} is not in the silhouette pass: {outline.Length} pixels");
        Assert.True(Mean(through, outline, at => at.B - at.R) > 20d, $"{piece}: the silhouette is not tinted blue");
        Assert.True(visible.AsSpan().SequenceEqual(stage.Picture(figure, outlined, wall: false)),
            $"{piece}: the silhouette shows where nothing hides the figure");

        // The item's tint reaches the item and nothing else: the body keeps its own colours.
        TintedCatalogue tinted = new(EquipmentCatalog.Shipped);
        using (Figure other = stage.Figure(tinted, slot, id))
        {
            byte[] dyed = stage.Picture(other, plain, wall: false);
            int changed = pixels.Count(i => Differs(dyed, visible, i * 4));
            if (id is null)
            {
                Assert.True(changed == 0, $"{piece} takes the tint of an item: {changed} pixels");
            }
            else
            {
                Assert.True(changed > Shown, $"{piece} does not get its item tint: {changed} pixels changed");
            }
        }

        // The shadows come from what the visible pass drew last: the same mesh, place, mask and palette.
        figure.Meshes.ClearRecords();
        stage.Picture(figure, plain, wall: false);
        Piece drawn = Assert.Single(figure.Meshes.Drawn);
        Matrix4[] palette = Assert.Single(figure.Meshes.Palettes);
        if (id is null)
        {
            Assert.True(drawn.Hidden != BodyRegions.None, "the cuirass hides no region of the body");
        }

        foreach ((string light, ShadowCasterView view) in ShadowViews())
        {
            figure.Meshes.ClearRecords();
            int covered = stage.Shadow(figure, in view);
            Assert.True(covered > Shown, $"{piece} is not in the {light} shadow: {covered} texels");
            Assert.True(figure.Meshes.DepthDrawn.SequenceEqual([drawn]), $"{piece}: the {light} shadow draws it otherwise");
            Assert.True(Assert.Single(figure.Meshes.DepthPalettes).SequenceEqual(palette),
                $"{piece}: the {light} shadow has another palette");
        }

        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    // The two directional lights as ShadowCasterPass hands them over, and the face of a fire that looks at the figure.
    private static IEnumerable<(string, ShadowCasterView)> ShadowViews()
    {
        yield return ("sun", Directional(new Vector3(.3f, .9f, .4f)));
        yield return ("moon", Directional(new Vector3(-.6f, .5f, -.6f)));

        Vector3 fire = Centre + new Vector3(1.6f, .4f, .7f);
        Matrix4 face = FireShadowAtlas.FaceView(fire, FireShadowAtlas.FaceOf(Centre - fire));
        Matrix4 projection = FireShadowAtlas.FaceProjection(.1f, 8f);
        ViewFrustum frustum = ShadowCasterSelection.FireFaceFrustum(in face, in projection);
        yield return ("fire", new ShadowCasterView(in face, in projection, in frustum, Centre));
    }

    private static ShadowCasterView Directional(Vector3 toLight)
    {
        Matrix4 identity = Matrix4.Identity;
        Matrix4 light = Matrix4.LookAt(Centre + toLight.Normalized() * 4f, Centre, Vector3.UnitY)
            * Matrix4.CreateOrthographic(3f, 3f, .1f, 10f);
        ViewFrustum frustum = ShadowCasterSelection.SunFrustum(in light);
        return new ShadowCasterView(in identity, in light, in frustum, Centre);
    }

    private static int[] Lit(byte[] picture) => Enumerable.Range(0, picture.Length / 4)
        .Where(i => picture[i * 4] != 0 || picture[(i * 4) + 1] != 0 || picture[(i * 4) + 2] != 0)
        .ToArray();

    private static double Mean(byte[] picture, int[] pixels, Func<(int R, int G, int B), int> value) =>
        pixels.Average(i => (double)value((picture[i * 4], picture[(i * 4) + 1], picture[(i * 4) + 2])));

    private static int Redness((int R, int G, int B) at) => at.R - at.G;

    private static int Brightness((int R, int G, int B) at) => at.R + at.G + at.B;

    private static bool Differs(byte[] a, byte[] b, int at) => a[at] != b[at] || a[at + 1] != b[at + 1] || a[at + 2] != b[at + 2];

    private static void Run(Action<Stage> test) => ActorGlRig.Run(rig =>
    {
        int colour = GL.GenTexture(), depth = GL.GenRenderbuffer(), target = GL.GenFramebuffer();
        GL.BindTexture(TextureTarget.Texture2D, colour);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, Size, Size, 0, PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depth);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent32f, Size, Size);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, target);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, colour, 0);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, depth);
        GL.Viewport(0, 0, Size, Size);

        try
        {
            ActorMotionSystem motion = new(Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!, Assert.Fail);
            Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
            motion.Advance(
                [new ActorMotionInputs(Actor, null, Vector3.Zero, Vector3.UnitZ, Vector3.Zero,
                    MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false)],
                .5f);
            test(new Stage(rig, motion));
        }
        finally
        {
            ModelAssets.DisposeAll();
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            GL.DeleteFramebuffer(target);
            GL.DeleteRenderbuffer(depth);
            GL.DeleteTexture(colour);
        }
    });

    private sealed class Stage(ActorGlRig rig, ActorMotionSystem motion)
    {
        // A renderer of its own whose target only ever gets the piece of `slot`, or the body for a null id.
        public Figure Figure(IEquipmentCatalog catalog, EquipmentSlot slot, string? id)
        {
            OnePiece meshes = new(new ActorMeshes(Assert.Fail));
            Figure figure = new(new FigureRenderer(catalog, motion, Assert.Fail, meshes) { RecordsShadows = true }, meshes);

            IActorMesh? body = null;
            IActorMesh? model = null;
            string? path = id is null ? null : catalog.Resolve(slot, id) is { Form: EquipmentForm.Model } item ? item.ModelPath : null;
            Stopwatch clock = Stopwatch.StartNew();
            while (meshes.Request(HumanFigure.PlayerModelPath, out body) != AsyncResourceState.Ready
                || !Loaded(meshes, Dressed, catalog)
                || (path is not null && meshes.Request(path, out model) != AsyncResourceState.Ready))
            {
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "the actor files still load");
                ModelAssets.PumpUploads(4);
                Thread.Sleep(1);
            }

            meshes.Only = id is null ? body : model ?? meshes.StandIn(catalog.WithoutModel(catalog.Resolve(slot, id)));
            return figure;
        }

        public void Flash(float flash)
        {
            Assert.True(motion.TryGet(Actor, out ActorPose? pose));
            pose.Publish(pose.ModelMatrix, flash, pose.IsDead, pose.MainHandInLeft, pose.Report);
        }

        // With a wall, everything is nearer than the figure.
        public byte[] Picture(Figure figure, in FigureRequest request, bool wall)
        {
            rig.Clear(wall ? 0f : 1f);
            GL.Enable(EnableCap.DepthTest);
            GL.DepthFunc(DepthFunction.Less);
            figure.Renderer.BeginFrame();
            Assert.True(figure.Renderer.Draw(rig.Shader, View, Projection, Eye, in request));
            byte[] pixels = new byte[Size * Size * 4];
            GL.ReadPixels(0, 0, Size, Size, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            return pixels;
        }

        // The texels the figure's casters write into an empty depth target.
        public int Shadow(Figure figure, in ShadowCasterView view)
        {
            rig.Clear(1f);
            GL.DepthFunc(DepthFunction.Less);
            figure.Renderer.DrawCasters(rig.DepthShader, in view);
            float[] depths = new float[Size * Size];
            GL.ReadPixels(0, 0, Size, Size, PixelFormat.DepthComponent, PixelType.Float, depths);
            return depths.Count(depth => depth < 1f);
        }

        // Every file of what the figure wears has arrived, so no stand-in is drawn for a model that still loads.
        private static bool Loaded(IActorMeshes meshes, in PlayerEquipmentVisuals worn, IEquipmentCatalog catalog)
        {
            bool loaded = true;
            foreach (EquipmentSlot slot in PlayerEquipmentVisuals.KeyFields)
            {
                if (worn.Get(slot) is { Length: > 0 } id && catalog.Resolve(slot, id) is { Form: EquipmentForm.Model, ModelPath: { } path })
                {
                    loaded &= meshes.Request(path, out _) == AsyncResourceState.Ready;
                }
            }

            return loaded;
        }
    }

    private sealed record Figure(FigureRenderer Renderer, OnePiece Meshes) : IDisposable
    {
        public void Dispose() => Renderer.Dispose();
    }

    private readonly record struct Piece(IActorMesh Mesh, Matrix4 Model, BodyRegions Hidden);

    // The game's meshes, of which one is let through to GL. What the renderer asked of that one is kept.
    private sealed class OnePiece(ActorMeshes inner) : IActorMeshes
    {
        public IActorMesh? Only { get; set; }

        public List<Piece> Drawn { get; } = [];

        public List<Piece> DepthDrawn { get; } = [];

        public List<Matrix4[]> Palettes { get; } = [];

        public List<Matrix4[]> DepthPalettes { get; } = [];

        public void ClearRecords()
        {
            Drawn.Clear();
            DepthDrawn.Clear();
            Palettes.Clear();
            DepthPalettes.Clear();
        }

        public AsyncResourceState Request(string path, out IActorMesh? mesh) => inner.Request(path, out mesh);

        public IActorMesh StandIn(EquipmentItem? item) => inner.StandIn(item);

        public void PreloadStandIns(IEnumerable<EquipmentItem?> items) => inner.PreloadStandIns(items);

        public int PendingStandIns => inner.PendingStandIns;

        public void Begin(Shader program, in Matrix4 view, in Matrix4 projection, Vector3 eye, ReadOnlySpan<Matrix4> palette, bool silhouette)
        {
            if (!silhouette)
            {
                Palettes.Add(palette.ToArray());
            }

            inner.Begin(program, in view, in projection, eye, palette, silhouette);
        }

        public void Draw(IActorMesh mesh, in Matrix4 model, BodyRegions hidden, in EquipmentTint tint, Vector3 tintOffset, Vector3 rim, Vector3 rimEye)
        {
            if (ReferenceEquals(mesh, Only))
            {
                Drawn.Add(new Piece(mesh, model, hidden));
                inner.Draw(mesh, in model, hidden, in tint, tintOffset, rim, rimEye);
            }
        }

        public void BeginDepth(Shader depth, ReadOnlySpan<Matrix4> palette)
        {
            DepthPalettes.Add(palette.ToArray());
            inner.BeginDepth(depth, palette);
        }

        public void DrawDepth(IActorMesh mesh, in Matrix4 model, BodyRegions hidden)
        {
            if (ReferenceEquals(mesh, Only))
            {
                DepthDrawn.Add(new Piece(mesh, model, hidden));
                inner.DrawDepth(mesh, in model, hidden);
            }
        }

        public void End() => inner.End();

        public void Dispose() => inner.Dispose();
    }

    // The shipped catalogue with a loud tint on every item.
    private sealed class TintedCatalogue(IEquipmentCatalog inner) : IEquipmentCatalog
    {
        private static readonly EquipmentTint Green = new(new Vector3(.2f, 2.5f, .2f), new Vector3(.2f, 2.5f, .2f));

        // One object for each item, as the interface promises: stand-ins are kept by object.
        private readonly Dictionary<EquipmentItem, EquipmentItem> _tinted = [];
        private readonly Dictionary<EquipmentItem, EquipmentItem> _plain = [];

        public IReadOnlyList<EquipmentItem> Items => inner.Items;

        public IReadOnlyList<EquipmentSet> Sets => inner.Sets;

        public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot) => inner.InSlot(slot);

        public bool TryGet(string? visualId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out EquipmentItem? item)
        {
            item = inner.TryGet(visualId, out EquipmentItem? found) ? Tinted(found) : null;
            return item is not null;
        }

        public EquipmentItem Resolve(EquipmentSlot slot, string visualId) => Tinted(inner.Resolve(slot, visualId));

        public EquipmentItem WithoutModel(EquipmentItem item) => Tinted(inner.WithoutModel(_plain.GetValueOrDefault(item, item)));

        private EquipmentItem Tinted(EquipmentItem item)
        {
            if (!_tinted.TryGetValue(item, out EquipmentItem? copy))
            {
                copy = new EquipmentItem
                {
                    Index = item.Index,
                    VisualId = item.VisualId,
                    Slot = item.Slot,
                    Form = item.Form,
                    ModelPath = item.ModelPath,
                    PartsId = item.PartsId,
                    SetId = item.SetId,
                    Tier = item.Tier,
                    Tint = Green,
                    Draws = item.Draws,
                    Min = item.Min,
                    Max = item.Max,
                    HiddenRegions = item.HiddenRegions,
                    Grip = item.Grip,
                    Socket = item.Socket,
                    Kind = item.Kind,
                    IsRanged = item.IsRanged,
                    LengthMetres = item.LengthMetres,
                    FlamePoint = item.FlamePoint,
                    SecondHand = item.SecondHand,
                    PartsOffset = item.PartsOffset,
                };
                _tinted.Add(item, copy);
                _plain.Add(copy, item);
            }

            return copy;
        }
    }
}
