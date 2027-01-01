using Dream.Rendering.Ui;
using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Files;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R099_IconsShareTheExistingStyleTests
{
    private const string Id = "R099";

    [NewSkillsAcceptanceFact(Id)]
    public void TheNewIconsAreSizedFramedAndColouredLikeTheExistingOnes()
    {
        IconSheet sheet = new(Id);

        // The existing icons: every item, the HUD's button icons and the default skill icon (values of the base).
        Icon[] existing = [.. sheet.Table.Names
            .Where(name => name.StartsWith("item.", StringComparison.Ordinal) || name.StartsWith("icon.", StringComparison.Ordinal)
                || name == UiSpriteNames.SkillIconDefault)
            .Select(name => sheet.Find(name)!)];
        Assert.True(existing.Length > 10, $"{Id}: found only {existing.Length} existing icons to compare with");
        Bars bars = Bars.Of(existing);

        // A tile filled to its edges with every colour is refused, an existing icon is not.
        Assert.True(bars.Faults(Rainbow()).Count >= 2, $"{Id}: the bars do not refuse a full tile of many colours");
        Assert.True(bars.Faults(existing[0]).Count == 0, $"{Id}: the bars refuse an existing icon");

        List<string> failures = [];
        foreach (SkillDefinition row in Eight.Rows(Id))
        {
            if (sheet.Find(row.IconKey) is not { } icon)
            {
                failures.Add($"the sheets have no icon {row.IconKey}");
                continue;
            }

            failures.AddRange(bars.Faults(icon).Select(fault => $"{row.IconKey} {fault}"));
        }

        Eight.NoneFails(Id, failures);
    }

    private static Icon Rainbow()
    {
        Rgba32[] pixels = new Rgba32[96 * 96];
        for (int i = 0; i < pixels.Length; i++)
        {
            System.Numerics.Vector3 c = (i % 96 / 16) switch
            {
                0 => new(1, 0, 0), 1 => new(1, 1, 0), 2 => new(0, 1, 0), 3 => new(0, 1, 1), 4 => new(0, 0, 1), _ => new(1, 0, 1)
            };
            pixels[i] = new Rgba32(c.X, c.Y, c.Z, 1f);
        }

        return new Icon(96, 96, pixels);
    }

    // Lenient bars around the range of the existing icons (own reading of how wide the range may be).
    private sealed record Bars(int MinSide, int MaxSide, float MinCover, float MaxCover, float MaxBorder, int MaxHues, float MinContrast)
    {
        public static Bars Of(IReadOnlyCollection<Icon> icons) => new(
            icons.Min(i => Math.Min(i.Width, i.Height)) / 2,
            icons.Max(i => Math.Max(i.Width, i.Height)) * 2,
            icons.Min(i => i.Cover) / 2f,
            icons.Max(i => i.Cover) * 1.25f,
            icons.Max(i => i.Border) + 0.1f,
            icons.Max(i => i.Hues) + 1,
            icons.Min(i => i.Contrast) / 2f);

        public List<string> Faults(Icon icon)
        {
            List<string> faults = [];
            if (Math.Min(icon.Width, icon.Height) < MinSide || Math.Max(icon.Width, icon.Height) > MaxSide)
            {
                faults.Add($"is {icon.Width}x{icon.Height} pixels, outside {MinSide} to {MaxSide}");
            }

            if (icon.Cover < MinCover || icon.Cover > MaxCover)
            {
                faults.Add($"covers {icon.Cover:0.00} of its place, outside {MinCover:0.00} to {MaxCover:0.00}");
            }

            if (icon.Border > MaxBorder)
            {
                faults.Add($"draws on {icon.Border:0.00} of its border, above {MaxBorder:0.00}");
            }

            if (icon.Hues > MaxHues)
            {
                faults.Add($"has {icon.Hues} hues, above {MaxHues}");
            }

            if (icon.Contrast < MinContrast)
            {
                faults.Add($"is flat: contrast {icon.Contrast:0.000}, below {MinContrast:0.000}");
            }

            return faults;
        }
    }
}
