using System.Globalization;
using Content.Client.Localizations;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Mech;

internal sealed class LocalizedMechPanel(Action refreshText) : BoxContainer
{
    private readonly DynamicLocalizationManager _localization = IoCManager.Resolve<DynamicLocalizationManager>();

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += Refresh;
        refreshText();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= Refresh;
        base.ExitedTree();
    }

    private void Refresh(CultureInfo previous, CultureInfo current) => refreshText();
}
