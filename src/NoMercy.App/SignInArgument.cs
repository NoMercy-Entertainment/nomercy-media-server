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

namespace NoMercy.App;

/// <summary>--sign-in &lt;url&gt;: the Launcher opens the server's sign-in page in the app, so the app keeps the session.</summary>
public static class SignInArgument
{
    private const string Flag = "--sign-in";

    private static readonly string[] AuthHosts = ["auth.nomercy.tv", "auth-dev.nomercy.tv"];

    /// <summary>The sign-in URL when it is https on a NoMercy auth host; anything else is ignored.</summary>
    public static string? Parse(IReadOnlyList<string> args)
    {
        string? value = null;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == Flag && i + 1 < args.Count)
                value = args[i + 1];
            else if (args[i].StartsWith(Flag + "=", StringComparison.Ordinal))
                value = args[i][(Flag.Length + 1)..];
        }

        if (value is null || !Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
            return null;

        bool trusted =
            uri.Scheme == Uri.UriSchemeHttps
            && AuthHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);
        return trusted switch
        {
            true => value,
            false => null,
        };
    }
}
