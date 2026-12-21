using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.Body;

public sealed partial class VisualBodySystem
{
    private static readonly ResPath DemonMixedParts = new("_Arcane/Mobs/Species/Demon/parts-mixed-stance.rsi");

    private void UpdateDemonMixedPose(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<HumanoidProfileComponent>(body, out var profile)
            || profile.Species.Id != "Demon" || !TryComp<SpriteComponent>(body, out var sprite))
            return;

        var sides = DemonHoofAnatomy.FromBody(_body, EntityManager, body, profile.Sex)?.Sides;
        Set("DemonLLegDefault-l_leg", "l_leg", sides == DemonHoofSides.Right);
        Set("DemonLFootDefault-l_foot", "l_foot", sides == DemonHoofSides.Right);
        Set("DemonRLegDefault-r_leg", "r_leg", sides == DemonHoofSides.Left);
        Set("DemonRFootDefault-r_foot", "r_foot", sides == DemonHoofSides.Left);

        // Add the missing far-only profile beside its ordinary shape layer. Frames other than
        // the missing profile are transparent: all stock textures and atlas UVs remain untouched.
        void Set(string key, string state, bool useMixed)
        {
            var target = (body, sprite);
            var sideKey = key + "-mixed-stance";
            if (!useMixed || !_sprite.LayerMapTryGet(target, key, out var index, false)
                || !_sprite.TryGetLayer(target, index, out var layer, false))
            {
                _sprite.RemoveLayer(target, sideKey, logMissing: false);
                return;
            }

            if (!_sprite.LayerMapTryGet(target, sideKey, out var sideIndex, false))
            {
                sideIndex = _sprite.AddLayer(target, new SpriteSpecifier.Rsi(DemonMixedParts, state), index);
                _sprite.LayerMapSet(target, sideKey, sideIndex);
            }

            _sprite.LayerSetColor(target, sideIndex, layer.Color);
            _sprite.LayerSetVisible(target, sideIndex, layer.Visible);
            _sprite.LayerSetScale(target, sideIndex, layer.Scale);
            _sprite.LayerSetOffset(target, sideIndex, layer.Offset);
            _sprite.LayerSetRotation(target, sideIndex, layer.Rotation);
        }
    }
}
