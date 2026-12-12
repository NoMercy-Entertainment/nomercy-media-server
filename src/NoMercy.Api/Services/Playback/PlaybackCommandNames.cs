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

using System.Diagnostics.CodeAnalysis;
using NoMercy.Api.Hubs;

namespace NoMercy.Api.Services.Playback;

// The first check of every playback command: the player must know the command's name.
internal static class PlaybackCommandNames
{
    public static bool IsKnown([NotNullWhen(true)] string? command, HashSet<string> known) =>
        !string.IsNullOrWhiteSpace(command) && known.Contains(command);

    public static Task<HubCommandResult> Unknown() =>
        Task.FromResult(HubCommandResult.Invalid("Unknown playback command."));
}
