// Arcane-Start
namespace Content.Goobstation.UIKit.UserInterface.Controls;

/// <summary>
/// Shares the announcement card palette with controls that preview an announcement.
/// </summary>
public static class AnnouncementCardStyle
{
    private static readonly Color BackgroundBase = Color.FromHex("#171D29");
    private static readonly Color BorderBase = Color.FromHex("#263448");

    public static Color Background(Color accent, bool highlighted = false) =>
        Color.InterpolateBetween(BackgroundBase, accent, highlighted ? 0.25f : 0.13f);

    public static Color Border(Color accent) => Color.InterpolateBetween(BorderBase, accent, 0.53f);

    public static Color Badge(Color accent) => Color.InterpolateBetween(accent, Color.White, 0.42f);
}
// Arcane-End
