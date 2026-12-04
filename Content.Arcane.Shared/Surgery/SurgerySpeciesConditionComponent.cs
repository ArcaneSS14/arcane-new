// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
namespace Content.Arcane.Shared.Surgery;
[RegisterComponent]
public sealed partial class SurgerySpeciesConditionComponent : Component
{
    [DataField(required: true)] public HashSet<ProtoId<SpeciesPrototype>> Species = new();
    [DataField] public bool Inverse;
}
