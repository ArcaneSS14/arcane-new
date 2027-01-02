// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cargo.Prototypes;
/* using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom; */ // Arcane-Edit: Removed

namespace Content.Trauma.Shared.Antag;

// Arcane-Edit-Start
/// <summary>
/// Requests a security grant in exchange for releasing the current round's threat reserve.
/// </summary>
[RegisterComponent, NetworkedComponent]
// Arcane-Edit-End
public sealed partial class AntagSummonerComponent : Component
{
    /* // Arcane-Edit-Start
    /// <summary>
    /// The gamerule to start when used.
    /// </summary>
    [DataField]
    public EntProtoId GameRule = "SecurityRandomAntagRule";
    */ // Arcane-Edit-End

    /// <summary>
    /// How much money to give <see cref="Account"/>.
    /// </summary>
    [DataField]
    public int Reward = 10000;

    /// <summary>
    /// The cargo account to give money to.
    /// </summary>
    [DataField]
    public ProtoId<CargoAccountPrototype> Account = "Security";

    /* // Arcane-Edit-Start
    /// <summary>
    /// When another antag can next be summoned.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoPausedField, AutoNetworkedField]
    public TimeSpan NextSummon;

    /// <summary>
    /// How long you have to wait to summon another antag.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(30);
    */ // Arcane-Edit-End
}

[Serializable, NetSerializable]
public enum AntagSummonerUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class SummonAntagMessage : BoundUserInterfaceMessage;

// Arcane-Start
[Serializable, NetSerializable]
public sealed class SecurityGrantUiState(TimeSpan? readyAt, int reward) : BoundUserInterfaceState
{
    public readonly TimeSpan? ReadyAt = readyAt;
    public readonly int Reward = reward;
}
// Arcane-End
