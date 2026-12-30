namespace Dream.Rendering.Actors;


public sealed class HealthTrailTracker
{
    public const float CatchUpSeconds = 0.3f;

    public int Count => 0;

    public void BeginFrame(float deltaSeconds)
    {
    }

    public float Observe(int actorId, int currentHealth, int maxHealth)
    {
        return maxHealth > 0 ? Math.Clamp((float)currentHealth / maxHealth, 0f, 1f) : 0f;
    }

    public void EndFrame()
    {
    }
}
