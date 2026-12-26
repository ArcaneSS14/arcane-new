// Arcane-Start
using System.Globalization;
using System.Linq;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.MainMenu;
using Content.Shared.Localizations;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Content.Client.UserInterface.Systems.EscapeMenu;

namespace Content.Client.Localizations;

/// <summary>
/// Applies the client's selected interface language and refreshes the UI without a restart.
/// </summary>
public sealed partial class DynamicLocalizationManager
{
    private const string FallbackCultureName = "en-US";

    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private ContentLocalizationManager _contentLocalization = default!;
    [Dependency] private ILocalizationManager _localization = default!;
    [Dependency] private ILogManager _logManager = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IUserInterfaceManager _uiManager = default!;

    private ISawmill _sawmill = default!;
    private readonly List<Action<CultureInfo, CultureInfo>> _cultureChangedHandlers = [];
    private bool _changingCulture;
    private bool _uiReady;
    private bool _culturePrepared;

    public event Action<CultureInfo, CultureInfo>? CultureChanged
    {
        add
        {
            if (value != null)
                _cultureChangedHandlers.Add(value);
        }
        remove
        {
            if (value == null)
                return;

            for (var index = _cultureChangedHandlers.Count - 1; index >= 0; index--)
            {
                if (!object.Equals(_cultureChangedHandlers[index], value))
                    continue;

                _cultureChangedHandlers.RemoveAt(index);
                return;
            }
        }
    }

    public void Initialize()
    {
        _sawmill = _logManager.GetSawmill("dynamic-localization");
        // Change the fallback value only. An explicit config value, including en-US, still wins.
        _configuration.OverrideDefault(CVars.LocCultureName, ContentLocalizationManager.DefaultCulture);
        _configuration.OnValueChanged(CVars.LocCultureName, OnCultureChanged, true);
        _uiReady = true;
    }

    public List<CultureInfo> GetAvailableCultures()
    {
        var current = _localization.DefaultCulture?.Name;
        return _localization.GetFoundCultures()
            .DistinctBy(culture => culture.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(culture => culture.Name.Equals(current, StringComparison.OrdinalIgnoreCase) ? 0
                : culture.Name.Equals(FallbackCultureName, StringComparison.OrdinalIgnoreCase) ? 1
                : 2)
            .ThenBy(culture => culture.NativeName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static string GetCultureLabel(CultureInfo culture)
    {
        return $"{culture.NativeName} ({culture.Name})";
    }

    private void OnCultureChanged(string cultureName)
    {
        if (_changingCulture)
            return;

        var previous = _localization.DefaultCulture ?? CultureInfo.GetCultureInfo(FallbackCultureName);
        var selected = GetAvailableCultures().FirstOrDefault(found =>
            found.Name.Equals(cultureName, StringComparison.OrdinalIgnoreCase));
        if (selected != null && _culturePrepared &&
            previous.Name.Equals(selected.Name, StringComparison.OrdinalIgnoreCase))
            return;

        if (selected != null && TryApplyCulture(selected, out var culture))
        {
            _culturePrepared = true;
            if (previous.Name.Equals(culture.Name, StringComparison.OrdinalIgnoreCase))
                return;

            if (_uiReady)
                RefreshUi();

            RaiseCultureChanged(previous, culture);
            return;
        }

        _sawmill.Warning("Rejected unavailable localization culture {Culture}; keeping {PreviousCulture}.",
            cultureName,
            previous.Name);

        _changingCulture = true;
        try
        {
            _configuration.SetCVar(CVars.LocCultureName, previous.Name);
            _configuration.SaveToFile();
        }
        finally
        {
            _changingCulture = false;
        }
    }

    private bool TryApplyCulture(CultureInfo selected, out CultureInfo culture)
    {
        culture = default!;
        var previous = _localization.DefaultCulture;
        try
        {
            var fallback = CultureInfo.GetCultureInfo(FallbackCultureName);
            _contentLocalization.LoadCulture(fallback);
            _contentLocalization.LoadCulture(selected);

            SetFallbackCulture(selected, fallback);

            _localization.SetCulture(selected);
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            // The initial culture is already loaded. Only reparse the bundles to invalidate
            // entity localization caches when we actually switch cultures.
            if (!string.Equals(previous?.Name, selected.Name, StringComparison.OrdinalIgnoreCase))
                _localization.ReloadLocalizations();
            culture = selected;
            return true;
        }
        catch (Exception exception)
        {
            _sawmill.Error("Failed to apply localization culture {Culture}: {Exception}",
                selected.Name,
                exception);

            if (previous != null)
            {
                _localization.SetCulture(previous);
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                SetFallbackCulture(previous, CultureInfo.GetCultureInfo(FallbackCultureName));
            }

            return false;
        }
    }

    private void SetFallbackCulture(CultureInfo culture, CultureInfo fallback)
    {
        if (culture.Name.Equals(FallbackCultureName, StringComparison.OrdinalIgnoreCase))
            _localization.SetFallbackCulture();
        else
            _localization.SetFallbackCulture(fallback);
    }

    private void RaiseCultureChanged(CultureInfo previous, CultureInfo current)
    {
        var handlers = _cultureChangedHandlers.ToArray();
        foreach (var handler in handlers)
        {
            try
            {
                handler(previous, current);
            }
            catch (Exception exception)
            {
                _sawmill.Error("A culture change subscriber failed: {Exception}", exception);
            }
        }
    }

    private void RefreshUi()
    {
        switch (_stateManager.CurrentState)
        {
            case MainScreen mainScreen:
                mainScreen.ReloadLocalization();
                break;
            case LobbyState lobbyState:
                lobbyState.ReloadLocalization();
                break;
            case GameplayState gameplayState:
                gameplayState.ReloadLocalization();
                break;
        }

        _uiManager.GetUIController<OptionsUIController>().ReloadLocalization();
    }
}
// Arcane-End
