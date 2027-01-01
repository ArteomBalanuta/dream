using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Tests.Rendering.Ui.Panels;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillUi;

public class SkillsWindowTests
{
    private static readonly Vector2 Nowhere = new(-1000f, -1000f);

    public static TheoryData<int, int, float> Canvases => new()
    {
        { 640, 480, 1f },
        { 1280, 960, 1.25f },
        { 1280, 720, 0f },
        { 1280, 960, 2f },
        { 1920, 1080, 0f },
        { 1920, 1440, 3f },
        { 2560, 1920, 4f },
        { 1440, 1080, 0f }
    };

    private static float Bake(UiTextStyle style) => style switch
    {
        UiTextStyle.Large => 26f,
        UiTextStyle.BodyLarge => 26f,
        UiTextStyle.Serif => 24f,
        _ => 13f
    };

    // Every text but its shadow, with the box it covers.
    private static List<(string Text, UiRect Box)> Texts(InventoryFakeCanvas canvas) =>
    [
        .. canvas.Texts.Where(call => call.Color != ItemTierStyle.Shadow).Select(call =>
        {
            canvas.SetTextScale(call.TextScale);
            float width = canvas.MeasureText(call.Text, call.TextStyle);
            return (call.Text, new UiRect(call.TextPos.X, call.TextPos.Y, width, Bake(call.TextStyle) * call.TextScale));
        })
    ];

    private static bool Inside(UiRect outer, UiRect inner) =>
        inner.X >= outer.X - 0.5f && inner.Y >= outer.Y - 0.5f
        && inner.Right <= outer.Right + 0.5f && inner.Bottom <= outer.Bottom + 0.5f;

    private static bool Overlap(UiRect a, UiRect b) =>
        a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    private static List<string> In(InventoryFakeCanvas canvas, UiRect box) =>
        [.. Texts(canvas).Where(text => box.Contains(InventoryScene.Centre(text.Box))).Select(text => text.Text)];

    private static bool SpriteIn(InventoryFakeCanvas canvas, string name, UiRect box) =>
        canvas.Named(name).Any(call => box.Contains(InventoryScene.Centre(call.Rect)));

    private static string Seconds(int ticks) =>
        (ticks / (double)SimulationClock.AuthoritativeTicksPerSecond).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s";

    // The details, as one line of words.
    private static string Details(SkillsWindowRig rig) => string.Join(" ", In(rig.Canvas, rig.Units(15f, 304f, 160f, 91f)));

