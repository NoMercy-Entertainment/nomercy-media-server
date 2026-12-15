// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Net;
using NoMercy.Api.Security;
using NoMercy.Database.Models.Security;
using NoMercy.Networking.Http;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The security writes the dashboard runs; the old security routes call the same code.</summary>
public sealed class SecurityWrites(
    IAbuseGuard abuseGuard,
    IAbuseGuardSettings settings,
    IBlocklistFeedSettings blocklistFeed
) : ISecurityWrites
{
    public const int DefaultBanMinutes = 60;
    public const string DefaultReason = "Manual";

    public async Task<IReadOnlyList<IpBan>> Bans(CancellationToken ct) =>
        await abuseGuard.ActiveBansAsync(ct);

    public async Task<WriteResult<IpBan>> Ban(string address, string? reason, int minutes, CancellationToken ct)
    {
        if (!IPAddress.TryParse(address, out IPAddress? parsed))
            return WriteResult<IpBan>.Refused(WriteStatus.BadRequest, "Not a valid IP address.");

        if (ClientIpResolver.IsPrivateNetwork(parsed))
            return WriteResult<IpBan>.Refused(
                WriteStatus.BadRequest,
                "Refusing to ban an address on your own network."
            );

        TimeSpan length = TimeSpan.FromMinutes((minutes > 0) switch { true => minutes, false => DefaultBanMinutes });
        IpBan ban = await abuseGuard.BanAsync(parsed, reason ?? DefaultReason, length, manual: true, ct);
        return WriteResult<IpBan>.Done(ban, "Address banned");
    }

    public async Task<WriteResult<string>> Unban(string address, CancellationToken ct) =>
        await abuseGuard.UnbanAsync(address, ct) switch
        {
            true => WriteResult<string>.Done(address, "Ban lifted"),
            false => WriteResult<string>.Refused(WriteStatus.NotFound, "No ban found for that address."),
        };

    public SecuritySettings Settings() =>
        new(
            settings.Enabled,
            settings.MaxScore,
            (int)settings.Window.TotalMinutes,
            (int)settings.BanDuration.TotalMinutes,
            (int)settings.MaxBanDuration.TotalMinutes,
            settings.AllowlistText
        );

    public async Task<WriteResult<SecuritySettings>> UpdateSettings(
        SecuritySettingsChange change,
        CancellationToken ct
    )
    {
        string? problem = Problem(change);
        if (problem is not null)
            return WriteResult<SecuritySettings>.Refused(WriteStatus.BadRequest, problem);

        foreach ((string key, string value) in Stored(change))
            await settings.SetAsync(key, value, ct);

        return WriteResult<SecuritySettings>.Done(Settings(), "Settings saved");
    }

    public Task<string> BlocklistToken(CancellationToken ct) => blocklistFeed.EnsureTokenAsync(ct);

    public Task<string> RotateBlocklistToken(CancellationToken ct) => blocklistFeed.RotateTokenAsync(ct);

    private static string? Problem(SecuritySettingsChange change) =>
        change switch
        {
            { MaxScore: < 1 } => "The offence threshold must be at least 1.",
            { WindowMinutes: < 1 } => "The window must be at least 1 minute.",
            { BanMinutes: < 1 } => "A ban must last at least 1 minute.",
            { MaxBanMinutes: < 1 } => "The longest ban must be at least 1 minute.",
            _ => BadAllowlistEntry(change.Allowlist),
        };

    private static string? BadAllowlistEntry(string? allowlist)
    {
        string[] entries = allowlist?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
        string? bad = entries.FirstOrDefault(entry => !IpRange.TryParse(entry, out IpRange _));
        return bad switch
        {
            null => null,
            _ => $"Not a valid address or CIDR range: {bad.Trim()}",
        };
    }

    private static IEnumerable<(string Key, string Value)> Stored(SecuritySettingsChange change)
    {
        if (change.Enabled is not null)
            yield return (AbuseGuardSettings.EnabledKey, change.Enabled.Value.ToString());
        if (change.MaxScore is not null)
            yield return (AbuseGuardSettings.MaxScoreKey, change.MaxScore.Value.ToString());
        if (change.WindowMinutes is not null)
            yield return (AbuseGuardSettings.WindowMinutesKey, change.WindowMinutes.Value.ToString());
        if (change.BanMinutes is not null)
            yield return (AbuseGuardSettings.BanMinutesKey, change.BanMinutes.Value.ToString());
        if (change.MaxBanMinutes is not null)
            yield return (AbuseGuardSettings.MaxBanMinutesKey, change.MaxBanMinutes.Value.ToString());
        if (change.Allowlist is not null)
            yield return (AbuseGuardSettings.AllowlistKey, change.Allowlist);
    }
}
