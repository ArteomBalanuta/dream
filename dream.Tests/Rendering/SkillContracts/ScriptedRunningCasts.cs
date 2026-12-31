using Dream.Rendering.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Rendering.SkillContracts;

public sealed class ScriptedRunningCasts : IRunningCasts
{
    public int Count => throw new NotImplementedException();

    public ref readonly RunningCast this[int index] => throw new NotImplementedException();

    public bool TryGetNewest(int casterActorId, out RunningCast cast) => throw new NotImplementedException();

    public int StrengtheningCount => throw new NotImplementedException();

    public ref readonly Strengthening StrengtheningAt(int index) => throw new NotImplementedException();

    public bool TryGetStrengthening(int actorId, out Strengthening strengthening) => throw new NotImplementedException();

    public int Cast(string skillKey, int casterActorId, float ageSeconds, bool isLocal = false,
        Vector3 origin = default, Vector3 direction = default, Vector3? target = null) => throw new NotImplementedException();

    public void SetAge(int serial, float ageSeconds, float previousAgeSeconds) => throw new NotImplementedException();

    public void End(int serial, float endedAtSeconds, float? bodyStopsAtSeconds = null) => throw new NotImplementedException();

    public void Strengthen(int actorId, float ageSeconds, float totalSeconds, bool isLocal = false) =>
        throw new NotImplementedException();

    public void Advance(float seconds) => throw new NotImplementedException();

    public void Clear() => throw new NotImplementedException();
}
