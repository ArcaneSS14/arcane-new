using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using Content.Shared.CartridgeLoader.Cartridges;
using Robust.Client.UserInterface;
using Content.Client._Arcane.PDA; // Arcane

namespace Content.Client.CartridgeLoader.Cartridges;

/// <summary>
///     UI fragment responsible for displaying NanoTask controls in a PDA and coordinating with the NanoTaskCartridgeSystem for state
/// </summary>
public sealed partial class NanoTaskUi : UIFragment
{
    private NanoTaskUiFragment? _fragment;
    private NanoTaskItemPopup? _popup;
    // Arcane-Start
    private BoundUserInterface? _userInterface;
    private NanoTaskItem? _pendingCreatedTask;
    private Guid _pendingCreateRequest;
    private int _editorRevision;
    private int _pendingEditorRevision;
    // Arcane-End

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        // Arcane-Start: Preserve the open editor across updates for the same PDA window.
        if (_fragment is { Disposed: false } && ReferenceEquals(_userInterface, userInterface))
            return;

        _userInterface = userInterface;
        _pendingCreatedTask = null;
        // Arcane-End
        _fragment = new NanoTaskUiFragment();
        _popup = new NanoTaskItemPopup();
        _fragment.NewTask += () =>
        {
            // Arcane-Start
            if (_fragment.Tasks.Count >= NanoTaskCartridgeSystem.MaxTasks)
                return;

            _editorRevision++;
            // Arcane-End

            _popup.ResetInputs(null);
            _popup.SetEditingTaskId(null);
            _popup.SetCreateStatus(pending: _pendingCreatedTask != null); // Arcane
            ApplyPopupTheme(); // Arcane
            _popup.OpenCentered();
        };
        _fragment.OpenTask += id =>
        {
            if (_fragment.Tasks.Find(task => task.Id == id) is not NanoTaskItemAndId task)
                return;

            _editorRevision++; // Arcane
            _popup.ResetInputs(task.Data);
            _popup.SetEditingTaskId(task.Id);
            ApplyPopupTheme(); // Arcane
            _popup.OpenCentered();
        };
        // Arcane-Start
        _fragment.MoveTaskStage += (id, stage) =>
        {
            if (_fragment.Tasks.Find(task => task.Id == id) is not NanoTaskItemAndId task)
                return;

            userInterface.SendPredictedMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskUpdateTask(new(id, new(
                description: task.Data.Description,
                taskIsFor: task.Data.TaskIsFor,
                isTaskDone: stage == NanoTaskStage.Done,
                priority: task.Data.Priority,
                stage: stage
            ))))));
        };
        // Arcane-End
        _fragment.ToggleTaskCompletion += id =>
        {
            if (_fragment.Tasks.Find(task => task.Id == id) is not NanoTaskItemAndId task)
                return;

            var nextStage = task.Data.Stage == NanoTaskStage.Done ? NanoTaskStage.InProgress : NanoTaskStage.Done; // Arcane
            userInterface.SendPredictedMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskUpdateTask(new(id, new(
                description: task.Data.Description,
                taskIsFor: task.Data.TaskIsFor,
                isTaskDone: !task.Data.IsTaskDone,
                priority: task.Data.Priority, // Arcane-Edit: add trailing comma for stage
                stage: nextStage // Arcane
            ))))));
        };
        _popup.TaskSaved += (id, data) =>
        {
            userInterface.SendPredictedMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskUpdateTask(new(id, data)))));
            _popup.Close();
        };
        _popup.TaskDeleted += id =>
        {
            userInterface.SendPredictedMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskDeleteTask(id))));
            _popup.Close();
        };
        _popup.TaskCreated += data =>
        {
            // Arcane-Start
            if (_pendingCreatedTask != null)
                return;

            _pendingCreateRequest = Guid.NewGuid();
            _pendingEditorRevision = _editorRevision;
            _pendingCreatedTask = data;
            _popup.SetCreateStatus(pending: true);
            // Arcane-End
            userInterface.SendMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskAddTask(data, _pendingCreateRequest)))); // Arcane-Edit: predicted create > authoritative acknowledged create
            /* // Arcane-Edit-Start: Keep draft open until server confirms creation.
            _popup.Close();
            */ // Arcane-Edit-End
        };
        _popup.TaskPrinted += data =>
        {
            userInterface.SendPredictedMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskPrintTask(data))));
        };
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not NanoTaskUiState nanoTaskState)
            return;

        _fragment?.UpdateState(nanoTaskState.Tasks);

        // Arcane-Start
        if (_pendingCreatedTask is not { } pending || nanoTaskState.CreateRequestId != _pendingCreateRequest)
            return;

        _pendingCreatedTask = null;
        if (_popup is not { IsOpen: true, IsCreating: true } popup)
            return;

        var sameEditor = _editorRevision == _pendingEditorRevision;
        popup.SetCreateStatus(pending: false, error: sameEditor ? nanoTaskState.CreateError : null);
        if (sameEditor && nanoTaskState.CreateError == null && popup.HasSameDraft(pending))
            popup.Close();
        // Arcane-End
    }

    // Arcane-Start
    private void ApplyPopupTheme()
    {
        if (_fragment != null && _popup != null && PdaInteriorTheme.TryGetAncestorPalette(_fragment, out var palette))
            PdaInteriorTheme.ApplyTo(_popup, palette);
    }
    // Arcane-End
}
