using Content.Shared.Veil.Cult;
using Content.Shared.Veil.Cult.Components;
using Content.Shared.StatusIcon.Components;
using Robust.Client.GameObjects;
using EnchantedComponent = Content.Shared.Veil.Cult.Components.VeilCultEnchantedComponent;

namespace Content.Client.Veil.Cult
{
    public sealed partial class VeilCultSystem : SharedVeilCultSystem
    {
        [Dependency] private SpriteSystem _sprite = default!;

        [SubscribeLocalEvent]
        private void GetCultistIcons(Entity<VeilCultistComponent> ent, ref GetStatusIconsEvent args)
        {
            var iconPrototype = ProtoMan.Index(ent.Comp.StatusIcon);
            args.StatusIcons.Add(iconPrototype);
        }

        [SubscribeLocalEvent]
        private void OnEnchantRemove(EntityUid uid, EnchantedComponent comp, ComponentRemove args)
        {
            _sprite.RemoveLayer(uid, 1, false);
        }
    }
}
