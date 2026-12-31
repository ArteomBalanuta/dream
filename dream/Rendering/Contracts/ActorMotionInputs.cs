using OpenTK.Mathematics;

namespace Dream.Rendering.Contracts;

public enum ActorKind : byte { LocalPlayer, RemotePlayer, Villager, Enemy }

// LocalPlayer always has id 0, so it cannot collide with a server-numbered remote player.
public readonly record struct ActorKey(ActorKind Kind, int Id);

// The facts about one actor in one frame. Speeds are in world units per second. A serial is compared,
// never counted: the first value seen is the baseline. The skill fields describe one cast, so casts
// that arrive together are handed over one per frame. The struct is a value; nobody keeps it.
public readonly record struct ActorMotionInputs(
    ActorKey Actor,
    string? Identity,               // session id or NPC key; a new value under the same key is a new actor
    Vector3 Position,               // body centre as drawn this frame
    Vector3 Facing,                 // as drawn this frame, need not be unit length
    Vector3 Velocity,               // world units/s of the body at the drawn moment, corrections excluded
    bool MoveIntent,                // local: a movement input is held; remote: the newest sample still moves
    bool Grounded,
    bool IsAlive,
    bool Discontinuity,             // teleport, snap, join, respawn, noclip: do not blend from before
    int AttackSerial = 0,
    float AttackIntervalSeconds = 0f,   // 0 = unknown
    float StrikeInSeconds = 0f,     // seconds until the damage tick is drawn; 0 for the local player
    int SkillSerial = 0,            // grows by exactly 1 with each accepted cast handed over, whatever the skill; at most one a frame
    string? SkillKey = null,        // key of the cast handed over last, as in skills.json and ActionTable; the skill fields below are that cast's
    float SkillAgeSeconds = float.PositiveInfinity,
    Vector3 SkillDirection = default,   // its aim, horizontal; zero = straight ahead
    ReadOnlyMemory<float> SkillMarks = default,   // when its marks fall, in seconds after the cast, ascending; empty = the clip's own times
    bool SkillNeedsCombat = false,  // this cast ends when its actor leaves Combat
    bool InCombat = true,           // the actor is in Combat mode now, whatever was cast last
    int HitSerial = 0,
    Vector3 HitFrom = default,      // unit direction from the victim to the attacker; zero = unknown
    string? MainHand = null,        // visual ids as shown, the gear preview included
    string? OffHand = null,
    bool WearsCloth = false);       // something is worn on back, body or legs: simulate the cloth joints
