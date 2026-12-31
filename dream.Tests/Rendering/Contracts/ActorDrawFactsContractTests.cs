using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Tests.Support.Figure;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

// What every IActorDrawFacts promises. A version joins by deriving this class and saying how its state is
// brought about. Nothing is asked about bounds or animation between Advance and the Draw that follows it:
// the contract lets them answer until the next Draw.
public abstract class ActorDrawFactsContractTests
{
    private static readonly ActorKey Player = new(ActorKind.LocalPlayer, 0);
    private static readonly ActorKey Other = new(ActorKind.RemotePlayer, 7);
    private static readonly Vector3 Sentinel = new(11f, 12f, 13f);

    // A version that has LitItems lit and UnlitItem not, with no actor solved or drawn.
    protected abstract IActorDrawFacts Create();

    // Visual ids of two held items that are lit and whose flames are in different places.
    protected abstract (string MainHand, string OffHand) LitItems { get; }

    // The visual id of a held item that casts no light.
    protected abstract string UnlitItem { get; }

    // A new frame: these actors are solved in it, all others are not.
    protected abstract void Advance(IActorDrawFacts facts, params ReadOnlySpan<ActorKey> solved);

    // Draws this frame: these of the solved actors and no others.
    protected abstract void Draw(IActorDrawFacts facts, params ReadOnlySpan<ActorKey> drawn);

    // The model matrix and report of the pose a solved actor has in this frame.
    protected abstract (Matrix4 ModelMatrix, ActorAnimationReport Report) PoseOf(IActorDrawFacts facts, ActorKey actor);

    // A version that needs OpenGL wraps this in a context.
    protected virtual void Run(Action test) => test();

    [Fact]
    public virtual void BeforeAnyFrame_EveryQuestionIsAnsweredNo() => Run(() =>
    {
        IActorDrawFacts facts = Create();

        AssertNoFlame(facts, Player, new(LitItems.MainHand, LitItems.OffHand));
        AssertNotDrawn(facts, Player);
    });

    [Fact]
    public virtual void AnActorWithoutAPose_HasNoFlame() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        PlayerEquipmentVisuals shown = new(LitItems.MainHand, LitItems.OffHand);

        Advance(facts, Other);
        AssertNoFlame(facts, Player, shown);

