using System.Globalization;
using System.Text.RegularExpressions;
using Dream.Rendering.Ui;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Tests.Acceptance.NewSkills.Support.Window;

// What a row of the skills window has to show. Numbers: each one is a value and the other ways it may be written.
internal sealed record RowSpec(string Name, string Icon, string Description, IReadOnlyList<double[]> Numbers, bool WithoutMana = false);

// What the screen shows: the lines of text (without their spaces) and the sprites. Hovered: by name, the lines that appear
// only while the pointer is on that name.
internal sealed record WindowView(
    IReadOnlyList<HudReader.Line> Lines,
    IReadOnlyList<HudReader.Piece> Sprites,
    IReadOnlyDictionary<string, IReadOnlyList<HudReader.Line>> Hovered);

// One row of the list of controls.
internal readonly record struct Control(string Input, string Effect);

// The measures, as functions of plain data.
internal static partial class WindowMeasures
{
    // Of the base: the keys that neither the list of controls (KeyBindingsPanel) nor CameraBinding.ReservedFor nor the two
    // camera rotation defaults give to anything.
    public static readonly Keys[] KeysFreeAtTheBase =
    [
        Keys.C, Keys.H, Keys.I, Keys.J, Keys.K, Keys.L, Keys.M, Keys.N, Keys.O, Keys.P, Keys.T, Keys.U, Keys.X,
        Keys.Semicolon, Keys.Apostrophe, Keys.LeftBracket, Keys.RightBracket, Keys.Minus, Keys.Equal, Keys.GraveAccent,
        Keys.Slash, Keys.Backslash,
        Keys.F1, Keys.F2, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F12,
        Keys.Insert, Keys.Delete, Keys.Backspace, Keys.PageUp, Keys.PageDown, Keys.End, Keys.CapsLock,
        Keys.KeyPad0, Keys.KeyPad1, Keys.KeyPad2, Keys.KeyPad3, Keys.KeyPad4, Keys.KeyPad5, Keys.KeyPad6, Keys.KeyPad7,
        Keys.KeyPad8, Keys.KeyPad9
    ];

    // The line that names a row: the name alone if there is such a line, else one that begins with it, else holds it.
    public static HudReader.Line? NameLine(IReadOnlyList<HudReader.Line> lines, string name)
    {
        string wanted = HudReader.Squeeze(name);
        foreach (Func<string, bool> matches in new Func<string, bool>[]
        {
            text => text == wanted,
            text => text.StartsWith(wanted, StringComparison.Ordinal),
            text => text.Contains(wanted, StringComparison.Ordinal)
        })
        {
            foreach (HudReader.Line line in lines)
            {
                if (matches(line.Text))
                {
                    return line;
                }
            }
        }

        return null;
    }

    // What the row of this entry does not show. all: every row of the window, which tells where one row ends and the next
    // begins.
    public static List<string> Missing(RowSpec row, IReadOnlyList<RowSpec> all, WindowView view)
    {
        if (NameLine(view.Lines, row.Name) is not HudReader.Line name)
        {
            return ["name"];
        }

        List<HudReader.Line> names = [];
        foreach (RowSpec other in all)
        {
            if (NameLine(view.Lines, other.Name) is HudReader.Line line)
            {
                names.Add(line);
            }
        }

        UiRect cell = Cell(name, names);
        List<HudReader.Line> hovered = view.Hovered.TryGetValue(row.Name, out IReadOnlyList<HudReader.Line>? more) ? [.. more] : [];
        List<HudReader.Line> own = [.. view.Lines.Where(line => cell.Contains(Centre(line.Rect))), .. hovered];
        List<string> missing = [];
        if (!view.Sprites.Any(sprite => sprite.Name == row.Icon && cell.Contains(Centre(sprite.Rect))))
        {
            missing.Add($"icon {row.Icon}");
        }

        string description = HudReader.Squeeze(row.Description);
        if (!Says([.. view.Lines, .. hovered], description))
        {
            missing.Add("description");
        }

        string title = HudReader.Squeeze(row.Name);
        List<string> rest = [.. own.Select(line => line.Text.Replace(title, " ", StringComparison.Ordinal))
            .Where(text => text.Length < 3 || !description.Contains(text, StringComparison.Ordinal))];
        List<double> found = [.. rest.SelectMany(text => Number().Matches(text))
            .Select(match => double.Parse(match.Value.Replace(',', '.'), CultureInfo.InvariantCulture))];
        foreach (double[] number in row.Numbers)
        {
            int at = found.FindIndex(value => number.Any(written => Math.Abs(written - value) < 0.001));
            if (at < 0)
            {
                missing.Add($"number {number[0].ToString(CultureInfo.InvariantCulture)} (read: {string.Join(" ", found)})");
            }
            else
            {
                found.RemoveAt(at);
            }
        }

        if (row.WithoutMana && rest.Any(text => text.Contains("mana", StringComparison.OrdinalIgnoreCase)))
        {
            missing.Add("no word of mana");
        }

        return missing;
    }

