using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillUi;

public class SkillsWindowAllocationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Frame_Allocates_Nothing(bool open)
    {
        using SkillsWindowRig rig = new();
        rig.Bag(SkillsWindowRig.Kinds, stack: 12);
        rig.State.IsOpen = open;
        Canvas canvas = new();
        Vector2 at = new(rig.SkillRow(4).X + 4f, rig.SkillRow(4).Y + 4f);

        long bytes = AllocationAssert.AtMost(0, () =>
        {
            rig.Router.BeginFrame(new UiPointer(at, false, false, true));
            SkillsWindow.TakeDrop(rig.Router, rig.Layout);
            SkillsWindow.Build(canvas, rig.Router, rig.View, rig.Layout, rig.Table);
            SkillsWindow.BuildGhost(canvas, rig.Router, rig.Layout, rig.Table);
            rig.Router.EndFrame();
        });

        Assert.Equal(0L, bytes);
        Assert.Equal(open, canvas.Calls > 0);
    }

    private sealed class Canvas : IUiCanvas
    {
        public int Calls { get; private set; }

        public void Sprite(in UiSprite s, UiRect dst, UiColor tint) => Calls++;

        public void SpriteClipped(in UiSprite s, UiRect dst, UiRect srcNormalized, UiColor tint) => Calls++;

        public void NineSlice(in UiSprite s, UiRect dst, UiColor tint) => Calls++;

        public void Tile(in UiSprite s, UiRect dst, UiColor tint) => Calls++;

        public void Solid(UiRect dst, UiColor color) => Calls++;

        public void MaskGlyph(in UiSprite s, UiRect dst, UiColor fill, UiColor rim) => Calls++;

        public float Text(ReadOnlySpan<char> text, Vector2 pos, UiTextStyle style, UiColor color) => text.Length * 7f;

        public float MeasureText(ReadOnlySpan<char> text, UiTextStyle style) => text.Length * 7f;

        public void PushClip(UiRect r)
        {
        }

        public void PopClip()
        {
        }
    }
}
