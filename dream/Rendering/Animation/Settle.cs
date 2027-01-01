using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// A difference that is led to zero in a given time, smoothly from the place and speed it starts with.
internal struct Settle
{
    private Vector3 _from, _speed;

    public Settle(Vector3 from, Vector3 speed, float seconds)
    {
        _from = from;
        _speed = speed;
        Seconds = MathF.Max(seconds, .001f);
    }

    public float Seconds { get; private set; }

    public readonly Vector3 Start => _from;

    public readonly Vector3 At(float age)
    {
        float t = Seconds;
        if (t <= 0f || age >= t)
        {
            return Vector3.Zero;
        }

        // The quintic with these starting values that ends at zero with neither speed nor acceleration.
        age = MathF.Max(age, 0f);
        float t3 = t * t * t;
        Vector3 third = ((10f * _from) + (6f * t * _speed)) / -t3;
        Vector3 fourth = ((15f * _from) + (8f * t * _speed)) / (t3 * t);
        Vector3 fifth = ((6f * _from) + (3f * t * _speed)) / (-t3 * t * t);
        return _from + (age * (_speed + (age * age * (third + (age * (fourth + (age * fifth)))))));
    }
}
