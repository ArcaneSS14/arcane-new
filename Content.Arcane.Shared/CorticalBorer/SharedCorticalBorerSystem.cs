// SPDX-FileCopyrightText: 2025 Coenx-flex
// SPDX-FileCopyrightText: 2025 Cojoke
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.FixedPoint;
using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Medical.Common.Targeting;
using Content.Shared.Actions;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.MedicalScanner;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Speech;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Eui;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;

namespace Content.Arcane.Shared.CorticalBorer;

[Virtual]
public partial class SharedCorticalBorerSystem : EntitySystem
{
    [Dependency] protected SpeechSystem BorerSpeech = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ISerializationManager _serManager = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] protected SharedPopupSystem Popup = default!;
    [Dependency] protected SharedUserInterfaceSystem UI = default!;
    [Dependency] protected SharedActionsSystem Actions = default!;
    [Dependency] protected SharedContainerSystem Container = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    protected const string BorerProtectionStatusEffect = "CorticalBorerProtection";
    private static readonly EntProtoId InfestedPressureEffect = "StatusEffectPressureImmunityCorticalBorer";
    private const string BruteDamageGroup = "Brute";
    public ReagentId SugarReagentId = new("Sugar", null);

    public bool CanUseAbility(Entity<CorticalBorerComponent> ent, EntityUid target)
    {
        if (!HasBorerProtection(target))
            return true;

        Popup.PopupEntity(Loc.GetString("cortical-borer-sugar-block"), ent.Owner, ent.Owner, PopupType.Medium);
        return false;
    }

    public bool HasBorerProtection(EntityUid target)
    {
        if (_statusEffects.HasStatusEffect(target, BorerProtectionStatusEffect))
            return true;

        if (!TryComp<BloodstreamComponent>(target, out var blood) ||
            blood.BloodSolution is not { } solution)
            return false;

        return solution.Comp.Solution.ContainsReagent(SugarReagentId);
    }

    public void InfestTarget(Entity<CorticalBorerComponent> ent, EntityUid target)
    {
        var (uid, comp) = ent;

        // Make sure the infected person is infected right
        var infestedComp = EnsureComp<CorticalBorerInfestedComponent>(target);

        // Make sure they get into the target
        if (!Container.Insert(uid, infestedComp.InfestationContainer))
        {
            RemCompDeferred<CorticalBorerInfestedComponent>(target); // Oh, no it didn't work somehow so remove the comp you just added...
            return;
        }

        // Set up the Borer
        infestedComp.Borer = ent;
        comp.Host = target;
        BorerSpeech.SetSpeech(uid, true);
        _statusEffects.TrySetStatusEffectDuration(uid, InfestedPressureEffect);

        EnsureRegistryComponents(ent, comp.AddOnInfest);
        RemoveRegistryComponents(ent, comp.RemoveOnInfest);

        if (TryComp<DamageableComponent>(ent, out var damComp))
            _damage.SetAllDamage((ent, damComp), FixedPoint2.Zero);
    }

    public virtual bool TryEjectBorer(Entity<CorticalBorerComponent> ent, bool force = false)
    {
        if (ent.Comp.Host is not { } host)
            return false;

        if (TerminatingOrDeleted(ent.Owner))
            return false;

        // Disable physical speech before clearing the host relationship.
        BorerSpeech.SetSpeech(ent.Owner, false);
        RemoveInfestedPressureEffect(ent.Owner);

        // Make sure they get out of the host
        if (!Container.TryRemoveFromContainer(ent.Owner, force))
        {
            if (!TerminatingOrDeleted(host))
                RemCompDeferred<CorticalBorerInfestedComponent>(host);

            ent.Comp.Host = null;
            return false;
        }

        // close all the UIs that relate to host
        if (TryComp<UserInterfaceComponent>(ent, out var uic))
        {
            UI.CloseUi((ent.Owner,uic), HealthAnalyzerUiKey.Key);
            UI.CloseUi((ent.Owner,uic), CorticalBorerDispenserUiKey.Key);
            UI.CloseUi((ent.Owner,uic), CorticalBorerForceSpeakUiKey.Key);
        }

        if (!TerminatingOrDeleted(host))
            RemCompDeferred<CorticalBorerInfestedComponent>(host);
        ent.Comp.Host = null;

        EnsureRegistryComponents(ent, ent.Comp.RemoveOnInfest);
        RemoveRegistryComponents(ent, ent.Comp.AddOnInfest);

        return true;
    }

    public void LayEgg(Entity<CorticalBorerComponent> ent)
    {
        if (ent.Comp.Host is not { } host)
            return;

        if (ent.Comp.EggProto is not {} egg)
            return;

        var coordinates = _transform.ToMapCoordinates(host.ToCoordinates());
        Spawn(egg, coordinates);

        // TODO: Brain damage
        _damage.TryChangeDamage(host, new DamageSpecifier(_proto.Index<DamageGroupPrototype>(BruteDamageGroup), 15), true, origin: ent, targetPart: TargetBodyPart.Head);
    }

    protected void RemoveInfestedPressureEffect(EntityUid borer)
        => _statusEffects.TryRemoveStatusEffect(borer, InfestedPressureEffect);

    protected void EnsureRegistryComponents(Entity<CorticalBorerComponent> ent, ComponentRegistry? registries)
    {
        if (registries is null)
            return;

        foreach (var (_, compReg) in registries)
        {
            var compType = compReg.Component.GetType();
            if (HasComp(ent, compType))
                continue;

            var newComp = (Component) _serManager.CreateCopy(compReg.Component, notNullableOverride: true);
            AddComp(ent, newComp, true);
        }
    }

    protected void RemoveRegistryComponents(Entity<CorticalBorerComponent> ent, ComponentRegistry? registries)
    {
        if (registries is null)
            return;

        foreach (var (_, compReg) in registries)
        {
            // Infestation can end in the same tick; a deferred removal would discard the restored component.
            RemComp(ent, compReg.Component.GetType());
        }
    }
}

