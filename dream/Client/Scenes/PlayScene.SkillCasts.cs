using Dream.Rendering.Core;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.SkillContracts;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Scenes;

// The scene's side of casting the eight new skills.
public partial class PlayScene
{
    private CastBook? _castBook;
    private SkillCasting? _skillCasting;
    private AimPreview _aimPreview = AimPreview.None;

    // A fixed point instead of the cursor's; null in the game.
    internal Func<Vector3?>? SkillGroundPick { get; set; }

    internal bool PressSkill(int slot, string skillKey)
    {
        SendEconomyIntent((IPlayerActionPayload)new SkillUseIntent(skillKey));
        return true;
    }

    // C# prefers this one for a skill press: its parameter is the more specific type.
    private void SendEconomyIntent(SkillUseIntent intent) => PressSkill(-1, intent.SkillKey);

    internal void UpdateSkillCasting(KeyboardState? keys, MouseState? mouse, in WorldPointerState pointer, bool gateOpen)
    {
    }

    internal void AdvanceRunningCasts(float frameSeconds)
    {
    }

    partial void AdvanceCastStandIns();

    partial void AdvanceCastEffectStandIns();

    partial void OnOwnCastStarted(string skillKey, Vector3 direction);
}
