using System.Text.Json;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

public sealed class BodyFormContractTests
{
    private const double CrownHeight = 2.6805;
    private const double HeelZ = -0.10;
    private const double ToeTipZ = 0.22;
    private const double Reach = 0.002;

    private static readonly string[] PartNames =
    [
        "torso", "neck", "head", "shoulder-l", "upperarm-l", "forearm-l", "hand-l", "thigh-l", "shin-l", "foot-l",
    ];

    [Fact]
    public void Form_has_the_ten_parts_with_complete_rings()
    {
        using JsonDocument form = Load("body_form.json");
        JsonElement root = form.RootElement;

        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal(1, root.GetProperty("rig").GetInt32());
        Assert.Equal(24, root.GetProperty("samples").GetInt32());
        Assert.Equal(
            PartNames.Order(StringComparer.Ordinal),
            Items(root, "parts").Select(part => Text(part, "name")).Order(StringComparer.Ordinal));
        foreach (JsonElement part in Items(root, "parts"))
        {
            string name = Text(part, "name");
            JsonElement[] rings = Items(part, "rings");
            Assert.InRange(rings.Length, 2, 14);
            Assert.True(Distance(Vector(part, "from"), Vector(part, "to")) > 0.01, name);
            Assert.All(rings.Zip(rings.Skip(1)), pair => Assert.True(Number(pair.First, "t") < Number(pair.Second, "t"), name));
            foreach (JsonElement ring in rings)
            {
                double[] u = Vector(ring, "u");
                double[] v = Vector(ring, "v");
                Assert.InRange(Length(u), 0.999, 1.001);
                Assert.InRange(Length(v), 0.999, 1.001);
                Assert.InRange(u[0] * v[0] + u[1] * v[1] + u[2] * v[2], -0.001, 0.001);
                Assert.Equal(24, Items(ring, "r").Length);
                Assert.All(Items(ring, "r"), radius => Assert.InRange(radius.GetDouble(), 0.0, 0.5));
                Assert.Equal(24, Items(ring, "weights").Length);
            }
        }
    }

    [Fact]
    public void Weights_name_at_most_four_body_joints_and_add_up_to_one()
    {
        using JsonDocument form = Load("body_form.json");
        using JsonDocument rig = Load("human_rig.json");
        HashSet<string> body = Items(rig.RootElement, "joints")
            .Where(joint => Text(joint, "kind") != "cloth")
            .Select(joint => Text(joint, "name"))
            .ToHashSet(StringComparer.Ordinal);

        foreach (JsonElement part in Items(form.RootElement, "parts"))
        {
            foreach (JsonElement sample in Items(part, "rings").SelectMany(ring => Items(ring, "weights")))
            {
                JsonElement[] pairs = sample.EnumerateArray().ToArray();
                Assert.InRange(pairs.Length, 1, 4);
                Assert.All(pairs, pair => Assert.Contains(pair[0].GetString()!, body));
                Assert.All(pairs, pair => Assert.InRange(pair[1].GetDouble(), 0.0, 1.000001));
                Assert.Equal(pairs.Length, pairs.Select(pair => pair[0].GetString()).Distinct().Count());
                Assert.InRange(pairs.Sum(pair => pair[1].GetDouble()), 0.99999, 1.00001);
            }
        }
    }

    [Fact]
    public void Crown_heel_and_toe_tip_stand_where_the_figure_needs_them()
    {
        using JsonDocument form = Load("body_form.json");
        double[][] all = Items(form.RootElement, "parts").SelectMany(Points).ToArray();
        double[][] head = Points(Part(form, "head")).ToArray();
        double[][] foot = Points(Part(form, "foot-l")).ToArray();

        Assert.InRange(head.Max(point => point[1]), CrownHeight - Reach, CrownHeight + Reach);
        Assert.InRange(all.Max(point => point[1]), CrownHeight - Reach, CrownHeight + Reach);
        Assert.InRange(all.Min(point => point[1]), -Reach, Reach);
        Assert.InRange(foot.Min(point => point[2]), HeelZ - Reach, HeelZ + Reach);
        Assert.InRange(foot.Max(point => point[2]), ToeTipZ - Reach, ToeTipZ + Reach);
    }

    [Fact]
    public void Tolerance_names_the_creases_and_the_fine_features_with_their_limits()
    {
        using JsonDocument form = Load("body_form.json");
        JsonElement tolerance = form.RootElement.GetProperty("tolerance");
        JsonElement[] places = Items(tolerance, "places");
        HashSet<string> parts = Items(form.RootElement, "parts").Select(part => Text(part, "name")).ToHashSet();

        Assert.Equal(0.004, Number(tolerance, "limit"), 6);
        Assert.All(places, place => Assert.Contains(Text(place, "part"), parts));
        Assert.All(places, place => Assert.InRange(Number(place, "radius"), 0.005, 0.12));
        Assert.All(places, place => Assert.InRange(Vector(place, "at")[0], 0.0, 0.6));
        foreach (string crease in new[] { "armpit", "crotch", "neck" })
        {
            Assert.Contains(places, place => Text(place, "name") == crease);
            Assert.All(places.Where(place => Text(place, "name") == crease), place => Assert.Equal(0.010, Number(place, "limit"), 6));
        }

        foreach (string feature in new[] { "nose", "ears", "thumb", "finger ridges" })
        {
            Assert.Contains(places, place => Text(place, "name") == feature);
            Assert.All(places.Where(place => Text(place, "name") == feature), place => Assert.InRange(Number(place, "limit"), 0.012, 0.016));
        }

        Assert.Contains(places, place => Text(place, "name") == "torso");
        Assert.All(places.Where(place => Text(place, "name") == "torso"), place => Assert.Equal(0.0045, Number(place, "limit"), 6));
        Assert.Equal(8, places.Select(place => Text(place, "name")).Distinct().Count());
    }

