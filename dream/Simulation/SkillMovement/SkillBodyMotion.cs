using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillMovement;

internal sealed class SkillBodyMotion : ISkillMotion
{
    public SkillMotionState State => default(SkillMotionState) with { Step = -1 };

    public SkillMotionRefusal Begin(in SkillMotionStart start) => SkillMotionRefusal.None;

    public void End(SkillMotionEnd reason)
    {
    }

    public Vector3 RestPosition(Vector3 current) => current;

    public bool HoldsMovementAt(ulong sequence) => false;

    public bool HoldsJumpAt(ulong sequence) => false;

    public void ObserveFigures(SkillFigureSet figures, int ownActorId)
    {
    }

    public PlayerSimulationInput Filter(in PlayerSimulationInput input) => input;

    public void BeforePhysics(float deltaTime)
    {
    }

    public void AfterPhysics()
    {
    }

    public bool TurnsBlocked => false;

    public void Refuse(ulong startSequence)
    {
    }

    public bool TakeRefusal(out ulong startSequence)
    {
        startSequence = 0;
        return false;
    }
}
