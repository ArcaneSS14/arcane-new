using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Arcane.Chemistry;
using Robust.Client.UserInterface;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class NanoChemWindow
{
    [Dependency] private IFileDialogManager _dialogs = default!;
    // UnauthorizedAccessException is not exposed to sandboxed content; the BCL still exposes its HRESULT.
    private const int AccessDenied = unchecked((int) 0x80070005);
    private CancellationTokenSource? _presetOperation;

    private async Task ImportSettingsAsync(Action<NanoChemSettings> stage)
    {
        var resultLabel = _presetResult;
        if (_presetOperation != null || resultLabel == null)
            return;

        using var operation = new CancellationTokenSource();
        _presetOperation = operation;
        try
        {
            await using var file = await _dialogs.OpenFile(new FileDialogFilters(new FileDialogFilters.Group("json")), FileAccess.Read);
            if (file == null || operation.IsCancellationRequested)
                return;

            var settings = await NanoChemPresetFile.ReadAsync(file, operation.Token);
            if (!IsOpen || _presetResult != resultLabel || operation.IsCancellationRequested)
                return;

            if (settings is { } valid)
            {
                stage(valid);
                resultLabel.Text = L("settings-import-ready");
            }
            else
                resultLabel.Text = L("settings-file-invalid");
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException || exception.HResult == AccessDenied)
        {
            if (IsOpen && _presetResult == resultLabel)
                resultLabel.Text = L("settings-file-invalid");
        }
        finally
        {
            _presetOperation = null;
        }
    }

    private async Task ExportSettingsAsync(NanoChemSettings settings)
    {
        var resultLabel = _presetResult;
        if (_presetOperation != null || resultLabel == null)
            return;

        using var operation = new CancellationTokenSource();
        _presetOperation = operation;
        try
        {
            // The engine exposes an authorized stream, not the destination path.
            // Do not truncate or overwrite an existing profile through that stream.
            var selection = await _dialogs.SaveFile(new FileDialogFilters(new FileDialogFilters.Group("json")),
                truncate: false, access: FileAccess.Write);
            if (selection == null)
                return;
            await using (var file = selection.Value.fileStream)
            {
                if (operation.IsCancellationRequested)
                    return;
                if (selection.Value.alreadyExisted)
                {
                    if (IsOpen && _presetResult == resultLabel)
                        resultLabel.Text = L("settings-file-exists");
                    return;
                }

                await NanoChemPresetFile.WriteAsync(file, settings, operation.Token);
                await file.FlushAsync(operation.Token);
            }

            if (IsOpen && _presetResult == resultLabel)
                resultLabel.Text = L("settings-export-done");
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException || exception.HResult == AccessDenied)
        {
            if (IsOpen && _presetResult == resultLabel)
                resultLabel.Text = L("settings-file-invalid");
        }
        finally
        {
            _presetOperation = null;
        }
    }
}
