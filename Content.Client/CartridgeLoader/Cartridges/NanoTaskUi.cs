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
    private NanoTaskItem? _pendingCreatedTask;
    private int _maxTaskIdBeforeCreate = -1;
    // Arcane-End

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _fragment = new NanoTaskUiFragment();
        _popup = new NanoTaskItemPopup();
        _popup.OnClose += () => _pendingCreatedTask = null; // Arcane
        _fragment.NewTask += () =>
        {
            // Arcane-Start
            if (_fragment.Tasks.Count >= NanoTaskCartridgeSystem.MaxTasks)
                return;

            _pendingCreatedTask = null;
            // Arcane-End

            _popup.ResetInputs(null);
            _popup.SetEditingTaskId(null);
            ApplyPopupTheme(); // Arcane
            _popup.OpenCentered();
        };
        _fragment.OpenTask += id =>
        {
            if (_fragment.Tasks.Find(task => task.Id == id) is not NanoTaskItemAndId task)
                return;

            _pendingCreatedTask = null; // Arcane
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
            if (_fragment.Tasks.Count >= NanoTaskCartridgeSystem.MaxTasks)
                return;

            _maxTaskIdBeforeCreate = -1;
            foreach (var task in _fragment.Tasks)
            {
                if (task.Id > _maxTaskIdBeforeCreate)
                    _maxTaskIdBeforeCreate = task.Id;
            }

            _pendingCreatedTask = data;
            // Arcane-End
            userInterface.SendPredictedMessage(new CartridgeUiMessage(new NanoTaskUiMessageEvent(new NanoTaskAddTask(data))));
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
        if (_pendingCreatedTask is { } pending)
        {
            foreach (var task in nanoTaskState.Tasks)
            {
                if (task.Id > _maxTaskIdBeforeCreate
                    && task.Data.Description == pending.Description
                    && task.Data.TaskIsFor == pending.TaskIsFor
                    && task.Data.Priority == pending.Priority
                    && task.Data.Stage == pending.Stage)
                {
                    _pendingCreatedTask = null;
                    _popup?.Close();
                    break;
                }
            }
        }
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