        Advance(facts, Player);
        Flame(facts, Player, shown);
        Advance(facts, Other);
        AssertNoFlame(facts, Player, shown);
    });

    [Fact]
    public virtual void WithNothingLitInEitherHand_ThereIsNoFlame() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        Advance(facts, Player);

        AssertNoFlame(facts, Player, PlayerEquipmentVisuals.Empty);
        AssertNoFlame(facts, Player, new(UnlitItem, UnlitItem));
    });

    [Fact]
    public virtual void TheFlameIsThatOfTheLitHand_AndTheOffHandWinsWhenBothAreLit() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        (string main, string off) = LitItems;
        Advance(facts, Player);

        Vector3 ofMain = Flame(facts, Player, new(main));
        Vector3 ofOff = Flame(facts, Player, new(OffHand: off));

        Assert.NotEqual(ofMain, ofOff);
        Assert.Equal(ofMain, Flame(facts, Player, new(main, UnlitItem)));
        Assert.Equal(ofOff, Flame(facts, Player, new(UnlitItem, off)));
        Assert.Equal(ofOff, Flame(facts, Player, new(main, off)));
    });

    [Fact]
    public virtual void ASolvedActorNotYetDrawn_HasAFlameAndNoBounds() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        Advance(facts, Player);

        Flame(facts, Player, new(LitItems.MainHand));
        AssertNotDrawn(facts, Player);
    });

    [Fact]
    public virtual void ASolvedActorLeftOutOfTheDrawing_HasNoBoundsAndNoAnimation() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        Advance(facts, Player, Other);
        Draw(facts, Other);

        AssertNotDrawn(facts, Player);
    });

    [Fact]
    public virtual void AnActorNotDrawnInTheLastFrame_HasNoBoundsAndNoAnimation() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        Advance(facts, Player, Other);
        Draw(facts, Player, Other);

        Advance(facts, Player, Other);
        Draw(facts, Other);
        AssertNotDrawn(facts, Player);

        Advance(facts, Player);
        Draw(facts, Player);
        AssertNotDrawn(facts, Other);
    });

    [Fact]
    public virtual void Bounds_AreWholeBoxesAppendedToTheList_WithTheMatrixUsed() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        Advance(facts, Player, Other);
        Draw(facts, Player, Other);

        foreach (ActorKey actor in new[] { Player, Other })
        {
            List<Vector3> corners = [Sentinel];

            Assert.True(facts.TryAppendBounds(actor, corners, out Matrix4 modelMatrix));
            Assert.Equal(PoseOf(facts, actor).ModelMatrix, modelMatrix);
            int added = corners.Count - 1;
            Assert.True(added > 0 && added % 8 == 0, $"{added} corners added");
            Assert.Equal(Sentinel, corners[0]);

            Assert.True(facts.TryAppendBounds(actor, corners, out _));
            Assert.Equal(1 + (2 * added), corners.Count);
            Assert.Equal(corners.GetRange(1, added), corners.GetRange(1 + added, added));
        }
    });

    [Fact]
    public virtual void TheAnimationReport_IsThatOfThePoseDrawnLast() => Run(() =>
    {
        IActorDrawFacts facts = Create();

        for (int frame = 0; frame < 3; frame++)
        {
            Advance(facts, Player, Other);
            Draw(facts, Player, Other);

            foreach (ActorKey actor in new[] { Player, Other })
            {
                Assert.True(facts.TryGetAnimation(actor, out ActorAnimationReport report));
                Assert.Equal(PoseOf(facts, actor).Report, report);
            }
        }
    });

    [Fact]
    public virtual void TheQuestions_AllocateNothingOnceTheListHasGrown() => Run(() =>
    {
        IActorDrawFacts facts = Create();
        Advance(facts, Player, Other);
        Draw(facts, Player);
        PlayerEquipmentVisuals shown = new(LitItems.MainHand, LitItems.OffHand);
        List<Vector3> corners = [];
        Ask(facts, in shown, corners);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Ask(facts, in shown, corners);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    });

    // Every question, for a drawn actor and for one that is solved only.
    private static void Ask(IActorDrawFacts facts, in PlayerEquipmentVisuals shown, List<Vector3> corners)
    {
        corners.Clear();
        facts.TryGetFlamePoint(Player, "name", in shown, out _);
        facts.TryGetFlamePoint(Other, null, in shown, out _);
        facts.TryAppendBounds(Player, corners, out _);
        facts.TryAppendBounds(Other, corners, out _);
        facts.TryGetAnimation(Player, out _);
        facts.TryGetAnimation(Other, out _);
    }

    private static Vector3 Flame(IActorDrawFacts facts, ActorKey actor, PlayerEquipmentVisuals shown)
    {
        Assert.True(facts.TryGetFlamePoint(actor, "name", in shown, out Vector3 point));
        return point;
    }

    private static void AssertNoFlame(IActorDrawFacts facts, ActorKey actor, PlayerEquipmentVisuals shown) =>
        Assert.False(facts.TryGetFlamePoint(actor, "name", in shown, out _));

    private static void AssertNotDrawn(IActorDrawFacts facts, ActorKey actor)
    {
        List<Vector3> corners = [Sentinel, -Sentinel];

        Assert.False(facts.TryAppendBounds(actor, corners, out _));
        Assert.Equal([Sentinel, -Sentinel], corners);
        Assert.False(facts.TryGetAnimation(actor, out _));
    }
}

public sealed class StandInDrawFactsTests : ActorDrawFactsContractTests
{
    private static readonly ActorKey Actor = new(ActorKind.Villager, 3);
    private static readonly Vector3 TorchFlame = new(1f, 2f, 3f);
    private static readonly Vector3 LanternFlame = new(-1f, .5f, 0f);
    private int _frame;

