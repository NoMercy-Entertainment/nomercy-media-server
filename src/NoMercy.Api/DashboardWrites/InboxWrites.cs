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

using NoMercy.Data.Services;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Inbox;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.Events.Inbox;
using NoMercy.MediaProcessing.Inbox;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The inbox write the dashboard runs; the old dismiss route runs the same steps.</summary>
public sealed class InboxWrites(
    InboxQueries inboxQueries,
    FolderQueries folderQueries,
    InboxEdits inboxEdits,
    InboxAssigner inboxAssigner,
    IEventBus eventBus
) : IInboxWrites
{
    private static readonly string[] AssignableTypes = ["movie", "tv", "anime", "music"];

    public async Task<WriteResult<InboxItem>> Assign(
        Ulid itemId,
        InboxAssignment assignment,
        CancellationToken ct
    )
    {
        if (!AssignableTypes.Contains(assignment.Type))
            return Refused(
                WriteStatus.BadRequest,
                $"Unsupported type '{assignment.Type}'. Expected: movie, tv, anime, music"
            );

        InboxItem? item = await inboxQueries.GetByIdAsync(itemId, ct);

        if (item is null)
            return Refused(WriteStatus.NotFound, "Inbox item not found");

        Folder? folder = await folderQueries.GetFolderByIdAsync(assignment.FolderId);

        if (folder is null)
            return Refused(WriteStatus.NotFound, "Target folder not found");

        return await Execute(itemId, folder, assignment, ct);
    }

    public async Task<WriteResult<InboxItem>> AssignToLibrary(
        Ulid itemId,
        Ulid libraryId,
        CancellationToken ct
    )
    {
        InboxItem? item = await inboxQueries.GetByIdAsync(itemId, ct);

        if (item is null)
            return Refused(WriteStatus.NotFound, "Inbox item not found");

        CandidateMatch? match = item.SelectedMatch
            ?? item.Candidates.MaxBy(candidate => candidate.Score);

        if (match is null)
            return Refused(WriteStatus.Unprocessable, "The item has no title to file it under");

        Folder? folder = await folderQueries.GetFirstFolderOfLibraryAsync(libraryId, ct);

        if (folder is null)
            return Refused(WriteStatus.NotFound, "Library has no folder");

        return await Assign(
            itemId,
            new(item.DetectedType, match, libraryId, folder.Id, Ulid.Empty),
            ct
        );
    }

    private async Task<WriteResult<InboxItem>> Execute(
        Ulid itemId,
        Folder folder,
        InboxAssignment assignment,
        CancellationToken ct
    )
    {
        InboxItem? item;

        try
        {
            item = await inboxAssigner.AssignAsync(
                itemId,
                assignment.Type,
                assignment.Match,
                DestinationOf(folder, assignment),
                ct
            );
        }
        catch (Exception ex)
        {
            return WriteResult<InboxItem>.Refused(
                WriteStatus.Failed,
                "Failed to assign the inbox item.",
                ex
            );
        }

        if (item is null)
            return Refused(WriteStatus.NotFound, "Inbox item not found");

        await eventBus.PublishAsync(
            new InboxItemUpdatedEvent { Id = item.Id.ToString(), Status = item.Status }
        );

        return WriteResult<InboxItem>.Done(item, "Successfully assigned inbox item.");
    }

    private static InboxDestination DestinationOf(Folder folder, InboxAssignment assignment) =>
        new()
        {
            LibraryId = assignment.LibraryId,
            FolderId = assignment.FolderId,
            ProfileId = assignment.ProfileId,
            DriverId = folder.DriverId,
            FolderPath = folder.Path,
        };

    private static WriteResult<InboxItem> Refused(WriteStatus status, string message) =>
        WriteResult<InboxItem>.Refused(status, message);

    public async Task<bool> Dismiss(Ulid itemId, CancellationToken ct)
    {
        if (!await inboxEdits.DismissAsync(itemId, ct))
            return false;

        await eventBus.PublishAsync(
            new InboxItemUpdatedEvent
            {
                Id = itemId.ToString(),
                Status = InboxEdits.DismissedStatus,
            }
        );

        return true;
    }
}
