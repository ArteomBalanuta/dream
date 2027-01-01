using System.Reflection;
using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.NewSkills.Support;

// Not marked, so the gate notices a test class that was lost or named wrongly: a skipped test would not.
public sealed class NewSkillsRosterTests
{
    // The requirements of the new skills that have an acceptance test, written out on purpose.
    private static readonly string[] Ids = """
        R001 R002 R003 R004 R005 R008 R009 R010 R011 R012 R013 R014 R015 R016 R017 R018 R019 R020 R021 R022
        R023 R024 R025 R026 R027 R028 R029 R031 R032 R033 R034 R035 R036 R037 R038 R039 R040 R041 R042 R043
        R044 R045 R046 R047 R048 R049 R050 R051 R052 R053 R054 R055 R056 R057 R058 R059 R060 R061 R062 R063
        R064 R065 R066 R067 R068 R069 R070 R071 R072 R073 R074 R075 R076 R077 R078 R079 R080 R081 R082 R083
        R084 R086 R087 R088 R089 R090 R091 R093 R094 R095 R096 R097 R098 R099 R101 R102 R103 R104 R105 R106
        R107 R108 R109 R110 R111 R112 R113 R114 R115 R117 R118 R119 R120 R121 R122 R123 R129 R130 R131 R132
        R133 R134 R135 R136 R137 R138 R139 R140 R141 R142
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // The folder's own namespace: the helpers stand below it.
    private static readonly string Namespace = typeof(NewSkillsAcceptanceFactAttribute).Namespace!;

    private static readonly string Folder = Path.Combine(RepoRoot.Find(), "dream.Tests", "Acceptance", "NewSkills");

    // What only one test class at a time may use.
    private static readonly string[] Exclusive = [nameof(Stage), "HiddenGlContext", nameof(ChangedContent)];

    [Fact]
    public void Every_Requirement_Has_Its_Tests_And_No_Other_Id_Is_Marked()
    {
        string[] marked = [.. Classes()
            .SelectMany(Tests)
            .SelectMany(method => TraitHelper.GetTraits(method))
            .Where(trait => trait.Key == NewSkillsAcceptanceFactAttribute.TraitName)
            .Select(trait => trait.Value)
            .Distinct()
            .Order()];

        Assert.Equal(130, Ids.Length);
        Assert.Equal(Ids, marked);
    }

    [Fact]
    public void Each_Class_Is_Named_After_Its_Id_And_Holds_Only_Tests_Of_It()
    {
        var wrong = new List<string>();
        foreach (Type type in RequirementClasses())
        {
            string id = type.Name.Split('_')[0];
            foreach (MethodInfo test in Tests(type))
            {
                if (test.GetCustomAttribute<FactAttribute>() is not NewSkillsAcceptanceFactAttribute mark || mark.RequirementId != id)
                {
                    wrong.Add($"{type.Name}.{test.Name} is not marked as a test of {id}");
                }
            }

            string file = Path.Combine(Folder, type.Name + ".cs");
            if (!File.Exists(file) || !Regex.IsMatch(Code(file), $@"\bclass {type.Name}\b"))
            {
                wrong.Add($"{type.Name} does not stand in a file of its name");
            }
        }

        Assert.Empty(wrong);
    }

    // The scene, the hidden context and the content of the process may only be used by one test class at a time.
    [Fact]
    public void Classes_That_Can_Start_The_Scene_Or_Change_The_Content_Are_In_The_Render_Collection()
    {
        var wrong = new List<string>();
        foreach (Type type in RequirementClasses())
        {
            string source = Path.Combine(Folder, type.Name + ".cs");
            bool collected = type.GetCustomAttributesData().Any(attribute =>
                attribute.AttributeType == typeof(CollectionAttribute)
                && (string?)attribute.ConstructorArguments[0].Value == RenderThreadAffinityCollection.Name);
            if (!collected && File.Exists(source) && Names(Code(source), ExclusiveNames(Code(source))))
            {
                wrong.Add(type.Name);
            }
        }

        Assert.Empty(wrong);
    }

    // The names that mean "runs alone" in a test with this code: also every helper type it can see whose file uses one
    // of them itself. A helper that only reads what such a type measured starts nothing.
    private static HashSet<string> ExclusiveNames(string code)
    {
        string support = Path.Combine(Folder, "Support");
        var folders = Regex.Matches(code, $@"(?m)^using {Regex.Escape(Namespace)}\.Support\.(\w+);")
            .Select(match => Path.Combine(support, match.Groups[1].Value))
            .Prepend(support);
        var helpers = folders
            .SelectMany(folder => Directory.GetFiles(folder, "*.cs"))
            .Where(file => Path.GetFileNameWithoutExtension(file) != nameof(NewSkillsRosterTests))
            .Select(Code)
            .ToList();

        var names = new HashSet<string>(Exclusive);
        foreach (string helper in helpers.Where(helper => Names(helper, Exclusive)))
        {
            names.UnionWith(Regex.Matches(helper, @"(?m)^(?:(?:internal|public|sealed|static|readonly|partial|abstract|ref)\s+)*(?:record\s+struct|record\s+class|class|struct|record|enum|interface)\s+([A-Z]\w*)")
                .Select(match => match.Groups[1].Value));
        }

        return names;
    }

    private static IEnumerable<Type> Classes() => typeof(NewSkillsRosterTests).Assembly.GetTypes()
        .Where(type => type.Namespace == Namespace);

    private static IEnumerable<Type> RequirementClasses() => Classes().Where(type => Regex.IsMatch(type.Name, @"^R\d{3}_"));

    private static IEnumerable<MethodInfo> Tests(Type type) => type
        .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
        .Where(method => method.IsDefined(typeof(FactAttribute)));

    // Without comments and text, which may speak of the scene where no code uses it. One pass, so that a // inside a
    // text is not taken for a comment.
    private static string Code(string file) => Regex.Replace(
        File.ReadAllText(file),
        """"
        \"""[\s\S]*?\""" | @"(?:[^"]|"")*" | "(?:\\.|[^"\\\n])*" | '(?:\\.|[^'\\\n])' | //[^\n]*
        """",
        " ",
        RegexOptions.IgnorePatternWhitespace);

    // A helper's type counts where it stands by itself: fighter.Cast(...) does not mean a type named Cast.
    private static bool Names(string code, IEnumerable<string> names) => names.Any(name =>
        Regex.IsMatch(code, Exclusive.Contains(name) ? $@"\b{name}\b" : $@"(?<![.\w]){name}\b"));
}
