using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// From a skill key to the request. Cleave, Bolt and Mend go out on the press, without aim or start command.
// The eight wait for Update of the same frame, when the cursor is known, and begin the own motion and copy
// with the command their request names. Leap Slam and Falling Star are aimed while their key is held.
internal sealed class SkillCasting(ISkillCastingHost host, CastBook book)
{
    private const int MaxUnanswered = 8;

    // Presses no slot made, one for each of the eight so that they do not replace each other; then one a slot.
    private const int Unslotted = 8;

    private readonly SkillDefinition?[] _pressed = new SkillDefinition?[Unslotted + InventoryConstants.QuickbarSlots];

    // Oldest first.
    private readonly (ulong Action, ulong Command, SkillDefinition Skill)[] _unanswered =
        new (ulong, ulong, SkillDefinition)[MaxUnanswered];

    private int _unansweredCount;

    // The highest slot that sent one of the old three this frame: an aim of a lower one has already ended.
    private int _oldSlot = -1;

    private SkillDefinition? _aimed;
    private int _aimSlot;

    // What the ground shows while a point skill is aimed.
    public AimPreview Preview { get; private set; }

    // False when nothing was taken: the content has no such skill.
    public bool Press(int slot, string skillKey)
    {
        if (!ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill))
        {
            return false;
        }

        if (!CastWire.TryGetListed(skill.Key, out _))
        {
            CancelAim();
            _oldSlot = Math.Max(_oldSlot, slot);
            host.Send(skill.Key, default, 0);
            return true;
        }

        if (slot < -1 || slot >= InventoryConstants.QuickbarSlots)
        {
            return false;
        }

        if (slot >= 0)
        {
            _pressed[Unslotted + slot] = skill;
            return true;
        }

        for (int i = 0; i < Unslotted; i++)
        {
            if (_pressed[i] is null || ReferenceEquals(_pressed[i], skill))
            {
                _pressed[i] = skill;
                break;
            }
        }

