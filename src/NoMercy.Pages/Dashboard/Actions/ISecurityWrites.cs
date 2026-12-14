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

using NoMercy.Database.Models.Security;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The abuse guard thresholds as the dashboard shows them. Durations are in minutes.</summary>
public sealed record SecuritySettings(
    bool Enabled,
    int MaxScore,
    int WindowMinutes,
    int BanMinutes,
    int MaxBanMinutes,
    string Allowlist
);

/// <summary>What a settings write changes. A null member keeps the stored value.</summary>
public sealed record SecuritySettingsChange(
    bool? Enabled,
    int? MaxScore,
    int? WindowMinutes,
    int? BanMinutes,
    int? MaxBanMinutes,
    string? Allowlist
);

/// <summary>The bans and thresholds the dashboard manages. The old security routes share the one implementation.</summary>
public interface ISecurityWrites
{
    Task<IReadOnlyList<IpBan>> Bans(CancellationToken cancellationToken);

    /// <summary>Bans an address by hand. A private network address and a malformed one are refused.</summary>
    Task<WriteResult<IpBan>> Ban(string address, string? reason, int minutes, CancellationToken cancellationToken);

    Task<WriteResult<string>> Unban(string address, CancellationToken cancellationToken);

    SecuritySettings Settings();

    Task<WriteResult<SecuritySettings>> UpdateSettings(
        SecuritySettingsChange change,
        CancellationToken cancellationToken
    );

    /// <summary>The token of the blocklist feed address; it is made on the first read.</summary>
    Task<string> BlocklistToken(CancellationToken cancellationToken);

    Task<string> RotateBlocklistToken(CancellationToken cancellationToken);
}
