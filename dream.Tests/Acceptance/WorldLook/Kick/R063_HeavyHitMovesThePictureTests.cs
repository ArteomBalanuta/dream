using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// A heavy hit moves the picture slightly and briefly; four of them and a hurt in one frame still give one such movement.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R063_HeavyHitMovesThePictureTests
{
    [WorldLookFact("R063")]
    public void A_Heavy_Hit_Moves_The_Picture_Slightly_And_Briefly()
    {
        KickRules.CheckBriefMovement("R063");
        CheckPictureMeasure();

        KickRecording recording = KickRecording.For("R063");
        foreach (Cause cause in new[] { Cause.HeavyHit, Cause.AllAtOnce })
        {
            string? problem = KickRules.BriefMovement(recording.After(cause, shake: 1f));
            Assert.True(problem == null, $"R063: looked for a slight, brief movement of the picture after {cause}; {problem}");
        }
    }

    // The measure of the picture, on a made-up ground: it finds a shift with a changed brightness, and none where
    // there is none.
    private static void CheckPictureMeasure()
    {
        const int Width = 480;
        const int Height = 320;
        (int, int)[] tiles = PictureShift.MiddleTiles(Width, Height);
        foreach (Vector2 shift in new[] { Vector2.Zero, new Vector2(2.4f, -1.3f), new Vector2(-0.8f, 3.5f) })
        {
            Vector2? found = PictureShift.Between(Ground(Vector2.Zero, 1f), Ground(shift, 0.8f), Width, Height, tiles);
            Assert.True(found != null && (found.Value - shift).Length < 0.2f, $"R063: the measure must find a shift of {shift}, it found {found}");
        }

        static float[] Ground(Vector2 shift, float gain)
        {
            float[] luma = new float[Width * Height];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    float u = x - shift.X, v = y - shift.Y;
                    float value = 0.5f + (0.15f * MathF.Sin(0.37f * u) * MathF.Cos(0.29f * v)) + (0.1f * MathF.Sin((0.11f * u) + (0.23f * v)));
                    luma[(y * Width) + x] = (value * gain) + 0.05f;
                }
            }

            return luma;
        }
    }
}
