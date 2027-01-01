using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Arcane.Server.EntityCloner.Components;

/// <summary>
/// Предмет-копир: при использовании на другом предмете создаёт его полную копию.
/// </summary>
[RegisterComponent]
public sealed partial class EntityClonerComponent : Component
{
    /// <summary>
    /// Удалить исходный предмет после успешного клонирования.
    /// </summary>
    [DataField]
    public bool DeleteOriginal;

    /// <summary>
    /// Удалить сам копир после использования.
    /// </summary>
    [DataField]
    public bool DeleteSelf;
}
