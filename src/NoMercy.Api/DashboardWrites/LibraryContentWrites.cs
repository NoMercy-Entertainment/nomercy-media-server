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
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Activity;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Libraries;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Intake;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Dashboard.Actions;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The manual add-content write; the dashboard and the old add-files route both run it.</summary>
public sealed class LibraryContentWrites(
    ILibraryRepository libraryRepository,
    FolderQueries folderQueries,
    IJobDispatcher jobDispatcher,
    IFilenameParserPipeline filenameParser,
    IActivityLogger activityLogger,
    ILogger<LibraryContentWrites> logger
) : ILibraryContentWrites
{
    public const string NoFilesText = "Select at least one file or album to import.";
    public const string NoPathText = "Every selected file or album must have a source path.";
    public const string MissingLibraryText = "Library not found";

    public async Task<WriteResult<int>> Add(NewContent content, CancellationToken ct)
    {
        if (Invalid(content) is { } problem)
            return WriteResult<int>.Refused(WriteStatus.BadRequest, problem);

        if (await libraryRepository.GetLibraryByIdLiteAsync(content.LibraryId) is not { } library)
            return WriteResult<int>.Refused(WriteStatus.NotFound, MissingLibraryText);

        try
        {
            ContentSource source = await SourceOf(content);
            await (
                library.Type switch
                {
                    var type when type == MediaTypes.MusicMediaType => AddAlbums(
                        library,
                        content,
                        source
                    ),
                    _ => AddVideos(library, content, source),
                }
            );
            return WriteResult<int>.Done(content.Files.Count, "Content added");
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to add file to library");
            return WriteResult<int>.Refused(WriteStatus.BadRequest, e.Message);
        }
    }

    private static string? Invalid(NewContent content) =>
        content.Files switch
        {
            { Count: 0 } => NoFilesText,
            var files when files.Any(file => string.IsNullOrWhiteSpace(file.Path)) => NoPathText,
            _ => null,
        };

    private sealed record ContentSource(bool Remote, Ulid? DriverId)
    {
        public string PathOf(string path) =>
            Remote switch
            {
                true => path,
                false => System.IO.Path.GetFullPath(path),
            };
    }

    // A remote folder or source holds driver-relative paths; GetFullPath would prepend the working directory.
    private async Task<ContentSource> SourceOf(NewContent content)
    {
        Folder? folder = await folderQueries.GetFolderByIdAsync(content.FolderId);
        bool remoteFolder =
            folder?.Driver is not null
            && !string.Equals(folder.Driver.Type, "local", StringComparison.OrdinalIgnoreCase);
        bool remoteSource = Ulid.TryParse(content.SourceDriverId, out Ulid driverId);

        return new(
            remoteFolder || remoteSource,
            remoteSource switch
            {
                true => driverId,
                false => null,
            }
        );
    }

    // Every source is resolved before dispatch, so an invalid later path cannot leave a part of the selection queued.
    private Task AddAlbums(Library library, NewContent content, ContentSource source)
    {
        logger.LogTrace("Adding music files to library");
        (Guid ReleaseId, string Path)[] albums =
        [
            .. content.Files.Select(file => (file.Id.ToGuid(), source.PathOf(file.Path))),
        ];

        foreach ((Guid releaseId, string path) in albums)
            jobDispatcher.DispatchJob<ReleaseImportJob>(
                library.Id,
                content.FolderId,
                releaseId,
                path
            );

        return Task.CompletedTask;
    }

    private async Task AddVideos(Library library, NewContent content, ContentSource source)
    {
        bool isShowLibrary = library.Type is MediaTypes.TvMediaType or MediaTypes.AnimeMediaType;
        ILookup<bool, ContentFile> byMatch = content.Files.ToLookup(file => HasMatch(file.Id));
        (List<ContentFile> selected, List<string> collided) = EpisodeClaims.PickOnePerEpisode(
            byMatch[true],
            file => file.Id,
            file => file.Path
        );

        // A show file without an id can still be placed by its name; a movie file without one has nothing to import.
        List<string> unmatched = [];
        if (isShowLibrary)
            selected.AddRange(byMatch[false]);
        else
            unmatched.AddRange(
                byMatch[false].Select(file => System.IO.Path.GetFileName(file.Path))
            );

        List<EncodeAfterImportFile> toEncode =
        [
            .. selected.Select(file => Encodable(file, library, content, source)),
        ];
        toEncode = await ImportUnheld(library, toEncode, unmatched);
        DispatchEncodes(library, toEncode);
        ReportSkipped(collided, unmatched);

        await activityLogger.LogSystemAsync(
            ActivityCategory.Library,
            "library.content_added_manually",
            metadata: new { library = library.Title, files = content.Files.Count }
        );
    }

    private static EncodeAfterImportFile Encodable(
        ContentFile file,
        Library library,
        NewContent content,
        ContentSource source
    ) =>
        new()
        {
            Id = file.Id,
            InputFile = source.PathOf(file.Path),
            FolderId = content.FolderId,
            SourceDriverId = source.DriverId,
            PresetId = library.EncodePresetId,
        };

    private static List<int> MatchIds(List<EncodeAfterImportFile> files) =>
        [
            .. files
                .Select(file =>
                    int.TryParse(file.Id, out int id) switch
                    {
                        true => id,
                        false => 0,
                    }
                )
                .Where(id => id != 0),
        ];

    private static async Task<HashSet<int>> HeldMovies(List<EncodeAfterImportFile> files)
    {
        List<int> ids = MatchIds(files);
        await using MediaContext context = new();
        return
        [
            .. await context
                .Movies.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(movie => ids.Contains(movie.Id))
                .Select(movie => movie.Id)
                .ToListAsync(),
        ];
    }

    private static async Task<HashSet<int>> HeldEpisodes(List<EncodeAfterImportFile> files)
    {
        List<int> ids = MatchIds(files);
        await using MediaContext context = new();
        return
        [
            .. await context
                .Episodes.AsNoTracking()
                .Where(episode => ids.Contains(episode.Id))
                .Select(episode => episode.Id)
                .ToListAsync(),
        ];
    }

    private static bool HasMatch(string? id) => int.TryParse(id, out int number) && number > 0;

    // A title the server does not hold has no rows to encode against: import it, and let that import queue the file.
    private async Task<List<EncodeAfterImportFile>> ImportUnheld(
        Library library,
        List<EncodeAfterImportFile> toEncode,
        List<string> unmatched
    )
    {
        if (library.Type == MediaTypes.MovieMediaType)
            return UnheldMovieImports.Dispatch(
                jobDispatcher,
                library,
                toEncode,
                await HeldMovies(toEncode)
            );

        if (library.Type is not (MediaTypes.TvMediaType or MediaTypes.AnimeMediaType))
            return toEncode;

        List<EncodeAfterImportFile> remaining = await UnheldShowImports.DispatchAsync(
            jobDispatcher,
            filenameParser,
            library,
            toEncode,
            await HeldEpisodes(toEncode)
        );
        unmatched.AddRange(
            remaining
                .Where(file => !HasMatch(file.Id))
                .Select(file => System.IO.Path.GetFileName(file.InputFile))
        );
        remaining.RemoveAll(file => !HasMatch(file.Id));
        return remaining;
    }

    private void DispatchEncodes(Library library, List<EncodeAfterImportFile> toEncode)
    {
        foreach (EncodeAfterImportFile file in toEncode)
            file.QueueEncode(jobDispatcher, library.Id);
    }

    // Never silently: a selected file that was not queued is the operator's to place.
    private void ReportSkipped(List<string> collided, List<string> unmatched)
    {
        if (collided.Count > 0)
            logger.LogWarning(
                "Add files: {Count} file(s) skipped because another selected file already claimed the same episode — {Files}",
                collided.Count,
                string.Join(", ", collided)
            );

        if (unmatched.Count > 0)
            logger.LogWarning(
                "Add files: {Count} file(s) skipped because they have no match — {Files}",
                unmatched.Count,
                string.Join(", ", unmatched)
            );
    }
}
