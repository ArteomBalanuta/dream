using Dream.Simulation.Content;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.SkillUi;

// What the skills window keeps between frames.
public sealed class SkillsWindowState
{
    private bool _isOpen;

    public SkillsWindowState()
        : this(ContentCatalog.Shipped)
    {
    }

    internal SkillsWindowState(ContentCatalog content)
    {
        Rows = new SkillRows(content);
    }

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            _isOpen = value;
            // A drag that the window was closed on binds nothing, also when it is open again at the release.
            if (!value)
            {
                Dragged = null;
            }
        }
    }

    // The HUD has called SkillsWindow.TakeDrop with this state, so the window can be seen.
    public bool Hosted { get; internal set; }

    internal SkillRows Rows { get; }

    // The entry last under the pointer.
    internal (QuickbarEntryKind Kind, string Key) Pointed { get; set; }

    // The entry being dragged, as it was when the drag began, and the drag's payload.
    internal SkillsEntry? Dragged { get; set; }

    internal int DragPayload { get; set; }
}