public sealed class InfestHostAttempt : CancellableEntityEventArgs
{
    /// <summary>
    ///     The equipment that is blocking the entrance
    /// </summary>
    public EntityUid? Blocker = null;
}

[Serializable, NetSerializable]
public enum CorticalBorerDispenserUiKey
{
    Key,
}

[Serializable, NetSerializable]
public enum CorticalBorerForceSpeakUiKey
{
    Key,
}

[Serializable, NetSerializable]
public sealed class CorticalBorerDispenserSetInjectAmountMessage : BoundUserInterfaceMessage
{
    public readonly int CorticalBorerDispenserDispenseAmount;

    public CorticalBorerDispenserSetInjectAmountMessage(int amount)
    {
        CorticalBorerDispenserDispenseAmount = amount;
    }

    public CorticalBorerDispenserSetInjectAmountMessage(string s)
    {
        CorticalBorerDispenserDispenseAmount = s switch
        {
            "1" => 1,
            "5" => 5,
            "10" => 10,
            "15" => 15,
            "20" => 20,
            "25" => 25,
            "30" => 30,
            "50" => 50,
            "100" => 100,
            _ => throw new Exception($"Cannot convert the string `{s}` into a valid DispenseAmount"),
        };
    }
}

[Serializable, NetSerializable]
public sealed class CorticalBorerDispenserInjectMessage : BoundUserInterfaceMessage
{
    public readonly string ChemProtoId;

    public CorticalBorerDispenserInjectMessage(string proto)
    {
        ChemProtoId = proto;
    }
}

[Serializable, NetSerializable]
public sealed class CorticalBorerForceSpeakMessage : BoundUserInterfaceMessage
{
    public readonly string Message;

    public CorticalBorerForceSpeakMessage(string message)
    {
        Message = message;
    }
}

[Serializable, NetSerializable]
public sealed class CorticalBorerWillingHostChoiceMessage : EuiMessageBase
{
    public readonly bool Accepted;

    public CorticalBorerWillingHostChoiceMessage(bool accepted)
    {
        Accepted = accepted;
    }
}

[Serializable, NetSerializable]
public sealed class CorticalBorerDispenserBoundUserInterfaceState : BoundUserInterfaceState
{
    public readonly List<CorticalBorerDispenserItem> DisList;

    public readonly int SelectedDispenseAmount;
    public CorticalBorerDispenserBoundUserInterfaceState(List<CorticalBorerDispenserItem> disList, int dispenseAmount)
    {
        DisList = disList;
        SelectedDispenseAmount = dispenseAmount;
    }
}

[Serializable, NetSerializable]
public sealed class CorticalBorerDispenserItem(string reagentName, string reagentId, int cost, int amount, int chemicals, Color reagentColor)
{
    public string ReagentName = reagentName;
    public string ReagentId = reagentId;
    public int Cost = cost;
    public int Amount = amount;
    public int Chemicals = chemicals;
    public Color ReagentColor = reagentColor;
}
