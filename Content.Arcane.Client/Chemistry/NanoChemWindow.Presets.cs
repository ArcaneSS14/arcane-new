using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Shared.Chemistry;

namespace Content.Arcane.Client.Chemistry;

public sealed partial class NanoChemWindow
{
    [Dependency] private IFileDialogManager _dialogs = default!;
    [Dependency] private ILogManager _presetLog = default!;
    private static readonly TimeSpan PresetIoTimeout = TimeSpan.FromSeconds(5);
    private CancellationTokenSource? _presetOperation;
    private bool _importingPreset;
    private Action<NanoChemSettings>? _stagePreset;
    private string? _presetNotice;

    internal void CancelPresetOperation() => _presetOperation?.Cancel();

    private void CancelPresetImport()
    {
        if (_importingPreset)
            CancelPresetOperation();
    }

    private bool CanFinishPreset(CancellationTokenSource operation) =>
        IsOpen && !Disposed && !operation.IsCancellationRequested;

    private void SetPresetNotice(string? key)
    {
        _presetNotice = key;
        if (_presetResult != null)
        {
            _presetResult.Visible = key != null;
            _presetResult.Text = key == null ? string.Empty : L(key);
        }
    }

    private async Task ImportSettingsAsync()
    {
        if (_presetOperation != null || _stagePreset == null || !_canEditSettings)
            return;

        using var operation = new CancellationTokenSource();
        _presetOperation = operation;
        _importingPreset = true;
        using var io = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
        try
        {
            await using var file = await _dialogs.OpenFile(new FileDialogFilters(new FileDialogFilters.Group("json")), FileAccess.Read);
            if (file == null || !CanFinishPreset(operation) || !_canEditSettings)
                return;

            // Limit only the stream work; choosing a file can take as long as needed.
            io.CancelAfter(PresetIoTimeout);
            var settings = await NanoChemPresetFile.ReadAsync(file, io.Token);
            io.Token.ThrowIfCancellationRequested();
            if (!CanFinishPreset(operation) || !_canEditSettings)
                return;

            if (settings is { } valid)
            {
                _stagePreset?.Invoke(valid);
                SetPresetNotice("settings-import-ready");
            }
            else
                SetPresetNotice("settings-file-invalid");
        }
        catch (OperationCanceledException)
        {
            if (io.IsCancellationRequested && CanFinishPreset(operation))
                SetPresetNotice("settings-file-timeout");
        }
        catch (Exception exception)
        {
            if (CanFinishPreset(operation))
            {
                _presetLog.GetSawmill("nanochem.presets").Warning($"NanoChem preset import failed (HRESULT {exception.HResult}).");
                SetPresetNotice("settings-file-invalid");
            }
        }
        finally
        {
            _importingPreset = false;
            _presetOperation = null;
        }
    }

    private async Task ExportSettingsAsync(NanoChemSettings settings)
    {
        if (_presetOperation != null || _presetResult == null || !settings.IsValid)
            return;

        using var operation = new CancellationTokenSource();
        _presetOperation = operation;
        using var io = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
        try
        {
            // The authorized stream does not expose a path; never truncate an existing profile.
            var selection = await _dialogs.SaveFile(new FileDialogFilters(new FileDialogFilters.Group("json")),
                truncate: false, access: FileAccess.Write);
            if (selection == null)
                return;
            await using (var file = selection.Value.fileStream)
            {
                if (!CanFinishPreset(operation))
                    return;
                if (selection.Value.alreadyExisted)
                {
                    SetPresetNotice("settings-file-exists");
                    return;
                }

                io.CancelAfter(PresetIoTimeout);
                await NanoChemPresetFile.WriteAsync(file, settings, io.Token);
                await file.FlushAsync(io.Token);
                io.Token.ThrowIfCancellationRequested();
            }

            if (CanFinishPreset(operation))
                SetPresetNotice("settings-export-done");
        }
        catch (OperationCanceledException)
        {
            if (io.IsCancellationRequested && CanFinishPreset(operation))
                SetPresetNotice("settings-file-timeout");
        }
        catch (Exception exception)
        {
            if (CanFinishPreset(operation))
            {
                _presetLog.GetSawmill("nanochem.presets").Warning($"NanoChem preset export failed (HRESULT {exception.HResult}).");
                SetPresetNotice("settings-export-failed");
            }
        }
        finally
        {
            _presetOperation = null;
        }
    }
}
