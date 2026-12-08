// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Lobby;
using Content.Client.UserInterface.Controls;
using Content.Trauma.Shared.Ghost;
// Arcane-Start
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Client.Stylesheets;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
// Arcane-End

namespace Content.Trauma.Client.Ghost.UI;

[GenerateTypedNameReferences]
public sealed partial class GhostCharacterWindow : FancyWindow
{
    [Dependency] private IClientPreferencesManager _prefs = default!;
    // Arcane-Start
    [Dependency] private IPrototypeManager _prototypes = default!;
    private static readonly ProtoId<JobPrototype> AssistantJob = "Passenger";
    // Arcane-End

    public event Action<int?>? OnSlotSet;
    public RadioOptions<int?> Buttons = new(RadioOptionsLayout.Vertical);

    public GhostCharacterWindow(CharacterData data)
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        Instructions.SetMessage(Loc.GetString("ghost-character-window-info")); // Arcane

        ScrollContainer.AddChild(Buttons);
        Buttons.GenerateItem = CreateCharacterButton; // Arcane

        AddCharacterButtons(data);
        AddRandomOption();

        Buttons.SelectByValue(data.DesiredSlot);

        Buttons.OnItemSelected += args =>
        {
            Buttons.Select(args.Id);
            OnSlotSet?.Invoke(Buttons.SelectedValue);
        };
    }

    private void AddCharacterButtons(CharacterData data)
    {
        if (_prefs.Preferences is not {} prefs)
            return;

        foreach (var (slot, profile) in prefs.Characters)
        {
            var name = profile.Name;
            var idx = Buttons.AddItem(name, slot);
            // don't allow picking already spawned characters
            Buttons.SetItemDisabled(idx, data.SpawnedNames.Contains(name));
        }
    }

    // Arcane-Start
    private Button CreateCharacterButton(string name, int? slot)
    {
        if (slot is not { } index || _prefs.Preferences is not { } prefs ||
            !prefs.Characters.TryGetValue(index, out var profile))
            return new Button { Text = name };

        var portrait = new ProfilePreviewSpriteView
        {
            MinSize = new Vector2(56, 56),
            Scale = new Vector2(1.75f, 1.75f),
            OverrideDirection = Direction.South,
            MouseFilter = MouseFilterMode.Ignore,
        };
        portrait.LoadPreview(profile, _prototypes.Index(AssistantJob));

        var gender = profile.Gender switch
        {
            Gender.Female => "female",
            Gender.Male => "male",
            _ => "other",
        };

        var info = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
            Children =
            {
                new Label { Text = name, ClipText = true, StyleClasses = { StyleClass.LabelHeading } },
                new Label
                {
                    Text = Loc.GetString("arcane-ghost-character-age", ("gender", gender), ("age", profile.Age)),
                },
            },
        };

        var button = new Button
        {
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 10,
                    Margin = new Thickness(0, 3),
                    MouseFilter = MouseFilterMode.Ignore,
                    Children = { portrait, info },
                },
            },
        };
        button.Label.Visible = false;
        return button;
    }
    // Arcane-End

    private void AddRandomOption()
    {
        Buttons.AddItem(Loc.GetString("ghost-character-window-random-character"), null);
    }
}
