using OpenTK.Mathematics;
using Xunit;
using Dream.Application;
using Dream.Assets;
using Dream.Client.CameraControl;
using Dream.Client.Presentation;
using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;

namespace Dream.Tests.Rendering.Hud;

// A heal, a miss and a critical from the feedback system, through the projection, to the glyphs drawn.
public class CombatTextPipelineTests
{
    private const int Width = 1920;
    private const int Height = 1080;

    private sealed class GlyphCanvas : IUiCanvas
    {
        public List<(UiSprite Sprite, UiRect Dst)> Glyphs { get; } = new();

        public void MaskGlyph(in UiSprite s, UiRect dst, UiColor fill, UiColor rim) => Glyphs.Add((s, dst));

        public void Sprite(in UiSprite s, UiRect dst, UiColor tint) { }

        public void SpriteClipped(in UiSprite s, UiRect dst, UiRect srcNormalized, UiColor tint) { }

        public void NineSlice(in UiSprite s, UiRect dst, UiColor tint) { }

        public void Tile(in UiSprite s, UiRect dst, UiColor tint) { }

        public void Solid(UiRect dst, UiColor color) { }

        public float Text(ReadOnlySpan<char> text, Vector2 pos, UiTextStyle style, UiColor color) => 0f;

        public float MeasureText(ReadOnlySpan<char> text, UiTextStyle style) => 0f;

        public void PushClip(UiRect r) { }

        public void PopClip() { }
    }

    private sealed class Anchor(Vector3 position) : ICombatAnchorProvider
    {
        public Vector3 GetCombatAnchorWorldPosition() => position;
    }

    [Fact]
    public void HealMissAndCritical_AreDrawnOverTheirActors()
    {
        Assert.True(UiSpriteTable.TryLoad(AssetPaths.UiDirectory, out UiSpriteTable? table, out string error), error);
        SceneEventHub hub = new();
        using CombatFeedbackSystem feedback = new(hub, new FloatingCombatTextSystem(), () => 7);
        Vector3 healed = new(0f, 0.6f, 0f);
        Vector3 missed = new(4f, 0.6f, 0f);
        Vector3 struck = new(-4f, 0.6f, 0f);

        feedback.ShowHeal(7, healed, 10);
        feedback.ShowMiss(2000, missed);
        hub.Publish(new DamageAppliedEvent(
            new CombatActorHandle(2001, CreatureKind.Object, new HealthState(100), new Anchor(struck)),
            48,
            FloatingCombatTextKind.Critical));

        Vector3 toCamera = IsometricView.FocusToCameraFor(IsometricView.YawDegrees, IsometricView.PitchDegrees, IsometricView.Distance);
        Camera camera = new(toCamera);
        camera.SetFacing(-toCamera);
        Matrix4 view = camera.GetViewMatrix();
        Matrix4 projection = IsometricView.CreateProjection((float)Width / Height, IsometricView.Distance);

        List<FloatingCombatTextRenderState> states = new();
        feedback.CollectRenderStates(states, FloatingCombatTextTuning.Default);
        List<FloatingCombatTextRenderState> drawn = new();
        foreach (FloatingCombatTextRenderState state in states)
        {
            Assert.True(CombatTextProjection.TryProject(
                state, view, projection, new Vector2i(Width, Height), CameraViewMode.Isometric,
                out FloatingCombatTextRenderState projected));
            Assert.True(projected.FigurePixels > 0f);
            drawn.Add(projected);
        }

        GlyphCanvas canvas = new();
        CombatTextPanel.Build(canvas, new HudView { CombatText = drawn }, UiLayout.Create(Width, Height, 0f), table!);

        string[] expected =
        [
            UiSpriteNames.DamagePlus, UiSpriteNames.Digit(1), UiSpriteNames.Digit(0),
            UiSpriteNames.DamageMissM, UiSpriteNames.DamageMissI, UiSpriteNames.DamageMissS, UiSpriteNames.DamageMissS,
            UiSpriteNames.Digit(4), UiSpriteNames.Digit(8)
        ];
        Assert.Equal(
            expected.Select(name =>
            {
                Assert.True(table!.TryGet(name, out UiSprite sprite), name);
                return sprite;
            }),
            canvas.Glyphs.Select(glyph => glyph.Sprite));

        // Each number stands by its own actor: heal in the middle, miss to the right, critical to the left.
        float healX = canvas.Glyphs[1].Dst.X;
        Assert.InRange(healX, (Width * 0.5f) - 60f, (Width * 0.5f) + 60f);
        Assert.True(canvas.Glyphs[3].Dst.X > healX + 100f);
        Assert.True(canvas.Glyphs[7].Dst.X < healX - 100f);
    }
}
