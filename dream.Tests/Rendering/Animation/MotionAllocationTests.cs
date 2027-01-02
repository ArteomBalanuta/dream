using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

public sealed class MotionAllocationTests
{
    [Fact]
    public void EightPlayersWhoMoveJumpAreHitAndDieAllocateNothing()
    {
        ActorMotionSystem system = new(new MadeUpMoves());
        ActorMotionInputs[] facts = new ActorMotionInputs[8];
        for (int i = 0; i < facts.Length; i++)
        {
            facts[i] = new ActorMotionInputs(
                new ActorKey(ActorKind.RemotePlayer, i), "someone", new Vector3(i, .5f, 0f), Vector3.UnitZ, Vector3.Zero,
                MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false, WearsCloth: true);
        }

        int frame = 0;
        void Advance()
        {
            // A round of 20 calls covers the 1650 frames after which every player's movements and deaths repeat.
            for (int step = 0; step < 90; step++, frame++)
            {
                for (int i = 0; i < facts.Length; i++)
                {
                    int part = (frame / 30) + i;
                    Vector3 velocity = (part % 5) switch
                    {
                        0 => Vector3.Zero,
                        1 => Vector3.UnitZ * 1.72f,
                        2 => Vector3.UnitX * -4f,
                        3 => Vector3.UnitZ * -1.72f,
                        _ => new Vector3(0f, 4f - (frame % 30 * .25f), 0f),
                    };
                    facts[i] = facts[i] with
                    {
                        Velocity = velocity, Position = facts[i].Position + (new Vector3(velocity.X, 0f, velocity.Z) / 60f),
                        MoveIntent = velocity.Xz != Vector2.Zero, Grounded = velocity.Y == 0f, IsAlive = part % 11 != 0,
                        Facing = Vector3.Transform(Vector3.UnitZ, Quaternion.FromAxisAngle(Vector3.UnitY, part * .7f)),
                        HitSerial = part / 3, HitFrom = Vector3.UnitX,
                    };
                }

                system.Advance(facts, 1f / 60f);
            }
        }

        Advance();
        AllocationAssert.AtMost(0, Advance);
    }
}
