using System.Text.RegularExpressions;

namespace Dream.Tests.Acceptance.WorldLook.History;

// What the landings are searched for. The names are those of the contracts, of the base, or of `done` of a slice.
internal static class Signs
{
    public static Sign Daylight { get; } = Order.Use("a use of DayLook", @"\bDayLook\b");

    // The page "Picture" of S12 has the rows Screen Shake and Flashes, and Game publishes LookSettings.
    public static Sign[] Settings { get; } =
    [
        Order.Use("a call of LookSettings.Publish", @"\bLookSettings\.Publish\b"),
        Order.Use("the row \"Screen Shake\"", "(?i)\"Screen Shake\""),
        Order.Use("the row \"Flashes\"", "(?i)\"Flashes\""),
    ];

    public static Sign Kick { get; } = Order.Use("a use of ScreenKick", @"\bScreenKick\b|\b_screenKick\b");

    // The work that is judged under the daylight: what the other contracts carry.
    public static Sign[] Effects { get; } =
    [
        Order.Use("a use of FirePoints", @"\bFirePoints\b"),
        Order.Use("a use of ContactShades", @"\bContactShades\b"),
        Kick,
        Order.Use("a use of FeelMoments", @"\bFeelMoments\b"),
    ];

    // A flash that obeys the setting reads it; HitReactions (S12) is what flashes a struck enemy.
    public static Sign Flash { get; } = Order.Use("a flash (.Flashes or HitReactions)", @"\.Flashes\b|\bHitReactions\b");

    // Slice S12: FxSimulation as partial files.
    public static Sign Split { get; } = new("FxSimulation in two files or more", files =>
        files.Count(file => Regex.IsMatch(file.Text, @"\bpartial\s+class\s+FxSimulation\b")) >= 2);

    // What R149 puts before the switch for shadows: ground marks, hits, mist by day, target frame.
    public static Sign[] BeforeShadowSwitch { get; } =
    [
        Order.Use("ground marks (ContactShades)", @"\bContactShades\b"),
        Order.Use("hits (HitReactions)", @"\bHitReactions\b"),
        Order.Use("mist by day (MistLook.Veil)", @"\bMistLook\.Veil\b"),
        Order.Use("the target (CombatFocus.On)", @"\bCombatFocus\.On\b"),
    ];

    // The menu's table of passes (LookPassSupport, S12) names every pass long before the switch works.
    public static Sign ShadowSwitch { get; } = Order.Use(
        "the switch for shadows (LookPass.Shadows)",
        @"\bLookPass\.Shadows\b",
        "dream/Rendering/Ui/Menu/", "dream/Client/Menu/", "/LookPassSupport");

    // R017 and R150.
    public static string? DaylightFirst(IReadOnlyList<Landing> landings) => Order.Fault(landings, [Daylight], Effects);
}
