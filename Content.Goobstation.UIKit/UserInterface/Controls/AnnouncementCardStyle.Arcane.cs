namespace Content.Goobstation.UIKit.UserInterface.Controls;

/// <summary>
/// Shares the announcement card palette with controls that preview an announcement.
/// </summary>
public static class AnnouncementCardStyle
{
    private static readonly Color BackgroundBase = Color.FromHex("#171D29");
    private static readonly Color BorderBase = Color.FromHex("#263448");

    public static Color Background(Color accent) =>
        Color.InterpolateBetween(BackgroundBase, accent, 0.13f);

    /// <summary>
    /// Background and stripe tones for the heading band; body text uses the quieter card background.
    /// </summary>
    internal static Color Header(Color accent) => Color.InterpolateBetween(BackgroundBase, accent, 0.28f);

    internal static Color Stripe(Color accent) => Color.InterpolateBetween(BackgroundBase, accent, 0.43f);

    public static Color Border(Color accent) => Color.InterpolateBetween(BorderBase, accent, 0.53f);

    public static Color Badge(Color accent) => Color.InterpolateBetween(accent, Color.White, 0.42f);
}
