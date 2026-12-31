using Dream.Client.Presentation;
using Dream.Rendering.Lighting;

namespace Dream.Client.Scenes;

// The frame's point lights. CollectHeldLights (PlayScene.HeldLights.cs) runs first: there are at
// most a few held lights, one per lit player, and they must never lose their slots in the 1,024-slot
// LightCollector to lamps. CollectPlacedLights (PlayScene.PlacedLights.cs) adds the authored braziers
// near the camera, then CollectLampLights (PlayScene.LampLights.cs) the lamps near the camera.
// Unimplemented partials compile away. Held lights and lamps are dimmed by day so that they give way
// to the sun; they are collected apart first and passed on in place.
public partial class PlayScene
{
    // Lights waiting to be dimmed. Reused: each producer that fills it clears it first.
    private readonly LightCollector _producedLights = new();

    private void CollectFrameLights(in WorldSessionPresentationState presentation, IReadOnlyList<RemotePlayerPresentationState> remotePlayers)
    {
        UpdateDayLook();
        LightCollector lights = _render.Lights;
        lights.Clear();
        _producedLights.Clear();
        CollectHeldLights(_producedLights, in presentation, remotePlayers);
        AddByDay(lights, _producedLights.Lights, _dayLook.FireShare);
        CollectPlacedLights(lights, in presentation);
        CollectLampLights(lights, in presentation);
        CollectEffectLights(lights, remotePlayers);
    }

    // Passes the lights on in order with their colour scaled by the share of fire left at this moment.
    internal static void AddByDay(LightCollector lights, ReadOnlySpan<PointLight> produced, float fireShare)
    {
        foreach (ref readonly PointLight light in produced)
        {
            lights.Add(light with { Color = light.Color * fireShare });
        }
    }

    partial void CollectPlacedLights(LightCollector lights, in WorldSessionPresentationState presentation);

    partial void CollectLampLights(LightCollector lights, in WorldSessionPresentationState presentation);

    partial void CollectEffectLights(LightCollector lights, IReadOnlyList<RemotePlayerPresentationState> remotePlayers);

    partial void CollectHeldLights(LightCollector lights, in WorldSessionPresentationState presentation, IReadOnlyList<RemotePlayerPresentationState> remotePlayers);
}
