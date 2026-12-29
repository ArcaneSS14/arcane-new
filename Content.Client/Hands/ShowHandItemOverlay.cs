/* // Arcane-Edit-Start
using Content.Trauma.Common.Weapons.AmmoSelector;
*/ // Arcane-Edit-End
// <Trauma>
using Content.Trauma.Common.MartialArts;
// </Trauma>
using System.Numerics;
using Content.Client.Hands.Systems;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
/* // Arcane-Edit-Start
using Robust.Shared.Prototypes;
*/ // Arcane-Edit-End
using Robust.Shared.Utility;
using Direction = Robust.Shared.Maths.Direction;

namespace Content.Client.Hands
{
    public sealed partial class ShowHandItemOverlay : Overlay
    {
        [Dependency] private IConfigurationManager _cfg = default!;
        [Dependency] private IInputManager _inputManager = default!;
        [Dependency] private IClyde _clyde = default!;
        [Dependency] private IEntityManager _entMan = default!;
        [Dependency] private IPlayerManager _player = default!; // Goobstation
        /* // Arcane-Edit-Start
        [Dependency] private IPrototypeManager _protoMan = default!; // Goobstation
        */ // Arcane-Edit-End
        [Dependency] private IResourceCache _resourceCache = default!; // Goobstation

        /* // Arcane-Edit-Start
        private readonly SpriteSystem _sprite; // Goobstation
        */ // Arcane-Edit-End

        private static readonly ResPath ComboAttackRsi =
            new ResPath("/Textures/_Goobstation/Interface/Misc/intents.rsi"); // Goobstation

        private HandsSystem? _hands;
        private readonly IRenderTexture _renderBackbuffer;

        public override OverlaySpace Space => OverlaySpace.ScreenSpace;

        public Texture? IconOverride;
        public EntityUid? EntityOverride;

        public ShowHandItemOverlay()
        {
            IoCManager.InjectDependencies(this);

            /* // Arcane-Edit-Start
            _sprite = _entMan.System<SpriteSystem>(); // Goobstation
            */ // Arcane-Edit-End

            _renderBackbuffer = _clyde.CreateRenderTarget(
                (64, 64),
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb, true),
                new TextureSampleParameters
                {
                    Filter = true
                }, nameof(ShowHandItemOverlay));
        }

        protected override void DisposeBehavior()
        {
            base.DisposeBehavior();

            _renderBackbuffer.Dispose();
            DisposeArcaneCooldown(); // Arcane
        }

        protected override bool BeforeDraw(in OverlayDrawArgs args)
        {
            // Arcane-Edit-Start
            // Keep this overlay alive for the cooldown indicator when the held-item sprite is disabled.
            // if (!_cfg.GetCVar(CCVars.HudHeldItemShow))
            //     return false;
            // Arcane-Edit-End
            return base.BeforeDraw(in args);
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            var mousePos = _inputManager.MouseScreenPosition;

            // Offscreen
            if (mousePos.Window == WindowId.Invalid)
                return;

            _hands ??= _entMan.System<HandsSystem>();
            var handEntity = _hands.GetActiveHandEntity();

            DrawArcaneCooldown(args, handEntity, mousePos);

            // Arcane-Start
            if (!_cfg.GetCVar(CCVars.HudHeldItemShow))
                return;
            // Arcane-End

            var screen = args.ScreenHandle;
            var offset = _cfg.GetCVar(CCVars.HudHeldItemOffset);
            var offsetVec = new Vector2(offset, offset);

            if (IconOverride != null)
            {
                screen.DrawTexture(IconOverride, mousePos.Position - IconOverride.Size / 2 + offsetVec, Color.White.WithAlpha(0.75f));
                return;
            }

            // Goob edit start
            if (_player.LocalEntity is { } player)
            {
                var comboEv = new GetPerformedAttackTypesEvent(null);
                _entMan.EventBus.RaiseLocalEvent(player, ref comboEv);
                if (comboEv.AttackTypes is { Count: > 0 })
                {
                    var color = Color.White.WithAlpha(0.75f);
                    for (var i = 0; i < comboEv.AttackTypes.Count; i++)
                    {
                        var rsiActual = _resourceCache.GetResource<RSIResource>(ComboAttackRsi).RSI;
                        if (!rsiActual.TryGetState(comboEv.AttackTypes[i].ToString().ToLower(), out var state))
                            continue;

                        var texture = state.Frame0;

                        var size = texture.Size;

                        var offsetVec2 = new Vector2(-offsetVec.X,
                            (2f * i + 1f - comboEv.AttackTypes.Count) * texture.Size.Y / 1.8f);

                        screen.DrawTextureRect(texture,
                            UIBox2.FromDimensions(mousePos.Position - size / 2 + offsetVec2, size),
                            color);
                    }
                }
            }

            if (handEntity == null)
                return;
            // Goob edit end

            /* // Arcane-Edit-Start
            if (_entMan.TryGetComponent(handEntity.Value, out AmmoSelectorComponent? ammoSelector) &&
                ammoSelector.CurrentlySelected is { } selected)
            {
                var selectedProto = _protoMan.Index(selected);
                var texture = _sprite.Frame0(selectedProto.Icon);
                screen.DrawTexture(texture,
                    mousePos.Position - texture.Size / 2 + offsetVec,
                    Color.White.WithAlpha(0.75f));
                return;
            }
            */ // Arcane-Edit-End

            // Goob edit start
            if (!_entMan.TryGetComponent(handEntity.Value, out SpriteComponent? sprite))
                return;
            // Goob edit end

            var halfSize = _renderBackbuffer.Size / 2;
            var uiScale = (args.ViewportControl as Control)?.UIScale ?? 1f;

            screen.RenderInRenderTarget(_renderBackbuffer, () =>
            {
                screen.DrawEntity(handEntity.Value, halfSize, new Vector2(1f, 1f) * uiScale, Angle.Zero, Angle.Zero, Direction.South, sprite);
            }, Color.Transparent);

            screen.DrawTexture(_renderBackbuffer.Texture, mousePos.Position - halfSize + offsetVec, Color.White.WithAlpha(0.75f));
        }
    }
}
