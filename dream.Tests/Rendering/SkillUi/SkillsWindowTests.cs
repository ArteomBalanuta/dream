using Dream.Rendering.SkillUi;
using Dream.Rendering.Ui;
using Xunit;

namespace Dream.Tests.Rendering.SkillUi;

public class SkillsWindowTests
{
    // Canvas, input, view and sprites are null: a window that drew or read anything would throw.
    [Fact]
    public void The_Window_Draws_Nothing()
    {
        SkillsWindowState? before = SkillsWindow.Current;
        try
        {
            UiLayout layout = UiLayout.Create(1280, 720, 0f);
            foreach (SkillsWindowState? state in new[] { null, new SkillsWindowState(), new SkillsWindowState { IsOpen = true } })
            {
                SkillsWindow.Current = state;
                Assert.Same(state, SkillsWindow.Current);
                SkillsWindow.TakeDrop(null!, in layout);
                SkillsWindow.Build(null!, null!, null!, in layout, null!);
                SkillsWindow.BuildGhost(null!, null!, in layout, null!);
            }

            Assert.Equal(0, new SkillRows().Count);
        }
        finally
        {
            SkillsWindow.Current = before;
        }
    }

    [Fact]
    public void Each_Thread_Has_Its_Own_Window()
    {
        SkillsWindowState? before = SkillsWindow.Current;
        try
        {
            SkillsWindow.Current = new SkillsWindowState();
            SkillsWindowState? elsewhere = SkillsWindow.Current;
            Thread thread = new(() => elsewhere = SkillsWindow.Current);
            thread.Start();
            thread.Join();

            Assert.Null(elsewhere);
        }
        finally
        {
            SkillsWindow.Current = before;
        }
    }
}