        return true;
    }

    // Ends an aim without a cast; true when there was one.
    public bool CancelAim()
    {
        Preview = AimPreview.None;
        if (_aimed is null)
        {
            return false;
        }

        _aimed = null;
        return true;
    }

    // Once a frame: takes what was pressed, in slot order, and looks after the aim. A closed gate drops both.
    public void Update(bool gateOpen)
    {
        if (!gateOpen)
        {
            DropPresses();
            CancelAim();
            return;
        }

        if (_aimed is not null && (!host.IsAlive || host.Mode != PlayerInteractionMode.Combat))
        {
            CancelAim();
        }

        for (int i = 0; i < _pressed.Length; i++)
        {
            if (_pressed[i] is not { } skill)
            {
                continue;
            }

            _pressed[i] = null;
            CancelAim();
            Take(i < Unslotted ? -1 : i - Unslotted, skill);
        }

        _oldSlot = -1;
        if (_aimed is not { } aimed)
        {
            Preview = AimPreview.None;
        }
        else if (host.IsHeld(_aimSlot))
        {
            Preview = Look(aimed);
        }
        else
        {
            CancelAim();
            Cast(aimed);
        }
    }

    public void ObserveResult(AuthoritativeActionResult result)
    {
        for (int i = 0; i < _unansweredCount; i++)
        {
            if (_unanswered[i].Action != result.ActionSequence)
            {
                continue;
            }

            ulong command = _unanswered[i].Command;
            Forget(i);
            if (result.Accepted)
            {
                book.ConfirmLocal(command, result.ServerTick);
            }
            else
            {
                book.EndLocal(command);
                host.EndLocalMove(command);
            }

            return;
        }

        if (result.Accepted
            && result.Payload is AbilityUsedResult used
            && CastWire.TryGetListed(used.Key, out SkillDefinition skill))
        {
            ShowUnasked(skill, result.ServerTick);
        }
    }

    // For a new session: copies, presses, the aim and unanswered requests are gone.
    public void Clear()
    {
        DropPresses();
        CancelAim();
        _unansweredCount = 0;
        book.Clear();
    }

    private void DropPresses()
    {
        Array.Clear(_pressed);
        _oldSlot = -1;
    }

    private void Take(int slot, SkillDefinition skill)
    {
        // A point skill whose key is still down is aimed first.
        if (!CastChecks.NeedsTarget(skill.Kind) || slot < 0 || !host.IsHeld(slot))
        {
            Cast(skill);
        }
        else if (host.LocalActorId != 0 && MayAim() && slot > _oldSlot)
        {
            _aimed = skill;
            _aimSlot = slot;
        }
    }

    // Said before any look for ground, which for a dead player or outside Combat mode is beside the point.
    private bool MayAim()
    {
        if (!host.IsAlive)
        {
            Show(CastRefusal.Dead);
            return false;
        }

        if (host.Mode != PlayerInteractionMode.Combat)
        {
            Show(CastRefusal.NotInCombat);
            return false;
        }

        return true;
    }

    private AimPreview Look(SkillDefinition skill)
    {
        if (!TryPickInRange(skill, host.Feet, out Vector3 wanted))
        {
            return AimPreview.None;
        }

        CastRefusal refusal = CheckPlace(skill, wanted, out Vector3 place, out _, out bool shortened);
        float radius = SkillShapes.HitRadius(skill);
        return refusal != CastRefusal.None
            ? new AimPreview(true, skill.Key, wanted, radius, AimVerdict.Blocked, CastChecks.Say(refusal))
            : new AimPreview(
                true, skill.Key, place, radius, shortened ? AimVerdict.Shortened : AimVerdict.Possible, null);
    }

    // The point under the cursor, moved into range and then back onto the ground.
    private bool TryPickInRange(SkillDefinition skill, Vector3 feet, out Vector3 wanted)
    {
        wanted = default;
        if (!host.TryPickGround(out Vector3 point))
        {
            return false;
        }

        wanted = SkillAim.ClampToRange(feet, point, skill.Range);
        if (wanted != point)
        {
            float higher = float.IsFinite(point.Y) && point.Y > feet.Y ? point.Y : feet.Y;
            wanted = host.OnGround(new Vector3(wanted.X, higher + LandingCheck.MaxRise, wanted.Z));
        }

        return true;
    }

    // place is what the mark shows and the request names; leapPlace is where the own body comes down.
    private CastRefusal CheckPlace(
        SkillDefinition skill, Vector3 wanted, out Vector3 place, out Vector3 leapPlace, out bool shortened)
    {
        leapPlace = default;
        shortened = false;
        if (skill.Kind != SkillKind.LeapStrike)
        {
            return host.CheckStarPlace(skill.Key, wanted, out place);
        }

        LandingResult landing = host.CheckLanding(wanted, skill.Range);
        place = landing.Ground;
        leapPlace = landing.Place;
        shortened = landing.Shortened;
        return CastChecks.Of(landing.Problem);
    }

    private void Cast(SkillDefinition skill)
    {
        // Without the id the server lists the own casts under, its entry would stand beside the own copy.
        int actorId = host.LocalActorId;
        bool atPoint = CastChecks.NeedsTarget(skill.Kind);
        if (actorId == 0 || (atPoint && !MayAim()))
        {
            return;
        }

        ulong command = host.NextCommand;
        Vector3 feet = host.Feet;
        Vector3 facing = host.Facing;
        Vector3 wanted = default;
        SkillAimData aim = new(CastWire.Flatten(facing), null, default);
        if (atPoint)
        {
            if (!TryPickInRange(skill, feet, out wanted))
            {
                Show(CastRefusal.NoGround);
                return;
            }

            aim = new SkillAimData(SkillAim.DirectionTo(feet, wanted, facing), wanted, default);
        }

        CountUnanswered(skill, command, out int manaHeld, out bool unanswered);
        if (host.Check(skill.Key, in aim, command, manaHeld, unanswered) is { } refused && refused != CastRefusal.None)
        {
            Show(refused);
            return;
        }

        if (atPoint)
        {
            CastRefusal blocked = CheckPlace(skill, wanted, out Vector3 place, out Vector3 leapPlace, out _);
            if (blocked != CastRefusal.None)
            {
                Show(blocked);
                return;
            }

            aim = new SkillAimData(SkillAim.DirectionTo(feet, place, facing), place, leapPlace);
        }

        // The body first: what will not move is not sent.
        CastRefusal refusal = host.BeginLocalMove(skill.Key, aim, command);
        if (refusal != CastRefusal.None)
        {
            Show(refusal);
            return;
        }

        ulong sequence = host.Send(skill.Key, aim, command);
        book.StartLocal(skill.Key, actorId, command, feet, aim.Direction!.Value, aim.Target);
        if (_unansweredCount == MaxUnanswered)
        {
            Forget(0);
        }

        _unanswered[_unansweredCount++] = (sequence, command, skill);
    }

    // What the casts without an answer may still take. One older than any skill lasts is taken to be lost,
    // so that a lost answer cannot lock a skill.
    private void CountUnanswered(SkillDefinition skill, ulong command, out int manaHeld, out bool unanswered)
    {
        manaHeld = 0;
        unanswered = false;
        for (int i = 0; i < _unansweredCount; i++)
        {
            (_, ulong sent, SkillDefinition held) = _unanswered[i];
            if (command > sent && command - sent > SkillTiming.MaxTicks)
            {
                continue;
            }

            manaHeld += held.ManaCost;
            unanswered |= ReferenceEquals(held, skill);
        }
    }

    // The server accepted one of the eight that this client did not ask for: clip and effect are shown, the
    // body follows the server's corrections.
    private void ShowUnasked(SkillDefinition skill, ulong serverTick)
    {
        for (int i = 0; i < _unansweredCount; i++)
        {
            if (ReferenceEquals(_unanswered[i].Skill, skill))
            {
                return;
            }
        }

        for (int i = 0; i < book.Count; i++)
        {
            ref readonly RunningCast cast = ref book[i];
            if (cast.IsLocal && cast.SkillKey == skill.Key && !cast.Ended && cast.AgeSeconds < cast.Marks.Span[^1])
            {
                return;
            }
        }

        ulong command = host.NextCommand;
        // Confirmed only when it was listed: else the tick would go to another cast of that command.
        if (book.StartLocal(skill.Key, host.LocalActorId, command, host.Feet, host.Facing, null) != 0)
        {
            book.ConfirmLocal(command, serverTick);
        }
    }

    private void Show(CastRefusal refusal) => host.ShowReason(CastChecks.Say(refusal));

    private void Forget(int index)
    {
        _unansweredCount--;
        Array.Copy(_unanswered, index + 1, _unanswered, index, _unansweredCount - index);
    }
}
