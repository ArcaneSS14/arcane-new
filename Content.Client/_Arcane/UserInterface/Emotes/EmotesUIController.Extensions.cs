using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;

namespace Content.Client.UserInterface.Systems.Emotes;

public sealed partial class EmotesUIController
{
    /// <summary>
    /// Lets client modules append options to the native emote wheel without owning its lifecycle.
    /// </summary>
    public static event Action<IUserInterfaceManager, List<RadialMenuOptionBase>>? ConfigureWheelExtensions;

    private IEnumerable<RadialMenuOptionBase> AddWheelExtensions(IEnumerable<RadialMenuOptionBase> options)
    {
        if (ConfigureWheelExtensions is not { } configure)
            return options;

        var extended = new List<RadialMenuOptionBase>(options);
        configure(UIManager, extended);
        return extended;
    }
}
