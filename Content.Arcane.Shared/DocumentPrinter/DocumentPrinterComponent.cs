using Robust.Shared.Audio;

namespace Content.Arcane.Shared.DocumentPrinter;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DocumentPrinterComponent : Component
{
    [DataField]
    public SoundSpecifier SwitchSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    [DataField, AutoNetworkedField]
    public bool IsOnAutocomplete = true;
}
