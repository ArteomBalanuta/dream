using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Runtime;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// LocalTicks is the command clock of the own casts (the last predicted command minus one, plus the part of
// the next), RenderTick the one others are drawn at, EstimatedTick the server's present.
public readonly record struct CastClocks(double LocalTicks, double RenderTick, double EstimatedTick, int LocalActorId);

public sealed class CastBook : IRunningCasts
{
    private readonly RunningCast[] _casts = [];
    private readonly Strengthening[] _strengthenings = [];

    public int Count => 0;

    public ref readonly RunningCast this[int index] => ref _casts[index];

    public int StrengtheningCount => 0;

    public ref readonly Strengthening StrengtheningAt(int index) => ref _strengthenings[index];

    public bool TryGetNewest(int casterActorId, out RunningCast cast)
    {
        cast = default;
        return false;
    }

    public bool TryGetStrengthening(int actorId, out Strengthening strengthening)
    {
        strengthening = default;
        return false;
    }

    public void Subscribe(SceneEventHub events)
    {
    }

    public int StartLocal(string skillKey, int actorId, ulong startCommand, Vector3 feet, Vector3 direction, Vector3? target) => 0;

    public void ConfirmLocal(ulong startCommand, ulong startTick)
    {
    }

    public void EndLocal(ulong startCommand)
    {
    }

    public bool IsLocalLocked(ulong command) => false;

    public void Advance(in CastClocks clocks)
    {
    }

    public void ApplyJoin(JoinAcceptedMessage message)
    {
    }

    public void Clear()
    {
    }
}
