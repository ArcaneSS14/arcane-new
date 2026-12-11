// SPDX-License-Identifier: AGPL-3.0-or-later

/* // Arcane-Edit-Start
using Content.Trauma.Common.Quality;
*/ // Arcane-Edit-End
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared.Construction.Prototypes;

public sealed partial class ConstructionPrototype
{
    /// <summary>
    /// Knowledge masteries that are required to be able to make this craft.
    /// Mastery is from 0-5.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<EntProtoId, int> Theory = new();

    // Arcane-Edit: Craft quality is no longer rolled.
}
