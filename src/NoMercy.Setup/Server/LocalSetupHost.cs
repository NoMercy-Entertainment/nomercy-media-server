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
using Microsoft.AspNetCore.Http;

namespace NoMercy.Setup.Server;

/// <summary>
/// Decides whether the request host is a local form of address, on which the setup
/// page may show the device sign-in code: localhost, an IP literal, a single-label
/// name, or a name under one of <see cref="LocalSuffixes"/>.
/// </summary>
public static class LocalSetupHost
{
    private static readonly string[] LocalSuffixes =
    [
        ".local",
        ".lan",
        ".home.arpa",
        ".nomercy.tv",
    ];

    public static bool IsLocal(HostString host)
    {
        if (!host.HasValue)
            return false;

        string name = host.Host.TrimEnd('.');

        if (name.Length == 0)
            return false;

        // "localhost" has no dot, so the single-label test covers it.
        return IPAddress.TryParse(name, out _)
            || !name.Contains('.')
            || LocalSuffixes.Any(suffix =>
                name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            );
    }
}
