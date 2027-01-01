// SPDX-FileCopyrightText: 2025 Coenx-flex
// SPDX-FileCopyrightText: 2025 Cojoke
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Containers;
using Robust.Shared.GameStates;

namespace Content.Arcane.Shared.CorticalBorer.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class CorticalBorerInfestedComponent : Component
{
    public const string InfestationContainerId = "InfestationContainer";

    /// <summary>
    /// Borer in the person
    /// </summary>
    [ViewVariables]
    public Entity<CorticalBorerComponent> Borer = new();

    /// <summary>
    ///     Container for borer
    /// </summary>
    public Container InfestationContainer = new();

    /// <summary>
    /// Simulation time when control expires, or null when no time limit is active.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), AutoPausedField]
    public TimeSpan? ControlTimeEnd;

    [ViewVariables]
    public EntityUid? OriginalMindId;

    [ViewVariables]
    public EntityUid BorerMindId;

    /// <summary>
    /// Where the mind gets hidden when the worm takes control
    /// </summary>
    public Container ControlContainer;

    /// <summary>
    /// Abilities to be removed once host gets control back
    /// </summary>
    public List<EntityUid> RemoveAbilities = new();
}
