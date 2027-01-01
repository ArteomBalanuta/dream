using System.Diagnostics;
using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Models;
using Dream.Rendering.Outfit;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// The renderer of the game on the shipped files: the body, the cuirass, the sword and the stand-ins, drawn with
// the shipped actor shader into a hidden target.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureShippedGlTests
{
    private const int Size = 256;
    private const string Sword = "held.weapon.sword";
    private const string Cuirass = "worn.body.plate-cuirass";

    private static readonly ActorKey First = new(ActorKind.RemotePlayer, 3);
    private static readonly ActorKey Second = new(ActorKind.RemotePlayer, 4);
    private static readonly Vector3 Eye = new(2f, 1.6f, 2f);
    private static readonly Matrix4 View = Matrix4.LookAt(Eye, new Vector3(0f, .6f, 0f), Vector3.UnitY);
    private static readonly Matrix4 Projection = Matrix4.CreateOrthographic(2.4f, 2.4f, .1f, 10f);

    [GlFact]
    public void A_Figure_With_Cuirass_And_Sword_Is_Drawn_And_Leaves_The_State_It_Found() => Run(stage =>
    {
        FigureRequest full = Request(First, new PlayerEquipmentVisuals(MainHand: Sword, Body: Cuirass));
        stage.Load(full, draws: 3);
        State before = default, after = default;

        byte[] picture = stage.Picture(() =>
        {
            before = State.Read();
            stage.Renderer.BeginFrame();
            Assert.True(stage.Draw(full));
            after = State.Read();
        });

        Assert.Equal(3, stage.Renderer.LastDrawCalls);
        Assert.Equal(before, after);
        Assert.Equal(ErrorCode.NoError, GL.GetError());
        byte[] noSword = stage.Picture(Request(First, new PlayerEquipmentVisuals(Body: Cuirass)));
        byte[] noCuirass = stage.Picture(Request(First, new PlayerEquipmentVisuals(MainHand: Sword)));
        byte[] nothing = stage.Picture();
        Assert.True(Differing(picture, noSword) > 20, "the sword shows nowhere");
        Assert.True(Differing(picture, noCuirass) > 200, "the cuirass shows nowhere");
        Assert.True(Differing(noCuirass, nothing) > 500, "the body shows nowhere");
    });

    [GlFact]
    public void Two_Figures_Do_Not_Share_A_Palette() => Run(stage =>
    {
        // The second stands to the side and walks, so its joints differ from the first one's.
        FigureRequest one = Request(First, default), other = Request(Second, default);
        stage.Load(one, draws: 1);

        byte[] nothing = stage.Picture();
        byte[] left = stage.Picture(one);
        byte[] right = stage.Picture(other);
        byte[] both = stage.Picture(one, other);

        int checkedPixels = 0;
        for (int at = 0; at < both.Length; at += 4)
        {
            bool onLeft = Differs(left, nothing, at), onRight = Differs(right, nothing, at);
            if (onLeft && onRight)
            {
                continue;
            }

            Assert.False(Differs(both, onLeft ? left : onRight ? right : nothing, at), $"pixel {at / 4}");
            checkedPixels += onLeft || onRight ? 1 : 0;
        }

        Assert.True(checkedPixels > 1000, $"{checkedPixels} pixels of the figures");
    });

    [GlFact]
    public void Every_Id_And_An_Unknown_One_Of_Each_Slot_Has_A_Finite_Stand_In_And_A_Draw_In_Place() => Run(stage =>
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;
        List<(EquipmentSlot Slot, string Id)> worn =
        [
            .. catalog.Items
                .Where(item => item.VisualId != "held.generic" && !item.VisualId.StartsWith("generic.", StringComparison.Ordinal))
                .Select(item => (item.Slot, item.VisualId)),
        ];
        Assert.Equal(50, worn.Count);
        worn.AddRange(PlayerEquipmentVisuals.KeyFields.Select(slot => (slot, "no.such.item")));
        using ActorMeshes standIns = new(Assert.Fail);
        stage.Load(Request(First, default), draws: 1);

        foreach ((EquipmentSlot slot, string id) in worn)
        {
            IActorMesh shape = standIns.StandIn(catalog.WithoutModel(catalog.Resolve(slot, id)));
            Assert.True(Finite(shape.Min) && Finite(shape.Max) && shape.Max != shape.Min, id);

            FigureRequest request = Request(First, Wearing(slot, id));
            stage.Load(request, draws: 2);

            List<Vector3> corners = [];
            stage.Renderer.BeginFrame();
            Assert.True(stage.Draw(request), id);
            Assert.True(stage.Renderer.LastDrawCalls == 2, $"{id}: {stage.Renderer.LastDrawCalls} draws");
            Assert.True(stage.Renderer.TryAppendBounds(First, corners, out Matrix4 model), id);
            // Rig units: a figure is 2.68 tall, and the longest item reaches about its height from the hand.
            Assert.All(corners, corner => Assert.True(
                Finite(corner) && MathF.Abs(corner.X) < 3f && corner.Y > -2f && corner.Y < 4.5f && MathF.Abs(corner.Z) < 3f,
                $"{id}: a corner at {corner}"));
            Assert.True(Finite(Vector3.TransformPosition(corners[^1], model)), id);
        }

        Assert.NotNull(standIns.StandIn(null));
        Assert.Equal(ErrorCode.NoError, GL.GetError());
    });

    [GlFact]
    public void An_Unmarked_Model_Has_The_Same_Pixels_Before_And_After_A_Figure() => Run(stage =>
    {
        using AnimatedModel unmarked = new(AssetPaths.Animation(Path.Combine("players", "player-grim.glb")));
        FigureRequest full = Request(First, new PlayerEquipmentVisuals(MainHand: Sword, Body: Cuirass));
        stage.Load(full, draws: 3);
        Matrix4 place = Matrix4.CreateScale(.4f);
        byte[] before = stage.Picture(() => unmarked.Render(stage.Rig.Shader, View, Projection, place));

        stage.Picture(full);
        byte[] after = stage.Picture(() => unmarked.Render(stage.Rig.Shader, View, Projection, place));

        Assert.True(Differing(before, stage.Picture()) > 200, "the unmarked model shows nowhere");
        Assert.Equal(0, Differing(before, after));
    });

    private static FigureRequest Request(ActorKey actor, PlayerEquipmentVisuals equipment) =>
        new(actor, null, HumanFigure.PlayerModelPath, equipment, -1, Silhouette: false, Vector3.Zero, Vector3.Zero);

    private static PlayerEquipmentVisuals Wearing(EquipmentSlot slot, string id) => slot switch
    {
        EquipmentSlot.MainHand => new(MainHand: id),
        EquipmentSlot.OffHand => new(OffHand: id),
        EquipmentSlot.Head => new(Head: id),
        EquipmentSlot.Body => new(Body: id),
        EquipmentSlot.Hands => new(Hands: id),
        EquipmentSlot.Feet => new(Feet: id),
        EquipmentSlot.Legs => new(Legs: id),
        EquipmentSlot.Back => new(Back: id),
        EquipmentSlot.Companion => new(Companion: id),
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool Differs(byte[] a, byte[] b, int at) => a[at] != b[at] || a[at + 1] != b[at + 1] || a[at + 2] != b[at + 2];

    private static int Differing(byte[] a, byte[] b) => Enumerable.Range(0, a.Length / 4).Count(i => Differs(a, b, i * 4));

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

        ActorMotionSystem motion = new(Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!, Assert.Fail);
        Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        motion.Advance([Facts(First, 0f, Vector3.Zero), Facts(Second, -.7f, Vector3.UnitZ * .64f)], .5f);
        using FigureRenderer renderer = new(EquipmentCatalog.Shipped, motion, Assert.Fail);
        test(new Stage(rig, renderer));

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(target);
        GL.DeleteRenderbuffer(depth);
        GL.DeleteTexture(colour);
    });

    private static ActorMotionInputs Facts(ActorKey actor, float x, Vector3 velocity) => new(
        actor, null, new Vector3(x, 0f, -x), Vector3.UnitZ, velocity,
        MoveIntent: velocity != Vector3.Zero, Grounded: true, IsAlive: true, Discontinuity: false);

    private sealed class Stage(ActorGlRig rig, FigureRenderer renderer)
    {
        public ActorGlRig Rig => rig;

        public FigureRenderer Renderer => renderer;

        public bool Draw(in FigureRequest request) =>
            renderer.Draw(rig.Shader, View, Projection, Eye, in request);

        // Draws and uploads until every file of the request has arrived.
        public void Load(FigureRequest request, int draws)
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (true)
            {
                renderer.BeginFrame();
                Assert.True(Draw(in request));
                if (renderer.LastDrawCalls == draws && ModelAssets.PendingCount == 0)
                {
                    return;
                }

                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"{renderer.LastDrawCalls} draws, not {draws}");
                ModelAssets.PumpUploads(4);
                Thread.Sleep(1);
            }
        }

        public byte[] Picture(params FigureRequest[] requests) => Picture(() =>
        {
            renderer.BeginFrame();
            foreach (FigureRequest request in requests)
            {
                Assert.True(Draw(in request));
            }
        });

        public byte[] Picture(Action draw)
        {
            rig.Clear(1f);
            GL.Enable(EnableCap.DepthTest);
            GL.DepthFunc(DepthFunction.Less);
            draw();
            byte[] pixels = new byte[Size * Size * 4];
            GL.ReadPixels(0, 0, Size, Size, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            return pixels;
        }
    }

    private readonly record struct State(
        bool DepthTest, bool Cull, int CullMode, int DepthFunc, bool DepthMask, int VertexArray, int ActiveTexture)
    {
        public static State Read() => new(
            GL.IsEnabled(EnableCap.DepthTest), GL.IsEnabled(EnableCap.CullFace), GL.GetInteger(GetPName.CullFaceMode),
            GL.GetInteger(GetPName.DepthFunc), GL.GetBoolean(GetPName.DepthWritemask),
            GL.GetInteger(GetPName.VertexArrayBinding), GL.GetInteger(GetPName.ActiveTexture));
    }
}
