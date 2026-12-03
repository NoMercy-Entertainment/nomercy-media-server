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

using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Launcher.Services;

/// <summary>Start-at-sign-in for the signed-in user, written by the Launcher itself.</summary>
public interface IUserAutoStart
{
    bool IsEnabled();

    bool Set(bool enabled);
}

/// <summary>
/// A server running as a system service would write the service account's startup entry,
/// so with a service installed the Launcher writes the user's own entry.
/// </summary>
public sealed class LocalUserAutoStart : IUserAutoStart
{
    public bool IsEnabled() => AutoStartupManager.IsEnabled();

    public bool Set(bool enabled)
    {
        if (enabled)
            AutoStartupManager.Initialize();
        else
            AutoStartupManager.Remove();
        return IsEnabled() == enabled;
    }
}
