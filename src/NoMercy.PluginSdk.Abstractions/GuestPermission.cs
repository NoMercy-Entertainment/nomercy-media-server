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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>The named rights a guest can hold, one consented grant each. Nothing above viewer level is in the set.</summary>
public static class GuestPermission
{
    public const string PlaybackRead = "playback.read";
    public const string PlaybackControl = "playback.control";
    public const string PlaybackStart = "playback.start";
    public const string HistoryWrite = "history.write";

    public static readonly IReadOnlySet<string> Grantable = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        PlaybackRead,
        PlaybackControl,
        PlaybackStart,
        HistoryWrite,
    };

    public static string GrantableText => string.Join(", ", Grantable);

    public static bool IsGrantable(string value) => Grantable.Contains(value);
}
