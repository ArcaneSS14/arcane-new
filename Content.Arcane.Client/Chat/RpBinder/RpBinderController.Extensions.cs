using Content.Client.Options.UI;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Emotes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Chat.RpBinder;

public sealed partial class RpBinderController
{
    static RpBinderController()
    {
        OptionsMenu.ConfigureExtensions += ConfigureOptions;
        EmotesUIController.ConfigureWheelExtensions += ConfigureWheel;
    }

    private static void ConfigureOptions(OptionsMenu menu)
    {
        var tab = new RpBinderOptionsTab();
        menu.Tabs.AddChild(tab);
        TabContainer.SetTabTitle(tab, Loc.GetString("arcane-rp-title"));
        menu.ReloadExtensionLocalization += () =>
        {
            TabContainer.SetTabTitle(tab, Loc.GetString("arcane-rp-title"));
            tab.ReloadLocalization();
        };
        menu.ReloadExtensions += tab.ReloadValues;
    }

    private static void ConfigureWheel(IUserInterfaceManager manager, List<RadialMenuOptionBase> options) =>
        options.Add(manager.GetUIController<RpBinderController>().Wheel());
}
