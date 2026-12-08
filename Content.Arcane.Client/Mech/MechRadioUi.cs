using Content.Client.UserInterface.Fragments;
using Content.Shared.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Client.Mech;

public sealed partial class MechRadioUi : UIFragment
{
    private BoxContainer? _fragment;
    private Button? _speaker;
    private Button? _microphone;
    private OptionButton? _channel;
    private MechRadioUiState? _state;
    private IPrototypeManager _prototypes = default!;

    public override Control GetUIFragmentRoot() => _fragment!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (fragmentOwner is not { } equipment)
            return;

        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        var netEquipment = IoCManager.Resolve<IEntityManager>().GetNetEntity(equipment);
        _fragment = new LocalizedMechPanel(RefreshText) { Orientation = BoxContainer.LayoutOrientation.Vertical };
        _speaker = new Button { Disabled = true };
        _microphone = new Button { Disabled = true };
        _channel = new OptionButton { Disabled = true };
        _fragment.AddChild(_channel);
        _fragment.AddChild(_speaker);
        _fragment.AddChild(_microphone);
        _speaker.OnPressed += _ => userInterface.SendMessage(new MechRadioCommandMessage(netEquipment, MechRadioCommand.ToggleReceiver));
        _microphone.OnPressed += _ => userInterface.SendMessage(new MechRadioCommandMessage(netEquipment, MechRadioCommand.ToggleMicrophone));
        _channel.OnItemSelected += args =>
        {
            if (_state is { } state && args.Id >= 0 && args.Id < state.Channels.Length)
                userInterface.SendMessage(new MechRadioCommandMessage(netEquipment, MechRadioCommand.SetChannel, state.Channels[args.Id]));
        };
        RefreshText();
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not MechRadioUiState radio || _channel is null || _speaker is null || _microphone is null)
            return;

        var changedChannels = _state == null || !_state.Channels.AsSpan().SequenceEqual(radio.Channels);
        _state = radio;
        _speaker.Disabled = false;
        _microphone.Disabled = false;
        _channel.Disabled = radio.Channels.Length < 2;
        if (changedChannels)
            RebuildChannels();

        SelectChannel();
        RefreshButtons();
    }

    private void RefreshText()
    {
        RebuildChannels();
        SelectChannel();
        RefreshButtons();
    }

    private void RefreshButtons()
    {
        if (_speaker is null || _microphone is null)
            return;

        _speaker.Text = Loc.GetString(_state?.Receiver == true
            ? "arcane-mech-radio-receiver-off"
            : "arcane-mech-radio-receiver-on");
        _microphone.Text = Loc.GetString(_state?.Microphone == true
            ? "arcane-mech-radio-microphone-off"
            : "arcane-mech-radio-microphone-on");
    }

    private void RebuildChannels()
    {
        if (_channel is null || _state is not { } state)
            return;

        _channel.Clear();
        for (var i = 0; i < state.Channels.Length; i++)
        {
            if (_prototypes.TryIndex(state.Channels[i], out var channel))
                _channel.AddItem(channel.LocalizedName, i);
        }
    }

    private void SelectChannel()
    {
        if (_channel is null || _state?.Channel is not { } current)
            return;

        var id = Array.IndexOf(_state.Channels, current);
        if (id >= 0)
            _channel.TrySelectId(id);
    }
}
