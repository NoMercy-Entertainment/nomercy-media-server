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

using Microsoft.Extensions.Logging;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Intake;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The intake settings the dashboard writes; the old intake routes call the same code.</summary>
public sealed class IntakeWrites(
    IIntakeSettings settings,
    ILibraryRepository libraryRepository,
    ILogger<IntakeWrites> logger
) : IIntakeWrites
{
    public const string NotAnInboxFolder =
        "The drop folder must be a folder of an Inbox-type library. Create/point an Inbox library at this folder first.";

    public async Task<IntakeState> State(CancellationToken ct) =>
        new(await settings.GetDropFolderAsync(ct), await settings.HasTokenAsync(ct));

    public async Task<WriteResult<string?>> SetDropFolder(string? path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            await settings.SetDropFolderAsync(null, ct);
            return WriteResult<string?>.Done(null, "Drop folder cleared");
        }

        if (await libraryRepository.FindInboxFolderAsync(path, ct) is null)
            return WriteResult<string?>.Refused(WriteStatus.BadRequest, NotAnInboxFolder);

        await settings.SetDropFolderAsync(path, ct);
        RefreshWatcher(path);
        return WriteResult<string?>.Done(path, "Drop folder saved");
    }

    public Task<string> IssueToken(CancellationToken ct) => settings.IssueTokenAsync(ct);

    // Best effort: a watcher refresh failure must not fail the save; the webhook works without it.
    private void RefreshWatcher(string path)
    {
        try
        {
            LibraryFileWatcher.RefreshLibraryCache();
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Failed to refresh the library watcher cache after updating the intake drop folder to {DropFolder}",
                path
            );
        }
    }
}
