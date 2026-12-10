using Content.Client.Stylesheets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Options.UI;

public sealed partial class EscapeMenu
{
    internal const string JoinedButtonStyleClass = "escapeMenuJoinedButton";

    private void InitializeJoinedSections()
    {
        ConnectSection(CommunityButtons);
        ConnectSection(HelpButtons);
        ConnectSection(PersonalButtons);
        ConnectSection(ExitButtons);
    }

    private static void ConnectSection(BoxContainer section)
    {
        foreach (var child in section.Children)
        {
            if (child is ContainerButton button)
            {
                button.AddStyleClass(JoinedButtonStyleClass);
                button.OnVisibilityChanged += _ => UpdateConnectedEdges(section);
            }
        }

        UpdateConnectedEdges(section);
    }

    private static void UpdateConnectedEdges(BoxContainer section)
    {
        ContainerButton? top = null;
        ContainerButton? bottom = null;
        foreach (var child in section.Children)
        {
            if (child is not ContainerButton { Visible: true } button)
                continue;

            top ??= button;
            bottom = button;
        }

        foreach (var child in section.Children)
        {
            if (child is not ContainerButton button)
                continue;

            var shape = !button.Visible || top == bottom
                ? null
                : button == top
                    ? StyleClass.ButtonOpenLeft
                    : button == bottom
                        ? StyleClass.ButtonOpenRight
                        : StyleClass.ButtonOpenBoth;

            SetShapeClass(button, StyleClass.ButtonOpenLeft, shape);
            SetShapeClass(button, StyleClass.ButtonOpenRight, shape);
            SetShapeClass(button, StyleClass.ButtonOpenBoth, shape);
        }
    }

    private static void SetShapeClass(ContainerButton button, string styleClass, string? shape)
    {
        if (styleClass == shape)
            button.AddStyleClass(styleClass);
        else
            button.RemoveStyleClass(styleClass);
    }
}
