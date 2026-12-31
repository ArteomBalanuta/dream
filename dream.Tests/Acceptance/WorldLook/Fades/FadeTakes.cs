using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Menu;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

// What the scene showed, taken once for all ids of this folder. Each part keeps its own failure, so that one that
// cannot be taken turns only its own tests red, each with its own id.
internal sealed class FadeTakes
{
    private static readonly Lazy<FadeTakes> Shared = new(() => new FadeTakes());

    private static readonly Box2 Whole = new(0f, 0f, 1f, 1f);

    // A pointer place that no window covers.
    private static readonly Vector2 Away = new(4f, 300f);

    private readonly Dictionary<string, string> _failures = [];

    public static FadeTakes Get => Shared.Value;

    public float[] BagOpening { get; private set; } = [];

    public float[] BagClosing { get; private set; } = [];

    public float[] DeathOpening { get; private set; } = [];

    public float[] DeathClosing { get; private set; } = [];

    // What a click on the closing bag did; null when it did nothing.
    public string? ClickOnClosing { get; private set; }

    // What of the first session's fade the second one showed; null when nothing.
    public string? LeftBehind { get; private set; }

    public List<Press> Presses { get; } = [];

    public void Require(string id, string part)
    {
        _failures.TryGetValue("scene", out string? scene);
        string? failure = scene ?? _failures.GetValueOrDefault(part);
        Assert.True(failure == null, $"{id}: {failure}");
    }

    private FadeTakes()
    {
        HashSet<string> windowSprites = [];
        Part("scene", () => Stage.Run("fades", stage =>
        {
            stage.ShowHour(12f);

            // Enemies of the shipped camps would hurt the player while the windows are looked at.
            stage.Dev("clear");
            stage.Point(Away.X, Away.Y);
            stage.Step(30);
            Vector3 spawn = stage.Player;
            Part("bag", () => Bag(stage, windowSprites));
            Part("click", () => Click(stage));
            Part("buttons", () => BagButtons(stage));
            Part("shop", () => ShopButton(stage));
            Part("pause", () => PauseButton());
            Part("death", () => Death(stage, spawn));

            // The session ends while a window is on its way in.
            Part("end", () =>
            {
                CloseAll(stage);
                Tap(stage, Keys.V);
                stage.Step(3);
            });
        }));
        Part("end", () => NextSession(windowSprites));
    }

    private void Part(string name, Action act)
    {
        try
        {
            act();
        }
        catch (Exception ex)
        {
            _failures.TryAdd(name, $"the {name} part of the scene could not be taken: {ex.Message}");
        }
    }

    // One frame with the key down, which is drawn, too.
    private static void Tap(Stage stage, Keys key)
    {
        stage.Keys = TestKeyboard.Down(key);
        stage.Step();
        stage.Keys = TestKeyboard.Down();
    }

    private static List<Take> Record(Stage stage, int frames, Action<int>? before = null)
    {
        List<Take> takes = [new Take(stage)];
        for (int i = 1; i < frames; i++)
        {
            before?.Invoke(i);
            stage.Step();
            takes.Add(new Take(stage));
        }

        return takes;
    }

    private static bool BagShown(Stage stage) => stage.Settings.InventoryVisible;

    private static void CloseAll(Stage stage)
    {
        stage.Point(Away.X, Away.Y);
        for (int i = 0; i < 4 && (BagShown(stage) || stage.Settings.SettingsVisible); i++)
        {
            Tap(stage, Keys.Escape);
            stage.Step(2);
        }

        stage.Step(40);
    }

