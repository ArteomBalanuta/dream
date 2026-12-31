using Dream.Rendering.Look;
using Dream.Rendering.LookContracts;
using Dream.Rendering.Mist;

namespace Dream.Client.Scenes;

// The look of the moment: the time of day of the frame's sun and the player's switches.
public partial class PlayScene
{
    private DayLook _dayLook;

    // DREAM_BOUNDARY_MIST=0 and the setting can each switch the smoke off; neither turns it back on.
    private bool LookEdgeSmoke => _boundaryMistSettings.Enabled && LookSettings.Current.IsOn(LookPass.EdgeSmoke);

    private float LookEdgeLoudness => MistLook.EdgeLoudness(_dayLook.Daylight);

    // Read back from the sun the frame is lit by, so it follows whatever set that sky.
    private void UpdateDayLook() =>
        _dayLook = DayLook.At(SkyHour.TimeOfDay01(_render.CurrentFrameLighting.SunDirection.Xyz));
}