    [Fact]
    public void Torso_neck_and_head_are_the_same_on_both_sides()
    {
        using JsonDocument form = Load("body_form.json");

        foreach (string name in new[] { "torso", "neck", "head" })
        {
            foreach (JsonElement ring in Items(Part(form, name), "rings"))
            {
                double[] radii = Items(ring, "r").Select(radius => radius.GetDouble()).ToArray();
                Assert.Equal(0.0, Vector(ring, "centre")[0], 6);
                Assert.Equal([1.0, 0.0, 0.0], Vector(ring, "u"));
                Assert.All(Enumerable.Range(0, 24), sample => Assert.Equal(radii[sample], radii[(36 - sample) % 24], 6));
            }
        }
    }

    [Fact]
    public void Rig_lists_parents_first_names_once_and_mirrors_the_left_side()
    {
        using JsonDocument rig = Load("human_rig.json");
        JsonElement root = rig.RootElement;
        JsonElement[] joints = Items(root, "joints");
        string[] names = joints.Select(joint => Text(joint, "name")).ToArray();

        Assert.Equal(58, names.Length);
        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        for (int index = 1; index < joints.Length; index++)
        {
            Assert.InRange(Array.IndexOf(names, Text(joints[index], "parent")), 0, index - 1);
        }

        foreach (JsonElement left in joints.Where(joint => Text(joint, "name").EndsWith("-l", StringComparison.Ordinal)))
        {
            JsonElement right = joints[Array.IndexOf(names, Mirror(Text(left, "name")))];
            Assert.Equal(Mirror(Text(left, "parent")), Text(right, "parent"));
            double[] at = Vector(left, "at");
            Assert.Equal([-at[0], at[1], at[2]], Vector(right, "at"));
        }

        Assert.Equal(24, joints.Count(joint => Text(joint, "kind") == "body"));
        Assert.Equal(10, joints.Count(joint => Text(joint, "kind") == "half"));
        Assert.Equal(24, joints.Count(joint => Text(joint, "kind") == "cloth"));
        Assert.Equal(["wrist-half-l", "wrist-half-r"], names[56..]);
        foreach (JsonElement half in Items(root, "halves"))
        {
            JsonElement joint = joints[Array.IndexOf(names, Text(half, "joint"))];
            JsonElement followed = joints[Array.IndexOf(names, Text(half, "follows"))];
            Assert.Equal(Text(followed, "parent"), Text(joint, "parent"));
            Assert.Equal(Vector(followed, "at"), Vector(joint, "at"));
        }

        Assert.Equal(10, Items(root, "halves").Length);
        Assert.Equal(16, Items(root, "sockets").Length);
        Assert.Equal(26, Items(root, "regions").Length);
        Assert.Equal(Items(root, "sockets").Length, Items(root, "sockets").Select(socket => Text(socket, "name")).Distinct().Count());
    }

    private static string Mirror(string name) =>
        name.EndsWith("-l", StringComparison.Ordinal) ? name[..^2] + "-r" : name;

    private static JsonElement Part(JsonDocument form, string name) =>
        Items(form.RootElement, "parts").Single(part => Text(part, "name") == name);

    private static IEnumerable<double[]> Points(JsonElement part)
    {
        foreach (JsonElement ring in Items(part, "rings"))
        {
            double[] centre = Vector(ring, "centre");
            double[] u = Vector(ring, "u");
            double[] v = Vector(ring, "v");
            JsonElement[] radii = Items(ring, "r");
            for (int sample = 0; sample < radii.Length; sample++)
            {
                double angle = 2.0 * Math.PI * sample / radii.Length;
                double radius = radii[sample].GetDouble();
                yield return Enumerable.Range(0, 3)
                    .Select(axis => centre[axis] + radius * (Math.Cos(angle) * u[axis] + Math.Sin(angle) * v[axis]))
                    .ToArray();
            }
        }
    }

    private static JsonDocument Load(string file)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "dream", "dream.csproj")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tools", "ui-assets", "contracts", file)));
    }

    private static JsonElement[] Items(JsonElement owner, string name) => owner.GetProperty(name).EnumerateArray().ToArray();

    private static string Text(JsonElement owner, string name) => owner.GetProperty(name).GetString() ?? string.Empty;

    private static double Number(JsonElement owner, string name) => owner.GetProperty(name).GetDouble();

    private static double[] Vector(JsonElement owner, string name)
    {
        double[] values = Items(owner, name).Select(item => item.GetDouble()).ToArray();
        Assert.Equal(3, values.Length);
        return values;
    }

    private static double Length(double[] vector) => Math.Sqrt(vector.Sum(value => value * value));

    private static double Distance(double[] first, double[] second) =>
        Length([first[0] - second[0], first[1] - second[1], first[2] - second[2]]);
}
