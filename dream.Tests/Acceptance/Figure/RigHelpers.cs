using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Figure;

internal sealed record RigSkeleton(IReadOnlyList<string> Names, IReadOnlyList<int> Parents, IReadOnlyList<Vector3> Rest);

/// <summary>Measures of a skeleton, a socket frame and the joint palette of a shader.</summary>
internal static class RigMeasure
{
    /// <summary>The contract and the code give positions and axes to at most four or seven decimals.</summary>
    internal const float SameValue = 1e-3f;

    private const int MaxLines = 20;

    internal static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (Directory.Exists(Path.Combine(folder.FullName, "tools", "ui-assets", "contracts")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("no folder above the test output holds tools/ui-assets/contracts");
    }

    /// <summary>Fails with every problem of the requirement at once, at most <see cref="MaxLines"/> lines.</summary>
    internal static void Refuse(string requirement, IReadOnlyCollection<string> problems) =>
        Xunit.Assert.True(
            problems.Count == 0,
            $"{requirement}: {problems.Count} problem(s)\n{string.Join("\n", problems.Take(MaxLines))}");

    internal static bool Near(Vector3 a, Vector3 b) => (a - b).Length <= SameValue;

    internal static Vector3 Vector(JsonElement array) =>
        new(array[0].GetSingle(), array[1].GetSingle(), array[2].GetSingle());

    /// <summary>The joints of a document shaped like <c>human_rig.json</c>; a parent no joint has is -2.</summary>
    internal static RigSkeleton Read(JsonElement rig)
    {
        var joints = rig.GetProperty("joints").EnumerateArray().ToArray();
        var names = joints.Select(joint => joint.GetProperty("name").GetString()!).ToList();
        var parents = joints
            .Select(joint => joint.GetProperty("parent").GetString() is { } parent
                ? names.IndexOf(parent) is int index && index >= 0 ? index : -2
                : -1)
            .ToList();
        return new RigSkeleton(names, parents, joints.Select(joint => Vector(joint.GetProperty("at"))).ToList());
    }

    internal static List<string> Differences(RigSkeleton code, RigSkeleton contract)
    {
        var problems = new List<string>();
        if (code.Names.Count != contract.Names.Count || code.Parents.Count != contract.Names.Count ||
            code.Rest.Count != contract.Names.Count)
        {
            problems.Add(
                $"code has {code.Names.Count} names, {code.Parents.Count} parents, {code.Rest.Count} rest positions; " +
                $"the contract has {contract.Names.Count} joints");
            return problems;
        }

        for (int i = 0; i < code.Names.Count; i++)
        {
            if (code.Names[i] != contract.Names[i])
            {
                problems.Add($"joint {i}: code '{code.Names[i]}', contract '{contract.Names[i]}'");
            }

            if (code.Parents[i] != contract.Parents[i])
            {
                problems.Add($"joint {contract.Names[i]}: parent {code.Parents[i]} in code, {contract.Parents[i]} in contract");
            }

            if (!Near(code.Rest[i], contract.Rest[i]))
            {
                problems.Add($"joint {contract.Names[i]}: rest {code.Rest[i]} in code, {contract.Rest[i]} in contract");
            }
        }

        return problems;
    }

    /// <summary>One root first, and every other joint after its parent.</summary>
    internal static List<string> ParentsNotFirst(RigSkeleton rig) =>
        Enumerable.Range(0, rig.Names.Count)
            .Where(i => i == 0 ? rig.Parents[i] != -1 : rig.Parents[i] < 0 || rig.Parents[i] >= i)
            .Select(i => $"joint {rig.Names[i]} ({i}) has parent {rig.Parents[i]}, which does not come before it")
            .ToList();

    internal static List<string> Repeated(IReadOnlyList<string> names) =>
        names.GroupBy(name => name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => $"'{group.Key}' names {group.Count()} joints")
            .ToList();

    /// <summary>A joint whose name ends in -l needs the same name ending in -r, and the other way round.</summary>
    internal static List<string> Unpaired(IReadOnlyList<string> names)
    {
        var known = names.ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (string name in names)
        {
            string? mirror = name.EndsWith("-l", StringComparison.Ordinal) ? name[..^1] + "r"
                : name.EndsWith("-r", StringComparison.Ordinal) ? name[..^1] + "l"
                : null;
            if (mirror != null && !known.Contains(mirror))
            {
                problems.Add($"'{name}' has no mirror '{mirror}'");
            }
        }

        return problems;
    }

    /// <summary>
    /// What is wrong with a chain given as joint then the joint it hangs below, such as head below neck: a joint that
    /// is missing, or one that does not have the other among its ancestors.
    /// </summary>
    internal static List<string> NotHanging(RigSkeleton rig, IEnumerable<(string Joint, string Below)> wanted)
    {
        var problems = new List<string>();
        var names = rig.Names.ToList();
        foreach (var (joint, below) in wanted)
        {
            int index = names.IndexOf(joint);
            if (index < 0)
            {
                problems.Add($"no joint '{joint}'");
                continue;
            }

            // Bounded, so that a loop of parents ends.
            bool found = false;
            for (int step = 0, at = rig.Parents[index]; step < names.Count && at >= 0 && at < names.Count; step++, at = rig.Parents[at])
            {
                found |= names[at] == below;
            }

            if (!found)
            {
                problems.Add($"'{joint}' does not hang below '{below}'");
            }
        }

        return problems;
    }

    /// <summary>Why a socket frame (row vectors, axes in the first three rows) scales, shears or mirrors; null if not.</summary>
    internal static string? FrameFault(Matrix4 frame)
    {
        Vector3 x = frame.Row0.Xyz, y = frame.Row1.Xyz, z = frame.Row2.Xyz;
        if (MathF.Abs(x.Length - 1f) > SameValue || MathF.Abs(y.Length - 1f) > SameValue || MathF.Abs(z.Length - 1f) > SameValue)
        {
            return $"scaled: its axes are {x.Length:0.####}, {y.Length:0.####} and {z.Length:0.####} long";
        }

        if (MathF.Abs(Vector3.Dot(x, y)) > SameValue || MathF.Abs(Vector3.Dot(y, z)) > SameValue ||
            MathF.Abs(Vector3.Dot(z, x)) > SameValue)
        {
            return "sheared: its axes are not at right angles";
        }

        return Vector3.Dot(Vector3.Cross(x, y), z) > 0f ? null : "a reflection";
    }

    /// <summary>The number of joint matrices a vertex shader declares, or null.</summary>
    internal static int? PaletteSize(string shader)
    {
        Match found = Regex.Match(shader, @"^\s*uniform\s+mat4\s+jointMatrices\[(\d+)\]\s*;", RegexOptions.Multiline);
        return found.Success ? int.Parse(found.Groups[1].Value) : null;
    }
}

/// <summary>The members of a type written as text, so that a test names a signature without naming its types.</summary>
internal static class RigSignatures
{
    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void", [typeof(bool)] = "bool", [typeof(int)] = "int", [typeof(uint)] = "uint",
        [typeof(float)] = "float", [typeof(string)] = "string",
    };

