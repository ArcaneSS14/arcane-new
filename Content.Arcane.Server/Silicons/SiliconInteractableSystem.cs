using Content.Arcane.Common.Preferences;
using Content.Arcane.Common.SiliconStanding;
using Content.Arcane.Shared.ERP;
using Content.Arcane.Shared.ErpPanel;
using Content.Arcane.Shared.Silicons;
using Content.Server.Preferences.Managers;
using Content.Shared.Actions;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Silicons;

public sealed partial class SiliconInteractableSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<SiliconInteractionPrototype> Settings = "ArcaneSiliconInteractions";
    private static readonly EntProtoId ModestyAction = "ActionToggleSiliconModesty";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgSwitchableSubtypeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<BorgSwitchableSubtypeComponent, BorgSubtypeSelectedEvent>(OnSubtypeSelected);
        SubscribeLocalEvent<SiliconInteractableComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SiliconInteractableComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SiliconInteractableComponent, PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<SiliconInteractableComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<SiliconInteractableComponent, ToggleSiliconModestyEvent>(OnModesty);
    }

    private void OnMapInit(Entity<BorgSwitchableSubtypeComponent> ent, ref MapInitEvent args) => UpdateSubtype(ent);
    private void OnSubtypeSelected(Entity<BorgSwitchableSubtypeComponent> ent, ref BorgSubtypeSelectedEvent args) => UpdateSubtype(ent);

    private void UpdateSubtype(EntityUid uid)
    {
        var enabled = TryComp<BorgSwitchableSubtypeComponent>(uid, out var subtype) &&
            subtype.BorgSubtype is { } selected && _prototypes.Index(Settings).Subtypes.Contains(selected);
        if (enabled)
            EnsureComp<SiliconInteractableComponent>(uid);
        else
            RemComp<SiliconInteractableComponent>(uid);
    }

    private void OnStartup(Entity<SiliconInteractableComponent> ent, ref ComponentStartup args)
    {
        if (!HasComp<BorgChassisComponent>(ent))
            return;
        var grants = EnsureComp<SiliconInteractionGrantsComponent>(ent);
        EnsureOwned<ErpStatusComponent>(ent, grants);
        EnsureOwned<ArousalComponent>(ent, grants);
        EnsureOwned<ErpPanelOwnerComponent>(ent, grants);
        EnsureOwned<ErpAllowedComponent>(ent, grants);
        if (!grants.GrantsInitialized || HasComp<SiliconModestyComponent>(ent))
            EnsureOwned<SiliconModestyComponent>(ent, grants);
        grants.GrantsInitialized = true;
        _actions.AddAction(ent.Owner, ref grants.Action, ModestyAction);
        _actions.SetToggled(grants.Action, HasComp<SiliconModestyComponent>(ent));
        ApplyProfile(ent, TryComp<ActorComponent>(ent, out var actor)
            ? _preferences.GetPreferencesOrNull(actor.PlayerSession.UserId)?.SelectedCharacter as HumanoidCharacterProfile
            : null);
    }

    private T EnsureOwned<T>(EntityUid uid, SiliconInteractionGrantsComponent grants) where T : Component, new()
    {
        var name = Factory.GetRegistration(typeof(T)).Name;
        if (TryComp<T>(uid, out var existing))
        {
            if (grants.OwnedNames.Contains(name))
                grants.Added[typeof(T)] = existing;
            return existing;
        }
        var added = AddComp<T>(uid);
        grants.Added[typeof(T)] = added;
        grants.OwnedNames.Add(name);
        return added;
    }

    private void OnAttached(Entity<SiliconInteractableComponent> ent, ref PlayerAttachedEvent args)
        => ApplyProfile(ent, _preferences.GetPreferencesOrNull(args.Player.UserId)?.SelectedCharacter as HumanoidCharacterProfile);

    private void OnDetached(Entity<SiliconInteractableComponent> ent, ref PlayerDetachedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;
        ApplyProfile(ent, null);
        _ui.CloseUi(ent.Owner, ErpPanelKey.Key);
    }

    private void ApplyProfile(Entity<SiliconInteractableComponent> ent, HumanoidCharacterProfile? profile)
    {
        ent.Comp.Sex = profile?.Sex ?? Content.Shared.Humanoid.Sex.Male;
        ent.Comp.Adult = profile != null && profile.Age >= HumanoidCharacterProfile.ErpMinAge;
        Dirty(ent);
        var status = EnsureComp<ErpStatusComponent>(ent);
        var old = status.Preference;
        status.Preference = ent.Comp.Adult ? profile!.ErpPreference : ErpPreference.No;
        Dirty(ent.Owner, status);
        if (old != status.Preference)
            RaiseLocalEvent(ent.Owner, new ErpPreferenceChangedEvent(old, status.Preference));
    }

    private void OnModesty(Entity<SiliconInteractableComponent> ent, ref ToggleSiliconModestyEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || !TryComp<SiliconInteractionGrantsComponent>(ent, out var grants))
            return;
        var covered = !HasComp<SiliconModestyComponent>(ent);
        if (covered)
            EnsureOwned<SiliconModestyComponent>(ent, grants);
        else
        {
            RemComp<SiliconModestyComponent>(ent);
            grants.Added.Remove(typeof(SiliconModestyComponent));
            grants.OwnedNames.Remove(Factory.GetRegistration(typeof(SiliconModestyComponent)).Name);
        }
        _actions.SetToggled(grants.Action, covered);
        args.Handled = true;
    }

    private void OnShutdown(Entity<SiliconInteractableComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !TryComp<SiliconInteractionGrantsComponent>(ent, out var grants))
            return;
        _ui.CloseUi(ent.Owner, ErpPanelKey.Key);
        _actions.RemoveAction(ent.Owner, grants.Action);
        foreach (var (type, added) in grants.Added)
        {
            if (TryComp(ent.Owner, type, out var current) && ReferenceEquals(current, added))
                RemComp(ent.Owner, added);
        }
        RemComp<SiliconInteractionGrantsComponent>(ent);
    }
}
