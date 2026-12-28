using System.Net;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Content.Shared.Administration.BanList; // Arcane

namespace Content.Shared.Administration;

// Arcane-Start
[Serializable, NetSerializable]
public enum PunishmentListStatus : byte
{
    None,
    Loading,
    Ready,
    Failed,
}
// Arcane-End

[Serializable, NetSerializable]
public sealed class BanPanelEuiState : EuiStateBase
{
    public string PlayerName { get; set; }
    public bool HasBan { get; set; }
    // Arcane-Start
    public List<SharedBan> ActivePunishments { get; set; } = [];
    public bool SubmittingBan { get; set; }
    public PunishmentListStatus RestrictionsStatus { get; set; }
    // Arcane-End

    public BanPanelEuiState(string playerName, bool hasBan)
    {
        PlayerName = playerName;
        HasBan = hasBan;
    }
}

public static class BanPanelEuiStateMsg
{
    // Arcane-Start
    [Serializable, NetSerializable]
    public sealed class PardonPunishmentRequest(int punishmentId) : EuiMessageBase
    {
        public int PunishmentId { get; } = punishmentId;
    }
    // Arcane-End

    [Serializable, NetSerializable]
    public sealed class CreateBanRequest(Ban ban) : EuiMessageBase
    {
        public Ban Ban { get; } = ban;
    }

    [Serializable, NetSerializable]
    public sealed class GetPlayerInfoRequest : EuiMessageBase
    {
        public string PlayerUsername { get; set; }

        public GetPlayerInfoRequest(string username)
        {
            PlayerUsername = username;
        }
    }
}

/// <summary>
///     Contains all the data related to a particular ban action created by the BanPanel window.
/// </summary>
[Serializable, NetSerializable]
public sealed record Ban
{
    // Arcane-Start
    public BanType Type { get; set; } = BanType.Server;

    public static bool IsDurationInRange(uint minutes, DateTimeOffset now)
    {
        // Adding minutes must leave both the local and UTC representations valid.
        return minutes <= (DateTime.MaxValue.Ticks - Math.Max(now.Ticks, now.UtcTicks)) / TimeSpan.TicksPerMinute;
    }

    public static bool TryNormalizeMappedAddress(ref IPAddress address, ref uint prefix)
    {
        if (!address.IsIPv4MappedToIPv6)
            return true;
        // Zero already means "use the default". A mapped /96 must not silently become /0 or /32.
        if (prefix is > 96 and <= 128)
            prefix -= 96;
        if (prefix > 32)
            return false;
        address = address.MapToIPv4();
        return true;
    }
    // Arcane-End
    public Ban(
        string? target,
        (IPAddress, int)? ipAddressTuple,
        bool useLastIp,
        ImmutableTypedHwid? hwid,
        bool useLastHwid,
        uint banDurationMinutes,
        string reason,
        NoteSeverity severity,
        ProtoId<JobPrototype>[]? bannedJobs,
        ProtoId<AntagPrototype>[]? bannedAntags,
        bool erase)
    {
        Target = target;
        IpAddress = ipAddressTuple?.Item1.ToString();
        IpAddressHid = ipAddressTuple?.Item2.ToString() ?? "0";
        UseLastIp = useLastIp;
        Hwid = hwid;
        UseLastHwid = useLastHwid;
        BanDurationMinutes = banDurationMinutes;
        Reason = reason;
        Severity = severity;
        BannedJobs = bannedJobs;
        BannedAntags = bannedAntags;
        Erase = erase;
    }

    public string? WebhookReason; // Trauma
    public readonly string? Target;
    public readonly string? IpAddress;
    public readonly string? IpAddressHid;
    public readonly bool UseLastIp;
    public readonly ImmutableTypedHwid? Hwid;
    public readonly bool UseLastHwid;
    public readonly uint BanDurationMinutes;
    public readonly string Reason;
    public readonly NoteSeverity Severity;
    public readonly ProtoId<JobPrototype>[]? BannedJobs;
    public readonly ProtoId<AntagPrototype>[]? BannedAntags;
    public readonly bool Erase;
}
