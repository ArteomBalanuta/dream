using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R095_SmallTextHasTheSerifsOfItsFaceTests
{
    // Letters that end on the line in an upright stem; L and E end in a bar with and without serifs.
    private const string Stems = "lhnmirIHKMNFP";

    // Bar: a serif widens the foot of a stem; without one the foot holds the ink of the stem, a ratio of 1.
    private const float Foot = 1.25f;

    [WorldLookFact("R095")]
    public void The_Font_Is_One_Of_The_Two_Faces_Of_The_Game()
    {
        string? fault = Faces.Fault(Faces.OnScreen("R095"));
        Assert.True(fault == null, $"R095: {fault}");
    }

    // At the largest window, where a letter has pixels enough to show its serifs.
    [WorldLookFact("R095")]
    public void The_Stems_Of_Small_Text_End_In_Serifs()
    {
        List<HudLetters.Letter> letters = HudLetters.Frames("R095")[^1].Letters;
        string? fault = Faces.Fault(letters) ?? SerifFault(letters);
        Assert.True(fault == null, $"R095: {fault}");
    }

    [WorldLookFact("R095")]
    public void The_Measures_Take_Serifs_And_Refuse_Bare_Stems()
    {
        Assert.Null(SerifFault(Faces.Sample(Faces.Cinzel, 38f)));
        Assert.Null(SerifFault(Faces.Sample(Faces.Garamond, 38f)));
        Assert.NotNull(SerifFault([BareStem()]));
        Assert.NotNull(Faces.Fault(Faces.Sample(Faces.Pixel, 13f)));
    }

    // Null when most upright stems are wider at the foot than above it.
    private static string? SerifFault(IReadOnlyList<HudLetters.Letter> letters)
    {
        List<float> ratios = [.. letters.Where(l => Stems.Contains(l.Character)).Select(l => FootRatio(l.Ink.Trim().Cut))];
        if (ratios.Count == 0)
        {
            return "looked for letters with an upright stem, found none";
        }

        int with = ratios.Count(r => r >= Foot);
        return with * 3 >= ratios.Count * 2
            ? null
            : $"looked for serifs at the feet of stems, {with} of {ratios.Count} stems have a foot {Foot} times as wide as the stem";
    }

    // The most ink of a row among the lowest eighth, against the middle row of the lower stem.
    private static float FootRatio(Ink ink)
    {
        float Row(int y) => Enumerable.Range(0, ink.Width).Sum(x => ink[x, y]);
        float foot = Enumerable.Range(ink.Height - Math.Max(1, ink.Height / 8), Math.Max(1, ink.Height / 8)).Max(Row);
        List<float> stem = [.. Enumerable.Range(ink.Height * 65 / 100, Math.Max(1, ink.Height * 15 / 100)).Select(Row).Order()];
        return foot / MathF.Max(stem[stem.Count / 2], 0.01f);
    }

    private static HudLetters.Letter BareStem()
    {
        Ink ink = new(4, 30);
        for (int y = 0; y < ink.Height; y++)
        {
            for (int x = 0; x < ink.Width; x++)
            {
                ink[x, y] = 1f;
            }
        }

        return new HudLetters.Letter('l', new(0f, 0f, 4f, 30f), 4f, 30f, ink);
    }
}