    private void Bag(Stage stage, HashSet<string> windowSprites)
    {
        HashSet<string> before = [.. stage.ReadHud().Sprites().Select(p => p.Name)];
        Take none = new(stage);
        Tap(stage, Keys.V);
        List<Take> opening = Record(stage, FadeMeasure.Frames);
        stage.Step(30);
        Take open = new(stage);
        windowSprites.UnionWith(stage.ReadHud().Sprites().Select(p => p.Name).Where(n => !before.Contains(n)));
        Tap(stage, Keys.V);
        List<Take> closing = Record(stage, FadeMeasure.Frames);
        BagOpening = Take.Opacity(none, open, opening, Whole);
        BagClosing = Take.Opacity(none, open, closing, Whole);
    }

    private void Click(Stage stage)
    {
        CloseAll(stage);
        HashSet<string> wordsBefore = Words(stage);
        Tap(stage, Keys.V);
        stage.Step(40);
        Vector2 close = CloseButton(stage, rightmost: true);
        Vector2 item = BagItem(stage);

        // While the bag is open the same right click opens a menu: the place is one that takes clicks.
        HashSet<string> open = Words(stage);
        Press(stage, item, MouseButton.Right);
        stage.Step(2);
        Assert.True(Words(stage).Except(open).Any(), "a right click on an item of the open bag opened no menu");
        Press(stage, Away, MouseButton.Left);
        stage.Step(5);

        Tap(stage, Keys.V);
        Press(stage, item, MouseButton.Right);
        Press(stage, close, MouseButton.Left);
        stage.Point(Away.X, Away.Y);
        stage.Step(60);
        string[] more = [.. Words(stage).Except(wordsBefore)];
        ClickOnClosing = BagShown(stage) ? "the bag opened again"
            : more.Length > 0 ? $"words appeared: {string.Join(", ", more)}"
            : null;
    }

    private static HashSet<string> Words(Stage stage) => [.. stage.ReadHud().Lines().Select(l => l.Text).Where(t => t.Any(char.IsLetter))];

    private static void Press(Stage stage, Vector2 at, MouseButton button)
    {
        stage.Point(at.X, at.Y);
        stage.Step();
        stage.Point(at.X, at.Y, button);
        stage.Step();
        stage.Point(at.X, at.Y);
        stage.Step();
    }

    private static Vector2 CloseButton(Stage stage, bool rightmost)
    {
        HudReader.Piece[] plates = [.. stage.ReadHud().Sprites().Where(p => p.Name == UiSpriteNames.ButtonNormal || p.Name == UiSpriteNames.ButtonHover)
            .OrderBy(p => p.Rect.X)];
        Assert.True(plates.Length > 0, "no close button plate was drawn");
        UiRect r = plates[rightmost ? plates.Length - 1 : 0].Rect;
        return new Vector2(r.X + (r.W / 2f), r.Y + (r.H / 2f));
    }

    private static Vector2 BagItem(Stage stage)
    {
        // The bag is in the right window, whose left edge its close button marks, under the worn things: a worn item would
        // only offer to be taken off, so the lowest icon is taken.
        float left = CloseButton(stage, rightmost: true).X - 15f;
        HudReader.Quad[] icons = [.. stage.ReadHud().Quads.Where(q => q.Page is UiPage.ItemsCommon or UiPage.ItemsUncommon or UiPage.ItemsRare
            && q.Rect.X >= left && q.Rect.Bottom < stage.Render.ViewportSize.Y * 0.85f).OrderByDescending(q => q.Rect.Y)];
        Assert.True(icons.Length > 0, "the open bag shows no item");
        UiRect r = icons[0].Rect;
        return new Vector2(r.X + (r.W / 2f), r.Y + (r.H / 2f));
    }

    private void BagButtons(Stage stage)
    {
        CloseAll(stage);
        Tap(stage, Keys.V);
        stage.Step(40);
        Vector2 item = BagItem(stage);
        Presses.Add(Measure(stage, "close button of the bag", CloseButton(stage, rightmost: true)));

        if (!BagShown(stage))
        {
            Tap(stage, Keys.V);
            stage.Step(40);
        }

        Press(stage, item, MouseButton.Right);
        stage.Step(2);
        Vector2 row = Word(stage, "Destroy...");
        Presses.Add(Measure(stage, "row of the item menu", row));

        // Measuring let go of the button away from the row, which closes no menu.
        Press(stage, row, MouseButton.Left);
        stage.Step(2);
        Vector2 cancel = Word(stage, "Cancel");
        Presses.Add(Measure(stage, "button of the destroy question", cancel));
        Press(stage, cancel, MouseButton.Left);
        stage.Step(2);
    }

