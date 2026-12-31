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

        List<string> problems = [];
        Value(problems, "box half extents", new BulletSharp.Math.Vector3(0.5f, 0.5f, 0.5f), box.HalfExtentsWithMargin);
        Value(problems, "box scaling", new BulletSharp.Math.Vector3(1f, 1f, 1f), box.LocalScaling);
        Value(problems, "inverse mass", 1f, body.InvMass);
        Value(problems, "friction", 0.5f, body.Friction);
        Value(problems, "restitution", 0f, body.Restitution);
        Value(problems, "swept motion threshold", 0.1f, body.CcdMotionThreshold);
        Value(problems, "swept sphere radius", 0.2f, body.CcdSweptSphereRadius);
        Value(problems, "start position", new BulletSharp.Math.Vector3(1f, 2f, 3f), body.WorldTransform.Origin);
        RulesMeasure.AssertNone("R007", problems);
    }

    [AcceptanceFact("R009")]
    public void TheCameraIsAsBefore()
    {
        List<string> problems = [];
        Value(problems, "pitch", 50f, IsometricView.PitchDegrees);
        Value(problems, "yaw", 45f, IsometricView.YawDegrees);
        Value(problems, "distance", 18f, IsometricView.Distance);
        Value(problems, "field of view", 35f, IsometricView.FieldOfViewDegrees);
        Value(problems, "near plane", 1f, IsometricView.NearPlane);
        Value(problems, "far plane", 98f, IsometricView.FarPlane);
        Value(problems, "projection",
            Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(35f), 1440f / 1024f, 1f, 98f),
            IsometricView.CreateProjection(1440f / 1024f));

        // The isometric camera: 18 m from the focus at pitch 50 and yaw 45, looking at it.
        Vector3 focus = new(10f, 2f, 20f);
        Vector3 offset = new(8.181351f, 13.788800f, 8.181351f);
        Camera camera = new(Vector3.Zero);
        IsometricView.ResolveInto(focus, camera);
        Near(problems, "isometric position", focus + offset, camera.Position);
        Near(problems, "isometric facing", -offset.Normalized(), camera.Front);

        // First person (D-45): the eye above the body, the lens, the held light and the arms.
        GameSettings settings = new(new Vector2i(1440, 1024));
        Value(problems, "eye height", 0.35f, settings.EyeHeightOffset);
        Value(problems, "first person field of view", 70f, settings.FieldOfViewDegrees);
        Value(problems, "first person light right", 0.25f, HeldLightAnchor.FirstPersonRight);
        Value(problems, "first person light down", 0.15f, HeldLightAnchor.FirstPersonDown);
        Value(problems, "first person light forward", 0.4f, HeldLightAnchor.FirstPersonForward);

        ViewModelRigSettings rig = ViewModelRigSettings.CreateDefault();
        Value(problems, "view model field of view", 60f, rig.FieldOfViewDegrees);
        Near(problems, "view model position", Vector3.Zero, rig.PositionOffset);
        Near(problems, "held item position", new Vector3(-0.046f, 0.204f, -0.156f), rig.HeldItem.PositionOffset);
        Near(problems, "held item rotation", new Vector3(0.938f, 1.406f, -1.406f), rig.HeldItem.RotationOffsetDegrees);
        Value(problems, "arm spread", 0f, rig.BodyAnchor.HorizontalSpread);
        Value(problems, "arm drop", 0.306f, rig.BodyAnchor.VerticalDrop);
        Value(problems, "arm pull", 0.180f, rig.BodyAnchor.ForwardPull);

        Camera eye = new(new Vector3(3f, 4f, 5f));
        Camera first = ThirdPersonCameraRig.Resolve(eye, Vector3.Zero, CameraViewMode.FirstPerson);
        Near(problems, "first person position", eye.Position, first.Position);
        Near(problems, "first person facing", eye.Front, first.Front);

        // Third person: 4.5 m behind the eye and 1.6 m above it, aimed 8 m ahead.
        Camera third = ThirdPersonCameraRig.Resolve(eye, Vector3.Zero, CameraViewMode.ThirdPerson);
        Vector3 behind = eye.Position - eye.HorizontalForward * 4.5f + Vector3.UnitY * 1.6f;
        Near(problems, "third person position", behind, third.Position);
        Near(problems, "third person facing", (eye.Position + eye.Front * 8f - behind).Normalized(), third.Front);
        RulesMeasure.AssertNone("R009", problems);
    }

    // These values are written in the code as literals, so they are to be exactly what they were.
    private static void Value<T>(List<string> problems, string what, T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"{what}: was {expected}, now {actual}"));
        }
    }

    private static void Near(List<string> problems, string what, Vector3 expected, Vector3 actual)
    {
        // Float round-off of the trigonometry and the normalising.
        if ((expected - actual).Length > 1e-3f)
        {
            problems.Add($"{what}: was {expected}, now {actual}");
        }
    }
}
