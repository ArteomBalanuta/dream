namespace Dream.Rendering.Animation;

internal enum BodyMove : byte
{
    // No clip: the rest pose.
    Rest,

    // The pose kept in HumanMotionState.Held.
    Held,
    Idle,
    Gait,
    Air,
    Land,
    Death,
}

// One of the poses a cross-fade is made of. The newest one leads the feet.
internal struct PoseSource
{
    public BodyMove Move;

    // For a gait the slower neighbour, with the share of the faster one.
    public int Clip;
    public int Faster;
    public float Share;
    public Sector Sector;

    // Of a gait, as a fraction of the stride from the landing of its left foot, so that two gaits at one phase
    // stand on the same foot.
    public float Phase;

    // Of every other clip.
    public float Seconds;

    // How far pelvis and legs are turned from the gait's own direction to that of travel.
    public float Turn;

    // The fade from the source before.
    public float Age;
    public float Fade;
}
