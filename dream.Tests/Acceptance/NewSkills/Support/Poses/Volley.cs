using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Poses;

// What flew: the median of how many times longer than wide its shapes are, and the share of red, green and blue in it.
internal readonly record struct Flight(float Elongation, Vector3 Tint)
{
    // Own reading, lenient: another shape by a third, or clearly another colour. Either one is another thing in the air.
    public bool LooksUnlike(Flight other) =>
        MathF.Max(Elongation, other.Elongation) > 1.33f * MathF.Min(Elongation, other.Elongation) || (Tint - other.Tint).Length > 0.12f;
}

// Multishot cast by another player in front of the game scene, once with a bow and once with a sword. The two tests
// that look at it share one run.
internal static class Volley
{
    private const string Skill = "skill.multishot";
    public const string Bow = "gear.short-bow";
    public const string Sword = "gear.long-sword";

    // Fault: why there is nothing to look at.
    internal sealed record Result(string? Fault, Flight Bow, Flight Sword);

    private static readonly Lazy<Result> Shared = new(Look);

    // The result, or a failure in the name of the requirement that asks.
    public static Result For(string id)
    {
        Result result = Shared.Value;
        Assert.True(result.Fault == null, $"{id}: {result.Fault}");
        return result;
    }

    private static Result Look()
    {
        Flight bow = default, sword = default;
        try
        {
            Stage.Run("volley", stage =>
            {
                Vector3 middle = new(44.5f, 1.5f, 40.5f);
                stage.Place(middle);
                stage.ShowHour(12f);

                // The picture takes a while to get used to another light and another place.
                Settle(stage, 128);

                // The way across the picture and the way into it, as the camera happens to stand.
                Vector2 origin = stage.ToPixel(middle);
                Vector3[] ways = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ];
                Vector3 across = ways.MaxBy(way => stage.ToPixel(middle + (way * 3f)).X - origin.X);
                Vector3 away = ways.MaxBy(way => origin.Y - stage.ToPixel(middle + (way * 3f)).Y);
                Fighter caster = stage.Arena.Join("volley-caster", middle + (away * 3f) - (across * 4f));
                caster.Facing = across;
                bow = Watch(stage, caster, Bow, across);
                sword = Watch(stage, caster, Sword, across);
            }, width: 640, height: 426);
        }
        catch (Xunit.Sdk.XunitException ex)
        {
            return new Result(ex.Message.Replace("volley: ", ""), bow, sword);
        }

