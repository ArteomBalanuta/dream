using Dream.Simulation.Content;

namespace Dream.Rendering.SkillUi;

// What the skills window keeps between frames.
public sealed class SkillsWindowState
{
    public SkillsWindowState()
    {
    }

    internal SkillsWindowState(ContentCatalog content)
    {
    }

    public bool IsOpen { get; set; }

    public bool Hosted => false;

    internal SkillRows Rows { get; } = new();
}
