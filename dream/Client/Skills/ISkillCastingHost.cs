using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// What a cast is aimed with. Direction: horizontal, length 1. Target: the place on the ground of a leap.
// LeapPlace: where the own body comes down. Nothing of it is set for a skill that is only sent.
internal readonly record struct SkillAimData(Vector3? Direction, Vector3? Target, Vector3 LeapPlace);

// The seam between the casting logic and the scene.
internal interface ISkillCastingHost
{
    // The actor id under which the server lists this player's casts; 0 while it is unknown.
    int LocalActorId { get; }

    // The command the next prediction tick will use.
    ulong NextCommand { get; }

    // On the ground under the own body.
    Vector3 Feet { get; }

    // The cursor's facing when it owns the facing, else the horizontal forward.
    Vector3 Facing { get; }

    // The feet of the enemy under the cursor, else the ground there. False over no ground.
    bool TryPickGround(out Vector3 point);

    // That quickbar key is down.
    bool IsHeld(int slot);

    bool IsAlive { get; }

    // The same place at the height of the ground there; the point as it is where there is none.
    Vector3 OnGround(Vector3 point);

    // The place check of Falling Star; place is the ground there.
    CastRefusal CheckStarPlace(string skillKey, Vector3 target, out Vector3 place);

    // The checks of a cast with what the client knows at that command; null when nothing is against it.
    // manaHeld: the cost of the casts not answered yet. unanswered: this skill is among them.
    CastRefusal? Check(string skillKey, in SkillAimData aim, ulong command, int manaHeld, bool unanswered);

    LandingResult CheckLanding(Vector3 target, float range);

    // Queues the request and returns its action sequence. command 0: the request names no start command.
    ulong Send(string skillKey, in SkillAimData aim, ulong command);

    // The mode that counts for NextCommand.
    PlayerInteractionMode Mode { get; }

    // Begins the own body's motion with that command.
    CastRefusal BeginLocalMove(string skillKey, in SkillAimData aim, ulong command);

    // Takes back the motion that began with that command.
    void EndLocalMove(ulong command);

    void ShowReason(string reason);
}
