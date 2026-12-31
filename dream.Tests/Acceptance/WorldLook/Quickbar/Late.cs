using System.Linq.Expressions;
using System.Reflection;
using Dream.Rendering.LookContracts;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

// Calls the game's code by name when the test runs, so that a changed parameter list turns one test red and does not
// stop the whole test project from compiling. What a call needs beyond the given arguments comes from the things this
// object holds, then from the parameter's default, then from the contracts. Every miss is an assertion that names the
// requirement.
internal sealed class Late(string id, params object[] things)
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly List<object> _things = [.. things];

    public string Id { get; } = id;

    // The arguments of the last call, with what it wrote into its out parameters.
    public object?[] LastArguments { get; private set; } = [];

    public Late With(params object[] more) => new(Id, [.. more, .. _things]);

    // A type of the game by its simple name; null when there is none.
    public static Type? Find(string name) =>
        Array.Find(typeof(LookSettings).Assembly.GetTypes(), type => type.Name == name);

    public Type Type(string name)
    {
        Type? type = Find(name);
        Assert.True(type != null, $"{Id}: the game has no type {name}");
        return type!;
    }

    public object Make(Type type, params object?[] arguments)
    {
        ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        foreach (ConstructorInfo constructor in constructors.OrderByDescending(c => c.IsPublic).ThenByDescending(c => c.GetParameters().Length))
        {
            if (TryFill(constructor.GetParameters(), arguments, out object?[] filled, out _))
            {
                return Guard(type.Name, () => constructor.Invoke(filled))!;
            }
        }

        if (type.IsValueType && arguments.Length == 0)
        {
            return Activator.CreateInstance(type)!;
        }

        throw Fail($"{type.Name} cannot be created with what this test has");
    }

    // target is an object, or a Type for a static member.
    public object? Call(object target, string method, params object?[] arguments)
    {
        Type type = target as Type ?? target.GetType();
        MethodInfo[] named = [.. Methods(type).Where(m => m.Name == method)];
        Assert.True(named.Length > 0, $"{Id}: {type.Name} has no method {method}");
        string missing = "";
        foreach (MethodInfo candidate in named.OrderBy(m => m.GetParameters().Length))
        {
            ParameterInfo[] parameters = candidate.GetParameters();
            if (!TryFill(parameters, arguments, out object?[] filled, out missing))
            {
                continue;
            }

            object? instance = candidate.IsStatic ? null : target;
            LastArguments = filled;
            return Guard($"{type.Name}.{method}", () => parameters.Any(p => p.ParameterType.IsByRefLike)
                ? InvokeWithSpans(candidate, instance, filled)
                : candidate.Invoke(instance, filled));
        }

        throw Fail($"{type.Name}.{method} cannot be called: {missing}");
    }

    // A field or property of any visibility.
    public object? Get(object target, string member)
    {
        Type type = target as Type ?? target.GetType();
        object? instance = target is Type ? null : target;
        for (Type? t = type; t != null; t = t.BaseType)
        {
            if (t.GetField(member, Any) is { } field)
            {
                return field.GetValue(instance);
            }

            if (t.GetProperty(member, Any) is { } property)
            {
                return Guard($"{type.Name}.{member}", () => property.GetValue(instance));
            }
        }

        throw Fail($"{type.Name} has no member {member}");
    }

    public T Get<T>(object target, string member)
    {
        object? value = Get(target, member);
        Assert.True(value is T, $"{Id}: {member} is {value?.GetType().Name ?? "null"}, not {typeof(T).Name}");
        return (T)value!;
    }

    public void Set(object target, string member, object? value)
    {
        Type type = target as Type ?? target.GetType();
        object? instance = target is Type ? null : target;
        for (Type? t = type; t != null; t = t.BaseType)
        {
            if (t.GetField(member, Any) is { } field)
            {
                field.SetValue(instance, value);
                return;
            }

            if (t.GetProperty(member, Any) is { CanWrite: true } property)
            {
                property.SetValue(instance, value);
                return;
            }
        }

        throw Fail($"{type.Name} has no member {member} that can be set");
    }

    // An object that answers every member of an interface with a default and reports the calls.
    public static object StandIn(Type type, Action<MethodInfo, object?[]>? onCall = null)
    {
        object proxy = typeof(DispatchProxy).GetMethods()
            .Single(m => m.Name == nameof(DispatchProxy.Create) && m.GetGenericArguments().Length == 2)
            .MakeGenericMethod(type, typeof(Recorder)).Invoke(null, null)!;
        ((Recorder)proxy).OnCall = onCall;
        return proxy;
    }

    private static IEnumerable<MethodInfo> Methods(Type type)
    {
        for (Type? t = type; t != null; t = t.BaseType)
        {
            foreach (MethodInfo method in t.GetMethods(Any | BindingFlags.DeclaredOnly))
            {
                yield return method;
            }
        }
    }

    private bool TryFill(ParameterInfo[] parameters, object?[] arguments, out object?[] filled, out string missing)
    {
        filled = new object?[parameters.Length];
        missing = "";
        List<object?> given = [.. arguments];
        List<int> open = [];
        for (int i = 0; i < parameters.Length; i++)
        {
            Type wanted = Bare(parameters[i].ParameterType);
            int match = parameters[i].IsOut ? -1 : given.FindIndex(a => a != null && Fits(a, wanted));
            if (match < 0)
            {
                open.Add(i);
                continue;
            }

            filled[i] = given[match];
            given.RemoveAt(match);
        }

        if (given.Count > 0)
        {
            missing = $"it takes no {given[0]?.GetType().Name ?? "null"}";
            return false;
        }

        foreach (int i in open)
        {
            ParameterInfo parameter = parameters[i];
            Type wanted = Bare(parameter.ParameterType);
            if (parameter.IsOut)
            {
                continue;
            }

            object? found = _things.Find(thing => !IsPlain(thing.GetType()) && Fits(thing, wanted));
            if (found != null)
            {
                filled[i] = found;
            }
            else if (parameter.HasDefaultValue)
            {
                filled[i] = parameter.DefaultValue ?? (wanted.IsValueType ? Activator.CreateInstance(wanted) : null);
            }
            else if (FromContracts(wanted) is { } contract)
            {
                filled[i] = contract;
            }
            else if (wanted.IsInterface && wanted.Namespace?.StartsWith("Dream", StringComparison.Ordinal) == true)
            {
                filled[i] = StandIn(wanted);
            }
            else
            {
                missing = $"nothing here for its parameter {parameter.Name} ({wanted.Name})";
                return false;
            }
        }

        return true;
    }

    private static object? FromContracts(Type type) =>
        type == typeof(LookSettings) ? LookSettings.Current
        : type == typeof(DayLook) ? DayLook.At(0.5f)
        : type == typeof(CombatFocus) ? CombatFocus.None
        : type == typeof(ScreenKick) ? new ScreenKick()
        : type == typeof(ContactShades) ? new ContactShades()
        : null;

    private static Type Bare(Type type) => type.IsByRef ? type.GetElementType()! : type;

    // A number or text says nothing about what it is for, so it is never taken from the things held.
    private static bool IsPlain(Type type) => type.IsPrimitive || type == typeof(string);

    private static bool Fits(object value, Type wanted) =>
        wanted.IsInstanceOfType(value)
        || (wanted.IsByRefLike && value is Array && wanted.GetMethod("op_Implicit", [value.GetType()]) != null);

    // Reflection cannot box a span, so the call is compiled and the array turned into the span inside it.
    private static object? InvokeWithSpans(MethodInfo method, object? instance, object?[] filled)
    {
        IEnumerable<Expression> arguments = method.GetParameters().Select((parameter, i) =>
        {
            Type wanted = Bare(parameter.ParameterType);
            return wanted.IsByRefLike
                ? (Expression)Expression.Call(wanted.GetMethod("op_Implicit", [filled[i]!.GetType()])!, Expression.Constant(filled[i]))
                : Expression.Constant(filled[i], wanted);
        });
        Expression call = Expression.Call(instance == null ? null : Expression.Constant(instance), method, arguments);
        Expression body = method.ReturnType == typeof(void)
            ? Expression.Block(call, Expression.Constant(null))
            : Expression.Convert(call, typeof(object));
        return Expression.Lambda<Func<object?>>(body).Compile()();
    }

    private object? Guard(string what, Func<object?> call)
    {
        try
        {
            return call();
        }
        catch (TargetInvocationException ex)
        {
            throw Fail($"{what} threw {ex.InnerException}");
        }
    }

    private Xunit.Sdk.XunitException Fail(string message) => new($"{Id}: {message}");

    public class Recorder : DispatchProxy
    {
        internal Action<MethodInfo, object?[]>? OnCall { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            OnCall?.Invoke(method!, arguments ?? []);
            Type result = method!.ReturnType;
            return result.IsValueType && result != typeof(void) ? Activator.CreateInstance(result) : null;
        }
    }
}
