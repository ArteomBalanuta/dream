using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Client.CameraControl;

// The capture state of the Key Bindings screen, GL-free: which action is listening for its new input and why
// the last one was refused. The listening row is named by its action, never by a list position. read and write
// are the live settings; write also saves them.
public sealed class CameraBindingEditor
{
    private readonly Func<TacticalCameraSettings> _read;
    private readonly Action<TacticalCameraSettings> _write;
    private bool _claimUntilRelease;

    public CameraBindingEditor(Func<TacticalCameraSettings> read, Action<TacticalCameraSettings> write)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _write = write ?? throw new ArgumentNullException(nameof(write));
    }

    // Holds its own settings; for a menu that has no config to save to.
    public CameraBindingEditor()
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default;
        _read = () => settings;
        _write = next => settings = next;
    }

    public CameraBindingAction? Listening { get; private set; }

    public string? Message { get; private set; }

    public CameraBinding BindingFor(CameraBindingAction action) => _read().Binding(action);

    public void Begin(CameraBindingAction action)
    {
        Listening = action;
        Message = null;
    }

    public void Cancel()
    {
        Listening = null;
        Message = null;
    }

    // Called with whether the Key Bindings screen is up; leaving it or closing its menu ends listening.
    public void SyncScreen(bool showing)
    {
        if (!showing)
        {
            Cancel();
        }
    }

    public void ResetToDefaults()
    {
        Cancel();
        _write(_read().WithDefaultBindings());
    }

    // A key or mouse button went down. False when nothing is listening; otherwise the press was used up
    // here (bound, refused or Esc) and must do nothing else.
    public bool Press(CameraBinding input)
    {
        if (Listening is not { } action)
        {
            return false;
        }

        _claimUntilRelease = true;
        if (input == CameraBinding.Of(Keys.Escape))
        {
            Cancel();
            return true;
        }

        if (CameraBinding.ReservedFor(input) is { } owner)
        {
            Message = $"{input.DisplayName} is used by {owner}.";
            return true;
        }

        if (!input.IsAllowed)
        {
            Message = "That input cannot be bound.";
            return true;
        }

        TacticalCameraSettings settings = _read();
        foreach (CameraBindingAction other in Enum.GetValues<CameraBindingAction>())
        {
            if (other != action && settings.Binding(other) == input)
            {
                Message = $"{input.DisplayName} is used by {CameraBinding.ActionName(other)}.";
                return true;
            }
        }

        Cancel();
        _write(settings.WithBinding(action, input));
        return true;
    }

    // For screens that poll the keyboard: true while listening, and after a captured press until every key
    // is up, so a held Esc or key is not read a second time.
    public bool ClaimsKeyboard(bool anyKeyDown)
    {
        if (Listening is not null)
        {
            return true;
        }

        _claimUntilRelease &= anyKeyDown;
        return _claimUntilRelease;
    }
}
