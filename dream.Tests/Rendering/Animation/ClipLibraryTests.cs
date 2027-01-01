using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dream.Assets;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Tests.Acceptance.Motion.Stances;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ClipLoading;

public sealed class ClipLibraryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dream-clips-").FullName;
    private readonly List<string> _log = [];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static HumanClipLibrary Wait(HumanClipLibrary library)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (library.Pending > 0)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"{library.Pending} clips are still loading");
            Thread.Sleep(2);
        }

        return library;
    }

    private HumanClipLibrary Load() => Wait(new HumanClipLibrary(_folder, _log.Add));

    private static MadeUpClip Idle(string name = "idle", string? fallback = null)
    {
        JsonObject meta = MadeUpClip.Facts("loop");
        if (fallback is not null)
        {
            meta["fallback"] = fallback;
        }

        return new MadeUpClip(name, 1f, 5, meta).Turn(HumanJoints.Spine1, Quaternion.Identity);
    }

    private static MadeUpClip Walk(string name = "forward-walk") => new MadeUpClip(name, 1f, 5, MadeUpClip.Facts(
        "loop",
        "body",
        ("speed", .64),
        ("direction", 0),
        ("contacts", new JsonObject
        {
            ["left"] = new JsonArray(new JsonArray(0, .625)),
            ["right"] = new JsonArray(new JsonArray(.5, 1.125)),
        }),
        ("fallback", "idle"))).Turn(HumanJoints.Spine1, Quaternion.Identity);

    private static float Degrees(Quaternion a, Quaternion b) => MathHelper.RadiansToDegrees(
        2f * MathF.Acos(Math.Min(MathF.Abs(Vector3.Dot(a.Xyz, b.Xyz) + (a.W * b.W)), 1f)));

    private static Quaternion[] Turns(HumanClipLibrary library, int clip, float seconds, out Vector3 pelvis)
    {
        Quaternion[] turns = new Quaternion[HumanJoints.Count];
        library.Sample(clip, seconds, turns, out pelvis);
        return turns;
    }

    [Fact]
    public void AGoodFileIsFoundByItsNameWithItsFacts()
    {
        Walk().Write(_folder);
        Idle().Write(_folder);

        HumanClipLibrary library = Load();

        int walk = library.Find("forward-walk");
        int idle = library.Find("idle");
        Assert.True(walk >= 0 && idle >= 0 && walk != idle, $"walk {walk}, idle {idle}");
        Assert.Equal("forward-walk", library.NameOf(walk));
        Assert.Equal(1f, library.Length(walk), 5);
        Assert.Equal(.64f, library.Speed(walk), 5);
        Assert.Equal(0f, library.Speed(idle));
        Assert.True(library.Loops(walk));
        Assert.Empty(_log);
    }

    [Fact]
    public void AKindThatIsNoLoopDoesNotLoop()
    {
        new MadeUpClip("hold-one", 1f, 3, MadeUpClip.Facts("hold", "right-arm")).Turn(HumanJoints.HandR, Quaternion.Identity)
            .Write(_folder);

        HumanClipLibrary library = Load();

        Assert.False(library.Loops(library.Find("hold-one")));
    }

    [Fact]
    public void SamplingBlendsTheKeysAroundATimeAndGivesThePelvisAsAnOffset()
    {
        MadeUpClip clip = new("wave", 1f, 3, MadeUpClip.Facts("once"));
        clip.Turn(HumanJoints.HandL, Quaternion.Identity, MadeUpClip.About(Vector3.UnitX, 40f), MadeUpClip.About(Vector3.UnitX, 60f));
        clip.Pelvis = [Vector3.Zero, new(0f, .1f, .2f), new(0f, .3f, 0f)];
        clip.Write(_folder);

        HumanClipLibrary library = Load();
        int index = library.Find("wave");
        Quaternion[] turns = Turns(library, index, .25f, out Vector3 pelvis);

        Assert.True(Degrees(turns[HumanJoints.IndexOf(HumanJoints.HandL)], MadeUpClip.About(Vector3.UnitX, 20f)) < .05f);
        Assert.Equal(.05f, pelvis.Y, 4);
        Assert.Equal(.1f, pelvis.Z, 4);
        Assert.Equal(Quaternion.Identity, turns[HumanJoints.IndexOf(HumanJoints.Head)]);
    }

    [Theory]
    [InlineData("loop", 1.25f, 20f)]
    [InlineData("loop", -.75f, 20f)]
    [InlineData("once", 1.25f, 0f)]
    [InlineData("once", -.75f, 0f)]
    [InlineData("hold", 7f, 0f)]
    [InlineData("loop", float.NaN, 0f)]
    [InlineData("once", float.PositiveInfinity, 0f)]
    public void ALoopWrapsAndTheRestStopAtTheirEnds(string kind, float seconds, float degrees)
    {
        MadeUpClip clip = new("turn", 1f, 3, MadeUpClip.Facts(kind));
        clip.Turn(HumanJoints.HandL, Quaternion.Identity, MadeUpClip.About(Vector3.UnitX, 40f), Quaternion.Identity);
        clip.Write(_folder);

        HumanClipLibrary library = Load();
        Quaternion got = Turns(library, library.Find("turn"), seconds, out _)[HumanJoints.IndexOf(HumanJoints.HandL)];

        Assert.True(Degrees(got, MadeUpClip.About(Vector3.UnitX, degrees)) < .05f, $"{Degrees(got, Quaternion.Identity)}");
    }

    [Fact]
    public void AClipOfOneKeyStandsStill()
    {
        new MadeUpClip("pose", 0f, 1, MadeUpClip.Facts("hold")).Turn(HumanJoints.HandL, MadeUpClip.About(Vector3.UnitX, 30f))
            .Write(_folder);

        HumanClipLibrary library = Load();
        int pose = library.Find("pose");

        Assert.Equal(0f, library.Length(pose));
        Assert.True(Degrees(Turns(library, pose, 3f, out _)[HumanJoints.IndexOf(HumanJoints.HandL)],
            MadeUpClip.About(Vector3.UnitX, 30f)) < .05f);
    }

    [Theory]
    [InlineData(0, 0f, true)]
    [InlineData(0, .625f, true)]
    [InlineData(0, .7f, false)]
    [InlineData(1, .5f, true)]
    [InlineData(1, .1f, true)]    // past the end of the clip
    [InlineData(1, .3f, false)]
    [InlineData(0, 2.1f, true)]
    [InlineData(0, -.1f, false)]
    [InlineData(0, float.NaN, false)]
    [InlineData(2, 0f, false)]
    [InlineData(-1, 0f, false)]
    public void AFootIsInContactInsideItsStances(int foot, float phase, bool expected)
    {
        Walk().Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(expected, library.InContact(library.Find("forward-walk"), foot, phase));
    }

    [Fact]
    public void AFootThatIsNotNamedIsPlantedExceptInAGaitAndAnEmptyListNeverIs()
    {
        new MadeUpClip("hold-one", 1f, 3, MadeUpClip.Facts(
            "hold", "body", ("contacts", new JsonObject { ["right"] = new JsonArray() })))
            .Turn(HumanJoints.HandR, Quaternion.Identity).Write(_folder);
        Idle().Write(_folder);
        new MadeUpClip("hop", 1f, 3, MadeUpClip.Facts("loop", "body", ("speed", 1), ("direction", 0),
            ("contacts", new JsonObject { ["left"] = new JsonArray(new JsonArray(0, .5)) })))
            .Turn(HumanJoints.HandR, Quaternion.Identity).Write(_folder);

        HumanClipLibrary library = Load();

        Assert.True(library.InContact(library.Find("idle"), 0, .3f));
        Assert.True(library.InContact(library.Find("idle"), 1, .9f));
        Assert.True(library.InContact(library.Find("hold-one"), 0, .5f));
        Assert.False(library.InContact(library.Find("hold-one"), 1, .5f));
        Assert.False(library.InContact(library.Find("hop"), 1, .25f));
    }

    [Fact]
    public void AMirroredClipIsMadeWithLeftAndRightSwapped()
    {
        Quaternion left = MadeUpClip.About(new Vector3(0f, 0f, 1f), 30f);
        Quaternion spine = MadeUpClip.About(Vector3.UnitY, 20f);
        MadeUpClip clip = new("left-walk", 1f, 3, MadeUpClip.Facts("loop", "body", ("speed", .64), ("direction", 90),
            ("contacts", new JsonObject
            {
                ["left"] = new JsonArray(new JsonArray(0, .25)),
                ["right"] = new JsonArray(new JsonArray(.5, .75)),
            }),
            ("mirror", "right-walk")));
        clip.Turn(HumanJoints.UpperarmL, left).Turn(HumanJoints.Spine1, spine);
        clip.Pelvis = [new(.1f, .02f, .03f), new(.1f, .02f, .03f), new(.1f, .02f, .03f)];
        clip.Write(_folder);

        HumanClipLibrary library = Load();
        int mirrored = library.Find("right-walk");

        Assert.True(mirrored >= 0, "no right-walk");
        Assert.Equal("right-walk", library.NameOf(mirrored));
        Assert.Equal(.64f, library.Speed(mirrored), 5);
        Quaternion[] turns = Turns(library, mirrored, 0f, out Vector3 pelvis);
        Assert.True(Degrees(turns[HumanJoints.IndexOf(HumanJoints.UpperarmR)], MadeUpClip.About(Vector3.UnitZ, -30f)) < .05f);
        Assert.Equal(Quaternion.Identity, turns[HumanJoints.IndexOf(HumanJoints.UpperarmL)]);
        Assert.True(Degrees(turns[HumanJoints.IndexOf(HumanJoints.Spine1)], MadeUpClip.About(Vector3.UnitY, -20f)) < .05f);
        Assert.Equal(new Vector3(-.1f, .02f, .03f), pelvis, (a, b) => (a - b).Length < 1e-4f);
        Assert.True(library.InContact(mirrored, 1, .1f));
        Assert.False(library.InContact(mirrored, 1, .6f));
        Assert.True(library.InContact(mirrored, 0, .6f));
    }

    [Fact]
    public void AFileOfItsOwnWinsOverAMirroredClip()
    {
        MadeUpClip source = Idle("aaa");
        source.Meta["mirror"] = "idle";
        source.Write(_folder);
        new MadeUpClip("idle", 2f, 3, MadeUpClip.Facts("loop")).Turn(HumanJoints.Spine1, Quaternion.Identity).Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(2f, library.Length(library.Find("idle")), 5);
    }

    [Fact]
    public void AMissingFolderIsSaidOnceAndNothingIsFound()
    {
        HumanClipLibrary library = Wait(new HumanClipLibrary(Path.Combine(_folder, "none"), _log.Add));

        Assert.Equal(-1, library.Find("idle"));
        Assert.Single(_log);
    }

    [Fact]
    public void AnUnknownNameIsNoneAndNotIdle()
    {
        Idle().Write(_folder);

        HumanClipLibrary library = Load();

        Assert.True(library.Find("idle") >= 0);
        Assert.Equal(-1, library.Find("forward-run"));
        Assert.Empty(_log);
    }

    public static TheoryData<string> Breakages => new(
        "cut short", "no glTF", "wrong joint", "wrong parent", "turned node", "moved node", "mesh", "two animations",
        "other name", "uneven grid", "late start", "not finite", "not unit", "other sign", "open loop", "open pelvis loop",
        "half joint keyed", "cloth keyed", "hand moved", "no pelvis", "too many keys", "too long", "too large",
        "not linear", "view past the end", "other count", "unknown field", "unknown kind", "version 2", "no layer",
        "gait without contacts", "swing field on a gait", "chain without settling", "led without contacts",
        "stance of one number", "out of range", "spine bend", "root without marks", "root below ground",
        "root ends away", "no dreamClip");

    private static MadeUpClip Broken(string how, out Func<byte[], byte[]> bytes)
    {
        bytes = file => file;
        Quaternion none = Quaternion.Identity;
        MadeUpClip clip = new(
            "broken",
            how == "too long" ? 5f : 1f,
            how == "too many keys" ? 161 : 5,
            MadeUpClip.Facts("loop", "body", ("fallback", "idle")));
        clip.Turn(HumanJoints.HandL, none);
        Quaternion[] hand = clip.Turns[HumanJoints.HandL];
        JsonObject Animation(JsonObject document) => document["animations"]![0]!.AsObject();
        JsonObject Node(JsonObject document, string joint) =>
            document["nodes"]!.AsArray().Select(n => n!.AsObject()).First(n => (string?)n["name"] == joint);

        switch (how)
        {
            case "cut short": bytes = file => file[..^8]; break;
            case "no glTF": bytes = _ => "not a model"u8.ToArray(); break;
            case "wrong joint": clip.Edit = d => Node(d, HumanJoints.HandL)["name"] = "paw-l"; break;
            case "wrong parent": clip.Edit = d => Node(d, HumanJoints.HandL)["name"] = HumanJoints.FootL; break;
            case "turned node": clip.Edit = d => Node(d, HumanJoints.HandL)["rotation"] = new JsonArray(0, 1, 0, 0); break;
            case "moved node": clip.Edit = d => Node(d, HumanJoints.HandL)["translation"] = new JsonArray(0, 0, 0); break;
            case "mesh": clip.Edit = d => d["meshes"] = new JsonArray(); break;
            case "two animations": clip.Edit = d => d["animations"]!.AsArray().Add(Animation(d).DeepClone()); break;
            case "other name": clip.Edit = d => Animation(d)["name"] = "another"; break;
            case "uneven grid": clip.Times[1] += .01f; break;
            case "late start": clip.Times[0] = .01f; break;
            case "not finite": hand[2] = new Quaternion(float.NaN, 0f, 0f, 1f); break;
            case "not unit": hand[2] = new Quaternion(0f, 0f, 0f, 1.1f); break;
            case "other sign": hand[2] = new Quaternion(0f, 0f, 0f, -1f); break;
            case "open loop": hand[4] = MadeUpClip.About(Vector3.UnitX, 5f); break;
            case "open pelvis loop": clip.Pelvis![4] = new Vector3(0f, .1f, 0f); break;
            case "half joint keyed": clip.Turn(HumanJoints.ElbowHalfL, none); break;
            case "cloth keyed": clip.Turn(HumanJoints.Cloak1, none); break;
            case "hand moved":
                clip.Edit = d => Animation(d)["channels"]![0]!["target"]!["path"] = "translation";
                break;
            case "no pelvis": clip.Pelvis = null; break;
            case "too large": clip.Edit = d => d["asset"]!["generator"] = new string('x', 100_000); break;
            case "not linear": clip.Edit = d => Animation(d)["samplers"]![0]!["interpolation"] = "STEP"; break;
            case "view past the end": clip.Edit = d => d["bufferViews"]![1]!["byteOffset"] = 1 << 20; break;
            case "other count": clip.Edit = d => d["accessors"]![1]!["count"] = 3; break;
            case "unknown field": clip.Meta["colour"] = "red"; break;
            case "unknown kind": clip.Meta["kind"] = "bounce"; break;
            case "version 2": clip.Meta["version"] = 2; break;
            case "no layer": clip.Meta.Remove("layer"); break;
            case "gait without contacts":
                clip.Meta["speed"] = 1;
                clip.Meta["direction"] = 0;
                break;
            case "swing field on a gait":
                clip.Meta["speed"] = 1;
                clip.Meta["direction"] = 0;
                clip.Meta["contacts"] = new JsonObject();
                clip.Meta["strike"] = .25;
                break;
            case "chain without settling":
                clip.Meta["strike"] = .25;
                clip.Meta["chainAt"] = .5;
                break;
            case "led without contacts": clip.Meta["legs"] = "led"; break;
            case "stance of one number":
                clip.Meta["contacts"] = new JsonObject { ["left"] = new JsonArray(new JsonArray(.5)) };
                break;
            case "out of range": clip.Turn(HumanJoints.ForearmL, MadeUpClip.About(Vector3.UnitX, -150f)); break;
            case "spine bend":
                // Each joint is inside its own range; the two together bend further than they may.
                Quaternion lean = MadeUpClip.About(new Vector3(1f, 0f, 1f).Normalized(), 35f);
                clip.Turn(HumanJoints.Spine1, lean).Turn(HumanJoints.Spine2, lean);
                break;
            case "root without marks": clip.Root = new Vector3[5]; break;
            case "root below ground":
                clip.Meta["marks"] = new JsonArray(.5);
                clip.Root = [default, default, new(0f, -.5f, 0f), default, default];
                break;
            case "root ends away":
                clip.Meta["marks"] = new JsonArray(.5);
                clip.Root = [default, default, default, default, new(.5f, 0f, 0f)];
                break;
            case "no dreamClip": clip.Edit = d => Animation(d).Remove("extras"); break;
            case "too long" or "too many keys": break;
            default: throw new ArgumentOutOfRangeException(nameof(how), how, null);
        }

        return clip;
    }

    [Theory]
    [MemberData(nameof(Breakages))]
    public void ABrokenFileIsRefusedAndSaidOnce(string how)
    {
        Idle().Write(_folder);
        MadeUpClip clip = Broken(how, out Func<byte[], byte[]> bytes);
        File.WriteAllBytes(Path.Combine(_folder, "broken.glb"), bytes(clip.Glb()));

        HumanClipLibrary library = Load();

        string line = Assert.Single(_log);
        Assert.Contains("broken", line);
        int found = library.Find("broken");
        Assert.True(found == -1 || found == library.Find("idle"), $"{how}: the broken clip itself is found");
        Assert.True(library.Find("idle") >= 0);
    }

    [Theory]
    [InlineData("gait", "foot-l")]
    [InlineData("hold", "foot-l")]
    [InlineData("hold", "Left")]
    [InlineData("hold", "")]
    public void AFootOfAnotherNameIsRefusedAndNamed(string type, string foot)
    {
        JsonObject feet = new() { ["left"] = new JsonArray(new JsonArray(0, .5)), [foot] = new JsonArray() };
        JsonObject facts = type == "gait"
            ? MadeUpClip.Facts("loop", "body", ("speed", .64), ("direction", 0), ("contacts", feet))
            : MadeUpClip.Facts("hold", "body", ("contacts", feet));
        new MadeUpClip("feet", 1f, 5, facts).Turn(HumanJoints.Spine1, Quaternion.Identity).Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(-1, library.Find("feet"));
        Assert.Contains($"a foot '{foot}'", Assert.Single(_log));
    }

    [Fact]
    public void AFileWithABadNameIsRefused()
    {
        Idle("Idle_2").Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Single(_log);
        Assert.Equal(-1, library.Find("Idle_2"));
    }

    [Fact]
    public void ASkillMayMoveItsRoot()
    {
        MadeUpClip leap = new("leap", 1f, 3, MadeUpClip.Facts("once", "body", ("marks", new JsonArray(.5)), ("legs", "clip")));
        leap.Root = [default, new(0f, 2f, 0f), default];
        leap.Turn(HumanJoints.Root, Quaternion.Identity, MadeUpClip.About(Vector3.UnitY, 80f), Quaternion.Identity);
        leap.Write(_folder);

        HumanClipLibrary library = Load();

        Assert.True(library.Find("leap") >= 0, string.Join("; ", _log));
    }

    [Fact]
    public void ARefusedClipUsesItsFallback()
    {
        MadeUpClip walk = Walk();
        walk.Turns[HumanJoints.Spine1][2] = new Quaternion(float.NaN, 0f, 0f, 1f);
        walk.Write(_folder);
        Idle().Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(library.Find("idle"), library.Find("forward-walk"));
        Assert.True(library.Find("idle") >= 0);
    }

    [Fact]
    public void AFallbackChainIsFollowedToTheFirstClipThatLoaded()
    {
        Broken("first", "second");
        Broken("second", "third");
        Idle("third").Write(_folder);
        Idle().Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(library.Find("third"), library.Find("first"));
        Assert.NotEqual(library.Find("idle"), library.Find("first"));
    }

    [Theory]
    [InlineData("second", "first")]    // a ring
    [InlineData("second", "absent")]
    public void AChainThatLeadsNowhereEndsAtIdle(string next, string last)
    {
        Broken("first", next);
        Broken(next, last);
        Idle().Write(_folder);

        HumanClipLibrary library = Load();

        Assert.True(library.Find("idle") >= 0);
        Assert.Equal(library.Find("idle"), library.Find("first"));
        Assert.Equal(2, _log.Count);
    }

    [Fact]
    public void ARingWithoutIdleIsNone()
    {
        Broken("first", "second");
        Broken("second", "first");

        HumanClipLibrary library = Load();

        Assert.Equal(-1, library.Find("first"));
        Assert.Equal(2, _log.Count);
    }

    private void Broken(string name, string fallback)
    {
        MadeUpClip clip = Idle(name, fallback);
        clip.Meta["version"] = 2;
        clip.Write(_folder);
    }

    [Fact]
    public void NothingIsFoundWhileTheClipsLoad()
    {
        Idle().Write(_folder);
        File.WriteAllText(Path.Combine(_folder, "zzz.glb"), "not a model");
        using ManualResetEventSlim said = new();
        using ManualResetEventSlim goOn = new();

        HumanClipLibrary library = new(_folder, _ =>
        {
            said.Set();
            goOn.Wait(TimeSpan.FromSeconds(30));
        });

        Assert.True(said.Wait(TimeSpan.FromSeconds(30)), "nothing was refused");
        Assert.True(library.Pending > 0);
        Assert.Equal(-1, library.Find("idle"));
        goOn.Set();
        Assert.True(Wait(library).Find("idle") >= 0);
    }

    [Fact]
    public void ALogThatThrowsDoesNotLeaveClipsPending()
    {
        Idle().Write(_folder);
        File.WriteAllText(Path.Combine(_folder, "aaa.glb"), "not a model");

        HumanClipLibrary library = Wait(new HumanClipLibrary(_folder, _ => throw new InvalidOperationException("log")));

        Assert.True(library.Find("idle") >= 0);
    }

    [Fact]
    public void TheClipsOfTheAcceptanceStagesLoad()
    {
        foreach (MadeClip made in MadeSkills.All.Select(MadeSkills.Clip).Append(MadeSkills.Hold()).Append(MadeSkills.Swing("made-up-swing")))
        {
            File.WriteAllBytes(Path.Combine(_folder, made.Name + ".glb"), made.Glb());
        }

        HumanClipLibrary library = Load();

        Assert.Empty(_log);
        Assert.True(library.Find(MadeSkills.Hold().Name) >= 0);
        Assert.True(library.Find("made-up-swing") >= 0);
    }

    [Fact]
    public void TheShippedLibraryIsOneForTheProcess() => Assert.Same(HumanClipLibrary.Shipped, HumanClipLibrary.Shipped);

    [Fact]
    public void TheRulesAreThoseOfTheClipContract()
    {
        string path = Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", "clip_format.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement format = document.RootElement;
        JsonElement limits = format.GetProperty("limits");
        JsonElement root = format.GetProperty("root");

        Assert.Equal(format.GetProperty("version").GetInt32(), HumanClipLibrary.Version);
        Assert.Equal(format.GetProperty("extrasKey").GetString(), HumanClipLibrary.ExtrasKey);
        Assert.Equal(limits.GetProperty("keys").GetInt32(), HumanClipLibrary.MaxKeys);
        Assert.Equal(limits.GetProperty("seconds").GetDouble(), HumanClipLibrary.MaxSeconds);
        Assert.Equal(limits.GetProperty("bytes").GetInt32(), HumanClipLibrary.MaxBytes);
        Assert.Equal(root.GetProperty("side").GetDouble(), HumanClipLibrary.RootSide);
        Assert.Equal(root.GetProperty("up").GetDouble(), HumanClipLibrary.RootUp);
        Assert.Equal(root.GetProperty("min").GetDouble(), HumanClipLibrary.RootMin);
        Assert.Equal(root.GetProperty("turnPerKey").GetDouble(), HumanClipLibrary.RootTurnPerKey);
        Assert.Equal(Strings(format.GetProperty("kinds")), HumanClipLibrary.Kinds);
        Assert.Equal(Strings(format.GetProperty("layers")), HumanClipLibrary.Layers);
        Assert.Equal(Strings(format.GetProperty("fields").GetProperty("contacts").GetProperty("feet")), HumanClipLibrary.Feet);
        Assert.Equal(format.GetProperty("fields").EnumerateObject().Select(f => f.Name), HumanClipLibrary.Fields);
        Assert.Equal(Strings(format.GetProperty("tracks").GetProperty("neverKeyed")), HumanClipLibrary.NeverKeyed);

        JsonElement sum = Assert.Single(format.GetProperty("jointRangeSums").EnumerateArray().ToArray());
        Assert.Equal([HumanJoints.Spine1, HumanJoints.Spine2], Strings(sum.GetProperty("joints")));
        Assert.Equal(sum.GetProperty("twist").GetDouble(), HumanClipLibrary.SpineTwist);
        Assert.Equal(sum.GetProperty("bend").GetDouble(), HumanClipLibrary.SpineBend);

        JsonElement ranges = format.GetProperty("jointRange");
        Assert.Equal(ranges.EnumerateObject().Count(), HumanClipLibrary.JointRanges.Count);
        foreach (JsonProperty joint in ranges.EnumerateObject())
        {
            Assert.Equal(Range(joint.Value, default), HumanClipLibrary.JointRanges[joint.Name]);
        }

        // An exception names only the limits it replaces.
        (string, string, JointRange)[] exceptions =
        [
            .. format.GetProperty("jointRangeExceptions").EnumerateArray().SelectMany(entry =>
                entry.GetProperty("jointRange").EnumerateObject().Select(joint => (
                    entry.GetProperty("names").GetString()!,
                    joint.Name,
                    Range(joint.Value, HumanClipLibrary.JointRanges[joint.Name])))),
        ];
        Assert.NotEmpty(exceptions);
        Assert.Equal(exceptions, HumanClipLibrary.JointRangeExceptions);
    }

    private static JointRange Range(JsonElement joint, JointRange otherwise)
    {
        (float Min, float Max) Pair(string part, float min, float max) => joint.TryGetProperty(part, out JsonElement pair)
            ? (pair[0].GetSingle(), pair[1].GetSingle())
            : (min, max);
        (float flexMin, float flexMax) = Pair("flex", otherwise.FlexMin, otherwise.FlexMax);
        (float sideMin, float sideMax) = Pair("side", otherwise.SideMin, otherwise.SideMax);
        (float twistMin, float twistMax) = Pair("twist", otherwise.TwistMin, otherwise.TwistMax);
        return new JointRange(flexMin, flexMax, sideMin, sideMax, twistMin, twistMax);
    }

    [Theory]
    [InlineData("die-made-up", HumanJoints.Pelvis, 85f, 0f, true)]
    [InlineData("die-made-up", HumanJoints.Pelvis, -88f, 0f, true)]
    [InlineData("die-made-up", HumanJoints.Pelvis, 95f, 0f, false)]
    [InlineData("die-made-up", HumanJoints.Pelvis, 0f, 14f, true)]
    [InlineData("die-made-up", HumanJoints.Pelvis, 0f, 17f, false)]
    [InlineData("made-up", HumanJoints.Pelvis, 85f, 0f, false)]
    [InlineData("the-die-made-up", HumanJoints.Pelvis, 85f, 0f, false)]
    [InlineData("die-made-up", HumanJoints.ForearmL, -150f, 0f, false)]
    [InlineData("die-made-up", HumanJoints.Spine1, 45f, 0f, false)]
    public void OnlyThePelvisOfADyingBodyMayLieDown(string name, string joint, float flex, float side, bool loads)
    {
        Quaternion turn = flex != 0f ? MadeUpClip.About(Vector3.UnitX, flex) : MadeUpClip.About(Vector3.UnitZ, side);
        new MadeUpClip(name, 1f, 3, MadeUpClip.Facts("hold")).Turn(joint, turn).Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(loads, library.Find(name) >= 0);
    }

    private static Quaternion Forearm(float flex, float twist) =>
        MadeUpClip.About(Vector3.UnitX, flex) * MadeUpClip.About(Vector3.UnitY, twist);

    // Whole poses are stored; the first key is what the clip is laid on.
    private static MadeUpClip Push(string kind = "additive")
    {
        JsonObject meta = MadeUpClip.Facts(kind, "upper", ("mirror", "push-right"));
        MadeUpClip clip = new("push", 1f, 3, meta);
        Quaternion lean = MadeUpClip.About(Vector3.UnitY, 10f);
        clip.Turn(HumanJoints.Spine1, lean, lean * MadeUpClip.About(Vector3.UnitX, 20f), lean);
        clip.Turn(HumanJoints.ForearmL, Forearm(-90f, 40f), Forearm(-20f, -10f), Forearm(-90f, 40f));
        clip.Pelvis = [new(0f, .01f, 0f), new(.02f, .05f, .03f), new(0f, .01f, 0f)];
        return clip;
    }

    [Fact]
    public void AnAdditiveClipGivesWhatItAddsToItsFirstKey()
    {
        Push().Write(_folder);

        HumanClipLibrary library = Load();
        Assert.Empty(_log);
        int push = library.Find("push");

        Quaternion[] start = Turns(library, push, 0f, out Vector3 still);
        Assert.All(start, turn => Assert.True(Degrees(turn, Quaternion.Identity) < .05f, $"{Degrees(turn, Quaternion.Identity)}"));
        Assert.True(still.Length < 1e-4f, $"{still}");

        Quaternion[] middle = Turns(library, push, .5f, out Vector3 pelvis);
        Quaternion spine = middle[HumanJoints.IndexOf(HumanJoints.Spine1)];
        Assert.True(Degrees(spine, MadeUpClip.About(Vector3.UnitX, 20f)) < .05f, $"{spine}");

        // The elbow bends 70 degrees less and turns 50 back, and never sideways.
        Quaternion elbow = middle[HumanJoints.IndexOf(HumanJoints.ForearmL)];
        Assert.True(Degrees(elbow, Forearm(70f, -50f)) < .05f, $"{elbow}");
        Assert.True((pelvis - new Vector3(.02f, .04f, .03f)).Length < 1e-4f, $"{pelvis}");
    }

    [Fact]
    public void AMirroredAdditiveClipAddsTheSameOnTheOtherSide()
    {
        Push().Write(_folder);

        HumanClipLibrary library = Load();
        int mirrored = library.Find("push-right");

        Quaternion[] middle = Turns(library, mirrored, .5f, out Vector3 pelvis);
        Quaternion elbow = middle[HumanJoints.IndexOf(HumanJoints.ForearmR)];
        Assert.True(Degrees(elbow, Forearm(70f, 50f)) < .05f, $"{elbow}");
        Assert.True((pelvis - new Vector3(-.02f, .04f, .03f)).Length < 1e-4f, $"{pelvis}");
    }

    [Fact]
    public void AClipThatIsNotAdditiveGivesItsPosesAsStored()
    {
        Push("once").Write(_folder);

        HumanClipLibrary library = Load();

        Quaternion[] start = Turns(library, library.Find("push"), 0f, out Vector3 pelvis);
        Assert.True(Degrees(start[HumanJoints.IndexOf(HumanJoints.ForearmL)], Forearm(-90f, 40f)) < .05f);
        Assert.Equal(.01f, pelvis.Y, 4);
    }

    [Fact]
    public void AGaitTellsWhereItGoesAndWhenItsFeetStand()
    {
        new MadeUpClip("left-walk", 1f, 3, MadeUpClip.Facts("loop", "body", ("speed", .64), ("direction", 90),
            ("contacts", new JsonObject
            {
                ["left"] = new JsonArray(new JsonArray(.1, .5)),
                ["right"] = new JsonArray(new JsonArray(.6, 1.0)),
            }),
            ("mirror", "right-walk"))).Turn(HumanJoints.Spine1, Quaternion.Identity).Write(_folder);
        Idle().Write(_folder);

        HumanClipLibrary library = Load();

        int left = library.Find("left-walk"), right = library.Find("right-walk"), idle = library.Find("idle");
        Assert.Equal(90f, library.Direction(left), 4);
        Assert.Equal(-90f, library.Direction(right), 4);
        Assert.Equal(.1f, library.Landing(left), 4);
        Assert.Equal(.6f, library.Landing(right), 4);
        Assert.Equal(.4f, library.StanceShare(left), 4);
        Assert.Equal(.4f, library.StanceShare(right), 4);
        Assert.Equal(0f, library.Direction(idle));
        Assert.Equal(0f, library.Landing(idle));
        Assert.Equal(1f, library.StanceShare(idle));
        Assert.False(library.LegsLed(left));
    }

    [Theory]
    [InlineData("led", true)]
    [InlineData("clip", false)]
    [InlineData("gait", false)]
    public void ASkillSaysWhetherItsLegsAreLed(string legs, bool led)
    {
        new MadeUpClip("lunge", 1f, 3, MadeUpClip.Facts("once", "body", ("marks", new JsonArray(.5)), ("legs", legs),
            ("contacts", new JsonObject { ["left"] = new JsonArray(new JsonArray(0, 1)) })))
            .Turn(HumanJoints.Spine1, Quaternion.Identity).Write(_folder);

        HumanClipLibrary library = Load();

        Assert.Equal(led, library.LegsLed(library.Find("lunge")));
    }

    [Fact]
    public void TheShippedClipsOfMovementAllLoad()
    {
        HumanClipLibrary library = Wait(new HumanClipLibrary(
            AssetPaths.Animation(Path.Combine("clips", "human")), _log.Add));

        Assert.Empty(_log);
        string[] gaits = [.. new[] { "forward", "left", "right", "back" }
            .SelectMany(sector => new[] { "walk", "run", "sprint" }.Select(pace => $"{sector}-{pace}"))];
        string[] others =
        [
            "idle", "idle-shift", "idle-look", "idle-roll", "jump-takeoff", "jump-rise", "jump-fall", "jump-land",
            "jump-land-run", "hit-front", "hit-back", "hit-left", "hit-right", "start", "stop", "turn-left",
            "turn-right", "die-back", "die-front",
        ];
        Assert.All(gaits.Concat(others), name =>
        {
            int clip = library.Find(name);
            Assert.True(clip >= 0, $"no {name}");
            Assert.Equal(name, library.NameOf(clip));
        });
        Assert.All(gaits, name =>
        {
            float direction = name.Split('-')[0] switch { "left" => 90f, "right" => -90f, "back" => 180f, _ => 0f };
            Assert.Equal(direction, library.Direction(library.Find(name)), 4);
            Assert.True(library.Speed(library.Find(name)) > 0f, $"{name} has no speed");
        });
    }

    private static string[] Strings(JsonElement array) => [.. array.EnumerateArray().Select(v => v.GetString()!)];
}
