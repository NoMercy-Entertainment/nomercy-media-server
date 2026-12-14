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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The repositories this server pulls plugins from. The old routes share these writes.</summary>
public interface IPluginRepositoryWrites
{
    Task<PluginWrite> Add(string? name, string? url, CancellationToken ct);

    Task<PluginWrite> Remove(string name, CancellationToken ct);

    Task<PluginWrite> SetTrust(string name, bool trusted, CancellationToken ct);

    Task<PluginWrite> Refresh(CancellationToken ct);
}

/// <summary>Installs a named version from the catalogue, with every marketplace check of the old route.</summary>
public interface IPluginInstallWrites
{
    Task<PluginWrite> Install(Ulid pluginId, string? version, CancellationToken ct);
}
