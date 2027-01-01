using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// The simulated cloth of one actor. Places are in rig units from the actor's place along the axes of the world.
// All arrays are made once, with the object.
internal sealed class ClothState
{
    public bool Running;

    // Time that passed since the last step.
    public float Rest;

    // How fast the body went in the last step.
    public Vector3 BodySpeed;

    public Vector3[] Places { get; } = new Vector3[ClothLayout.Count];

    public Vector3[] Speeds { get; } = new Vector3[ClothLayout.Count];

    // Where the body would have the points in the last step, and the ends of the colliders.
    public Vector3[] Home { get; } = new Vector3[ClothLayout.Count];

    public Vector3[] Ends { get; } = new Vector3[2 * ClothLayout.ColliderCount];

    // The same in this frame, and between the two at the time of a step.
    public Vector3[] HomeNow { get; } = new Vector3[ClothLayout.Count];

    public Vector3[] EndsNow { get; } = new Vector3[2 * ClothLayout.ColliderCount];

    // Away from home after the last step and the one before: what is drawn lies between them.
    public Vector3[] Away { get; } = new Vector3[ClothLayout.Count];

    public Vector3[] AwayBefore { get; } = new Vector3[ClothLayout.Count];

    public Vector3[] Before { get; } = new Vector3[ClothLayout.Count];

    public Vector3[] Push { get; } = new Vector3[ClothLayout.Count];

    // The turns written last, held through a frame whose facts are not numbers.
    public Quaternion[] Written { get; } = new Quaternion[ClothLayout.Count];

    // The next frame hangs the cloth on the body.
    public void Reset() => Running = false;
}
