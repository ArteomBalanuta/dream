using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Dream.Multiplayer.Protocol;

namespace Dream.Tests.Acceptance.NewSkills.Support.Saves;

// The message kinds of the game and the fields they carry, read from the types: "kind <name> <type>" and
// "<type>.<field>". A field is a public property that can be set or that a constructor takes, so derived ones are not.
internal static class WireShape
{
    public static string[] OfTheGame()
    {
        Assembly game = typeof(TransportEnvelope).Assembly;
        Type[] types = game.GetTypes();
        Type[] roots = [typeof(IProtocolMessage), typeof(IPlayerActionPayload), typeof(IActionResultPayload)];
        SortedSet<string> rows = new(StringComparer.Ordinal);
        HashSet<Type> seen = [];
        Queue<Type> open = new(types.Where(t => Concrete(t) && roots.Any(root => root.IsAssignableFrom(t))));
        open.Enqueue(typeof(TransportEnvelope));
        while (open.TryDequeue(out Type? type))
        {
            if (!seen.Add(type))
            {
                continue;
            }

            if (typeof(IProtocolMessage).IsAssignableFrom(type))
            {
                string kind = ((IProtocolMessage)RuntimeHelpers.GetUninitializedObject(type)).MessageKind;
                rows.Add($"kind {kind} {type.Name}");
            }

            HashSet<string> taken = new(
                type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.Name!), StringComparer.OrdinalIgnoreCase);
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetIndexParameters().Length > 0
                    || property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always }
                    || (property.SetMethod is not { IsPublic: true } && !taken.Contains(property.Name)))
                {
                    continue;
                }

                rows.Add($"{type.Name}.{property.Name}");
                foreach (Type part in Parts(property.PropertyType).Where(p => p.Assembly == game && !p.IsEnum))
                {
                    foreach (Type next in Concrete(part) ? [part] : types.Where(t => Concrete(t) && part.IsAssignableFrom(t)))
                    {
                        open.Enqueue(next);
                    }
                }
            }
        }

        return [.. rows];
    }

    // Null when the two agree: the same fields, or another protocol number.
    public static string? Judge(int baseNumber, IReadOnlyList<string> baseRows, int number, IReadOnlyList<string> rows)
    {
        string[] changes = [.. rows.Except(baseRows).Select(r => "+" + r), .. baseRows.Except(rows).Select(r => "-" + r)];
        return changes.Length == 0 || number != baseNumber
            ? null
            : $"the messages differ from the base and the protocol number is still {number}: {string.Join(", ", changes)}";
    }

    private static bool Concrete(Type type) => !type.IsAbstract && !type.IsInterface && !type.ContainsGenericParameters;

    // The types a field is made of: itself, or what an array, a list, a map or a nullable holds.
    private static IEnumerable<Type> Parts(Type type)
    {
        if (type.IsArray)
        {
            return Parts(type.GetElementType()!);
        }

        return type.IsGenericType ? type.GetGenericArguments().SelectMany(Parts) : [type];
    }
}
