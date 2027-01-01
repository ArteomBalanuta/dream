using Dream.Rendering.Ui;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// A chat line wider than the box breaks into rows and loses no letter, also when it is a single long word; with the
// chat closed as with it open. The rows are what a message adds to the lines of the HUD.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R119_ChatWrapsLongLinesTests
{
    // Many words, then one word; both longer than a line of the whole 960 pixel window. Letters and digits only, and no
    // stretch repeats, so a lost letter cannot be made up by another.
    private static readonly string Words = string.Join(' ', Enumerable.Range(0, 48).Select(i => $"w{i:00}q"));
    private static readonly string LongWord = string.Concat(Enumerable.Range(0, 80).Select(i => $"{(char)('A' + (i % 26))}{i:00}"));

    [WorldLookFact("R119")]
    public void A_Long_Line_Breaks_With_No_Letter_Lost()
    {
        ProveTheMeasure();
        Stage.Run("R119", stage =>
        {
            List<string> failed = [];
            foreach (bool open in new[] { false, true })
            {
                foreach ((string name, string message) in new[] { ("words", Words), ("one word", LongWord) })
                {
                    ChatBox.Of(stage).Clear();
                    ChatBox.Open(stage, open);
                    List<HudReader.Line> before = stage.ReadHud().Lines();
                    ChatBox.Say(stage, message);
                    stage.Step(40);
                    List<HudReader.Line> rows = BagScreen.NewLines(before, stage.ReadHud().Lines());
                    if (Fault(rows, message, stage.Render.ViewportSize.X) is { } fault)
                    {
                        failed.Add($"{(open ? "open" : "closed")}, {name}: {fault}");
                    }
                }
            }

            Assert.True(failed.Count == 0, $"R119: looked for every letter of a long line in rows inside the window and measured {string.Join("; ", failed)}");
        });
    }

    private static string? Fault(List<HudReader.Line> rows, string message, float width)
    {
        string wanted = HudReader.Squeeze(message);
        int found = 0;
        foreach (char c in rows.SelectMany(r => r.Text))
        {
            if (found < wanted.Length && c == wanted[found])
            {
                found++;
            }
        }

        if (found < wanted.Length)
        {
            return $"{found} of {wanted.Length} letters in {rows.Count} rows";
        }

        if (rows.Count < 2)
        {
            return "one row only";
        }

        float right = rows.Max(r => r.Rect.Right);
        return right > width ? $"a row ending at {right:0} of {width:0} pixels" : null;
    }

    private static void ProveTheMeasure()
    {
        static HudReader.Line Row(string text, float right) => new(text, new UiRect(0f, 0f, right, 10f), UiColor.White);
        Assert.Null(Fault([Row("[Say]Tess:abcd-", 300f), Row("efgh", 100f)], "abcd efgh", 960f));
        Assert.NotNull(Fault([Row("[Say]Tess:abcd", 300f)], "abcd efgh", 960f));
        Assert.NotNull(Fault([Row("abc", 300f), Row("efgh", 100f)], "abcd efgh", 960f));
        Assert.NotNull(Fault([Row("abcd", 1200f), Row("efgh", 100f)], "abcd efgh", 960f));
    }
}