        return new Result(null, bow, sword);
    }

    private static Flight Watch(Stage stage, Fighter caster, string weapon, Vector3 aim)
    {
        (bool ok, string message) = stage.World.DevGive(caster.Session, weapon, null, 1);
        Assert.True(ok, $"volley: {message}");
        int slot = stage.World.TryCaptureInventorySnapshot(caster.Session)!.Value.Slots.First(s => s.Item?.ItemKind == weapon).SlotIndex;
        Answer equipped = caster.Send(new InventoryEquipIntent(slot));
        Assert.True(equipped.Accepted, $"volley: {weapon} was not equipped: {equipped.Reason}");
        caster.Refresh();

        // Long enough for the change of weapon to arrive and for what the last cast left to be gone.
        Settle(stage, 128);

        // What moves by itself (idle figures, grass) is left out of the comparison.
        Shot still = stage.WorldPicture();
        bool[] busy = new bool[still.Width * still.Height];
        for (int frame = 0; frame < 32; frame++)
        {
            Settle(stage, 1);
            Mark(busy, still, stage.WorldPicture());
        }

        // Around the two figures, where the pose and the flash of the cast are, nothing counts as flying.
        float aMetre = Vector2.Distance(stage.ToPixel(caster.Position), stage.ToPixel(caster.Position + Vector3.UnitY));
        foreach (Vector3 figure in new[] { caster.Position, stage.Player })
        {
            Disc(busy, still.Width, still.Height, stage.ToPixel(figure), 1.3f * aMetre);
        }

        Answer answer = caster.Cast(Skill, aim: aim);
        Assert.True(answer.Accepted, $"volley: the server refused {Skill} with {weapon}: {answer.Reason}");

        // Release and flight end well inside a second (content: Release at 14, 8 ticks of flight).
        List<float> shapes = [];
        Vector3 colour = Vector3.Zero;
        for (int frame = 0; frame < 32; frame++)
        {
            Settle(stage, 1);
            Shot now = stage.WorldPicture();
            bool[] changed = new bool[busy.Length];
            Mark(changed, still, now);
            for (int i = 0; i < changed.Length; i++)
            {
                changed[i] &= !busy[i];
                if (changed[i])
                {
                    colour += now[i % still.Width, i / still.Width];
                }
            }

            shapes.AddRange(Shapes.Elongations(changed, still.Width, still.Height));
        }

        Assert.True(shapes.Count > 0, $"volley: nothing was seen flying from {weapon}");
        shapes.Sort();
        return new Flight(shapes[shapes.Count / 2], colour / MathF.Max(colour.X + colour.Y + colour.Z, 1e-6f));
    }

    private static void Settle(Stage stage, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            stage.Step();
            Thread.Sleep(1);
        }
    }

    private static void Mark(bool[] changed, Shot before, Shot now)
    {
        for (int y = 0; y < before.Height; y++)
        {
            for (int x = 0; x < before.Width; x++)
            {
                Vector3 by = before[x, y] - now[x, y];
                changed[(y * before.Width) + x] |= MathF.Max(MathF.Abs(by.X), MathF.Max(MathF.Abs(by.Y), MathF.Abs(by.Z))) > 0.08f;
            }
        }
    }

    private static void Disc(bool[] mask, int width, int height, Vector2 centre, float radius)
    {
        for (int y = Math.Max((int)(centre.Y - radius), 0); y < Math.Min((int)(centre.Y + radius) + 1, height); y++)
        {
            for (int x = Math.Max((int)(centre.X - radius), 0); x < Math.Min((int)(centre.X + radius) + 1, width); x++)
            {
                mask[(y * width) + x] |= (new Vector2(x, y) - centre).Length <= radius;
            }
        }
    }
}

// The connected shapes among the marked pixels, as how many times longer than wide each is.
internal static class Shapes
{
    // Fewer pixels than this are flicker.
    private const int Smallest = 8;

    public static IEnumerable<float> Elongations(bool[] marked, int width, int height)
    {
        bool[] left = [.. marked];
        Stack<int> open = new();
        for (int start = 0; start < left.Length; start++)
        {
            if (!left[start])
            {
                continue;
            }

            List<Vector2> shape = [];
            left[start] = false;
            open.Push(start);
            while (open.Count > 0)
            {
                int at = open.Pop();
                int x = at % width, y = at / width;
                shape.Add(new Vector2(x, y));
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 0 && nx < width && ny >= 0 && ny < height && left[(ny * width) + nx])
                        {
                            left[(ny * width) + nx] = false;
                            open.Push((ny * width) + nx);
                        }
                    }
                }
            }

            if (shape.Count >= Smallest)
            {
                yield return Elongation(shape);
            }
        }
    }

    // From the spread of the pixels along their longest and shortest direction.
    public static float Elongation(IReadOnlyList<Vector2> pixels)
    {
        Vector2 mean = Vector2.Zero;
        foreach (Vector2 pixel in pixels)
        {
            mean += pixel / pixels.Count;
        }

        float xx = 0f, yy = 0f, xy = 0f;
        foreach (Vector2 pixel in pixels)
        {
            Vector2 off = pixel - mean;
            xx += off.X * off.X / pixels.Count;
            yy += off.Y * off.Y / pixels.Count;
            xy += off.X * off.Y / pixels.Count;
        }

        float half = (xx + yy) / 2f;
        float root = MathF.Sqrt((((xx - yy) / 2f) * ((xx - yy) / 2f)) + (xy * xy));

        // A line one pixel wide still has the width of a pixel.
        return MathF.Sqrt((half + root + (1f / 12f)) / (MathF.Max(half - root, 0f) + (1f / 12f)));
    }
}
