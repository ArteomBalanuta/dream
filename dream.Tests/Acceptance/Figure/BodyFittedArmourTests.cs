using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Dream.Application;
using Dream.Assets;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Figure;

[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class BodyFittedArmourTests
{
    private const int LoadSeconds = 20;

    private static readonly string[] PlateSet =
    [
        "worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets",
        "worn.legs.plate-greaves", "worn.feet.plate-sabatons", "worn.back.grave-mantle",
    ];

    // Turns of the figure: front, back and both sides as the fixed camera can see them.
    private static readonly float[] Turns = [0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f];

    /// <summary>
    /// The body and the six plate pieces are drawn, and at rest the armoured figure shows no background wider than 1 px
    /// where the bare one is solid. Whether it looks like one well-made figure in fitted armour is for the user's eye:
    /// the picture of <c>python tools/ui-assets/pictures set plate --size both</c>, and the plate set worn in the game.
    /// </summary>
    [AcceptanceFact("R035")]
    public void ThePlateSetCoversTheFigureWithoutGaps()
    {
        RequireFiles();
        HiddenGlContext.Run(() =>
        {
            using Render render = new(new GameSettings(new Vector2i(BodyScreen.Width, BodyScreen.Height)));
            try
            {
                using Stage stage = new(render);
                List<string> faults = [];
                foreach (float turn in Turns)
                {
                    float[] bare = stage.Draw(turn, []);
                    float[] dressed = stage.Draw(turn, PlateSet);
                    int gaps = BodyGaps.WiderThanOnePixel(Covered(bare), Covered(dressed), BodyScreen.Width, BodyScreen.Height);
                    if (gaps > 0)
                    {
                        faults.Add($"R035 turn {turn}: {gaps} blocks of 2 x 2 px of background inside the figure, 0 expected");
                    }
                }

                // A piece that is all there changes the picture from at least one turn.
                foreach (string piece in PlateSet)
                {
                    string[] others = [.. PlateSet.Where(id => id != piece)];
                    if (!Turns.Any(turn => !stage.Draw(turn, PlateSet).SequenceEqual(stage.Draw(turn, others))))
                    {
                        faults.Add($"R035 {piece}: adds nothing to the picture from any turn");
                    }
                }

                Assert.True(faults.Count == 0, string.Join("\n", faults.Take(20)));
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });
    }

    private static void RequireFiles()
    {
        string body = AssetPaths.Animation(HumanFigure.PlayerModelPath);
        Assert.True(File.Exists(body), $"R035: missing {body}");
        string[] missing =
        [
            .. PlateSet.Where(id => !File.Exists(AssetPaths.Animation($"equipment/{id}.glb")) ||
                !EquipmentCatalog.Shipped.TryGet(id, out EquipmentItem? item) || item.Form != EquipmentForm.Model),
        ];
        Assert.True(missing.Length == 0, $"R035: 6 plate pieces with a model expected, missing: {string.Join(", ", missing)}");
    }

    private static bool[] Covered(float[] depth) => [.. depth.Select(d => d < 1f)];

    // The figure alone in a framebuffer of its own, at rest, seen by the play camera.
    private sealed class Stage : IActorPoseSource, IDisposable
    {
        private static readonly ActorKey Actor = new(ActorKind.LocalPlayer, 0);

        private readonly Render _render;
        private readonly FigureRenderer _figure;
        private readonly ActorPose _pose = new(Actor, HumanJoints.Count, HumanJoints.Sockets.Length);
        private readonly int _framebuffer = GL.GenFramebuffer();
        private readonly int _colour = GL.GenRenderbuffer();
        private readonly int _depth = GL.GenRenderbuffer();

        public Stage(Render render)
        {
            _render = render;
            _figure = new FigureRenderer(EquipmentCatalog.Shipped, this, _ => { });
            GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _colour);
            GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Rgba16f, BodyScreen.Width, BodyScreen.Height);
            GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
            GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent32f, BodyScreen.Width, BodyScreen.Height);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
            GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, _colour);
            GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _depth);
        }

        public int PendingClips => 0;

        public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose)
        {
            pose = actor == Actor ? _pose : null;
            return pose is not null;
        }

        /// <summary>The depth of each pixel, bottom row first, as GL gives it.</summary>
        public float[] Draw(float turnDegrees, string[] items)
        {
            Pose(turnDegrees);
            string? Worn(string slot) => items.FirstOrDefault(id => id.StartsWith($"worn.{slot}.", StringComparison.Ordinal));
            FigureRequest request = new(
                Actor, "stage", HumanFigure.PlayerModelPath,
                new global::Dream.Rendering.Actors.PlayerEquipmentVisuals(
                    Head: Worn("head"), Body: Worn("body"), Hands: Worn("hands"), Feet: Worn("feet"),
                    Legs: Worn("legs"), Back: Worn("back")),
                ShadowOwnerId: 0, Silhouette: false, Rim: Vector3.Zero, RimEye: Vector3.Zero);

            // Models load on other threads; the picture counts once nothing is pending any more.
            Stopwatch waited = Stopwatch.StartNew();
            while (true)
            {
                bool drawn = Once(request);
                if (ModelAssets.PendingCount == 0)
                {
                    drawn = Once(request);
                    if (ModelAssets.PendingCount == 0)
                    {
                        Assert.True(drawn, "R035: FigureRenderer.Draw drew nothing");
                        break;
                    }
                }

                Assert.True(waited.Elapsed.TotalSeconds < LoadSeconds, $"R035: models still loading after {LoadSeconds} s");
                ModelAssets.PumpUploads(8);
                Thread.Sleep(10);
            }

            float[] depth = new float[BodyScreen.Width * BodyScreen.Height];
            GL.ReadPixels(0, 0, BodyScreen.Width, BodyScreen.Height, PixelFormat.DepthComponent, PixelType.Float, depth);
            Assert.True(depth.Any(d => d < 1f), "R035: FigureRenderer.Draw drew nothing");
            return depth;
        }

        public void Dispose()
        {
            _figure.Dispose();
            GL.DeleteFramebuffer(_framebuffer);
            GL.DeleteRenderbuffer(_colour);
            GL.DeleteRenderbuffer(_depth);
        }

        private bool Once(in FigureRequest request)
        {
            (Matrix4 view, Matrix4 projection, Vector3 eye) = BodyScreen.Camera();
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
            GL.Viewport(0, 0, BodyScreen.Width, BodyScreen.Height);
            GL.Enable(EnableCap.DepthTest);
            GL.DepthMask(true);
            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            _figure.BeginFrame();
            return _figure.Draw(_render.GetShader("enemy"), view, projection, eye, request);
        }

        private void Pose(float turnDegrees)
        {
            for (int i = 0; i < HumanJoints.Count; i++)
            {
                _pose.WritableJoints[i] = Matrix4.CreateTranslation(HumanJoints.RestPositions[i]);
            }

            for (int i = 0; i < HumanJoints.Sockets.Length; i++)
            {
                HumanSocket socket = HumanJoints.Sockets[i];
                _pose.WritableSockets[i] = socket.Local * _pose.WritableJoints[socket.Joint];
            }

            Matrix4 model = Matrix4.CreateScale(HumanFigure.TargetWorldHeight / HumanFigure.RestHeight) *
                Matrix4.CreateRotationY(MathHelper.DegreesToRadians(turnDegrees)) *
                Matrix4.CreateTranslation(HumanFigure.BodyCenterToFootOffset);
            _pose.Publish(model, 0f, false, false, new ActorAnimationReport(string.Empty, 0f, 0f, null, 0f, 0f));
        }
    }
}
