using System.Globalization;
using BulletSharp;
using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.ViewModels;
using Dream.Simulation.Combat;
using Dream.Simulation.Physics;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

public sealed class RulesPlayTests
{
    // Float round-off only: these values are to be what they were.
    private const float Same = 1e-4f;

    [AcceptanceFact("R006")]
    public void EveryHeldItemReachesAsFarAsBefore()
    {
        var held = RulesMeasure.RecordedItems()
            .Where(item => item.Item["equipSlots"]?.AsArray().Any(slot => (string)slot! is "MainHand" or "OffHand") == true)
            .ToList();
        Assert.Equal(23, held.Count);

        List<string> problems = [];
        void Check(string what, float expected, float actual)
        {
            if (MathF.Abs(expected - actual) > Same)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{what}: was {expected}, now {actual}"));
            }
        }

        foreach ((string key, var item) in held)
        {
            Check(key, (float?)item["attackRange"] ?? 1.4f, WeaponReach.ForItemKind(key));
        }

        Check("empty hand", 1.4f, WeaponReach.ForItemKind(null));
        Check("server tolerance", 0.25f, WeaponReach.ServerToleranceMetres);
        Check("click-to-attack approach", 0.9f, WeaponReach.ClientApproachFraction);
        RulesMeasure.AssertNone("R006", problems);
    }

    [AcceptanceFact("R007")]
    public void ThePlayerCollidesAsBefore()
    {
        using RigidBody body = new PhysicsFactory().CreatePlayerBody(new BulletSharp.Math.Vector3(1f, 2f, 3f));

        BoxShape box = Assert.IsType<BoxShape>(body.CollisionShape);
        Assert.Equal(new BulletSharp.Math.Vector3(0.5f, 0.5f, 0.5f), box.HalfExtentsWithMargin);
        Assert.Equal(new BulletSharp.Math.Vector3(1f, 1f, 1f), box.LocalScaling);
        Assert.Equal(1f, body.InvMass, Same);
        Assert.Equal(0.5f, body.Friction, Same);
        Assert.Equal(0f, body.Restitution, Same);
        Assert.Equal(0.1f, body.CcdMotionThreshold, Same);
        Assert.Equal(0.2f, body.CcdSweptSphereRadius, Same);
        Assert.Equal(new BulletSharp.Math.Vector3(1f, 2f, 3f), body.WorldTransform.Origin);
    }

    [AcceptanceFact("R009")]
    public void TheCameraIsAsBefore()
    {
        Assert.Equal(50f, IsometricView.PitchDegrees);
        Assert.Equal(45f, IsometricView.YawDegrees);
        Assert.Equal(18f, IsometricView.Distance);
        Assert.Equal(35f, IsometricView.FieldOfViewDegrees);
        Assert.Equal(1f, IsometricView.NearPlane);
        Assert.Equal(98f, IsometricView.FarPlane);
        Assert.Equal(
            Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(35f), 1440f / 1024f, 1f, 98f),
            IsometricView.CreateProjection(1440f / 1024f));

        // The isometric camera: 18 m from the focus at pitch 50 and yaw 45, looking at it.
        Vector3 focus = new(10f, 2f, 20f);
        Vector3 offset = new(8.181351f, 13.788800f, 8.181351f);
        Camera camera = new(Vector3.Zero);
        IsometricView.ResolveInto(focus, camera);
        Near(focus + offset, camera.Position, "isometric position");
        Near(-offset.Normalized(), camera.Front, "isometric facing");

        // First person (D-45): the eye above the body, the lens, the held light and the arms.
        GameSettings settings = new(new Vector2i(1440, 1024));
        Assert.Equal(0.35f, settings.EyeHeightOffset, Same);
        Assert.Equal(70f, settings.FieldOfViewDegrees, Same);
        Assert.Equal(0.25f, HeldLightAnchor.FirstPersonRight, Same);
        Assert.Equal(0.15f, HeldLightAnchor.FirstPersonDown, Same);
        Assert.Equal(0.4f, HeldLightAnchor.FirstPersonForward, Same);

        ViewModelRigSettings rig = ViewModelRigSettings.CreateDefault();
        Assert.Equal(60f, rig.FieldOfViewDegrees, Same);
        Near(Vector3.Zero, rig.PositionOffset, "view model position");
        Near(new Vector3(-0.046f, 0.204f, -0.156f), rig.HeldItem.PositionOffset, "held item position");
        Near(new Vector3(0.938f, 1.406f, -1.406f), rig.HeldItem.RotationOffsetDegrees, "held item rotation");
        Assert.Equal(0f, rig.BodyAnchor.HorizontalSpread, Same);
        Assert.Equal(0.306f, rig.BodyAnchor.VerticalDrop, Same);
        Assert.Equal(0.180f, rig.BodyAnchor.ForwardPull, Same);

        Camera eye = new(new Vector3(3f, 4f, 5f));
        Camera first = ThirdPersonCameraRig.Resolve(eye, Vector3.Zero, CameraViewMode.FirstPerson);
        Near(eye.Position, first.Position, "first person position");
        Near(eye.Front, first.Front, "first person facing");

        // Third person: 4.5 m behind the eye and 1.6 m above it, aimed 8 m ahead.
        Camera third = ThirdPersonCameraRig.Resolve(eye, Vector3.Zero, CameraViewMode.ThirdPerson);
        Vector3 behind = eye.Position - eye.HorizontalForward * 4.5f + Vector3.UnitY * 1.6f;
        Near(behind, third.Position, "third person position");
        Near((eye.Position + eye.Front * 8f - behind).Normalized(), third.Front, "third person facing");
    }

    private static void Near(Vector3 expected, Vector3 actual, string what) =>
        Assert.True((expected - actual).Length <= 1e-3f, $"R009: {what} was {expected}, now {actual}");
}
