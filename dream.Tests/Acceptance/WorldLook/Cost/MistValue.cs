using System.Reflection;
using Dream.Rendering.LookContracts;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// A value of MistLook, which the slices' `done` names (MistLook.Veil, MistLook.EdgeLoudness), in whatever form it has:
// a constant, a property, a function of the daylight, or a member of a look made for a moment. No test writes to it.
internal static class MistValue
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // What the value is at midnight and at noon; a value that does not follow the time reads the same twice.
    internal sealed record Read(double[] Night, double[] Noon);

    // The night is today's (R024), so a veil by day that differs from it means one value brings the old picture back.
    public static bool DiffersFromNight(Read value) =>
        AreNumbers(value) && !value.Night.SequenceEqual(value.Noon);

    // A loudness may also be turned down at night (R025 holds by day and night): then it differs from 1, the factor that
    // leaves today's picture as it is.
    public static bool DiffersFromToday(Read value) =>
        DiffersFromNight(value) || (AreNumbers(value) && value.Noon.Any(number => number != 1d));

    public static Read Of(string id, Type type, string name)
    {
        Late late = new(id);
        return new Read(Numbers(id, At(late, type, name, 0f)), Numbers(id, At(late, type, name, 0.5f)));
    }

    private static bool AreNumbers(Read value) =>
        value.Night.Length > 0 && value.Night.Length == value.Noon.Length
        && value.Night.Concat(value.Noon).All(double.IsFinite);

    private static object? At(Late late, Type type, string name, float timeOfDay01)
    {
        if (type.GetField(name, Static) is { } field)
        {
            return field.GetValue(null);
        }

        if (type.GetProperty(name, Static) is { } property)
        {
            return property.GetValue(null);
        }

        DayLook day = DayLook.At(timeOfDay01);
        MethodInfo? method = type.GetMethods(Static).FirstOrDefault(m => m.Name == name);
        if (method != null)
        {
            // A float is read as the time of day or the daylight; both are 0 at midnight.
            object?[] arguments = method.GetParameters().Select(p => p.ParameterType).Any(t => t == typeof(float))
                ? [timeOfDay01]
                : method.GetParameters().Length > 0 ? [day] : [];
            return late.With(day).Call(type, name, arguments);
        }

        // A member of a look made for a moment: by a static method that returns one, else by a constructor.
        MethodInfo? factory = type.GetMethods(Static).FirstOrDefault(m => m.ReturnType == type && !m.IsSpecialName);
        object look = factory != null
            ? late.With(day).Call(
                type,
                factory.Name,
                factory.GetParameters() is [{ ParameterType: var only }] && only == typeof(float) ? [timeOfDay01] : [])!
            : late.With(day).Make(type);
        Assert.True(
            type.GetField(name, Instance) != null || type.GetProperty(name, Instance) != null,
            $"{late.Id}: {type.Name} has no member {name}");
        return late.Get(look, name);
    }

    // The numbers of a value: itself, or those of its public fields and properties.
    private static double[] Numbers(string id, object? value, int depth = 0)
    {
        if (value is float or double or int or byte)
        {
            return [Convert.ToDouble(value)];
        }

        Assert.True(value != null && depth < 3, $"{id}: the value holds no number this test can read");
        Type type = value!.GetType();
        IEnumerable<object?> parts = type.GetFields(BindingFlags.Instance | BindingFlags.Public).Select(f => f.GetValue(value))
            .Concat(type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.GetIndexParameters().Length == 0)
                .Select(p => p.GetValue(value)));
        return [.. parts.SelectMany(part => Numbers(id, part, depth + 1))];
    }
}
