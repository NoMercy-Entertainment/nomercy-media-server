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

using NoMercy.Api.Plugins;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The repository writes of the old repository routes and of the dashboard pages.</summary>
public class PluginRepositoryWrites(
    IPluginRepository repository,
    IUpdateAnnouncer? updateAnnouncer = null
) : IPluginRepositoryWrites
{
    public async Task<PluginWrite> Add(string? name, string? url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
            return PluginWrite.Invalid("A repository needs a name");

        // http(s) only: the server fetches this URL, so file:// would read its own disk.
        if (
            !Uri.TryCreate(url, UriKind.Absolute, out Uri? address)
            || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
        )
            return PluginWrite.Invalid("A repository URL must be http or https");

        try
        {
            await repository.AddRepositoryAsync(name, address.ToString(), ct);
        }
        catch (InvalidOperationException ex)
        {
            return PluginWrite.Invalid(ex.Message);
        }

        return PluginWrite.Done("Repository added");
    }

    public Task<PluginWrite> Remove(string name, CancellationToken ct) =>
        Guarded(() => repository.RemoveRepositoryAsync(name, ct), "Repository removed");

    public Task<PluginWrite> SetTrust(string name, bool trusted, CancellationToken ct) =>
        Guarded(
            () => repository.SetRepositoryTrustAsync(name, trusted, ct),
            trusted switch
            {
                true => "Repository trusted",
                false => "Repository no longer trusted",
            }
        );

    public async Task<PluginWrite> Refresh(CancellationToken ct)
    {
        await repository.RefreshAsync(ct);

        if (updateAnnouncer is not null)
            await updateAnnouncer.AnnounceAsync(ct);

        return PluginWrite.Done("Repositories refreshed");
    }

    private static async Task<PluginWrite> Guarded(Func<Task> change, string done)
    {
        try
        {
            await change();
        }
        catch (OfficialRepositoryProtectedException ex)
        {
            return PluginWrite.Conflict(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return PluginWrite.NotFound(ex.Message);
        }

        return PluginWrite.Done(done);
    }
}
