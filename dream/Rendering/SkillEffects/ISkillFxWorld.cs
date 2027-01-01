using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// What a skill has to know about the world it is drawn in.
public interface ISkillFxWorld
{
    // The capsule centre at which this actor's figure is drawn in this frame.
    bool TryBody(int actorId, out Vector3 centre);

    // The top of the ground at or below a point.
    bool TryGround(Vector3 near, out float y);

    // How far a line is free, at most range. Allocation free.
    float FreeLength(Vector3 origin, Vector3 direction, float range);

    bool HoldsBow(int actorId);
}
