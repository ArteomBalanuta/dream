namespace Dream.Tests.Acceptance.WorldLook.Hits;

// Which kinds have no sound of their own: none that ships, or only ones another kind makes too, hurt or dying.
internal static class Own
{
    public static List<string> Without(IReadOnlyList<Voice> voices, Func<Voice, IReadOnlyList<string>> pick) =>
        [.. voices
            .Where(v => !pick(v).Any(sound => !voices.Any(other => other.Kind != v.Kind
                && (other.Hurt.Contains(sound) || other.Death.Contains(sound)))))
            .Select(v => $"{v.Kind} ({string.Join("+", v.Heard)})")];

    public static Voice MadeUp(string kind, string hurt, string death) => new(kind, [hurt], [death], []);
}
