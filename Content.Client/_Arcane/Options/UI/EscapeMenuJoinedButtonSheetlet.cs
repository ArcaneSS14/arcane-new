using Content.Client.Stylesheets;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Sheetlets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Options.UI;

/// <summary>
/// Keeps vertically joined Escape Menu buttons centered without changing their theme textures or crop margins.
/// </summary>
[CommonSheetlet]
public sealed class EscapeMenuJoinedButtonSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, IButtonConfig
{
    public override StyleRule[] GetRules(T sheet, object config)
    {
        var standard = StyleBoxHelpers.BaseStyleBox(sheet);
        var sideMargin = Math.Max(standard.GetContentMargin(StyleBox.Margin.Left),
            standard.GetContentMargin(StyleBox.Margin.Right));

        return
        [
            Centered(StyleClass.ButtonOpenLeft, StyleBoxHelpers.OpenLeftStyleBox(sheet)),
            Centered(StyleClass.ButtonOpenRight, StyleBoxHelpers.OpenRightStyleBox(sheet)),
            Centered(StyleClass.ButtonOpenBoth, StyleBoxHelpers.SquareStyleBox(sheet)),
        ];

        StyleRule Centered(string shape, StyleBoxTexture box)
        {
            // StyleBox adds drawing padding to the content inset; preserve it for the original edge shape.
            box.ContentMarginLeftOverride = Math.Max(0, sideMargin - box.PaddingLeft);
            box.ContentMarginRightOverride = Math.Max(0, sideMargin - box.PaddingRight);
            return E<ContainerButton>()
                .Class(ContainerButton.StyleClassButton)
                .Class(EscapeMenu.JoinedButtonStyleClass)
                .Class(shape)
                .Box(box);
        }
    }
}
