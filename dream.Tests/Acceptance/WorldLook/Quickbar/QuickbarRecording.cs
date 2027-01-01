using Dream.Rendering.Ui;
using Dream.Simulation.Content;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

// One run of one scene that all quickbar ids look at: the looks of two tiles and the words hovering adds. It asserts
// nothing about a requirement, so that each test says its own.
internal sealed class QuickbarRecording
{
    // The cost and cooldown of Cleave as the content of the base has them.
    public const string Skill = "skill.cleave";

    private static readonly Lazy<(QuickbarRecording? Recording, string? Fault)> Shared = new(Record);

    public List<string> Rest { get; } = [];

    public List<string> HealRest { get; } = [];

    public List<string> HealPressed { get; } = [];

    public List<string> NoManaRest { get; } = [];

    public List<string> NoManaPressed { get; } = [];

    public List<string> Added { get; } = [];

    public string CoolingEarly { get; private set; } = "";

    public string CoolingLate { get; private set; } = "";

    public string Ready { get; private set; } = "";

    public static QuickbarRecording For(string id)
    {
        (QuickbarRecording? recording, string? fault) = Shared.Value;
        Xunit.Assert.True(recording != null, $"{id}: the quickbar could not be recorded: {fault}");
        return recording!;
    }

    private static (QuickbarRecording?, string?) Record()
    {
        try
        {
            QuickbarRecording recording = new();
            Stage.Run("quickbar", recording.Play);
            return (recording, null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    private void Play(Stage stage)
    {
        Xunit.Assert.True(ContentCatalog.Shipped.TryGetSkill(Skill, out SkillDefinition cleave));
        Xunit.Assert.True(ContentCatalog.Shipped.TryGetSkill("skill.mend", out SkillDefinition mend));

        // Away from the bar and from anything that answers the pointer.
        Vector2 away = new(stage.Render.ViewportSize.X * 0.5f, stage.Render.ViewportSize.Y * 0.2f);
        stage.Point(away.X, away.Y);
        stage.Step(30);

        UiRect tile = Find(stage, cleave, default) ?? throw new InvalidOperationException("no tile shows Cleave");
        UiRect? heal = Find(stage, mend, tile);

        HashSet<string> before = [.. Words(stage)];
        stage.Point(tile.X + (tile.W * 0.5f), tile.Y + (tile.H * 0.5f));
        stage.Step(120);
        Added.AddRange(Words(stage).Where(word => !before.Contains(word)));
        stage.Point(away.X, away.Y);
        stage.Step(60);

        Sample(stage, tile, Rest, 30);

        // Mend at full health is refused: no cooldown and no mana change, so only a press can change its tile.
        if (heal is UiRect healTile)
        {
            Sample(stage, healTile, HealRest, 30);
            Press(stage, Keys.D3, healTile, HealPressed);
            stage.Step(60);
        }

        // Cleave with nothing near: it cools down and nothing else happens.
        Press(stage, Keys.D1, tile, []);

        // The cooldown comes back over loopback in its own time. A tile that never changes is a result, not a fault.
        for (int i = 0; i < 300 && Rest.Contains(Look(stage, tile)); i++)
        {
            stage.Step();
            Thread.Sleep(1);
        }

        stage.Step(20);
        CoolingEarly = Look(stage, tile);
        stage.Step(32);
        CoolingLate = Look(stage, tile);

        // 1.5 s of cooldown, and time for whatever says that it is over.
        stage.Step(150);
        Ready = Look(stage, tile);

        // Held before every tick, as mana comes back by itself.
        stage.BeforeTick = () => stage.Dev("mana 0");
        stage.Step(90);
        Sample(stage, tile, NoManaRest, 30);
        Press(stage, Keys.D1, tile, NoManaPressed);
        stage.BeforeTick = null;
    }

    private static void Sample(Stage stage, UiRect tile, List<string> into, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            stage.Step();
            into.Add(Look(stage, tile));
        }
    }

    private static void Press(Stage stage, Keys key, UiRect tile, List<string> into)
    {
        stage.Keys = TestKeyboard.Down(key);
        Sample(stage, tile, into, 6);
        stage.Keys = TestKeyboard.Down();
        Sample(stage, tile, into, 6);
    }

    // The tile of a skill: where its icon lies, else where its two letters stand; widened to take in rim and veil.
    private static UiRect? Find(Stage stage, SkillDefinition skill, UiRect like)
    {
        HudReader hud = stage.ReadHud();
        List<HudReader.Piece> icons = [.. hud.Sprites().Where(piece => piece.Name == skill.IconKey)];
        if (icons.Count > 0)
        {
            UiRect icon = icons[0].Rect;
            float wider = icon.W * 0.2f;
            return new UiRect(icon.X - wider, icon.Y - wider, icon.W + (2 * wider), icon.H + (2 * wider));
        }

        if (like.W <= 0f)
        {
            return null;
        }

        string letters = skill.DisplayName[..2];
        List<HudReader.Line> lines = [.. hud.Lines().Where(line => line.Text == letters)];
        if (lines.Count == 0)
        {
            return null;
        }

        UiRect at = lines[0].Rect;
        return new UiRect(at.X + (at.W * 0.5f) - (like.W * 0.5f), at.Y + (at.H * 0.5f) - (like.H * 0.5f), like.W, like.H);
    }

    // Everything whose middle lies on the tile.
    private static string Look(Stage stage, UiRect tile) => string.Join(
        ";",
        stage.ReadHud().Quads
            .Where(quad => Holds(tile, quad.Rect.X + (quad.Rect.W * 0.5f), quad.Rect.Y + (quad.Rect.H * 0.5f)))
            .Select(quad => quad.ToString()));

    private static bool Holds(UiRect r, float x, float y) => x >= r.X && x <= r.Right && y >= r.Y && y <= r.Bottom;

    // Reading words draws probe letters into the HUD's batch, so every reading gets a frame of its own.
    private static List<string> Words(Stage stage)
    {
        stage.Step();
        return [.. stage.ReadHud().Lines().Select(line => line.Text)];
    }
}
