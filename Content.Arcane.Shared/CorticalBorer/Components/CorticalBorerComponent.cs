// SPDX-FileCopyrightText: 2025 Coenx-flex
// SPDX-FileCopyrightText: 2025 Cojoke
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.CorticalBorer.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CorticalBorerComponent : Component
{
    /// <summary>
    ///     Host of this Borer
    /// </summary>
    [ViewVariables]
    public EntityUid? Host = null;

    // Agreement belongs to a particular mind in a particular body, not the next occupant.
    public readonly HashSet<(EntityUid Host, EntityUid Mind)> ConsentingHosts = new();

    /// <summary>
    ///     Objectives assigned to the cortical borer role.
    /// </summary>
    [DataField]
    public List<EntProtoId> Objectives = new();

    /// <summary>
    ///     Current number of chemical points
    /// </summary>
    [DataField, AutoNetworkedField]
    public int ChemicalPoints = 50;

    /// <summary>
    ///     Chemicals added every second WHILE IN A HOST
    /// </summary>
    [DataField]
    public int ChemicalGenerationRate = 1;

    /// <summary>
    ///     Multiplier for chemical generation when the current host is a willing host.
    /// </summary>
    [DataField]
    public float WillingHostChemicalGenerationMultiplier = 2f;

    /// <summary>
    ///     Max Chemicals that can be held
    /// </summary>
    [DataField]
    public int ChemicalPointCap = 250;

    /// <summary>
    ///     Reagent injection amount
    /// </summary>
    public int InjectAmount = 10;

    /// <summary>
    ///     At what interval does the chem ui update
    /// </summary>
    public int UiUpdateInterval = 5; // Prevent constant update on cap

    /// <summary>
    ///     Healing applied to the borer every update tick while it is inside a host.
    /// </summary>
    [DataField]
    public DamageSpecifier HealingDamage = new()
    {
        DamageDict = new Dictionary<ProtoId<DamageTypePrototype>, FixedPoint2>
        {
            { "Blunt", -0.1 },
            { "Slash", -0.1 },
            { "Piercing", -0.1 },
            { "Heat", -0.1 },
            { "Shock", -0.1 },
            { "Cold", -0.1 },
            { "Poison", -0.1 },
            { "Radiation", -0.1 },
            { "Asphyxiation", -0.1 },
        },
    };

    /// <summary>
    ///     The max duration you can take control of your host
    /// </summary>
    [DataField]
    public TimeSpan ControlDuration = TimeSpan.FromSeconds(40);

    /// <summary>
    ///     Cooldown between chem regen events
    /// </summary>
    public TimeSpan UpdateTimer = TimeSpan.Zero;
    public float UpdateCooldown = 1f;

    /// <summary>
    ///     Can this borer be PREGNANT
    /// </summary>
    [DataField]
    public bool CanReproduce = true;

    /// <summary>
    ///     What does it vomit out of its mouth when it lays an egg
    /// </summary>
    [DataField]
    public string EggProto = "CorticalBorerEgg";

    /// <summary>
    ///     Cost to lay an egg... will not update ability desc if changed
    /// </summary>
    [DataField]
    public int EggCost = 200;

    /// <summary>
    ///     Duration of host paralysis from borer ability
    /// </summary>
    [DataField]
    public TimeSpan ParalyzeHostDuration = TimeSpan.FromSeconds(6);

    /// <summary>
    ///     Max forced host speech message length
    /// </summary>
    [DataField]
    public int MaxForceSpeakLength = 360;

    /// <summary>
    ///     Whether the borer currently controls the host body.
    /// </summary>
    [DataField]
    public bool ControllingHost;

    /// <summary>
    ///     Components added to the borer on infestation and removed on ejection.
    /// </summary>
    [DataField]
    public ComponentRegistry? AddOnInfest;

    /// <summary>
    ///     Components removed from the borer on infestation and restored on ejection.
    /// </summary>
    [DataField]
    public ComponentRegistry? RemoveOnInfest;

    /// <summary>
    ///     Alert displaying the borer's chemical reserve.
    /// </summary>
    [DataField]
    public ProtoId<AlertPrototype> ChemicalAlert = "Chemicals";

    /// <summary>
    ///     Alert shown while the current host is protected against borer abilities.
    /// </summary>
    [DataField]
    public ProtoId<AlertPrototype> SugarAlert = "BorerSugar";
}
