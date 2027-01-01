using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Replication;
using Dream.Client.World;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Simulation.SkillMovement;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Client.Replication;

public class ClientCommandTickStreamSkillTests
{
    private static readonly PlayerSessionId Session = new("session-a");

    // A dash holds to age 21, so a start on command 3 holds the commands 3 to 24.
    [Theory]
    [InlineData(SkillMotionKind.Dash, 24)]
    [InlineData(SkillMotionKind.Free, 23)]
    public void Held_Ticks_Go_Out_Idle(SkillMotionKind kind, int lastHeld)
    {
        using ClientWorldSession runtime = new(40, new Vector3(10.5f, 1.5f, 20.5f), new SceneEventHub());
        ClientCommandTickStream stream = new(Session);
        stream.ObserveSkillMotion(runtime.Player.SkillMotion);
        SkillMotionSpec spec = kind == SkillMotionKind.Dash ? MotionRig.Dash : MotionRig.Free;
        Assert.Equal(
            SkillMotionRefusal.None,
            runtime.Player.SkillMotion.Begin(new SkillMotionStart(spec, 3, Vector3.UnitX, Vector3.Zero)));
        PlayerCommandFrame input = new(
            Session,
            0,
            new PlayerModeSwitchIntent(PlayerInteractionMode.Combat),
            new PlayerMoveIntent(1f, 0.5f, 1f, JumpPressed: true, FreezePressed: false, ToggleNoclipPressed: false, SprintHeld: true),
            new PlayerLookIntent(0f, 0f, Vector3.UnitZ),
            PrimaryUsePressed: true);
        List<PlayerCommandFrame> commands = [];

        for (int tick = 1; tick <= 27; tick++)
        {
            stream.CaptureInput(input);
            stream.Advance(SimulationClock.FixedDeltaSeconds, commands, static (list, command, _) => list.Add(command));
        }

        Assert.Equal(27, commands.Count);
        foreach (PlayerCommandFrame command in commands)
        {
            bool held = command.Sequence >= 3 && command.Sequence <= (ulong)lastHeld;
            PlayerMoveIntent expected = !held
                ? input.MoveIntent
                : kind == SkillMotionKind.Free
                    ? input.MoveIntent with { JumpPressed = false }
                    : PlayerMoveIntent.None;
            Assert.Equal(expected, command.MoveIntent);
            Assert.Equal(input.LookIntent.Facing, command.LookIntent.Facing);
            Assert.Equal(input.RequestedMode, command.RequestedMode);
            Assert.True(command.PrimaryUsePressed);
        }
    }
}
