using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R003_GraphicsOverhaulFilesUntouchedTests
{
    [WorldLookFact("R003")]
    public void Files_Of_Graphics_Overhaul_Name_Nothing_Of_This_System()
    {
        GraphicsOverhaulFiles.Check("R003");
    }
}
