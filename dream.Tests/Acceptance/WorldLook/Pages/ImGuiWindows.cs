using ImGuiNET;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

internal static class ImGuiWindows
{
    // The ImGui windows of the last drawn frame. A screen that does not use ImGui has no context or no draw data.
    public static string[] Drawn()
    {
        if (ImGui.GetCurrentContext() == IntPtr.Zero)
        {
            return [];
        }

        ImDrawDataPtr data = ImGui.GetDrawData();
        if (data.Equals(default(ImDrawDataPtr)) || !data.Valid)
        {
            return [];
        }

        List<string> owners = [];
        for (int i = 0; i < data.CmdListsCount; i++)
        {
            owners.Add(data.CmdLists[i]._OwnerName.ToString()!);
        }

        return Measures.DeveloperWindows(owners);
    }
}
