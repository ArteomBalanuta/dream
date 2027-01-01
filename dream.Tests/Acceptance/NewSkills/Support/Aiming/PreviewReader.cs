using System.Reflection;
using Dream.Rendering.SkillContracts;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Aiming;

// Finds what the scene says about the aim. The contract names the value, not who holds it, so every field, property and
// parameterless method of that type on the game's objects behind the scene is asked.
internal static class PreviewReader
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const int Depth = 4;

    // The reader on made-up holders: it finds a visible aim some objects down, and nothing where none is held.
    public static void ProveOnExamples(string id)
    {
        AimPreview made = new(true, "made.up", default, 1f, AimVerdict.Possible, null);
        Assert.True(Read(new Outer(new Inner(made))) == (true, made), $"{id}: the reader does not find a held aim");
        Assert.True(Read(new Outer(new Inner(AimPreview.None))) == (true, AimPreview.None), $"{id}: the reader takes a hidden aim for shown");
        Assert.False(Read(new Outer(null)).Held, $"{id}: the reader finds an aim where nothing holds one");
    }

    // Held: whether anything holds such a value at all. Shown: the first visible one, else None.
    public static (bool Held, AimPreview Shown) Read(object scene)
    {
        bool held = false;
        HashSet<object> seen = new(ReferenceEqualityComparer.Instance) { scene };
        Queue<(object Thing, int Depth)> open = new();
        open.Enqueue((scene, 0));
        while (open.TryDequeue(out (object Thing, int Depth) next))
        {
            for (Type? type = next.Thing.GetType(); type != null && Ours(type); type = type.BaseType)
            {
                foreach (Func<object?> ask in Previews(type, next.Thing))
                {
                    held = true;
                    if (Ask(ask) is AimPreview { Visible: true } shown)
                    {
                        return (true, shown);
                    }
                }

                if (next.Depth == Depth)
                {
                    continue;
                }

                foreach (FieldInfo field in type.GetFields(Any))
                {
                    if (!field.FieldType.IsValueType && field.GetValue(next.Thing) is { } child && Ours(child.GetType()) && seen.Add(child))
                    {
                        open.Enqueue((child, next.Depth + 1));
                    }
                }
            }
        }

        return (held, AimPreview.None);
    }

    private static IEnumerable<Func<object?>> Previews(Type type, object thing)
    {
        foreach (FieldInfo field in type.GetFields(Any).Where(f => Fits(f.FieldType)))
        {
            yield return () => field.GetValue(thing);
        }

        foreach (PropertyInfo property in type.GetProperties(Any).Where(p => Fits(p.PropertyType) && p.GetIndexParameters().Length == 0))
        {
            yield return () => property.GetValue(thing);
        }

        foreach (MethodInfo method in type.GetMethods(Any).Where(m => !m.IsSpecialName && Fits(m.ReturnType) && m.GetParameters().Length == 0))
        {
            yield return () => method.Invoke(thing, null);
        }
    }

    private static object? Ask(Func<object?> ask)
    {
        try
        {
            return ask();
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private static bool Fits(Type type) => (Nullable.GetUnderlyingType(type) ?? type) == typeof(AimPreview);

    private static bool Ours(Type type) => type.Namespace?.StartsWith("Dream", StringComparison.Ordinal) == true && !type.IsArray;

    private sealed class Outer(Inner? inner)
    {
        public readonly Inner? Held = inner;
    }

    private sealed class Inner(AimPreview preview)
    {
        public AimPreview Preview { get; } = preview;
    }
}
