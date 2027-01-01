using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameStates;
// Arcane-End

namespace Content.Shared.Weapons.Ranged.Systems;

public sealed partial class BatteryWeaponFireModesSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _accessReaderSystem = default!;
    [Dependency] private SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    // Arcane-Start
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedItemSystem _item = default!;
    // Arcane-End

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BatteryWeaponFireModesComponent, UseInHandEvent>(OnUseInHandEvent);
        SubscribeLocalEvent<BatteryWeaponFireModesComponent, GetVerbsEvent<Verb>>(OnGetVerb);
        SubscribeLocalEvent<BatteryWeaponFireModesComponent, ExaminedEvent>(OnExamined);
        // Arcane-Start
        SubscribeLocalEvent<BatteryWeaponFireModesComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerb);
        SubscribeLocalEvent<BatteryWeaponFireModesComponent, AfterAutoHandleStateEvent>(OnModeState);
        // Arcane-End
    }

    private void OnExamined(Entity<BatteryWeaponFireModesComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.FireModes.Count < 2)
            return;

        var fireMode = GetMode(ent.Comp);

        if (!ProtoMan.TryIndex<EntityPrototype>(fireMode.Prototype, out var proto))
            return;

        args.PushMarkup(Loc.GetString("gun-set-fire-mode-examine", ("mode", proto.Name)));
    }

    private BatteryWeaponFireMode GetMode(BatteryWeaponFireModesComponent component)
    {
        return component.FireModes[component.CurrentFireMode];
    }

    private void OnGetVerb(EntityUid uid, BatteryWeaponFireModesComponent component, GetVerbsEvent<Verb> args)
    {
        if (!CanChangeMode(uid, component, args)) // Arcane-Edit: Share verb access checks.
            return;

        for (var i = 0; i < component.FireModes.Count; i++)
        {
            var fireMode = component.FireModes[i];
            var entProto = ProtoMan.Index<EntityPrototype>(fireMode.Prototype);
            var index = i;

            var v = new Verb
            {
                Priority = 1,
                Category = VerbCategory.SelectType,
                Text = entProto.Name,
                Disabled = i == component.CurrentFireMode,
                Impact = LogImpact.Medium,
                DoContactInteraction = true,
                Act = () =>
                {
                    TrySetFireMode((uid, component), index, args.User);
                }
            };

            args.Verbs.Add(v);
        }
    }

    // Arcane-Start
    private bool CanChangeMode<T>(EntityUid uid, BatteryWeaponFireModesComponent component, GetVerbsEvent<T> args) where T : Verb
    {
        return args.CanAccess && args.CanInteract && args.CanComplexInteract &&
            component.FireModes.Count >= 2 && _accessReaderSystem.IsAllowed(args.User, uid);
    }

    private void OnGetAltVerb(EntityUid uid, BatteryWeaponFireModesComponent component, GetVerbsEvent<AlternativeVerb> args)
    {
        if (!component.CycleOnAltClick || !CanChangeMode(uid, component, args))
            return;

        var index = (component.CurrentFireMode + 1) % component.FireModes.Count;
        var mode = ProtoMan.Index<EntityPrototype>(component.FireModes[index].Prototype);
        args.Verbs.Add(new AlternativeVerb
        {
            Priority = 1,
            Text = Loc.GetString("gun-selector-verb", ("mode", mode.Name)),
            Impact = LogImpact.Medium,
            Act = () => TryCycleFireMode((uid, component), args.User)
        });
    }

    private void OnModeState(Entity<BatteryWeaponFireModesComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        var index = ent.Comp.CurrentFireMode;
        if (index < 0 || index >= ent.Comp.FireModes.Count)
            return;

        var mode = ent.Comp.FireModes[index];
        // The provider networks fire cost, but resolves its projectile from the selected mode.
        if (TryComp<BatteryAmmoProviderComponent>(ent, out var provider))
            provider.Prototype = mode.Prototype;

        if (mode.HeldPrefix is { } prefix && TryComp<WieldableComponent>(ent, out var wieldable))
            wieldable.OldInhandPrefix = prefix;
    }

    private void ApplyModeVisuals(EntityUid uid, BatteryWeaponFireMode mode)
    {
        if (mode.EquippedPrefix is { } equippedPrefix)
            _clothing.SetEquippedPrefix(uid, equippedPrefix);

        if (mode.HeldPrefix == null && mode.WieldedInhandPrefix == null)
            return;

        var prefix = mode.HeldPrefix;
        if (TryComp<WieldableComponent>(uid, out var wieldable))
        {
            if (prefix != null)
                wieldable.OldInhandPrefix = prefix;
            if (mode.WieldedInhandPrefix is { } wieldedPrefix && wieldable.WieldedInhandPrefix != wieldedPrefix)
            {
                wieldable.WieldedInhandPrefix = wieldedPrefix;
                Dirty(uid, wieldable);
            }

            if (wieldable.Wielded)
                prefix = wieldable.WieldedInhandPrefix;
        }

        if (prefix != null)
            _item.SetHeldPrefix(uid, prefix);
    }
    // Arcane-End

    private void OnUseInHandEvent(Entity<BatteryWeaponFireModesComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || ent.Comp.CycleOnAltClick) // Arcane-Edit: Keep the mode switch on the configured interaction.
            return;

        args.Handled = true;
        TryCycleFireMode(ent, args.User);
    }

    public void TryCycleFireMode(Entity<BatteryWeaponFireModesComponent> ent, EntityUid? user = null)
    {
        if (ent.Comp.FireModes.Count < 2)
            return;

        var index = (ent.Comp.CurrentFireMode + 1) % ent.Comp.FireModes.Count;
        TrySetFireMode(ent, index, user);
    }

    public bool TrySetFireMode(Entity<BatteryWeaponFireModesComponent> ent, int index, EntityUid? user = null)
    {
        if (index < 0 || index >= ent.Comp.FireModes.Count)
            return false;

        if (user != null && !_accessReaderSystem.IsAllowed(user.Value, ent))
            return false;

        SetFireMode(ent, index, user);

        return true;
    }

    private void SetFireMode(Entity<BatteryWeaponFireModesComponent> ent, int index, EntityUid? user = null)
    {
        var fireMode = ent.Comp.FireModes[index];
        ent.Comp.CurrentFireMode = index;
        Dirty(ent);

        if (ProtoMan.TryIndex<EntityPrototype>(fireMode.Prototype, out var prototype))
        {
            if (TryComp<AppearanceComponent>(ent, out var appearance))
                _appearanceSystem.SetData(ent, BatteryWeaponFireModeVisuals.State, prototype.ID, appearance);

            if (user != null)
                _popupSystem.PopupEntity(Loc.GetString("gun-set-fire-mode-popup", ("mode", prototype.Name)), ent, user.Value);
        }

        if (TryComp(ent, out BatteryAmmoProviderComponent? batteryAmmoProviderComponent))
        {
            batteryAmmoProviderComponent.Prototype = fireMode.Prototype;
            batteryAmmoProviderComponent.FireCost = fireMode.FireCost;

            Dirty(ent, batteryAmmoProviderComponent);

            _gun.UpdateShots((ent, batteryAmmoProviderComponent));
        }

        ApplyModeVisuals(ent, fireMode); // Arcane
    }
}
