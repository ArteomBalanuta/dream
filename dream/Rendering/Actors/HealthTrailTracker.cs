namespace Dream.Rendering.Actors;


// The paler part of a health bar that catches up after a loss, kept per actor id. Owned by one render
// thread; a warm frame allocates nothing.
public sealed class HealthTrailTracker
{
    public const float CatchUpSeconds = 0.3f;

    private readonly Dictionary<int, Entry> _entries = new();
    private float _deltaSeconds;
    private int _frame;

    public int Count => _entries.Count;

    public void BeginFrame(float deltaSeconds)
    {
        _deltaSeconds = float.IsFinite(deltaSeconds) && deltaSeconds > 0f ? deltaSeconds : 0f;
        _frame++;
    }

    // Once per listed enemy per frame, drawn or not. Returns the trail's end as a fraction of maxHealth,
    // never below the current fraction; equal to it when there is no trail.
    public float Observe(int actorId, int currentHealth, int maxHealth)
    {
        float fraction = maxHealth > 0 ? Math.Clamp((float)currentHealth / maxHealth, 0f, 1f) : 0f;

        // A first sight, a gain and a changed maximum on its own all show no trail.
        float trail = fraction;
        float speed = 0f;
        if (_entries.TryGetValue(actorId, out Entry entry))
        {
            if (currentHealth < entry.CurrentHealth)
            {
                // Starts from where the trail is now; this frame does not advance it.
                trail = Math.Max(entry.Trail, fraction);
                speed = (trail - fraction) / CatchUpSeconds;
            }
            else if (currentHealth == entry.CurrentHealth && maxHealth == entry.MaxHealth)
            {
                trail = Math.Max(entry.Trail - (entry.Speed * _deltaSeconds), fraction);
                speed = entry.Speed;
            }
        }

        _entries[actorId] = new Entry(currentHealth, maxHealth, trail, speed, _frame);
        return trail;
    }

    // Forgets every id not observed since BeginFrame.
    public void EndFrame()
    {
        // Removing while enumerating is allowed for a Dictionary and does not invalidate the enumerator.
        foreach ((int actorId, Entry entry) in _entries)
        {
            if (entry.Frame != _frame)
            {
                _entries.Remove(actorId);
            }
        }
    }

    // Speed is in health fractions per second.
    private readonly record struct Entry(int CurrentHealth, int MaxHealth, float Trail, float Speed, int Frame);
}
