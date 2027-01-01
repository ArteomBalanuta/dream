using Dream.Rendering.Effects;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// What the game's effects pass and mixer do for a skill. Render thread only. No method throws or allocates.
public interface ISkillFxStage
{
    // One particle for the game's pool. False when it was refused: pool too full, or a value is not finite.
    bool Emit(in FxParticle particle);

    // A light for one frame. Called again in each frame in which it burns.
    void HoldLight(Vector3 position, float radius, Vector3 color);

    // A push of the picture along a direction in the world; strength 0..1 of the largest shift, before the shake setting.
    void Kick(Vector3 direction, float strength, float seconds);

    void Sound(SkillSound sound, Vector3 position, float volume, float pitch);
}
