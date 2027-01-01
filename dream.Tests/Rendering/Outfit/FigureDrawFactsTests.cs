using System.Runtime.CompilerServices;
using System.Reflection;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Tests.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

public sealed class FigureDrawFactsTests : ActorDrawFactsContractTests
{
    private static readonly ActorKey Actor = FigureStage.Actor;
    private readonly FigureStage _stage = new();
    private int _frame;

    protected override (string MainHand, string OffHand) LitItems => (FigureStage.Torch, FigureStage.Lantern);

    protected override string UnlitItem => FigureStage.Sword;

    // The recording of the fake allocates, which the questions must not be charged with.
    protected override IActorDrawFacts Create()
    {
        _stage.Meshes.Recording = false;
        return _stage.Renderer;
    }

    // Another matrix for every actor and frame.
    protected override void Advance(IActorDrawFacts facts, params ReadOnlySpan<ActorKey> solved)
    {
        _frame++;
        _stage.Poses.Advance(solved);
        foreach (ActorKey actor in solved)
        {
            FigureStage.Pose(_stage.Poses.Solved(actor), Vector3.Zero, Matrix4.CreateTranslation(actor.Id, _frame, 0f));
        }
    }

    protected override void Draw(IActorDrawFacts facts, params ReadOnlySpan<ActorKey> drawn)
    {
        _stage.Renderer.BeginFrame();
        foreach (ActorKey actor in drawn)
        {
            _stage.Draw(FigureStage.Request(actor));
        }
    }

    protected override (Matrix4 ModelMatrix, ActorAnimationReport Report) PoseOf(IActorDrawFacts facts, ActorKey actor)
    {
        ActorPose pose = _stage.Poses.Solved(actor);
        return (pose.ModelMatrix, pose.Report);
    }

    [Fact]
    public void Bounds_AreOneBoxForTheBodyAndOneForEachItem_HeldOnesOnTheirSocket()
    {
        Advance(_stage.Renderer, Actor);
        _stage.Renderer.BeginFrame();
        _stage.Draw(FigureStage.Request(Actor, new(FigureStage.Sword, Body: FigureStage.Cuirass)));
        List<Vector3> corners = [];

        Assert.True(_stage.Renderer.TryAppendBounds(Actor, corners, out _));

        Assert.Equal(24, corners.Count);
        FakeMesh mesh = new("any");
        AssertBox(corners.GetRange(0, 8), mesh.Min, mesh.Max);
        AssertBox(corners.GetRange(8, 8), mesh.Min, mesh.Max);
        Matrix4 socket = _stage.Poses.Solved(Actor).Sockets[HumanJoints.SocketIndexOf(HumanJoints.GripR)];
        for (int i = 16; i < 24; i++)
        {
            Vector3 local = Vector3.TransformPosition(corners[i], socket.Inverted());
            Assert.True(MathF.Abs(MathF.Abs(local.X) - .1f) < 1e-4f && MathF.Abs(MathF.Abs(local.Y) - .2f) < 1e-4f, $"{local}");
        }
    }

    // The capture's acceptance scene makes the renderer this way and fills only its collections.
    [Fact]
    public void ARendererMadeWithoutItsConstructor_KnowsNoBoundsAndNoAnimation()
    {
        object renderer = RuntimeHelpers.GetUninitializedObject(typeof(FigureRenderer));
        foreach (FieldInfo field in typeof(FigureRenderer).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            if (field.FieldType.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true)
            {
                field.SetValue(renderer, Activator.CreateInstance(field.FieldType));
            }
        }

        IActorDrawFacts facts = (IActorDrawFacts)renderer;

        Assert.False(facts.TryAppendBounds(Actor, [], out Matrix4 modelMatrix));
        Assert.Equal(Matrix4.Identity, modelMatrix);
        Assert.False(facts.TryGetAnimation(Actor, out _));
    }

    private static void AssertBox(List<Vector3> corners, Vector3 min, Vector3 max)
    {
        Assert.Equal(8, corners.Distinct().Count());
        Assert.All(corners, corner =>
        {
            Assert.True(corner.X == min.X || corner.X == max.X, $"{corner}");
            Assert.True(corner.Y == min.Y || corner.Y == max.Y, $"{corner}");
            Assert.True(corner.Z == min.Z || corner.Z == max.Z, $"{corner}");
        });
    }
}
