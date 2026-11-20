using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Runtime;

namespace Dream.Tests.Support;

// Kill loot lies on the ground until its claimant picks it up with an explicit intent (ground drops). Tests that
// used to read the killer's backpack right after a kill now pick the ground up through the real action path,
// which is also what pushes the "Looted" notice.
internal static class GroundPickupKit
{
    // Action sequences must rise per session, so a test that also sends its own actions passes its counter (ref);
    // the overloads without one start far above any test's own sequences and are for pickups at the end.
    private static long _sequenceSigned = 1L << 48;

    public static List<GroundItemSnapshot> Ground(WorldSessionRuntime runtime)
    {
        List<GroundItemSnapshot> items = [];
        runtime.CaptureGroundItems(items);
        return items;
    }

    // Stands the session on the item and sends the pickup intent. The actor stays where it was put.
    public static AuthoritativeActionResult PickUp(WorldSessionRuntime runtime, PlayerSessionId session, GroundItemSnapshot item)
    {
        ulong sequence = unchecked((ulong)Interlocked.Increment(ref _sequenceSigned));
        return PickUp(runtime, session, item, ref sequence);
    }

    public static AuthoritativeActionResult PickUp(WorldSessionRuntime runtime, PlayerSessionId session, GroundItemSnapshot item, ref ulong sequence)
    {
        Assert.True(runtime.TryGetSessionPlayerTarget(session, out IAuthoritativePlayerTarget? target) && target != null);
        target!.SetWorldPosition(item.Position);
        return runtime.ProcessAuthoritativeAction(new PlayerActionMessage(session, ++sequence, new GroundPickupIntent(item.ItemInstanceId)));
    }

    // Picks up every item now on the ground, in id order; returns how many were accepted.
    public static int PickUpAll(WorldSessionRuntime runtime, PlayerSessionId session)
    {
        ulong sequence = unchecked((ulong)Interlocked.Increment(ref _sequenceSigned));
        return PickUpAll(runtime, session, ref sequence);
    }

    public static int PickUpAll(WorldSessionRuntime runtime, PlayerSessionId session, ref ulong sequence)
    {
        int accepted = 0;
        foreach (GroundItemSnapshot item in Ground(runtime))
        {
            if (PickUp(runtime, session, item, ref sequence).Accepted)
            {
                accepted++;
            }
        }

        return accepted;
    }
}
