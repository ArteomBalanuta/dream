using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Simulation.Runtime;

public sealed partial class WorldSessionRuntime
{
    internal IReadOnlyList<CastEventDelta>? CaptureRunningCasts() => null;

    internal IReadOnlyList<StrengthenDelta>? CaptureStrengthenings() => null;

    internal void QueueCastEnd(in CastEndDelta end)
    {
    }
}
