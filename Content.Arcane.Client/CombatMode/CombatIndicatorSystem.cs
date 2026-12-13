using Content.Arcane.Common.CCVar;
using Content.Goobstation.Common.DoAfter;
using Content.Shared.CombatMode;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.CombatMode;

public sealed partial class CombatIndicatorSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private static readonly SpriteSpecifier.Rsi Indicator =
        new(new ResPath("/Textures/_Arcane/Effects/combat_mode.rsi"), "combat_mode");

    private const string Layer = "combat_mode_indicator";
    private bool _enabled;

    public override void Initialize()
    {
        SubscribeLocalEvent<CombatModeComponent, ComponentStartup>(OnCombatStartup);
        SubscribeLocalEvent<CombatModeComponent, ComponentShutdown>(OnCombatShutdown);
        SubscribeLocalEvent<CombatModeComponent, CombatModeToggledEvent>(OnCombatToggled);
        SubscribeLocalEvent<CombatModeComponent, AfterAutoHandleStateEvent>(OnCombatState);
        SubscribeLocalEvent<SpriteComponent, ComponentStartup>(OnSpriteStartup);
        Subs.CVar(_config, ArcaneCVars.CombatIndicator, OnSettingChanged, true);
    }

    private void OnCombatStartup(Entity<CombatModeComponent> ent, ref ComponentStartup args)
        => UpdateIndicator(ent, ent.Comp.IsInCombatMode);

    private void OnCombatShutdown(Entity<CombatModeComponent> ent, ref ComponentShutdown args)
        => UpdateIndicator(ent, false);

    private void OnCombatToggled(Entity<CombatModeComponent> ent, ref CombatModeToggledEvent args)
        => UpdateIndicator(ent, args.Activated);

    private void OnCombatState(Entity<CombatModeComponent> ent, ref AfterAutoHandleStateEvent args)
        => UpdateIndicator(ent, ent.Comp.IsInCombatMode);

    private void OnSpriteStartup(Entity<SpriteComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<CombatModeComponent>(ent, out var combat) && combat.IsInCombatMode)
            UpdateIndicator(ent, true);
    }

    private void OnSettingChanged(bool enabled)
    {
        _enabled = enabled;

        var query = AllEntityQuery<CombatModeComponent>();
        while (query.MoveNext(out var uid, out var combat))
            UpdateIndicator(uid, combat.IsInCombatMode);
    }

    private void UpdateIndicator(EntityUid uid, bool inCombatMode)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (!_enabled || !inCombatMode)
        {
            _sprites.RemoveLayer((uid, sprite), Layer, logMissing: false);
            return;
        }

        if (!_sprites.LayerMapTryGet((uid, sprite), Layer, out _, false))
            _sprites.LayerMapSet((uid, sprite), Layer, _sprites.AddLayer((uid, sprite), Indicator));
    }
}
