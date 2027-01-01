using Content.Shared.Eui;
using Robust.Shared.Serialization;
// Arcane-Start
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;
// Arcane-End

namespace Content.Shared.Administration
{
    [Serializable, NetSerializable]
    public sealed class SetOutfitEuiState : EuiStateBase
    {
        public NetEntity TargetNetEntity;
        // Arcane-Start
        public string TargetName = string.Empty;
        public ProtoId<InventoryTemplatePrototype>? Template;
        public ProtoId<SpeciesPrototype>? Species;
        public Sex? Sex;
        public bool HasHands;
        public OutfitHandSlot[] Hands = [];
        public OutfitItemSelection[] Equipment = [];
        public OutfitJobEffect[] JobEffects = [];
        // Arcane-End
    }
}
