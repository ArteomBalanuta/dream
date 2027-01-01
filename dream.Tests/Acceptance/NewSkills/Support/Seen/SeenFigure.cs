using System.Collections;
using System.Text.Json;
using Dream.Client.Presentation;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Models;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Seen;

// The figure of another player as the scene shows it, through names the game has at the base.
internal static class SeenFigure
{
    // Every new character holds a torch. Its flame flickers over the ground around them, which would drown what a cast
    // changes, so the scene's player and the casters put it away.
    private static InventoryUnequipIntent Torch => new(EquipmentSlots.ToSlotIndex(EquipmentSlot.OffHand));

    public static void Douse(Stage stage)
    {
        stage.Late.Call(stage.Scene, "SendEconomyIntent", Torch);
        stage.Step(20);
    }

    public static void Douse(Fighter fighter, string id)
    {
        Answer answer = fighter.Send(Torch);
        Xunit.Assert.True(answer.Accepted, $"{id}: the torch could not be put away: {answer.Reason}");
    }

    public static AnimatedModelInstance? Instance(Stage stage, int actorId)
    {
        IDictionary models = stage.Late.Get<IDictionary>(stage.Render.RemotePlayers, "_playerModels");
        if (!models.Contains(actorId))
        {
            return null;
        }

        return stage.Late.Call(models[actorId]!, "TryGet") is true ? (AnimatedModelInstance)stage.Late.LastArguments[1]! : null;
    }

    // The joints as the playing clip has put them, without the facing and the place.
    public static float[] Pose(AnimatedModelInstance instance)
    {
        float[] pose = new float[instance.Pose.NodeCount * 12];
        for (int i = 0; i < instance.Pose.NodeCount; i++)
        {
            System.Numerics.Matrix4x4 m = instance.Pose.GetNodeLocalMatrix(i);
            new[] { m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33, m.M41, m.M42, m.M43 }.CopyTo(pose, i * 12);
        }

        return pose;
    }

    // Where the scene draws the player and where it has them look; null while it does not show them.
    public static InterpolatedActorPose? Shown(Stage stage, int actorId)
    {
        object presenter = stage.Late.Get(stage.Scene, "_scenePresenter")!;
        double tick = stage.Late.Get<double>(stage.Scene, "RemotePlayerRenderTick");
        var states = (IReadOnlyList<RemotePlayerPresentationState>)stage.Late.Call(presenter, "BuildRemotePlayerStates", tick)!;
        foreach (RemotePlayerPresentationState state in states)
        {
            if (state.ActorId == actorId)
            {
                return state.Pose;
            }
        }

        return null;
    }

    // The part of the picture a figure at this body centre can cover, its arms and weapon included.
    public static Box Around(Stage stage, Vector3 body, float reach = 1.1f)
    {
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (float x in new[] { -reach, reach })
        {
            foreach (float y in new[] { -1f, 1.4f })
            {
                foreach (float z in new[] { -reach, reach })
                {
                    Vector2 pixel = stage.ToPixel(body + new Vector3(x, y, z));
                    (left, top) = (MathF.Min(left, pixel.X), MathF.Min(top, pixel.Y));
                    (right, bottom) = (MathF.Max(right, pixel.X), MathF.Max(bottom, pixel.Y));
                }
            }
        }

        return new Box((int)left, (int)top, (int)right, (int)bottom);
    }

    // Every string in the row of the table of graphics-overhaul that is about this skill; none when there is no table.
    public static IReadOnlyCollection<string> TableNames(string skillKey)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "animations", "actions.json");
        if (!File.Exists(path))
        {
            return [];
        }

        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(path));
        HashSet<string> names = [];
        Find(table.RootElement);
        return names;

        void Find(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in node.EnumerateObject())
                {
                    bool named = property.Name == skillKey
                        || (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() == skillKey);
                    if (named)
                    {
                        Collect(property.Value.ValueKind == JsonValueKind.String ? node : property.Value);
                    }

                    Find(property.Value);
                }
            }
            else if (node.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in node.EnumerateArray())
                {
                    Find(item);
                }
            }
        }

        void Collect(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.String && node.GetString() != skillKey)
            {
                names.Add(node.GetString()!);
            }
            else if (node.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in node.EnumerateObject())
                {
                    Collect(property.Value);
                }
            }
            else if (node.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in node.EnumerateArray())
                {
                    Collect(item);
                }
            }
        }
    }
}
