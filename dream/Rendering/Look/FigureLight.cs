using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// How much light of its own a figure gets by day.
public static class FigureLight
{
    public const float DarkerThanEveryGround = 0.178f;
    public const float BrighterThanEveryGround = 0.38f;
    public const float FloorShare = 0.1f;
    public const float AbovePower = 3f;

    public static float NoonBrightness(Vector3 paint) => throw new NotImplementedException();

    public static Vector3 For(Vector3 meanPaint) => throw new NotImplementedException();

    public static float FromAbove(Vector3 normal) => throw new NotImplementedException();
}