    // Whether the lines say this text (without spaces), in one line or wrapped over several.
    public static bool Says(IReadOnlyList<HudReader.Line> lines, string text)
    {
        if (string.Concat(lines.Select(line => line.Text)).Contains(text, StringComparison.Ordinal))
        {
            return true;
        }

        string left = text;
        while (left.Length > 0)
        {
            string? next = lines.Select(line => line.Text)
                .Where(part => part.Length >= Math.Min(3, left.Length) && left.StartsWith(part, StringComparison.Ordinal))
                .MaxBy(part => part.Length);
            if (next == null)
            {
                return false;
            }

            left = left[next.Length..];
        }

        return true;
    }

    // What a sample of the pairs of entry and slot lacks: every entry on some slot, and on every slot some entry.
    public static List<string> Unreached(IReadOnlyList<string> keys, IReadOnlySet<(string Key, int Slot)> reached) =>
    [
        .. keys.Where(key => !reached.Any(pair => pair.Key == key)).Select(key => $"{key} on no slot"),
        .. Enumerable.Range(0, InventoryConstants.QuickbarSlots)
            .Where(slot => !reached.Any(pair => pair.Slot == slot && keys.Contains(pair.Key)))
            .Select(slot => $"nothing on slot {slot + 1}")
    ];

    public static bool Holds(IReadOnlyList<QuickbarSlotSnapshot> bar, int slot, QuickbarEntryKind kind, string key) =>
        bar.Any(entry => entry.Slot == slot && entry.Kind == kind && entry.Key == key);

    // Whether the list of controls names this key for the skills window. Own reading: the row says "skill".
    public static bool ListsTheWindow(IEnumerable<Control> controls, string key) =>
        controls.Any(control => Names(control, key) && IsForSkills(control));

    // The rows that give this key to something other than the skills window.
    public static List<Control> OtherUses(IEnumerable<Control> controls, string key) =>
        [.. controls.Where(control => Names(control, key) && !IsForSkills(control))];

    private static bool IsForSkills(Control control) => control.Effect.Contains("skill", StringComparison.OrdinalIgnoreCase);

    private static bool Names(Control control, string key) =>
        control.Input.Split(['/', ' ', ','], StringSplitOptions.RemoveEmptyEntries).Contains(key, StringComparer.OrdinalIgnoreCase);

    // The part of the screen that belongs to the row of this name: as high as the rows are apart, from a little above the
    // name, with room for an icon to its left, up to the next column (own reading, generous).
    private static UiRect Cell(HudReader.Line name, IReadOnlyList<HudReader.Line> names)
    {
        float aligned = name.Rect.H * 1.5f;
        float[] steps = [.. names
            .Where(a => Math.Abs(a.Rect.X - name.Rect.X) <= aligned)
            .Select(a => a.Rect.Y).Order()
            .Aggregate((Last: float.NaN, Steps: new List<float>()), (seen, y) =>
            {
                if (y - seen.Last > name.Rect.H * 0.5f)
                {
                    seen.Steps.Add(y - seen.Last);
                }

                return (y, seen.Steps);
            }).Steps.Order()];
        float pitch = steps.Length > 0 ? steps[steps.Length / 2] : name.Rect.H * 4f;
        float top = name.Rect.Y - (pitch * 0.35f);
        float left = name.Rect.X - (pitch * 1.6f);
        float right = names
            .Where(other => other.Rect.X > name.Rect.X + aligned && Math.Abs(other.Rect.Y - name.Rect.Y) < pitch * 0.5f)
            .Select(other => other.Rect.X - (pitch * 0.8f))
            .DefaultIfEmpty(float.MaxValue / 2f)
            .Min();
        return new UiRect(left, top, right - left, pitch);
    }

    public static Vector2 Centre(UiRect rect) => new(rect.X + (rect.W * 0.5f), rect.Y + (rect.H * 0.5f));

    [GeneratedRegex(@"\d+([.,]\d+)?")]
    private static partial Regex Number();
}
