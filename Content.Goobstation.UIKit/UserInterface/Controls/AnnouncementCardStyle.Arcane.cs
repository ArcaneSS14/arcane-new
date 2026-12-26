namespace Content.Goobstation.UIKit.UserInterface.Controls;

/// <summary>
/// Defines the shared broadcast palette for chat and the admin preview.
/// </summary>
public static class AnnouncementCardStyle
{
    private static readonly Color BodyBase = Color.FromHex("#0D1119");
    private static readonly Color HeaderBase = Color.FromHex("#11151C");

    internal static Color Background(Color accent) =>
        Color.InterpolateBetween(BodyBase, accent, 0.055f);

    internal static Color Header(Color accent, bool urgent) =>
        Color.InterpolateBetween(HeaderBase, accent, urgent ? 0.28f : 0.24f);

    internal static Color Stripe(Color accent, bool urgent) =>
        Color.InterpolateBetween(HeaderBase, accent, urgent ? 0.44f : 0.38f);

    internal static Color Border(Color accent, bool urgent) =>
        Color.InterpolateBetween(HeaderBase, accent, urgent ? 0.48f : 0.37f);

    /// <summary>
    /// Centers visible glyphs on a band and snaps the baseline without biasing it upward.
    /// </summary>
    internal static float CenterInk(float center, int above, int below) =>
        MathF.Ceiling(center + (above - below) / 2f);

    public static Color Heading(Color accent) => Color.InterpolateBetween(accent, Color.White, 0.58f);

    public static Color Badge(Color accent) => Color.InterpolateBetween(accent, Color.White, 0.72f);

    public static Color IconBackground(Color accent) => Color.InterpolateBetween(BodyBase, accent, 0.1f);

    public static Color IconBorder(Color accent) => Color.InterpolateBetween(HeaderBase, accent, 0.49f);
}
