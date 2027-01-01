using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// From a skill key to the request. Dash Strike and Leap Slam are predicted: they wait for Update of the same
// frame, when the cursor is known, and begin the own motion and copy with the command their request names.
// Every other skill goes out on the press, without aim or start command.
internal sealed class SkillCasting(ISkillCastingHost host, CastBook book)
{
    private const int MaxUnanswered = 8;

    // Presses no slot made, one for each predicted skill so that they do not replace each other; then one a slot.
    private const int Unslotted = 2;

    private readonly SkillDefinition?[] _pressed = new SkillDefinition?[Unslotted + InventoryConstants.QuickbarSlots];

    // Oldest first.
    private readonly (ulong Action, ulong Command)[] _unanswered = new (ulong, ulong)[MaxUnanswered];
    private int _unansweredCount;

    // What the ground shows while a point skill is aimed.
    public AimPreview Preview => AimPreview.None;

    // Ends an aim without a cast; true when there was one.
    public bool CancelAim() => false;

    // False when nothing was taken: the content has no such skill.
    public bool Press(int slot, string skillKey)
    {
        if (!ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill))
        {
            return false;
        }

        if (skill.Kind is not (SkillKind.DashStrike or SkillKind.LeapStrike))
        {
            host.Send(skill.Key, default, 0);
            return true;
        }

        if (slot < -1 || slot >= InventoryConstants.QuickbarSlots)
        {
            return false;
        }

        int unslotted = skill.Kind == SkillKind.DashStrike ? 0 : 1;
        _pressed[slot < 0 ? unslotted : Unslotted + slot] = skill;
        return true;
    }

    // Once a frame: casts what was pressed, in slot order. A closed gate drops it.
    public void Update(bool gateOpen)
    {
        for (int i = 0; i < _pressed.Length; i++)
        {
            if (_pressed[i] is not { } skill)
            {
                continue;
            }

            _pressed[i] = null;
            if (gateOpen)
            {
                Cast(skill);
            }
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
    }

    // For a new session: copies, presses and unanswered requests are gone.
    public void Clear()
    {
        Array.Clear(_pressed);
        _unansweredCount = 0;
        book.Clear();
    }

    private void Cast(SkillDefinition skill)
    {
        // Without the id the server lists the own casts under, its entry would stand beside the own copy.
        int actorId = host.LocalActorId;
        if (actorId == 0)
        {
            return;
        }

        ulong command = host.NextCommand;
        Vector3 feet = host.Feet;
        bool aimed = skill.Kind == SkillKind.LeapStrike
            ? TryAimLeap(skill, feet, command, out SkillAimData aim)
            : TryAimDash(skill, command, out aim);
        if (!aimed)
        {
            return;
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

        _unanswered[_unansweredCount++] = (sequence, command);
    }

    private bool TryAimDash(SkillDefinition skill, ulong command, out SkillAimData aim)
    {
        aim = new SkillAimData(CastWire.Flatten(host.Facing), null, default);
        return Passes(skill, in aim, command);
    }

    // The point under the cursor, moved into range; what is sent is where the leap comes down.
    private bool TryAimLeap(SkillDefinition skill, Vector3 feet, ulong command, out SkillAimData aim)
    {
        aim = default;

        // Said before any look for ground, which outside Combat mode is beside the point.
        if (host.Mode != PlayerInteractionMode.Combat)
        {
            Show(CastRefusal.NotInCombat);
            return false;
        }

        if (!host.TryPickGround(out Vector3 point))
        {
            Show(CastRefusal.NoGround);
            return false;
        }

        Vector3 facing = host.Facing;
        Vector3 wanted = SkillAim.ClampToRange(feet, point, skill.Range);
        SkillAimData asked = new(SkillAim.DirectionTo(feet, wanted, facing), wanted, default);
        if (!Passes(skill, in asked, command))
        {
            return false;
        }

        LandingResult landing = host.CheckLanding(wanted, skill.Range);
        if (landing.Problem != LandingProblem.None)
        {
            Show(CastChecks.Of(landing.Problem));
            return false;
        }

        aim = new SkillAimData(SkillAim.DirectionTo(feet, landing.Ground, facing), landing.Ground, landing.Place);
        return true;
    }

    private bool Passes(SkillDefinition skill, in SkillAimData aim, ulong command)
    {
        if (host.Check(skill.Key, in aim, command, 0, false) is not { } refusal || refusal == CastRefusal.None)
        {
            return true;
        }

        Show(refusal);
        return false;
    }

    private void Show(CastRefusal refusal) => host.ShowReason(CastChecks.Say(refusal));

    private void Forget(int index)
    {
        _unansweredCount--;
        Array.Copy(_unanswered, index + 1, _unanswered, index, _unansweredCount - index);
    }
}