    [Theory]
    [MemberData(nameof(Canvases))]
    public void Shows_Every_Entry(int width, int height, float scale)
    {
        using SkillsWindowRig rig = new(width, height, scale);
        string[] kinds = SkillsWindowRig.Kinds;
        rig.Bag(kinds, stack: 47);
        rig.Frame(Nowhere);

        IReadOnlyList<SkillDefinition> skills = ContentCatalog.Shipped.Skills;
        Assert.Contains("Skills", rig.Canvas.Texts.Select(call => call.Text));
        Assert.Contains("Consumables", rig.Canvas.Texts.Select(call => call.Text));
        for (int n = 0; n < skills.Count; n++)
        {
            SkillDefinition skill = skills[n];
            UiRect row = rig.SkillRow(n);
            List<string> texts = In(rig.Canvas, row);
            Assert.Contains(skill.DisplayName, texts);
            Assert.Contains(skill.ManaCost.ToString(System.Globalization.CultureInfo.InvariantCulture), texts);
            Assert.Contains(Seconds(skill.CooldownTicks), texts);
            if (rig.Table.Contains(skill.IconKey))
            {
                Assert.True(SpriteIn(rig.Canvas, skill.IconKey, row), skill.IconKey);
            }
            else
            {
                // Without its icon an entry shows two letters.
                Assert.Contains(texts, text => text.Length == 2);
            }
        }

        for (int n = 0; n < kinds.Length; n++)
        {
            Assert.True(ContentCatalog.Shipped.TryGetItem(kinds[n], out ItemDefinition item));
            UiRect row = rig.BagRow(n);
            List<string> texts = In(rig.Canvas, row);
            Assert.Contains(item.DisplayName, texts);
            Assert.Contains("47", texts);
            Assert.DoesNotContain(texts, text => text.Contains("mana", StringComparison.Ordinal));
            Assert.True(SpriteIn(rig.Canvas, "item." + item.Key, row), item.Key);
        }

        // The details of the entry under the pointer, which stay when it leaves.
        for (int n = 0; n < skills.Count + kinds.Length; n++)
        {
            bool isSkill = n < skills.Count;
            Vector2 at = InventoryScene.Centre(isSkill ? rig.SkillRow(n) : rig.BagRow(n - skills.Count));
            rig.Frame(at);
            rig.Frame(at);
            rig.Frame(Nowhere);
            rig.Frame(Nowhere);
            string details = Details(rig);
            if (isSkill)
            {
                SkillDefinition skill = skills[n];
                Assert.Contains(skill.DisplayName, details);
                Assert.Contains($"{skill.ManaCost} mana", details);
                Assert.Contains(Seconds(skill.CooldownTicks), details);
                Assert.Contains(skill.Description, details);
                Assert.Equal(skill.Range > 0f, details.Contains("Range ", StringComparison.Ordinal));
            }
            else
            {
                Assert.True(ContentCatalog.Shipped.TryGetItem(kinds[n - skills.Count], out ItemDefinition item));
                Assert.Contains(item.DisplayName, details);
                Assert.Contains("Cooldown " + Seconds(item.Use!.CooldownTicks), details);
                Assert.Contains(item.Description, details);
                Assert.DoesNotContain(" mana ", details.Replace(item.Description, string.Empty, StringComparison.Ordinal));
            }
        }

        Assert.Equal(skills.Count + kinds.Length, rig.State.Rows.Count);
    }

    [Fact]
    public void Before_A_Pointer_The_Details_Are_Of_The_First_Skill()
    {
        using SkillsWindowRig rig = new();
        rig.Frame(Nowhere);

        Assert.Contains(ContentCatalog.Shipped.Skills[0].Description, Details(rig));
    }

    [Fact]
    public void An_Empty_Bag_Says_So()
    {
        using SkillsWindowRig rig = new();
        rig.Frame(Nowhere);
        Assert.Contains("No consumables in your bag.", rig.Canvas.Texts.Select(call => call.Text));

        rig.Bag([]);
        rig.Frame(Nowhere);
        Assert.Contains("No consumables in your bag.", rig.Canvas.Texts.Select(call => call.Text));
    }

