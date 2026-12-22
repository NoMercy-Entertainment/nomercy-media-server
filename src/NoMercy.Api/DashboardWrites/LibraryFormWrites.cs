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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Api.Middleware;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Activity;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage.Validation;
using IDefaultEncodingPresetLinker = NoMercy.MediaProcessing.Libraries.IDefaultEncodingPresetLinker;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The library form writes the dashboard runs; the old libraries routes call the same steps.</summary>
public sealed class LibraryFormWrites(
    ILibraryRepository libraryRepository,
    FolderQueries folderQueries,
    FolderEdits folderEdits,
    IJobDispatcher jobDispatcher,
    IDbContextFactory<MediaContext> mediaContextFactory,
    IActivityLogger activityLogger,
    IDefaultEncodingPresetLinker defaultEncodingPresetLinker,
    IFileManager fileManager,
    ILogger logger,
    IEventBus eventBus,
    IServedFolderRegistry servedFolders,
    ILibraryFolderGuard libraryFolderGuard,
    IUserCache userCache
) : ILibraryFormWrites
{
    private static readonly string[] CreatableTypes =
    [
        MediaTypes.MovieMediaType,
        MediaTypes.TvMediaType,
        MediaTypes.AnimeMediaType,
        MediaTypes.MusicMediaType,
    ];

    private sealed record Refusal(WriteStatus Status, string Message, Exception? Error = null)
    {
        public WriteResult<T> To<T>() => WriteResult<T>.Refused(Status, Message, Error);
    }

    public async Task<WriteResult<Library>> Create(
        NewLibrary request,
        Guid userId,
        CancellationToken ct
    )
    {
        string? type = TypeOf(request.Type);

        if (type is not null && !CreatableTypes.Contains(type))
            return Bad<Library>("type must be one of: movie, tv, anime, music.");

        foreach (NewFolder folder in request.Folders)
        {
            Refusal? refused = await CheckFolder(folder);

            if (refused is not null)
                return refused.To<Library>();
        }

        try
        {
            return await Persist(request, type, userId);
        }
        catch (Exception ex)
        {
            return WriteResult<Library>.Refused(
                WriteStatus.Failed,
                "Something went wrong creating the library",
                ex
            );
        }
    }

    private async Task<WriteResult<Library>> Persist(NewLibrary request, string? type, Guid userId)
    {
        Library library = await Added(request, type, userId);

        // The library has its final type before any folder is attached, so the
        // one scan below reads the folders with the right type.
        bool attachedFolder = false;
        foreach (NewFolder folder in request.Folders)
        {
            (FolderLibrary? link, Refusal? refused) = await Attach(
                library,
                folder,
                dispatchScan: false
            );

            if (refused is not null)
                return refused.To<Library>();

            attachedFolder |= link is not null;
        }

        if (attachedFolder)
            jobDispatcher.DispatchJob<LibraryScanJob>(library.Id);

        return WriteResult<Library>.Done(library, "Successfully created a new library.");
    }

    private async Task<Library> Added(NewLibrary request, string? type, Guid userId)
    {
        int libraries = await libraryRepository.CountAsync();
        string? title = request.Title?.Trim() switch
        {
            null or "" => null,
            string trimmed => trimmed,
        };

        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = title ?? $"Library {libraries + 1}",
            AutoRefreshInterval = 30,
            ChapterImages = true,
            ExtractChapters = true,
            ExtractChaptersDuring = true,
            PerfectSubtitleMatch = true,
            Realtime = true,
            SpecialSeasonName = "Specials",
            Type = type ?? MediaTypes.MovieMediaType,
            Order = 99,
        };

        await libraryRepository.AddLibraryAsync(library, userId);

        if (request.Access.Count > 0)
            await libraryRepository.GrantLibraryToUsersAsync(library.Id, [.. request.Access]);

        await LogCreated(userId, library);
        await eventBus.PublishAsync(new LibraryChangedEvent { LibraryId = library.Id });
        return library;
    }

    private async Task LogCreated(Guid userId, Library library)
    {
        try
        {
            await activityLogger.LogConfigurationAsync(
                "config.library_added",
                userId,
                Ulid.Empty,
                configKey: $"library.{library.Id}",
                oldValue: null,
                newValue: new
                {
                    id = library.Id.ToString(),
                    name = library.Title,
                    type = library.Type,
                }
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning("Failed to log library created: {Message}", ex.Message);
        }
    }

    public async Task<WriteResult<FolderLibrary>> AddFolder(
        Ulid libraryId,
        NewFolder folder,
        CancellationToken ct
    )
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(libraryId);

        if (library is null)
            return WriteResult<FolderLibrary>.Refused(WriteStatus.NotFound, "Library not found");

        (FolderLibrary? link, Refusal? refused) = await Attach(library, folder, dispatchScan: true);

        if (refused is not null)
            return refused.To<FolderLibrary>();

        return WriteResult<FolderLibrary>.Done(
            link!,
            "Successfully added folder to {0} library.",
            library.Title
        );
    }

    public async Task<WriteResult<string>> RemoveFolder(
        Ulid libraryId,
        Ulid folderId,
        CancellationToken ct
    )
    {
        Folder? folder = await folderQueries.GetFolderByIdAsync(folderId);

        if (folder is null)
            return NoFolder();

        try
        {
            await folderEdits.DeleteFolderAsync(folder);
            await ForgetRuntime(folder);

            return WriteResult<string>.Done(
                folder.Path,
                "Successfully deleted folder {0}.",
                folder.Path
            );
        }
        catch (Exception ex)
        {
            logger.LogError(
                "[DeleteFolder] folder={FolderId} library={Id} failed: {Ex}",
                folderId,
                libraryId,
                ex
            );
            return WriteResult<string>.Refused(
                WriteStatus.Failed,
                "Something went wrong deleting the library folder",
                ex
            );
        }
    }

    // Remove the folder from the middleware immediately.
    private async Task ForgetRuntime(Folder folder)
    {
        servedFolders.Remove(folder.Id);
        await userCache.RefreshFolderIdsAsync(mediaContextFactory);
        await eventBus.PublishAsync(new FolderPathRemovedEvent { RequestPath = folder.Id });
    }

    public async Task<WriteResult<string>> Move(int itemId, Ulid folderId, CancellationToken ct)
    {
        Folder? folder = await folderQueries.GetFolderByIdAsync(folderId);

        if (folder is null)
            return NoFolder();

        return await MoveInto(itemId, folder);
    }

    private static WriteResult<string> NoFolder() =>
        WriteResult<string>.Refused(WriteStatus.NotFound, "Folder not found");

    private async Task<WriteResult<string>> MoveInto(int itemId, Folder folder)
    {
        try
        {
            return MoveAnswer(await fileManager.MoveToLibraryFolder(itemId, folder), itemId);
        }
        catch (Exception ex)
        {
            return WriteResult<string>.Refused(
                WriteStatus.Failed,
                "Something went wrong moving the item",
                ex
            );
        }
    }

    private static WriteResult<string> MoveAnswer(MoveToLibraryFolderResult result, int itemId) =>
        result switch
        {
            MoveToLibraryFolderResult.TargetFolderHasNoLibrary => WriteResult<string>.Refused(
                WriteStatus.Unprocessable,
                "The target folder is not linked to a library"
            ),
            MoveToLibraryFolderResult.SourceFolderNotFound => WriteResult<string>.Refused(
                WriteStatus.NotFound,
                "The item's folder was not found on disk"
            ),
            MoveToLibraryFolderResult.DatabaseUpdateFailed => WriteResult<string>.Refused(
                WriteStatus.Failed,
                "The files were moved but the library records could not be updated"
            ),
            _ => WriteResult<string>.Done(
                itemId.ToString(),
                "Successfully moved item {0}.",
                itemId.ToString()
            ),
        };

    private static string? TypeOf(string? type) =>
        type?.Trim().ToLowerInvariant() switch
        {
            null or "" => null,
            string trimmed => trimmed,
        };

    private static WriteResult<T> Bad<T>(string message) =>
        WriteResult<T>.Refused(WriteStatus.BadRequest, message);

    private async Task<Refusal?> CheckFolder(NewFolder folder)
    {
        if (folder.DriverId == default)
            return new(
                WriteStatus.BadRequest,
                "driver_id is required. Every folder must have a driver."
            );

        LibraryFolderVerdict verdict = await libraryFolderGuard.CheckAsync(
            folder.DriverId,
            folder.Path
        );

        return verdict.Allowed switch
        {
            true => null,
            false => new Refusal(
                WriteStatus.BadRequest,
                verdict.Reason ?? "This folder cannot be a library folder."
            ),
        };
    }

    /// <summary>Validates, creates and links one folder; Create scans once itself.</summary>
    private async Task<(FolderLibrary? Link, Refusal? Refused)> Attach(
        Library library,
        NewFolder request,
        bool dispatchScan
    )
    {
        Refusal? refused = await CheckFolder(request);

        if (refused is not null)
            return (null, refused);

        (Folder? folder, bool isNewFolder, bool failed) = await ResolveOrCreate(
            library.Id,
            request
        );

        if (failed)
            return (null, new(WriteStatus.Failed, "Something went wrong adding the folder"));

        if (folder is null)
            return (null, new(WriteStatus.NotFound, "Folder not found"));

        FolderLibrary link = new() { LibraryId = library.Id, FolderId = folder.Id };
        await folderEdits.AddFolderLibraryAsync(link);

        if (isNewFolder)
            await Prepare(library, folder, dispatchScan);

        await RegisterRuntime(folder);
        return (link, null);
    }

    private async Task Prepare(Library library, Folder folder, bool dispatchScan)
    {
        await defaultEncodingPresetLinker.AttachDefaultIfMissingAsync(folder.Id, library.Type);

        // A new folder may already hold media; scan it now. Never for a folder
        // that was already known, so upgrades trigger no scans.
        if (dispatchScan)
            jobDispatcher.DispatchJob<LibraryScanJob>(library.Id);
    }

    /// <summary>
    /// The folder a library gets, created first when it does not exist. IsNewFolder is read
    /// before the create, so a known folder attached to a second library gets no default preset.
    /// </summary>
    private async Task<(Folder? Folder, bool IsNewFolder, bool Failed)> ResolveOrCreate(
        Ulid libraryId,
        NewFolder request
    )
    {
        Folder? existing = await folderQueries.GetFolderByDriverAndPathAsync(
            request.DriverId,
            request.Path
        );
        bool isNewFolder = existing is null;

        if (!await TryAddFolder(libraryId, request))
            return (null, isNewFolder, Failed: true);

        // The lookup stays on the same driver so equal sub-paths on two drivers do not cross-link.
        Folder? found = await folderQueries.GetFolderByDriverAndPathAsync(
            request.DriverId,
            request.Path
        );
        return (found, isNewFolder, Failed: false);
    }

    private async Task<bool> TryAddFolder(Ulid libraryId, NewFolder request)
    {
        try
        {
            await folderEdits.AddFolderAsync(
                new()
                {
                    Id = Ulid.NewUlid(),
                    Path = request.Path,
                    DriverId = request.DriverId,
                }
            );
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(
                "[AddFolder] failed for library={Id} driver={DriverId} path='{Path}': {Ex}",
                libraryId,
                request.DriverId,
                request.Path,
                ex
            );
            return false;
        }
    }

    private async Task RegisterRuntime(Folder folder)
    {
        servedFolders.Add(folder.Id, folder.DriverId, folder.Path);
        await userCache.RefreshFolderIdsAsync(mediaContextFactory);

        await eventBus.PublishAsync(
            new FolderPathAddedEvent
            {
                RequestPath = folder.Id,
                DriverId = folder.DriverId,
                SubPath = folder.Path,
            }
        );
    }
}
