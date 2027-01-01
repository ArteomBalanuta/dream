namespace Dream.Rendering.SkillClips;

// The swings the old figure can already play.
public enum OldFigureSwing : byte { Cut, Blow, Shot }

public interface IOldFigureSwings
{
    bool HoldsBow(int casterId);
    void Start(int casterId, OldFigureSwing swing);
}
