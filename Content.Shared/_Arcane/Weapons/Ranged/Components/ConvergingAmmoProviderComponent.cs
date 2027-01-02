using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Weapons.Ranged.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ConvergingAmmoProviderComponent : Component
{
    /// <summary>
    /// Время (в секундах), за которое веер полностью сходится в один луч.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxChargeTime = 2.5f;

    /// <summary>
    /// Пауза после последнего выстрела, прежде чем заряд начнёт падать.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DecayDelay = 0.25f;

    /// <summary>
    /// Скорость сброса заряда в секунду.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DecayRate = 2.5f;

    /// <summary>
    /// Начальный угол веера в каждую сторону (в градусах).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxSpreadDegrees = 35f;

    /// <summary>
    /// Снаряды, вылетающие веером в фазе разгона.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> ChargeProjectiles = new();

    /// <summary>
    /// Снаряды, по очереди вылетающие при полном заряде.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> FullChargeProjectiles = new();

    [ViewVariables, AutoNetworkedField]
    public float Charge;

    [ViewVariables, AutoNetworkedField]
    public int FullChargeIndex;

    [ViewVariables, AutoNetworkedField]
    public TimeSpan LastShotTime;
}
