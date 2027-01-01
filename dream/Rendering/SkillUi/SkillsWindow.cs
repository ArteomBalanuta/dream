using Dream.Rendering.Ui;

namespace Dream.Rendering.SkillUi;

// The window of skills and consumables. The HUD is to call it; it shows nothing yet.
public static class SkillsWindow
{
    [ThreadStatic]
    private static SkillsWindowState? _current;

    // Set by the scene each frame. With none, or a closed one, all three methods do nothing.
    public static SkillsWindowState? Current
    {
        get => _current;
        set => _current = value;
    }

    public static void TakeDrop(IUiInput i, in UiLayout l) => throw new NotImplementedException();

    public static void Build(IUiCanvas c, IUiInput i, HudView v, in UiLayout l, UiSpriteTable s) =>
        throw new NotImplementedException();

    public static void BuildGhost(IUiCanvas c, IUiInput i, in UiLayout l, UiSpriteTable s) =>
        throw new NotImplementedException();
}
