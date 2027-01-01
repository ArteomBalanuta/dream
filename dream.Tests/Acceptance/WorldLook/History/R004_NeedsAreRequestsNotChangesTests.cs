using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

public sealed class R004_NeedsAreRequestsNotChangesTests
{
    [WorldLookFact("R004")]
    public void A_Need_In_A_File_Of_Graphics_Overhaul_Is_Not_Built_Here()
    {
        // A need that was built here instead of handed over would name this system in the other system's file.
        GraphicsOverhaulFiles.Check("R004");
    }
}
