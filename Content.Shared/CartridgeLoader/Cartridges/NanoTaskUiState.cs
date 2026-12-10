using Robust.Shared.Serialization;

namespace Content.Shared.CartridgeLoader.Cartridges;

/// <summary>
///     The priority assigned to a NanoTask item
/// </summary>
[Serializable, NetSerializable]
public enum NanoTaskPriority : byte
{
    High,
    Medium,
    Low,
};

// Arcane-Start
/// <summary>
/// Kanban workflow column assigned to a <see cref="NanoTaskItem"/>.
/// </summary>
[Serializable, NetSerializable]
public enum NanoTaskStage : byte
{
    ToDo,
    InProgress,
    Done,
}
// Arcane-End

/// <summary>
///     The data relating to a single NanoTask item, but not its identifier
/// </summary>
[Serializable, NetSerializable, DataRecord]
public sealed partial class NanoTaskItem : IRobustCloneable<NanoTaskItem>
{
    /// <summary>
    ///     The maximum length of the Description and TaskIsFor fields
    /// </summary>
    public static int MaximumStringLength = 30;

    /// <summary>
    ///     The task description, i.e. "Bake a cake"
    /// </summary>
    public readonly string Description;

    /// <summary>
    ///     Who the task is for, i.e. "Cargo"
    /// </summary>
    public readonly string TaskIsFor;

    /// <summary>
    ///     If the task is marked as done or not
    /// </summary>
    public readonly bool IsTaskDone;

    /// <summary>
    ///     The task's marked priority
    /// </summary>
    public readonly NanoTaskPriority Priority;

    // Arcane-Start
    /// <summary>
    /// Kanban workflow stage for this task.
    /// </summary>
    public readonly NanoTaskStage Stage;
    // Arcane-End

    public NanoTaskItem(string description, string taskIsFor, bool isTaskDone, NanoTaskPriority priority)
        // Arcane-Edit-Start: Delegate initialization to the Kanban constructor.
        : this(description, taskIsFor, isTaskDone, priority, isTaskDone ? NanoTaskStage.Done : NanoTaskStage.ToDo)
    {
    }
    // Arcane-Edit-End

    // Arcane-Start
    public NanoTaskItem(string description, string taskIsFor, bool isTaskDone, NanoTaskPriority priority, NanoTaskStage stage)
    {
        Description = description;
        TaskIsFor = taskIsFor;
        Stage = stage;
        IsTaskDone = stage == NanoTaskStage.Done;
        Priority = priority;
    }
    // Arcane-End

    public bool Validate()
    {
        // Arcane-Edit-Start: Validate Priority and Stage bounds
        return Description.Length <= MaximumStringLength
               && TaskIsFor.Length <= MaximumStringLength
               && Priority is >= NanoTaskPriority.High and <= NanoTaskPriority.Low
               && Stage is >= NanoTaskStage.ToDo and <= NanoTaskStage.Done;
        // Arcane-Edit-End
    }

    public NanoTaskItem Clone()
    {
        return new(Description, TaskIsFor, IsTaskDone, Priority, Stage); // Arcane-Edit: pass Stage
    }
};

/// <summary>
///     Pairs a NanoTask item and its identifier
/// </summary>
[Serializable, NetSerializable, DataRecord]
public sealed partial class NanoTaskItemAndId
{
    public readonly int Id;
    public readonly NanoTaskItem Data;

    public NanoTaskItemAndId(int id, NanoTaskItem data)
    {
        Id = id;
        Data = data;
    }
};

/// <summary>
///     The UI state of the NanoTask
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoTaskUiState : BoundUserInterfaceState
{
    public List<NanoTaskItemAndId> Tasks;

    // Arcane-Start
    /// <summary>
    /// The create request completed by this update, if any.
    /// </summary>
    public Guid CreateRequestId;

    /// <summary>
    /// Localizable failure reason for the acknowledged create, or null on success.
    /// </summary>
    public LocId? CreateError;
    // Arcane-End

    public NanoTaskUiState(List<NanoTaskItemAndId> tasks)
    {
        Tasks = tasks;
    }
}
