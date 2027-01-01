using Dream.Rendering.SkillContracts;
using Dream.Simulation.Runtime;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// The sounds the stand-ins use. This folder does not name the client's audio.
public enum StandInSound : byte { Swing, Jump, BlockBreak }

public interface IStandInSounds
{
    void Play(StandInSound sound, Vector3 place, float volume, float pitch);
}

// Shows the running casts with effects and sounds the game already has.
public sealed class SkillStandIns(SceneEventHub events, ISkillFxWorld world, IStandInSounds sounds)
{
    // Once per frame, after the casts were brought up to date.
    public void Advance(IRunningCasts casts)
    {
    }
}
