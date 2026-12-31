using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// A foot that landed in the newest frame.
internal readonly record struct FootContact(ActorKey Actor, int Foot, Vector3 Position, float Speed);

internal sealed class ContactFeed
{
    public ReadOnlySpan<FootContact> Contacts => default;
}
