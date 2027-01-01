using Dream.Rendering.SkillClips;

namespace Dream.Client.Scenes;

// The stand-in swings of the running casts on the local avatar. The arm of another player's figure does not
// swing yet.
public partial class PlayScene
{
    private CastStandIns? _castStandIns;
    private OwnFigureSwings? _ownFigureSwings;

    partial void AdvanceCastStandIns() =>
        (_castStandIns ??= new CastStandIns()).Advance(_castBook!, _ownFigureSwings ??= new OwnFigureSwings(this));

    // Raises the counters the local avatar's animation compares.
    private sealed class OwnFigureSwings(PlayScene scene) : IOldFigureSwings
    {
        public bool HoldsBow(int casterId) => scene.ActorHoldsBow(casterId);

        public void Start(int casterId, OldFigureSwing swing)
        {
            if (casterId != scene._serverLocalActorId)
            {
                return;
            }

            if (swing == OldFigureSwing.Cut)
            {
                scene._localSkillSwingSerial++;
            }
            else
            {
                scene._localAttackSerial++;
            }
        }
    }
}
