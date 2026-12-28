using Robust.Shared.Prototypes;

namespace Content.Shared.Damage.Prototypes
{
    /// <summary>
    ///     A named damage modifier set with optional rules for bodies that route damage to organs. <!-- Arcane-Edit: identical to DamageModifierSet > optional body routing -->
    /// </summary>
    /// <remarks>
    ///     Done to avoid removing the 'required' tag on the ID and passing around a 'prototype' when we really
    ///     just want normal data to be deserialized.
    /// </remarks>
    [Prototype]
    public sealed partial class DamageModifierSetPrototype : DamageModifierSet, IPrototype
    {
        [ViewVariables]
        [IdDataField]
        public string ID { get; private set; } = default!;

        // Arcane-Start
        /// <summary>
        /// Skip this modifier set on a body that routes damage to organs.
        /// Direct damage to an organ or other non-routing entity still uses its modifier set.
        /// </summary>
        [DataField]
        public bool OrganMaterialOnly;
        // Arcane-End
    }
}
