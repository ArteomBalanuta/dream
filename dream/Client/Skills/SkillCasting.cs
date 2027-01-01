using Dream.Multiplayer.Protocol;

namespace Dream.Client.Skills;

internal sealed class SkillCasting(ISkillCastingHost host, CastBook book)
{
    public bool Press(int slot, string skillKey)
    {
        host.Send(skillKey, default, 0);
        return true;
    }

    public void Update(bool gateOpen)
    {
    }

    public void ObserveResult(AuthoritativeActionResult result)
    {
    }

    public void Clear() => book.Clear();
}
