using System.Globalization;
using Content.Shared._Arcane.Chemistry;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class NanoChemWindow
{
    private NanoChemSettings _terminalSettings = NanoChemSettings.Standard;
    private Label? _presetResult;
    private bool _canEditSettings;
    private Func<NanoChemSettings?>? _readSettingsDraft;

    internal void SetAuthoritativeSettings(NanoChemSettings settings, bool canEdit)
    {
        var changed = _terminalSettings != settings;
        var declined = _submittedSettings is { } submitted && settings != submitted;
        _submittedSettings = null;
        ApplySettings(settings, canEdit, force: declined);
        if (changed)
            UpdatePlan();
    }

    private NanoChemSettings? _submittedSettings;

    private void ApplySettings(NanoChemSettings value, bool canEdit, bool force = false)
    {
        if (!force && _presetResult != null && _terminalSettings == value && _canEditSettings == canEdit)
            return;

        var draftToRetain = _terminalSettings == value && canEdit && _canEditSettings ? _readSettingsDraft?.Invoke() : null;
        _terminalSettings = value;
        _canEditSettings = canEdit;
        SettingsContent.Children.Clear();
        SettingsContent.AddChild(Section(L("settings")));
        SettingsContent.AddChild(Wrap(L(canEdit ? "settings-hint" : "settings-access"), canEdit ? Muted : Amber));

        var limits = Stack(8);
        limits.AddChild(Section(L("settings-limits")));
        SettingsContent.AddChild(Backed(limits, DarkCard));
        var mode = new OptionButton { Disabled = !canEdit, MinWidth = 160 };
        mode.AddItem(L("settings-percent"), (int) NanoChemToleranceUnit.Percent);
        mode.AddItem(L("settings-units"), (int) NanoChemToleranceUnit.Units);
        mode.SelectId((int) value.ToleranceUnit);
        AddSettingsRow(limits, "settings-mode", mode);

        var shortfall = AddNumber(limits, "settings-shortfall", value.Shortfall);
        var surplus = AddNumber(limits, "settings-surplus", value.Surplus);
        var atLeast = AddCheck(limits, "settings-at-least", value.AtLeastRequested);

        var actions = Stack(8);
        actions.AddChild(Section(L("settings-actions")));
        SettingsContent.AddChild(Backed(actions, DarkCard));
        var savings = AddNumber(actions, "settings-savings", value.MinimumSavings);
        var transfer = AddNumber(actions, "settings-transfer", value.TransferCost);
        var secondVessel = AddCheck(actions, "settings-second-vessel", value.SecondVessel);

        var buttons = new BoxContainer { SeparationOverride = 5, HorizontalAlignment = HAlignment.Right };
        var export = new Button { Text = L("settings-export") };
        var import = new Button { Text = L("settings-import"), Disabled = !canEdit };
        var reset = new Button { Text = L("settings-default"), Disabled = !canEdit };
        var apply = new Button { Text = L("settings-apply"), Disabled = true };
        buttons.AddChild(export);
        buttons.AddChild(import);
        buttons.AddChild(reset);
        buttons.AddChild(apply);
        SettingsContent.AddChild(buttons);
        _presetResult = new Label { FontColorOverride = Amber };
        SettingsContent.AddChild(_presetResult);

        foreach (var input in new[] { shortfall, surplus, savings, transfer })
            input.OnTextChanged += _ => Refresh();
        atLeast.OnToggled += _ => Refresh();
        secondVessel.OnToggled += _ => Refresh();
        mode.OnItemSelected += choice =>
        {
            mode.SelectId(choice.Id);
            Refresh();
        };
        reset.OnPressed += _ => Stage(NanoChemSettings.Standard);
        apply.OnPressed += _ => { if (Draft() is { } draft) Submit(draft); };
        export.OnPressed += async _ => await ExportSettingsAsync(_terminalSettings);
        import.OnPressed += async _ => await ImportSettingsAsync(Stage);
        _readSettingsDraft = Draft;
        if (draftToRetain is { } previous)
            Stage(previous);
        else
            Refresh();

        NanoChemSettings? Draft()
        {
            if (!Read(shortfall, out var under) || !Read(surplus, out var over) ||
                !Read(savings, out var minimumSavings) || !Read(transfer, out var transferCost))
                return null;
            var draft = new NanoChemSettings(under, over, minimumSavings, transferCost,
                secondVessel.Pressed, atLeast.Pressed, (NanoChemToleranceUnit) mode.SelectedId);
            return draft.IsValid ? draft : null;
        }

        static bool Read(LineEdit field, out byte number) =>
            byte.TryParse(field.Text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

        void Refresh()
        {
            var draft = Draft();
            apply.Disabled = !canEdit || draft == null || draft == _terminalSettings;
            if (_presetResult != null)
                _presetResult.Text = draft == null ? Loc.GetString("nanochem-settings-range",
                    ("limit", mode.SelectedId == (int) NanoChemToleranceUnit.Percent ?
                        NanoChemSettings.MaximumPercent : NanoChemSettings.MaximumUnits)) : string.Empty;
        }

        void Stage(NanoChemSettings settings)
        {
            if (!canEdit || !settings.IsValid)
                return;
            mode.SelectId((int) settings.ToleranceUnit);
            shortfall.Text = ToText(settings.Shortfall);
            surplus.Text = ToText(settings.Surplus);
            savings.Text = ToText(settings.MinimumSavings);
            transfer.Text = ToText(settings.TransferCost);
            secondVessel.Pressed = settings.SecondVessel;
            atLeast.Pressed = settings.AtLeastRequested;
            Refresh();
        }

        void Submit(NanoChemSettings settings)
        {
            if (!canEdit || !settings.IsValid)
                return;
            apply.Disabled = true;
            _submittedSettings = settings;
            FlushWorkspace();
            SettingsChanged?.Invoke(settings);
        }

        CheckBox AddCheck(BoxContainer container, string label, bool initial)
        {
            var control = new CheckBox { Text = L(label), Pressed = initial, Disabled = !canEdit };
            container.AddChild(control);
            return control;
        }

        LineEdit AddNumber(BoxContainer container, string label, byte initial)
        {
            var field = new LineEdit { Text = ToText(initial), Editable = canEdit, MinWidth = 72 };
            AddSettingsRow(container, label, field);
            return field;
        }
    }

    private static void AddSettingsRow(BoxContainer parent, string label, Control field)
    {
        var row = new BoxContainer { SeparationOverride = 5 };
        row.AddChild(new Label { Text = L(label), HorizontalExpand = true, VerticalAlignment = VAlignment.Center });
        row.AddChild(field);
        parent.AddChild(row);
    }

    private static string ToText(byte number) => number.ToString(CultureInfo.InvariantCulture);
}
