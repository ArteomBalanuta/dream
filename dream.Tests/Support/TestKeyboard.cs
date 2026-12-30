using System.Reflection;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Dream.Tests.Support;

// A KeyboardState with the given keys down, built by reflection (OpenTK fills it through an internal setter whose
// arity differs between versions).
internal static class TestKeyboard
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static KeyboardState Down(params Keys[] down)
    {
        KeyboardState state = (KeyboardState)Activator.CreateInstance(typeof(KeyboardState), nonPublic: true)!;
        MethodInfo set = typeof(KeyboardState).GetMethods(Fields).Single(m => m.Name == "SetKeyState");
        foreach (Keys key in down)
        {
            object[] args = set.GetParameters().Length == 3 ? [key, 0, true] : [key, true];
            set.Invoke(state, args);
        }

        return state;
    }
}
