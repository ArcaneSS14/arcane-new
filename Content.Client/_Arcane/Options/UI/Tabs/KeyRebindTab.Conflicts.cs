using System.Linq;
using Content.Arcane.Common.Input;
using Content.Client.Stylesheets;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client.Options.UI.Tabs;

public sealed partial class KeyRebindTab
{
    private static readonly string[] ConflictContextNames =
        ["common", "human", "ghost", "aghost", "editor", "shuttle", "posing"];

    private bool _keyConflictsDirty = true;

    private static string GetBindingActionName(BoundKeyFunction function)
        => Loc.GetString($"ui-options-function-{CaseConversion.PascalToKebab(function.FunctionName)}");

    /// <summary>
    /// Updates both binding slots together after the input manager finishes a rebind or reset.
    /// </summary>
    private void RefreshKeyConflicts()
    {
        if (!_keyConflictsDirty)
            return;

        _keyConflictsDirty = false;
        var byChord = new Dictionary<KeyChord, HashSet<BoundKeyFunction>>();
        foreach (var binding in _inputManager.AllBindings)
        {
            // UI-only bindings (clicking, tab navigation, arcade controls) are not gameplay rows.
            if (!_keyControls.ContainsKey(binding.Function))
                continue;

            var chord = new KeyChord(binding);
            if (!byChord.TryGetValue(chord, out var actions))
                byChord.Add(chord, actions = []);

            actions.Add(binding.Function);
        }

        var contexts = _inputManager.Contexts;
        var common = contexts.GetContext("common");
        var namedContexts = ConflictContextNames.Select(name =>
            contexts.TryGetContext(name, out var context) ? context : null).ToArray();
        var active = contexts.ActiveContext;
        var scopes = new Dictionary<BoundKeyFunction, int>();

        int Scope(BoundKeyFunction action)
        {
            if (scopes.TryGetValue(action, out var scope))
                return scope;

            for (var i = 0; i < ConflictContextNames.Length; i++)
            {
                if (namedContexts[i]?.FunctionExistsHierarchy(action) ??
                    ExpectedWorldContext(ConflictContextNames[i], action, common))
                    scope |= 1 << i;
            }

            if (active.FunctionExistsHierarchy(action))
                scope |= 1 << ConflictContextNames.Length;

            scopes.Add(action, scope);
            return scope;
        }

        void Refresh(BindButton button)
        {
            if (button == _currentlyRebinding || button.Binding is not { } binding ||
                !byChord.TryGetValue(new KeyChord(binding), out var actions) || actions.Count < 2)
            {
                button.SetConflictActions([]);
                return;
            }

            var scope = Scope(binding.Function);
            var movement = MovementModeOf(binding.Function);
            var conflicts = new List<string>();
            foreach (var other in actions)
            {
                if (other == binding.Function)
                    continue;

                // Engine movement keys are registered in common, even though these modes
                // route movement separately. Do not flag intentional reuse between them.
                var otherMovement = MovementModeOf(other);
                if (movement != MovementMode.None && otherMovement != MovementMode.None && movement != otherMovement)
                    continue;

                var otherScope = Scope(other);
                // Keep reporting possible conflicts for configurable actions with no known context.
                if (scope == 0 || otherScope == 0 || (scope & otherScope) != 0)
                    conflicts.Add(GetBindingActionName(other));
            }

            conflicts.Sort(StringComparer.CurrentCulture);
            button.SetConflictActions(conflicts.ToArray());
        }

        foreach (var control in _keyControls.Values)
        {
            Refresh(control.BindButton1);
            Refresh(control.BindButton2);
        }
    }

    /// <summary>
    /// Shuttle and posing are registered by world systems. Model their common parent and extra actions
    /// when settings are opened from the main menu, before either system exists.
    /// </summary>
    private static bool ExpectedWorldContext(string context, BoundKeyFunction action, IInputCmdContext common)
    {
        if (context is not ("shuttle" or "posing"))
            return false;

        if (common.FunctionExistsHierarchy(action))
            return true;

        var mode = MovementModeOf(action);
        return context == "shuttle" ? mode == MovementMode.Shuttle :
            mode == MovementMode.Posing || action == ArcaneKeyFunctions.TogglePosing;
    }

