using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// Keeps what the effects hand to the game. With Keep off it only counts, and so allocates nothing.
internal sealed class FakeStage : ISkillFxStage
{
    public bool Keep { get; set; } = true;
    public int Calls { get; private set; }
    public List<FxParticle> Particles { get; } = [];
    public List<(Vector3 Place, float Radius, Vector3 Colour)> Lights { get; } = [];
    public List<(Vector3 Direction, float Strength, float Seconds)> Kicks { get; } = [];
    public List<(SkillSound Sound, Vector3 Place, float Volume, float Pitch)> Sounds { get; } = [];

    public bool Emit(in FxParticle particle)
    {
        Calls++;
        if (Keep)
        {
            Particles.Add(particle);
        }

        return true;
    }

    public void HoldLight(Vector3 position, float radius, Vector3 color)
    {
        Calls++;
        if (Keep)
        {
            Lights.Add((position, radius, color));
        }
    }

    public void Kick(Vector3 direction, float strength, float seconds)
    {
        Calls++;
        if (Keep)
        {
            Kicks.Add((direction, strength, seconds));
        }
    }

    public void Sound(SkillSound sound, Vector3 position, float volume, float pitch)
    {
        Calls++;
        if (Keep)
        {
            Sounds.Add((sound, position, volume, pitch));
        }
    }
}
