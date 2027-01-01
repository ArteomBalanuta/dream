using Dream.Rendering.Ui;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// An old chat line fades and returns when chat opens. The measure is taken from the picture, so a fade by the letters'
// own alpha and one of a whole layer both count: how much brighter the pixels the letters filled are than the pixels
// around them, against the same for the fresh line.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R120_ChatFadesTests
{
    // Own reading, lenient: after two minutes a line is old. No number is given.
    private const int OldSteps = 1200;
    private const double StepSeconds = 0.1;

    // Own reading: gone is under three tenths of the fresh contrast, part way is between that and eight tenths, and a
    // line that returns has six tenths.
    private const float Gone = 0.3f;
    private const float PartWay = 0.8f;
    private const float Returned = 0.6f;

    private const string Message = "ÆØÞÐ ÆØÞÐ ÆØÞÐ";

    [WorldLookFact("R120")]
    public void An_Old_Line_Fades_And_Returns_When_Chat_Opens()
    {
        ProveTheMeasure();
        Stage.Run("R120", stage =>
        {
            stage.ShowHour(0f);
            ChatBox.Say(stage, Message);
            stage.Step(40);
            HudReader.Line? fresh = Find(stage);
            Assert.True(fresh != null, "R120: looked for the new chat line and did not read it");
            Letters letters = Letters.Of(stage.Picture(), fresh!.Value.Rect);
            float full = letters.Contrast(stage.Picture());
            Assert.True(full > 0.15f, $"R120: looked for bright letters on a darker ground and measured a contrast of {full:0.00}");

            List<float> share = [1f];
            for (int i = 0; i < OldSteps && share[^1] >= Gone; i++)
            {
                stage.Step(seconds: StepSeconds);
                share.Add(letters.Contrast(stage.Picture()) / full);
            }

            string? fault = Fault(share);
            Assert.True(fault == null, $"R120: looked for a line that fades out within {OldSteps * StepSeconds:0} s and measured {fault}");

            ChatBox.Open(stage, open: true);
            HudReader.Line? again = Find(stage);
            Assert.True(again != null, "R120: looked for the old line with chat open and did not read it");
            Shot open = stage.Picture();
            float back = Letters.Of(open, again!.Value.Rect).Contrast(open) / full;
            Assert.True(back >= Returned, $"R120: looked for the old line at full strength with chat open and measured {back:P0} of it");
        });
    }

    private static HudReader.Line? Find(Stage stage) =>
        stage.ReadHud().Lines().Where(l => l.Text.Contains(HudReader.Squeeze(Message), StringComparison.Ordinal))
            .Select(l => (HudReader.Line?)l).LastOrDefault();

    private static string? Fault(List<float> share)
    {
        if (share[^1] >= Gone)
        {
            return $"{share[^1]:P0} of its contrast still there";
        }

        return share.Any(s => s >= Gone && s <= PartWay) ? null : "a line that went from full to gone in one step";
    }

    private static void ProveTheMeasure()
    {
        Assert.Null(Fault([1f, 1f, 0.7f, 0.4f, 0.1f]));
        Assert.NotNull(Fault([1f, 1f, 1f]));
        Assert.NotNull(Fault([1f, 1f, 0f]));
    }

    // Which pixels of a rectangle the letters filled: the brightest third between its darkest and brightest.
    private sealed class Letters
    {
        private readonly List<Vector2i> _letters = [];
        private readonly List<Vector2i> _around = [];

        public static Letters Of(Shot picture, UiRect rect)
        {
            List<Vector2i> all =
            [
                .. from y in Enumerable.Range((int)rect.Y, (int)rect.H + 1)
                   from x in Enumerable.Range((int)rect.X, (int)rect.W)
                   select new Vector2i(x, y)
            ];
            float high = all.Max(p => Shot.Luma(picture[p.X, p.Y]));
            float low = all.Min(p => Shot.Luma(picture[p.X, p.Y]));
            Letters letters = new();
            foreach (Vector2i p in all)
            {
                (Shot.Luma(picture[p.X, p.Y]) > low + ((high - low) * 2f / 3f) ? letters._letters : letters._around).Add(p);
            }

            Assert.True(letters._letters.Count > 0 && letters._around.Count > 0, "R120: no letters could be told from their ground");
            return letters;
        }

        public float Contrast(Shot picture) =>
            _letters.Average(p => Shot.Luma(picture[p.X, p.Y])) - _around.Average(p => Shot.Luma(picture[p.X, p.Y]));
    }
}