    protected override (string MainHand, string OffHand) LitItems => ("held.torch", "held.lantern");

    protected override string UnlitItem => "held.sword";

    protected override IActorDrawFacts Create()
    {
        StandInDrawFacts facts = new();
        facts.Flame("held.torch", TorchFlame);
        facts.Flame("held.lantern", LanternFlame);
        return facts;
    }

    protected override void Advance(IActorDrawFacts facts, params ReadOnlySpan<ActorKey> solved)
    {
        StandInDrawFacts standIn = (StandInDrawFacts)facts;
        _frame++;
        standIn.NextFrame();
        foreach (ActorKey actor in solved)
        {
            standIn.Pose(actor);
        }
    }

    protected override void Draw(IActorDrawFacts facts, params ReadOnlySpan<ActorKey> drawn)
    {
        foreach (ActorKey actor in drawn)
        {
            (Matrix4 modelMatrix, ActorAnimationReport report) = PoseOf(facts, actor);
            ((StandInDrawFacts)facts).Draw(actor, in modelMatrix, in report, new Box3(-Vector3.One, Vector3.One));
        }
    }

    // Another matrix and report for every actor and frame.
    protected override (Matrix4 ModelMatrix, ActorAnimationReport Report) PoseOf(IActorDrawFacts facts, ActorKey actor) =>
        (Matrix4.CreateTranslation(actor.Id, _frame, 0f), new("walk", _frame, actor.Id, null, 0f, 0f));

    [Fact]
    public void GivesBackTheFlamePointItWasTold()
    {
        StandInDrawFacts facts = new();
        facts.Flame("held.torch", TorchFlame);
        facts.Pose(Actor);

        Assert.True(facts.TryGetFlamePoint(Actor, null, new("held.torch"), out Vector3 point));
        Assert.Equal(TorchFlame, point);
    }

    [Fact]
    public void AFlameStaysLit_WhileThePoseIsGoneWithTheFrame()
    {
        StandInDrawFacts facts = new();
        facts.Flame("held.torch", TorchFlame);
        facts.Draw(Actor, Matrix4.Identity, default);

        facts.NextFrame();

        Assert.False(facts.TryGetFlamePoint(Actor, null, new("held.torch"), out _));
        Assert.False(facts.TryGetAnimation(Actor, out _));
        facts.Pose(Actor);
        Assert.True(facts.TryGetFlamePoint(Actor, null, new("held.torch"), out _));
    }

    [Fact]
    public void GivesBackTheCornersOfEveryBox_AndTheMatrixAndReportOfTheDrawing()
    {
        StandInDrawFacts facts = new();
        Matrix4 drawnWith = Matrix4.CreateRotationY(1f);
        ActorAnimationReport told = new("run", .25f, 1.5f, "swing", .1f, .3f);
        facts.Draw(Actor, in drawnWith, in told,
            new Box3(new Vector3(0f, 1f, 2f), new Vector3(3f, 4f, 5f)),
            new Box3(new Vector3(-2f), new Vector3(-1f)));
        List<Vector3> corners = [];

        Assert.True(facts.TryAppendBounds(Actor, corners, out Matrix4 modelMatrix));
        Assert.True(facts.TryGetAnimation(Actor, out ActorAnimationReport report));

        Assert.Equal(drawnWith, modelMatrix);
        Assert.Equal(told, report);
        Assert.Equal(
            [
                new(0f, 1f, 2f), new(3f, 1f, 2f), new(0f, 4f, 2f), new(3f, 4f, 2f),
                new(0f, 1f, 5f), new(3f, 1f, 5f), new(0f, 4f, 5f), new(3f, 4f, 5f),
                new(-2f, -2f, -2f), new(-1f, -2f, -2f), new(-2f, -1f, -2f), new(-1f, -1f, -2f),
                new(-2f, -2f, -1f), new(-1f, -2f, -1f), new(-2f, -1f, -1f), new(-1f, -1f, -1f),
            ],
            corners);
    }
}
