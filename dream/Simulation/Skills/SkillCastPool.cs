namespace Dream.Simulation.Skills;

internal sealed class SkillCastPool
{
    private readonly Stack<SkillCast> _free = new();

    public SkillCast Rent() => _free.Count > 0 ? _free.Pop() : new SkillCast();

    public void Return(SkillCast cast)
    {
        cast.Message = null!;
        cast.Skill = null!;
        cast.Caster = null!;
        cast.ActorId = 0;
        cast.StartTick = 0;
        cast.Direction = default;
        cast.Target = default;
        cast.HeldEye = default;
        cast.LiveBolts = 0;
        cast.Announced = false;
        cast.Started = default;
        cast.HitSet.Clear();
        _free.Push(cast);
    }
}