    private static MovementMode MovementModeOf(BoundKeyFunction action)
    {
        if (action == EngineKeyFunctions.MoveUp || action == EngineKeyFunctions.MoveDown ||
            action == EngineKeyFunctions.MoveLeft || action == EngineKeyFunctions.MoveRight ||
            action == EngineKeyFunctions.Walk || action == ContentKeyFunctions.Sprint)
            return MovementMode.OnFoot;

        if (action == ContentKeyFunctions.ShuttleStrafeUp || action == ContentKeyFunctions.ShuttleStrafeDown ||
            action == ContentKeyFunctions.ShuttleStrafeLeft || action == ContentKeyFunctions.ShuttleStrafeRight ||
            action == ContentKeyFunctions.ShuttleRotateLeft || action == ContentKeyFunctions.ShuttleRotateRight ||
            action == ContentKeyFunctions.ShuttleBrake)
            return MovementMode.Shuttle;

        if (action == ArcaneKeyFunctions.PosingOffsetUp || action == ArcaneKeyFunctions.PosingOffsetDown ||
            action == ArcaneKeyFunctions.PosingOffsetLeft || action == ArcaneKeyFunctions.PosingOffsetRight ||
            action == ArcaneKeyFunctions.PosingRotateNegative || action == ArcaneKeyFunctions.PosingRotatePositive)
            return MovementMode.Posing;

        return MovementMode.None;
    }

    private enum MovementMode : byte
    {
        None,
        OnFoot,
        Shuttle,
        Posing,
    }

    /// <summary>
    /// The held key set, independent of which key was released first and assigned as the base key.
    /// </summary>
    internal readonly record struct KeyChord
    {
        private readonly Keyboard.Key _key1;
        private readonly Keyboard.Key _key2;
        private readonly Keyboard.Key _key3;
        private readonly Keyboard.Key _key4;

        public KeyChord(IKeyBinding binding) : this(binding.BaseKey, binding.Mod1, binding.Mod2, binding.Mod3)
        {
        }

        internal KeyChord(Keyboard.Key key1, Keyboard.Key key2, Keyboard.Key key3, Keyboard.Key key4)
        {
            Order(ref key1, ref key2);
            Order(ref key3, ref key4);
            Order(ref key1, ref key3);
            Order(ref key2, ref key4);
            Order(ref key2, ref key3);
            (_key1, _key2, _key3, _key4) = (key1, key2, key3, key4);
        }

        private static void Order(ref Keyboard.Key left, ref Keyboard.Key right)
        {
            if (left > right)
                (left, right) = (right, left);
        }
    }

    private sealed partial class BindButton
    {
        private string[] _conflictActions = [];

        /// <summary>Updates the styled binding and invalidates a tooltip already on screen.</summary>
        public void SetConflictActions(string[] actions)
        {
            if (_conflictActions.SequenceEqual(actions, StringComparer.Ordinal))
                return;

            _conflictActions = actions;
            Button.HideTooltip();

            if (actions.Length == 0)
            {
                Button.Label.RemoveStyleClass(StyleClass.StatusWarning);
                Button.TooltipSupplier = null;
                return;
            }

            Button.Label.AddStyleClass(StyleClass.StatusWarning);
            Button.TooltipSupplier = _ => CreateConflictTooltip();
        }

        private Tooltip CreateConflictTooltip()
        {
            var message = new FormattedMessage();
            message.AddText(Loc.GetString("arcane-keybind-conflict-heading"));
            foreach (var action in _conflictActions)
                message.AddText($"\n  • {action}");

            var tooltip = new Tooltip { MaxWidth = 380, MouseFilter = MouseFilterMode.Ignore };
            tooltip.SetMessage(message);
            return tooltip;
        }
    }
}