    /// <summary>Constructors, methods, readable properties and interfaces; members that are internal say so.</summary>
    internal static HashSet<string> Of(Type type)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (Type implemented in type.GetInterfaces())
        {
            found.Add($"implements {Name(implemented)}");
        }

        foreach (ConstructorInfo constructor in type.GetConstructors(all))
        {
            if (Access(constructor) is { } access)
            {
                found.Add($"{access}constructor({Parameters(constructor)})");
            }
        }

        foreach (MethodInfo method in type.GetMethods(all).Where(method => !method.IsSpecialName))
        {
            if (Access(method) is { } access)
            {
                found.Add($"{access}{Name(method.ReturnType)} {method.Name}({Parameters(method)})");
            }
        }

        foreach (PropertyInfo property in type.GetProperties(all))
        {
            if (property.GetGetMethod(nonPublic: true) is { } getter && Access(getter) is { } access)
            {
                found.Add($"{access}{Name(property.PropertyType)} {property.Name}");
            }
        }

        return found;
    }

    internal static List<string> Missing(Type type, IEnumerable<string> wanted)
    {
        var found = Of(type);
        return wanted.Where(member => !found.Contains(member))
            .Select(member => $"{type.Name} lacks '{member}'")
            .ToList();
    }

    // Null: a private or protected member, which is no part of a seam.
    private static string? Access(MethodBase member) =>
        (member.IsStatic ? "static " : string.Empty) is var still && member.IsPublic ? still
        : member.IsAssembly ? "internal " + still
        : null;

    private static string Parameters(MethodBase method) =>
        string.Join(", ", method.GetParameters().Select(parameter =>
        {
            Type type = parameter.ParameterType;
            if (!type.IsByRef)
            {
                return Name(type);
            }

            string way = parameter.IsOut ? "out" : parameter.IsIn ? "in" : "ref";
            return $"{way} {Name(type.GetElementType()!)}";
        }));

    private static string Name(Type type)
    {
        if (Keywords.TryGetValue(type, out string? keyword))
        {
            return keyword;
        }

        if (Nullable.GetUnderlyingType(type) is { } value)
        {
            return Name(value) + "?";
        }

        return type.IsGenericType
            ? $"{type.Name[..type.Name.IndexOf('`')]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
            : type.Name;
    }
}
