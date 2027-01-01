using Xunit;

namespace Dream.Tests.Support.Figure;

// A test that saves pictures of the figure for a person to look at. It runs only when a folder is named.
public sealed class FigurePicturesFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "DREAM_FIGURE_PICTURES";

    public FigurePicturesFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Folder))
        {
            Skip = $"Saves pictures; set {EnvironmentVariable}=<folder> to run it.";
        }
        else if (GlFactAttribute.IsDisabled)
        {
            Skip = $"GL test; {GlFactAttribute.EnvironmentVariable}=0 skips tests that need a hidden OpenGL context.";
        }
    }

    public static string? Folder => Environment.GetEnvironmentVariable(EnvironmentVariable);
}
