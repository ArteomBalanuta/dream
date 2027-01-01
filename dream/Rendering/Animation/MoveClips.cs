using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

// The quarter of the compass around the figure in which it travels.
internal enum Sector { Forward, Left, Back, Right }

// The clips of movement by what they are for, looked up once. A sector without clips uses the forward ones.
internal sealed class MoveClips
{
    private static readonly string[][] GaitNames =
    [
        ["forward-walk", "forward-run", "forward-sprint"],
        ["left-walk", "left-run", "left-sprint"],
        ["back-walk", "back-run", "back-sprint"],
        ["right-walk", "right-run", "right-sprint"],
    ];

    private static readonly string[] VariationNames = ["idle-shift", "idle-look", "idle-roll"];

    // For each sector its clips from slow to fast. A missing one is the next slower of its sector, the slowest the
    // forward walk.
    private readonly int[][] _gaits = [new int[3], new int[3], new int[3], new int[3]];
    private readonly int[] _variations = new int[VariationNames.Length];
    private readonly IHumanClips _clips;
    private bool _complete;

    public MoveClips(IHumanClips clips)
    {
        _clips = clips;
        Refresh();
    }

    public int Idle { get; private set; }

    public int TakeOff { get; private set; }

    public int Rise { get; private set; }

    public int Fall { get; private set; }

    public int Land { get; private set; }

    public int LandOnTheRun { get; private set; }

    public int DieBack { get; private set; }

    public int DieFront { get; private set; }

    public int Start { get; private set; }

    public int Stop { get; private set; }

    public int TurnLeft { get; private set; }

    public int TurnRight { get; private set; }

    public int HitFront { get; private set; }

    public int HitBack { get; private set; }

    public int HitLeft { get; private set; }

    public int HitRight { get; private set; }

    public int VariationCount { get; private set; }

    public bool HasGaits => _gaits[0][0] >= 0;

    public int Variation(int index) => _variations[index];

    // Looks the clips up until all have loaded.
    public void Refresh()
    {
        if (_complete)
        {
            return;
        }

        _complete = _clips.Pending == 0;
        Idle = _clips.Find("idle");
        TakeOff = Own("jump-takeoff");
        Rise = Own("jump-rise");
        Fall = Own("jump-fall");
        Land = Own("jump-land");
        LandOnTheRun = Own("jump-land-run");
        DieBack = Own("die-back");
        DieFront = Own("die-front");
        Start = Own("start");
        Stop = Own("stop");
        TurnLeft = Own("turn-left");
        TurnRight = Own("turn-right");
        HitFront = Own("hit-front");
        HitBack = Own("hit-back");
        HitLeft = Own("hit-left");
        HitRight = Own("hit-right");
        VariationCount = 0;
        foreach (string name in VariationNames)
        {
            if (Own(name) is var clip and >= 0)
            {
                _variations[VariationCount++] = clip;
            }
        }

        for (int sector = 0; sector < _gaits.Length; sector++)
        {
            int slower = Gait(GaitNames[0][0]);
            for (int pace = 0; pace < GaitNames[sector].Length; pace++)
            {
                if (Gait(GaitNames[sector][pace]) is var clip and >= 0)
                {
                    slower = clip;
                }

                _gaits[sector][pace] = slower;
            }
        }
    }

    // The two neighbouring gaits of a speed and the share of the faster one.
    public (int Slower, int Faster, float Share) Pair(Sector sector, float speed)
    {
        int[] clips = _gaits[(int)sector];
        for (int i = 0; i < clips.Length - 1; i++)
        {
            float slow = _clips.Speed(clips[i]), fast = _clips.Speed(clips[i + 1]);
            if (speed < fast)
            {
                return speed <= slow ? (clips[i], clips[i], 0f) : (clips[i], clips[i + 1], (speed - slow) / (fast - slow));
            }
        }

        return (clips[^1], clips[^1], 0f);
    }

    private int Gait(string name) => Own(name) is var clip and >= 0 && _clips.Speed(clip) > 0f ? clip : -1;

    // A clip that is no more than idle standing in for it is none: an additive idle would double the pose.
    private int Own(string name) =>
        _clips.Find(name) is var clip and >= 0 && _clips.NameOf(clip) == name ? clip : -1;
}
