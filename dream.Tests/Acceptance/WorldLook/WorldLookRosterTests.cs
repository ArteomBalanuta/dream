using System.Reflection;
using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance.WorldLook;

// Not marked, so the gate notices a test class that was lost or named wrongly: a skipped test would not.
public sealed class WorldLookRosterTests
{
    // The requirements of the world look that have an acceptance test, written out on purpose.
    private static readonly string[] Ids = """
        R003 R004 R007 R008 R009 R010 R011 R012 R013 R014 R015 R016 R017 R018 R019 R020 R021 R022 R023 R024
        R025 R026 R027 R028 R029 R030 R031 R032 R033 R034 R035 R036 R037 R038 R039 R040 R041 R042 R043 R044
        R045 R046 R047 R048 R049 R050 R051 R052 R053 R054 R055 R056 R057 R058 R059 R060 R061 R063 R064 R065
        R066 R067 R068 R069 R070 R071 R072 R073 R074 R075 R076 R077 R078 R079 R080 R081 R082 R083 R084 R085
        R086 R087 R088 R089 R090 R091 R092 R093 R094 R095 R096 R097 R098 R099 R100 R101 R102 R103 R104 R105
        R106 R107 R108 R109 R110 R111 R112 R113 R114 R115 R116 R117 R118 R119 R120 R121 R122 R123 R124 R125
        R126 R127 R128 R129 R130 R131 R132 R133 R134 R135 R136 R137 R138 R139 R140 R141 R147 R148 R149 R150
        R151 R152 R153
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // R000 marks the test of the marker itself.
    private const string NoRequirement = "R000";

    private static readonly string Folder = Path.Combine(RepoRoot.Find(), "dream.Tests", "Acceptance", "WorldLook");

    [Fact]
    public void Every_Requirement_Has_Its_Tests_And_No_Other_Id_Is_Marked()
    {
        string[] marked = [.. Classes()
            .SelectMany(Tests)
            .SelectMany(method => TraitHelper.GetTraits(method))
            .Where(trait => trait.Key == WorldLookFactAttribute.TraitName && trait.Value != NoRequirement)
            .Select(trait => trait.Value)
            .Distinct()
            .Order()];

        Assert.Equal(143, Ids.Length);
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
                if (test.GetCustomAttribute<FactAttribute>() is not WorldLookFactAttribute mark || mark.RequirementId != id)
                {
                    wrong.Add($"{type.Name}.{test.Name} is not marked as a test of {id}");
                }
            }

            string file = Path.Combine(FolderOf(type), type.Name + ".cs");
            if (!File.Exists(file) || !Regex.IsMatch(Code(file), $@"\bclass {type.Name}\b"))
            {
                wrong.Add($"{type.Name} does not stand in a file of its name");
            }
        }

        Assert.Empty(wrong);
    }

    // The scene and the hidden context may only be used by one test class at a time.
    [Fact]
    public void Classes_That_Can_Start_The_Scene_Are_In_The_Render_Collection()
    {
        var wrong = new List<string>();
        foreach (Type type in RequirementClasses())
        {
            var names = new List<string> { nameof(Stage), "HiddenGlContext" };
            foreach (string helper in Directory.GetFiles(FolderOf(type), "*.cs"))
            {
                string code = Code(helper);
                if (!Path.GetFileName(helper).StartsWith('R') && Names(code, names.Take(2)))
                {
                    names.AddRange(Regex.Matches(code, @"(?m)^(?:(?:internal|public|sealed|static|readonly|partial)\s+)*(?:class|struct|record|enum|interface)\s+([A-Z]\w*)")
                        .Select(match => match.Groups[1].Value));
                }
            }

            string source = Path.Combine(FolderOf(type), type.Name + ".cs");
            bool collected = type.GetCustomAttributesData().Any(attribute =>
                attribute.AttributeType == typeof(CollectionAttribute)
                && (string?)attribute.ConstructorArguments[0].Value == RenderThreadAffinityCollection.Name);
            if (File.Exists(source) && Names(Code(source), names) && !collected)
            {
                wrong.Add(type.Name);
            }
        }

        Assert.Empty(wrong);
    }

    private static IEnumerable<Type> Classes() => typeof(WorldLookRosterTests).Assembly.GetTypes()
        .Where(type => type.Namespace?.StartsWith(typeof(WorldLookRosterTests).Namespace!, StringComparison.Ordinal) == true);

    private static IEnumerable<Type> RequirementClasses() => Classes().Where(type => Regex.IsMatch(type.Name, @"^R\d{3}_"));

    private static IEnumerable<MethodInfo> Tests(Type type) => type
        .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
        .Where(method => method.IsDefined(typeof(FactAttribute)));

    // A class of the folder Sun is in the namespace ...WorldLook.Sun.
    private static string FolderOf(Type type) => Path.Combine(Folder, type.Namespace!.Split('.')[^1]);

    // Without line comments, which may speak of the scene where no code uses it.
    private static string Code(string file) => Regex.Replace(File.ReadAllText(file), "(?m)//.*$", string.Empty);

    private static bool Names(string code, IEnumerable<string> names) =>
        names.Any(name => Regex.IsMatch(code, $@"\b{name}\b"));
}
