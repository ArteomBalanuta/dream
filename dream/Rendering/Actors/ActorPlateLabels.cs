using OpenTK.Mathematics;
using Dream.Rendering.Ui;

namespace Dream.Rendering.Actors;

// Turns a listed actor into the plate the classic HUD draws over it. GL-free; a warm frame allocates nothing.
public static class ActorPlateLabels
{
    // Call once per listed actor per frame, on screen or not, so an enemy's health trail keeps running.
    public static ActorPlate Prepare(
        in WorldActorLabelState label, in PlateFocus focus, HealthTrailTracker trails, out float trail)
    {
        trail = label.Relation == HoverDisposition.Hostile
            ? trails.Observe(label.ActorId, label.CurrentHealth, label.MaxHealth)
            : 0f;
        return ActorPlateRule.Resolve(label, focus);
    }

    public static HudWorldLabel Create(in WorldActorLabelState label, ActorPlate plate, float trail, Vector2 screen)
    {
        float? fill = null;
        if (plate.ShowBar)
        {
            fill = label.MaxHealth > 0 ? Math.Clamp((float)label.CurrentHealth / label.MaxHealth, 0f, 1f) : 0f;
        }

        return new HudWorldLabel(
            screen,
            plate.ShowName ? label.DisplayName : string.Empty,
            string.Empty,
            Relation: label.Relation,
            Level: plate.ShowName ? label.Level : 0,
            BarFill: fill,
            BarTrail: plate.ShowBar ? trail : 0f);
    }
}
