using Dream.Rendering.SkillUi;

namespace Dream.Client.Scenes;

// The scene's side of the skills window: its key and its state, both made on first use.
public partial class PlayScene
{
    private SkillsWindowState? _skillsWindow;
    private bool _skillsKeyWasDown;
    private bool _skillsWasConnected;
    private string? _skillsSession;

    // Once an Update. The key acts when it goes down with the keys open, on the classic HUD, and once that HUD
    // has called the window; one held across a closed gate does not fire. Without the classic HUD the window
    // closes, so that Esc never closes one nobody sees.
    internal void UpdateSkillsWindow(bool keyDown, bool gateOpen, bool classicHud)
    {
        // A new session starts with a window that is closed and knows nothing.
        bool connected = _remoteClient.IsConnected;
        string session = _remoteClient.SessionId;
        if (_skillsWindow is null
            || (_skillsWasConnected && !connected)
            || (_skillsSession is not null && _skillsSession != session))
        {
            _skillsWindow = new SkillsWindowState();
        }

        _skillsWasConnected = connected;
        _skillsSession = session;

        bool pressed = keyDown && !_skillsKeyWasDown;
        _skillsKeyWasDown = keyDown;
        if (pressed && gateOpen && classicHud && _skillsWindow.Hosted)
        {
            _skillsWindow.IsOpen = !_skillsWindow.IsOpen;
        }

        if (!classicHud)
        {
            _skillsWindow.IsOpen = false;
        }

        SkillsWindow.Current = _skillsWindow;
    }

    // True when it was open.
    internal bool CloseSkillsWindow()
    {
        if (_skillsWindow is not { IsOpen: true } window)
        {
            return false;
        }

        window.IsOpen = false;
        return true;
    }

    // Esc: an aim first, then the window. False when there was neither.
    internal bool TryEscapeSkills() => CancelSkillAim() || CloseSkillsWindow();
}