    private void ShopButton(Stage stage)
    {
        CloseAll(stage);

        // A runtime built for a test has no vendors until it is told to spawn the content's.
        stage.World.SpawnContentNpcs();
        stage.Step(30);
        stage.Dev("tp npc spawn-quartermaster");
        stage.Step(30);
        Tap(stage, Keys.E);
        object vendor = stage.Late.Get(stage.Scene, "_vendorHud")!;
        stage.StepUntil("the shop opening", () => stage.Late.Get<bool>(vendor, "IsOpen"));
        stage.Step(40);
        Presses.Add(Measure(stage, "close button of the shop", CloseButton(stage, rightmost: false)));
        CloseAll(stage);
    }

    private static void Teleport(Stage stage, float x, float z)
    {
        stage.Dev(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"tp {x:0.##} {z:0.##}"));
        stage.Step(30);
    }

    private static Vector2 Word(Stage stage, string word)
    {
        UiRect r = Line(stage, word);
        return new Vector2(r.X + (r.W / 2f), r.Y + (r.H / 2f));
    }

    private static UiRect Line(Stage stage, string word)
    {
        HudReader.Line[] found = [.. stage.ReadHud().Lines().Where(l => l.Text == HudReader.Squeeze(word))];

        // Reading words draws into the batch.
        stage.Step();
        Assert.True(found.Length > 0, $"the words {word} were not drawn, but: {string.Join(' ', Words(stage))}");
        return found[^1].Rect;
    }

    private static Press Measure(Stage stage, string kind, Vector2 at)
    {
        stage.Point(Away.X, Away.Y);
        stage.Step(5);
        string rest = Signature(stage.ReadHud(), at);
        stage.Point(at.X, at.Y);
        stage.Step(5);
        string hover = Signature(stage.ReadHud(), at);
        stage.Point(at.X, at.Y, MouseButton.Left);
        stage.Step(5);
        string held = Signature(stage.ReadHud(), at);

        // Let go away from the button, so nothing is clicked.
        stage.Point(Away.X, Away.Y, MouseButton.Left);
        stage.Step(2);
        stage.Point(Away.X, Away.Y);
        stage.Step(5);
        return new Press(kind, rest, hover, held);
    }

    // What is drawn at a place, without the cursor, which changes its own shape while a button is down.
    private static string Signature(HudReader hud, Vector2 at)
    {
        UiRect near = new(at.X - 60f, at.Y - 12f, 120f, 24f);
        return string.Join(';', hud.Quads
            .Where(q => q.Page != UiPage.Cursors && (q.Rect.Contains(at)
                || (q.Page == UiPage.Font && near.Contains(new Vector2(q.Rect.X + (q.Rect.W / 2f), q.Rect.Y + (q.Rect.H / 2f))))))
            .Select(q => q.ToString()));
    }

    // The pause menu is drawn by the menu renderer, as Game does it over the world.
    private void PauseButton()
    {
        Late late = new("R108");
        MenuUiRenderer? renderer = MenuUiRenderer.TryCreate(out string error);
        Assert.True(renderer != null, $"the menu renderer could not be made: {error}");
        using (renderer)
        {
            Vector2 at = Away;
            bool down = false;

            void Draw()
            {
                for (int i = 0; i < 40; i++)
                {
                    Action<MenuWidgets> build = w => late.Call(typeof(PauseMenuPanel), "Build", w, false);
                    late.Call(renderer, "Draw", 960, 640, 1f, new UiPointer(at, down, false, true), build);
                }
            }

            HudReader Read() => new(late, late.Get<UiBatch>(renderer, "_batch"), late.Get<UiAtlasStore>(renderer, "_atlas").Table!);

            for (int i = 0; i < 2000 && renderer.State != UiAtlasState.Ready; i++)
            {
                Draw();
                Thread.Sleep(1);
            }

            Draw();
            HudReader.Line resume = Read().Lines().Single(l => l.Text == PauseMenuPanel.ResumeLabel);
            Vector2 button = new(resume.Rect.X + (resume.Rect.W / 2f), resume.Rect.Y + (resume.Rect.H / 2f));
            Draw();
            string rest = Signature(Read(), button);
            at = button;
            Draw();
            string hover = Signature(Read(), button);
            down = true;
            Draw();
            Presses.Add(new Press("button of the pause menu", rest, hover, Signature(Read(), button)));
        }
    }

    private void Death(Stage stage, Vector3 spawn)
    {
        CloseAll(stage);
        Teleport(stage, spawn.X, spawn.Z);
        stage.Dev("clear");
        object deaths = stage.Late.Get(stage.Scene, "_deathTracker")!;
        bool Dead() => stage.Late.Get<bool>(deaths, "IsDead");

        stage.Dev("hp 1");

        // The picture without the screen. The world moves on until the bite, which the measure reads from each frame.
        Take before = new(stage);
        stage.Dev("spawn wolf 1 2");
        for (int i = 0; i < 1500 && !Dead(); i++)
        {
            stage.Step();
            Thread.Sleep(1);
        }

        Assert.True(Dead(), "the wolf did not kill a player with 1 health within 1500 frames");
        List<Take> opening = Record(stage, FadeMeasure.Frames);
        stage.Step(30);
        Take open = new(stage);

        // Only the title and the line under it are measured: name labels around them move with the world and stay after
        // the screen has gone.
        UiRect title = Line(stage, HudStatusSnapshot.DeathTitle);
        Vector2 size = stage.Render.ViewportSize;
        Box2 area = new((title.X - title.H) / size.X, title.Y / size.Y, (title.Right + title.H) / size.X, (title.Bottom + (2f * title.H)) / size.Y);
        DeathOpening = Take.Opacity(before, open, opening, area);

        for (int i = 0; i < 3000 && Dead(); i++)
        {
            stage.Step();
            Thread.Sleep(1);
        }

        Assert.True(!Dead(), "the player did not come back within 3000 frames");
        stage.Step(30);
        DeathClosing = Take.Opacity(before, open, Record(stage, FadeMeasure.Frames), area);
    }

    // A second session in the same process begins without a rest of the first one's fade (scenario 7).
    private void NextSession(HashSet<string> windowSprites)
    {
        // What Game does at the end of a session, where the build has it (S09: UiLayers.Clear drops the layers).
        Type? layers = Late.Find("UiLayers");
        if (layers?.GetMethods().Any(m => m.Name == "Clear" && m.IsStatic) == true)
        {
            new Late("R107").Call(layers, "Clear");
        }

        Stage.Run("R107", stage =>
        {
            stage.Point(Away.X, Away.Y);
            stage.Step();
            string[] left = [.. stage.ReadHud().Sprites().Select(p => p.Name).Where(windowSprites.Contains).Distinct()];
            Assert.True(windowSprites.Count > 0, "the first session showed no window to look for");
            LeftBehind = left.Length == 0 ? null : $"the new session still draws {string.Join(", ", left)}";
        });
    }
}

// What a button draws at rest, under the pointer and while held down.
internal sealed record Press(string Kind, string Rest, string Hover, string Held)
{
    public string? Problem =>
        Rest.Length == 0 ? $"nothing is drawn at the {Kind}"
        : Held == Hover ? $"the {Kind} draws the same held down as under the pointer"
        : Held == Rest ? $"the {Kind} draws the same held down as at rest"
        : null;
}
