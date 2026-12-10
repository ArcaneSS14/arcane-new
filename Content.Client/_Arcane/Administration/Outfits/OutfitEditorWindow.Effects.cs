using Content.Shared._Arcane.Administration.Outfits;

namespace Content.Client._Arcane.Administration.Outfits;

public sealed partial class OutfitEditorWindow
{
    private OutfitEffectsWindow? _effectsWindow;
    private OutfitJobEffect[] _jobEffects = [];
    private bool _useJobEffects;

    private void RefreshEffectsControl(bool canEdit)
    {
        if (_preset == null)
            _useJobEffects = false;

        Special.Disabled = !canEdit || _preset == null && _state?.JobEffects.Length is not > 0;
        Special.Text = _jobEffects.Length > 0
            ? Loc.GetString("arcane-outfit-effects-summary-custom", ("count", _jobEffects.Length))
            : Loc.GetString("arcane-outfit-effects-summary", ("mode",
                Loc.GetString(_useJobEffects ? "arcane-outfit-effects-job" : "arcane-outfit-effects-none")));
    }

    private void OpenEffects()
    {
        if (_pending || _state == null || Special.Disabled)
            return;

        _effectsWindow?.Close();
        var window = new OutfitEffectsWindow(_prototypes, _state.JobEffects, _preset != null, _useJobEffects,
            _jobEffects, SetDraftEffects);
        _effectsWindow = window;
        window.OnClose += () =>
        {
            if (_effectsWindow == window)
                _effectsWindow = null;
        };
        window.OpenCentered();
    }

    internal void SetDraftEffects(bool job, OutfitJobEffect[] selection)
    {
        _useJobEffects = job && _preset != null;
        _jobEffects = selection;
        RefreshControls();
    }

    private void ResetJobEffects()
    {
        _effectsWindow?.Close();
        _jobEffects = [];
        _useJobEffects = false;
    }
}