    [Fact]
    public void Stacks_Of_A_Kind_Add_Up_In_The_Order_Of_The_Bag()
    {
        using SkillsWindowRig rig = new();
        rig.View.Inventory = SkillsWindowRig.Snapshot([(9, "potion.health", 3), (2, "potion.mana", 2), (17, "potion.health", 4)]);
        rig.Frame(Nowhere);

        Assert.Contains("2", In(rig.Canvas, rig.BagRow(0)));
        Assert.Contains("Mana Potion", In(rig.Canvas, rig.BagRow(0)));
        Assert.Contains("7", In(rig.Canvas, rig.BagRow(1)));
        Assert.Contains("Health Potion", In(rig.Canvas, rig.BagRow(1)));
        Assert.Empty(In(rig.Canvas, rig.BagRow(2)));
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void The_Content_Fits(int width, int height, float scale)
    {
        // There is no scrolling: eleven skill rows and eight consumable rows are all there is room for.
        Assert.True(ContentCatalog.Shipped.Skills.Count <= 11);
        Assert.True(SkillsWindowRig.Kinds.Length <= 8);

        ContentCatalog content = SkillsWindowRig.WithAnEighthKind();
        using SkillsWindowRig rig = new(width, height, scale, new SkillsWindowState(content) { IsOpen = true });
        string[] kinds = [.. SkillsWindowRig.Kinds, "potion.extra"];
        rig.Bag(kinds, stack: 99);
        rig.Frame(Nowhere);
        Assert.Equal(content.Skills.Count + 8, rig.State.Rows.Count);

        List<UiRect> boxes =
        [
            rig.Units(15f, 8f, 160f, 20f),
            rig.Units(15f, 211f, 160f, 11f),
            rig.Units(15f, 304f, 160f, 91f),
            .. Enumerable.Range(0, 11).Select(rig.SkillRow),
            .. Enumerable.Range(0, 8).Select(rig.BagRow)
        ];

        List<(string Text, UiRect Box)> texts = Texts(rig.Canvas);
        for (int a = 0; a < texts.Count; a++)
        {
            Assert.True(boxes.Any(box => Inside(box, texts[a].Box)), $"'{texts[a].Text}' leaves its box: {texts[a].Box}");
            Assert.True(texts[a].Box.H >= (8f * rig.Layout.Scale) - 0.5f, $"'{texts[a].Text}' is under 8 u");
            for (int b = a + 1; b < texts.Count; b++)
            {
                Assert.False(Overlap(texts[a].Box, texts[b].Box), $"'{texts[a].Text}' overlaps '{texts[b].Text}'");
            }
        }

        // No name is cut.
        for (int n = 0; n < kinds.Length; n++)
        {
            Assert.True(content.TryGetItem(kinds[n], out ItemDefinition item));
            Assert.Contains(item.DisplayName, In(rig.Canvas, rig.BagRow(n)));
        }

        for (int n = 0; n < content.Skills.Count; n++)
        {
            Assert.Contains(content.Skills[n].DisplayName, In(rig.Canvas, rig.SkillRow(n)));
        }

        // Every description is there whole.
        for (int n = 0; n < content.Skills.Count + kinds.Length; n++)
        {
            bool isSkill = n < content.Skills.Count;
            Vector2 at = InventoryScene.Centre(isSkill ? rig.SkillRow(n) : rig.BagRow(n - content.Skills.Count));
            rig.Frame(at);
            rig.Frame(at);
            string description = isSkill
                ? content.Skills[n].Description
                : content.TryGetItem(kinds[n - content.Skills.Count], out ItemDefinition item) ? item.Description : "?";
            Assert.Contains(description, Details(rig));
            foreach ((string Text, UiRect Box) text in Texts(rig.Canvas))
            {
                Assert.True(boxes.Any(box => Inside(box, text.Box)), $"'{text.Text}' leaves its box: {text.Box}");
            }
        }
    }

    [Fact]
    public void Nothing_Is_Drawn_Without_An_Open_Window()
    {
        using SkillsWindowRig rig = new();
        rig.State.IsOpen = false;
        rig.Frame(Nowhere);
        Assert.Empty(rig.Canvas.Calls);
        Assert.True(rig.State.Hosted);

        SkillsWindow.Current = null;
        rig.Frame(Nowhere);
        Assert.Empty(rig.Canvas.Calls);
    }

    [Fact]
    public void The_Close_Button_Closes_The_Window()
    {
        using SkillsWindowRig rig = new();
        Vector2 at = InventoryScene.Centre(rig.Units(19f, 395f, 24f, 24f));
        rig.Frame(at);
        rig.Frame(at, down: true);
        rig.Frame(at);

        Assert.False(rig.State.IsOpen);
    }

    [Fact]
    public void The_Whole_Window_Takes_The_Pointer()
    {
        using SkillsWindowRig rig = new();
        rig.Frame(InventoryScene.Centre(rig.Units(2f, 300f, 2f, 2f)));
        rig.Frame(Nowhere);

        Assert.NotEqual(UiInputRouter.NoId, rig.Router.HotId);
    }

    [Fact]
    public void Each_Thread_Has_Its_Own_Window()
    {
        SkillsWindowState? before = SkillsWindow.Current;
        try
        {
            SkillsWindow.Current = new SkillsWindowState();
            SkillsWindowState? elsewhere = SkillsWindow.Current;
            Thread thread = new(() => elsewhere = SkillsWindow.Current);
            thread.Start();
            thread.Join();

            Assert.Null(elsewhere);
        }
        finally
        {
            SkillsWindow.Current = before;
        }
    }
}
