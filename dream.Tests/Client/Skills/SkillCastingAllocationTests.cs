using Dream.Client.Skills;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

public class SkillCastingAllocationTests
{
    // Allocates nothing itself.
    private sealed class StillHost : ISkillCastingHost
    {
        public bool Held = true;
        public LandingProblem Landing;
        public CastRefusal Star;

        public int LocalActorId => 7;

        public ulong NextCommand => 40;

        public Vector3 Feet => new(1f, 0f, 1f);

        public Vector3 Facing => Vector3.UnitZ;

        public bool IsAlive => true;

        public PlayerInteractionMode Mode => PlayerInteractionMode.Combat;

        public bool IsHeld(int slot) => Held;

        public bool TryPickGround(out Vector3 point)
        {
            point = new Vector3(40f, 0f, 1f);
            return true;
        }

        public Vector3 OnGround(Vector3 point) => point;

        public CastRefusal? Check(string skillKey, in SkillAimData aim, ulong command, int manaHeld, bool unanswered) => null;

        public LandingResult CheckLanding(Vector3 target, float range) => new(Landing, target, true);

        public CastRefusal CheckStarPlace(string skillKey, Vector3 target, out Vector3 place)
        {
            place = target;
            return Star;
        }

        public ulong Send(string skillKey, in SkillAimData aim, ulong command) => 1;

        public CastRefusal BeginLocalMove(string skillKey, in SkillAimData aim, ulong command) => CastRefusal.None;

        public void EndLocalMove(ulong command)
        {
        }

        public void ShowReason(string reason)
        {
        }
    }

    [Theory]
    [InlineData("skill.leap-slam", false)]
    [InlineData("skill.leap-slam", true)]
    [InlineData("skill.falling-star", false)]
    [InlineData("skill.falling-star", true)]
    public void Aiming_Allocates_Nothing(string key, bool blocked)
    {
        StillHost host = new()
        {
            Landing = blocked ? LandingProblem.TooHigh : LandingProblem.None,
            Star = blocked ? CastRefusal.NoSight : CastRefusal.None
        };
        SkillCasting casting = new(host, new CastBook());
        Assert.True(casting.Press(0, key));
        for (int i = 0; i < 100; i++)
        {
            casting.Update(gateOpen: true);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            casting.Update(gateOpen: true);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(key, casting.Preview.SkillKey);
        Assert.Equal(blocked ? AimVerdict.Blocked : key == "skill.leap-slam" ? AimVerdict.Shortened : AimVerdict.Possible,
            casting.Preview.Verdict);
    }
}
