namespace Content.Goobstation.UIKit.UserInterface.Controls;

/// <summary>
/// Shares the announcement card palette with controls that preview an announcement.
/// </summary>
public static class AnnouncementCardStyle
{
    private static readonly Color BackgroundBase = Color.FromHex("#171D29");
    private static readonly Color BorderBase = Color.FromHex("#263448");

    public static Color Background(Color accent, bool urgent = false) =>
        Color.InterpolateBetween(BackgroundBase, accent, urgent ? 0.23f : 0.13f);

    /// <summary>
    /// Background and stripe tones for the heading band; body text uses the quieter card background.
    /// </summary>
    internal static Color Header(Color accent, bool urgent) =>
        Color.InterpolateBetween(BackgroundBase, accent, urgent ? 0.37f : 0.28f);

    internal static Color Stripe(Color accent, bool urgent) =>
        Color.InterpolateBetween(BackgroundBase, accent, urgent ? 0.52f : 0.43f);

    public static Color Border(Color accent, bool urgent = false) =>
        Color.InterpolateBetween(BorderBase, accent, urgent ? 0.85f : 0.53f);

    public static Color Badge(Color accent) => Color.InterpolateBetween(accent, Color.White, 0.42f);
}
