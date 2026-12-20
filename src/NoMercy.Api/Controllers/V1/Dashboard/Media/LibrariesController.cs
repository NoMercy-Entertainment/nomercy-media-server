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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Api.Middleware;
using NoMercy.Authorization;
using NoMercy.Data.DTOs;
using NoMercy.Data.Repositories;
using NoMercy.Data.Requests;
using NoMercy.Database;
using NoMercy.Database.Activity;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Encoder;
using NoMercy.Database.Queries.Languages;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Shows;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage.Validation;
using FolderPresetDto = NoMercy.Database.Queries.Encoder.FolderPresetDto;
using IDefaultEncodingPresetLinker = NoMercy.MediaProcessing.Libraries.IDefaultEncodingPresetLinker;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;
using ILibraryFolderAvailability = NoMercy.MediaProcessing.Libraries.ILibraryFolderAvailability;

namespace NoMercy.Api.Controllers.V1.Dashboard.Media;

[ApiController]
[Tags("Dashboard Libraries")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/dashboard/libraries", Order = 10)]
public class LibrariesController(
    ILibraryRepository libraryRepository,
    ILibraryWrites libraryWrites,
    EncodingPresetQueries presetQueries,
    FolderQueries folderQueries,
    FolderEdits folderEdits,
    IJobDispatcher jobDispatcher,
    LanguageQueries languageQueries,
    IDbContextFactory<MediaContext> mediaContextFactory,
    IActivityLogger activityLogger,
    IDefaultEncodingPresetLinker defaultEncodingPresetLinker,
    IFileManager fileManager,
    IAnimeClassificationAuditService animeClassificationAuditService,
    ILogger<LibrariesController> logger,
    IEventBus eventBus,
    IServedFolderRegistry servedFolders,
    ILibraryFolderGuard libraryFolderGuard
) : BaseController
{
    /// <summary>
    /// The full settings of every library, folder paths and encoder presets
    /// included, for the dashboard and the disc-confirm flow. Every client calls
    /// it only from screens a moderator reaches; a member reads its libraries
    /// through GET /setup/libraries or GET /libraries, without the paths (#127).
    /// </summary>
    [HttpGet]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Index(
        [FromServices] ILibraryFolderAvailability folderAvailability
    )
    {
        Guid userId = User.UserId();

        IEnumerable<Library> libraries = await libraryRepository.GetDashboardLibraries(userId);

        return Ok(
            new LibrariesDto
            {
                Data = libraries.Select(library => new LibrariesResponseItemDto(
                    library,
                    folderAvailability
                )),
            }
        );
    }

    [HttpPost]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Store(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LibraryCreateRequest? request = null
    )
    {
        NewLibrary newLibrary = new(
            request?.Title,
            request?.Type,
            [
                .. (request?.Folders ?? []).Select(folder => new NewFolder(
                    folder.Path,
                    folder.DriverId
                )),
            ],
            request?.Access ?? []
        );

        WriteResult<Library> result = await FormWrites.Create(
            newLibrary,
            User.UserId(),
            HttpContext.RequestAborted
        );

        if (!result.IsDone)
            return RefusedResponse(result);

        return Ok(
            new StatusResponseDto<Library>
            {
                Status = "ok",
                Data = result.Data!,
                Message = result.Message,
                Args = [],
            }
        );
    }

    [HttpPatch]
    [Route("{id:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Update(Ulid id, [FromBody] LibraryUpdateRequest request)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);
        if (library is null)
            return NotFoundResponse("Library not found");

        if (request.EncodePresetId.HasValue)
        {
            EncodingPreset? encodingPreset = await presetQueries.GetByIdAsync(
                request.EncodePresetId.Value
            );
            if (encodingPreset is null)
                return NotFoundResponse("Encoding preset not found");
        }

        Guid userId = User.UserId();
        bool? oldRealtime = request.Realtime.HasValue switch
        {
            true => library.Realtime,
            false => null,
        };

        try
        {
            ApplyFieldUpdates(library, request);
            await libraryRepository.UpdateLibraryAsync(library);
            await eventBus.PublishAsync(new LibraryChangedEvent { LibraryId = library.Id });
            if (request.Realtime.HasValue)
                LibraryFileWatcher.SetRealtime(library.Id, library.Realtime);
            await UpdateSubtitleLanguagesAsync(library, request);
        }
        catch (Exception e)
        {
            logger.LogError(e, e.Message);
            return InternalServerErrorResponse(
                $"Something went wrong updating the library: {e.GetType().Name}: {e.Message}"
            );
        }

        if (oldRealtime.HasValue)
            await LogRealtimeScheduleChangeAsync(userId, library, oldRealtime.Value);

        string? folderSyncError = await SyncFolderLibrariesAsync(library, request);
        if (folderSyncError != null)
            return InternalServerErrorResponse(folderSyncError);

        return Ok(
            new StatusResponseDto<Library>
            {
                Status = "ok",
                Message = "Successfully updated {0} library.",
                Args = [library.Title],
                Data = library,
            }
        );
    }

    /// <summary>Only fields provided in the request are applied; everything else is left as-is.</summary>
    private static void ApplyFieldUpdates(Library library, LibraryUpdateRequest request)
    {
        if (request.Title != null)
            library.Title = request.Title;

        if (request.Image != null)
            library.Image = string.IsNullOrWhiteSpace(request.Image) switch
            {
                true => null,
                false => request.Image,
            };

        if (request.PerfectSubtitleMatch.HasValue)
            library.PerfectSubtitleMatch = request.PerfectSubtitleMatch.Value;

        if (request.Realtime.HasValue)
            library.Realtime = request.Realtime.Value;

        if (request.AutoEncodeOnScan.HasValue)
            library.AutoEncodeOnScan = request.AutoEncodeOnScan.Value;

        if (request.AutoConfirmDiscMatches.HasValue)
            library.AutoConfirmDiscMatches = request.AutoConfirmDiscMatches.Value;

        if (request.EncodePresetId.HasValue)
            library.EncodePresetId = request.EncodePresetId.Value;

        if (request.SpecialSeasonName != null)
            library.SpecialSeasonName = request.SpecialSeasonName;

        if (request.Type != null)
            library.Type = request.Type;
    }

    private async Task UpdateSubtitleLanguagesAsync(Library library, LibraryUpdateRequest request)
    {
        if (request.Subtitles is null)
            return;

        List<Language> languages = await languageQueries.GetLanguagesAsync();
        List<int> languageIds = request
            .Subtitles.Select(subtitle => languages.FirstOrDefault(l => l.Iso6391 == subtitle))
            .OfType<Language>()
            .Select(language => language.Id)
            .ToList();

        await libraryRepository.SetLibraryLanguagesAsync(library.Id, languageIds);
    }

    private async Task LogRealtimeScheduleChangeAsync(
        Guid userId,
        Library library,
        bool oldRealtime
    )
    {
        try
        {
            await activityLogger.LogConfigurationAsync(
                "config.library_scan_schedule_changed",
                userId,
                Ulid.Empty,
                configKey: $"library.{library.Id}.scan_schedule",
                oldValue: new { realtime = oldRealtime },
                newValue: new { realtime = library.Realtime }
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning("Failed to log library scan schedule change: {Message}", ex.Message);
        }
    }

    /// <summary>
    /// Syncs the library's folders and, per folder, its encoder-profile links. Both steps
    /// need the request's <see cref="FolderLibraryDto"/> array resolved against real
    /// <see cref="Folder"/> rows, so the same lookup is shared between them. Returns a
    /// caller-facing error message on failure, or null on success.
    /// </summary>
    private async Task<string?> SyncFolderLibrariesAsync(
        Library library,
        LibraryUpdateRequest request
    )
    {
        if (request.FolderLibrary is null)
            return null;

        List<Folder> folders;
        try
        {
            folders = await folderQueries.GetFoldersByIdsAsync([
                .. request.FolderLibrary.Select(f => f.FolderId),
            ]);
            FolderLibrary[] folderLibraries = folders
                .Select(folder => new FolderLibrary
                {
                    LibraryId = library.Id,
                    FolderId = folder.Id,
                })
                .ToArray();

            await folderEdits.SyncFolderLibraryAsync(folderLibraries, folders);
        }
        catch (Exception e)
        {
            logger.LogError(e, e.Message);
            return $"Something went wrong updating the library folders: {e.GetType().Name}: {e.Message}";
        }

        try
        {
            List<EncodingPresetFolder> encodingPresetFolders = [];

            foreach (FolderLibraryDto folder in request.FolderLibrary)
            {
                Folder? folderDb = folders.FirstOrDefault(f => f.Id == folder.FolderId);
                if (folderDb is null)
                    continue;

                foreach (FolderPresetDto profile in folder.Folder.EncoderProfiles)
                {
                    EncodingPreset? encodingPreset = await presetQueries.GetByIdAsync(profile.Id);
                    if (encodingPreset is null)
                        continue;

                    encodingPresetFolders.Add(
                        new() { FolderId = folderDb.Id, PresetId = encodingPreset.Id }
                    );
                }
            }

            await libraryRepository.SyncEncodingPresetFolderAsync(encodingPresetFolders, folders);

            await defaultEncodingPresetLinker.RememberChoiceAsync(
                library.Type,
                encodingPresetFolders
                    .GroupBy(link => link.FolderId)
                    .LastOrDefault()
                    ?.Select(link => link.PresetId)
                    .ToList()
                    ?? []
            );
        }
        catch (Exception e)
        {
            logger.LogError(e, e.Message);
            return $"Something went wrong updating the library encoder profiles: {e.GetType().Name}: {e.Message}";
        }

        return null;
    }

    [HttpDelete]
    [Route("{id:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Delete(Ulid id)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);

        if (library is null)
            return NotFoundResponse("Library not found");

        Guid userId = User.UserId();

        try
        {
            await libraryRepository.DeleteLibraryAsync(library);

            await RemoveLibraryFromRuntimeAsync(library);
            await PublishLibraryDeletedEventsAsync(library);
            await LogLibraryRemovedAsync(userId, library);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Successfully deleted {0} library.",
                    Args = [library.Title],
                }
            );
        }
        catch (Exception e)
        {
            logger.LogError(e, e.Message);
            return InternalServerErrorResponse("Something went wrong deleting the library");
        }
    }

    private async Task RemoveLibraryFromRuntimeAsync(Library library)
    {
        // Remove all associated folders from the middleware immediately
        foreach (FolderLibrary fl in library.FolderLibraries)
            servedFolders.Remove(fl.FolderId);

        await UserCacheService.RefreshFolderIdsAsync(mediaContextFactory);
    }

    private async Task PublishLibraryDeletedEventsAsync(Library library)
    {
        await eventBus.PublishAsync(
            new LibraryDeletedEvent { LibraryId = library.Id, LibraryName = library.Title }
        );

        foreach (FolderLibrary fl in library.FolderLibraries)
            await eventBus.PublishAsync(new FolderPathRemovedEvent { RequestPath = fl.FolderId });
    }

    private async Task LogLibraryRemovedAsync(Guid userId, Library library)
    {
        try
        {
            await activityLogger.LogConfigurationAsync(
                "config.library_removed",
                userId,
                Ulid.Empty,
                configKey: $"library.{library.Id}",
                oldValue: new { id = library.Id.ToString(), name = library.Title },
                newValue: null
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning("Failed to log library removed: {Message}", ex.Message);
        }
    }

    [HttpPatch]
    [Route("sort")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Sort([FromBody] LibrarySortRequest request)
    {
        List<Library> libraries = await libraryRepository.GetAllLibrariesAsync();

        if (libraries.Count == 0)
            return NotFoundResponse("No libraries exist");

        try
        {
            foreach (LibrarySortRequestItem item in request.Libraries)
            {
                await libraryWrites.SetOrder(item.Id, item.Order, HttpContext.RequestAborted);
            }

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Successfully sorted libraries.",
                    Args = [],
                }
            );
        }
        catch (Exception)
        {
            return InternalServerErrorResponse("Something went wrong sorting the libraries");
        }
    }

    [HttpPost]
    [Route("rescan")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Rescan()
    {
        List<Library> librariesList = await libraryRepository.GetAllLibrariesAsync();

        if (librariesList.Count == 0)
            return NotFoundResponse("No libraries found to rescan");

        foreach (Library library in librariesList)
        {
            RescanLibraryFiles(library);
        }

        return Ok(
            new StatusResponseDto<List<string?>>
            {
                Status = "ok",
                Message = "Rescanning all libraries.",
            }
        );
    }

    private void RescanLibraryFiles(Library library) =>
        FileRescans.ForLibrary(jobDispatcher, library);

    [HttpPost]
    [Route("{id:ulid}/rescan")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Rescan(Ulid id)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);

        if (library is null)
            return NotFoundResponse("Library not found");

        RescanLibraryFiles(library);

        return Ok(
            new StatusResponseDto<List<dynamic>>
            {
                Status = "ok",
                Message = "Rescanning {0} library.",
                Args = [library.Title],
            }
        );
    }

    /// <summary>
    /// A regular library rescan only discovers NEW folders (<see cref="ScanNewAudioFolder"/>
    /// filters by <c>existingFolders</c>), so it can never revisit a folder whose tracks are
    /// already registered — which is exactly the state a track-matching bug leaves behind: the
    /// rows exist, they are just paired with the wrong file. A mismatch is not always several
    /// tracks sharing one file (a distinct-file-count check only catches that shape) — it can
    /// also be a 1:1 swap, where two tracks each keep their own distinct file but hold each
    /// other's title. So every folder with tracked files is walked, re-running the corrected
    /// matcher (<see cref="AudioImportJob.ResolveFilesForTracks"/>) against what is actually on
    /// disk and re-storing each corrected pairing onto the SAME track ids. The job is a no-op
    /// where nothing was wrong. No file is re-encoded — only which title is attached to which
    /// already-playable source file changes.
    /// </summary>
    [HttpPost]
    [Route("{id:ulid}/repair-track-matches")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> RepairTrackMatches(Ulid id)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);

        if (library is null)
            return NotFoundResponse("Library not found");

        if (library.Type != MediaTypes.MusicMediaType)
            return BadRequestResponse("This operation only applies to music libraries");

        List<TrackHostFolderDto> rows = await libraryRepository.GetTrackHostFoldersForLibraryAsync(
            id
        );

        List<(string HostFolder, Guid AlbumId, Ulid FolderId)> affectedFolders =
        [
            .. rows.GroupBy(row => row.HostFolder)
                .Select(group => (group.Key, group.First().AlbumId, group.First().FolderId)),
        ];

        if (affectedFolders.Count == 0)
            return Ok(
                new StatusResponseDto<List<dynamic>>
                {
                    Status = "ok",
                    Message = "No mismatched tracks found in {0}.",
                    Args = [library.Title],
                }
            );

        // Each folder is repaired under the library folder its tracks are stored in,
        // not the library's first folder (#279).
        foreach ((string hostFolder, Guid albumId, Ulid folderId) in affectedFolders)
            jobDispatcher.DispatchJob<MusicTrackRepairJob>(
                library.Id,
                folderId,
                albumId,
                hostFolder
            );

        return Ok(
            new StatusResponseDto<List<dynamic>>
            {
                Status = "ok",
                Message = "Repairing track matches in {0} folder(s) of {1}.",
                Args = [affectedFolders.Count, library.Title],
            }
        );
    }

    [HttpPost]
    [Route("refresh")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> RefreshAll()
    {
        List<Library> librariesList = await libraryRepository.GetAllLibrariesAsync();

        if (librariesList.Count == 0)
            return NotFoundResponse("No libraries found to refresh");

        List<string?> titles = [];

        foreach (Library library in librariesList)
        {
            jobDispatcher.DispatchJob<LibraryRescanJob>(library.Id);
        }

        return Ok(
            new StatusResponseDto<List<string?>>
            {
                Status = "ok",
                Data = titles,
                Message = "Rescanning all libraries.",
            }
        );
    }

    [HttpPost]
    [Route("{id:ulid}/refresh")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Refresh(Ulid id)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);

        if (library is null)
            return NotFoundResponse("Library not found");

        jobDispatcher.DispatchJob<LibraryRescanJob>(id);

        return Ok(
            new StatusResponseDto<List<dynamic>>
            {
                Status = "ok",
                Message = "Rescanning {0} library.",
                Args = [library.Title],
            }
        );
    }

    [HttpPost]
    [Route("scan-new")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> ScanNewAll()
    {
        List<Library> librariesList = await libraryRepository.GetAllLibrariesAsync();

        if (librariesList.Count == 0)
            return NotFoundResponse("No libraries found to scan");

        foreach (Library library in librariesList)
        {
            jobDispatcher.DispatchJob<LibraryScanJob>(library.Id);
        }

        return Ok(
            new StatusResponseDto<List<string?>>
            {
                Status = "ok",
                Message = "Scanning all libraries for new items.",
            }
        );
    }

    [HttpPost]
    [Route("{id:ulid}/scan-new")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> ScanNew(Ulid id)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);

        if (library is null)
            return NotFoundResponse("Library not found");

        jobDispatcher.DispatchJob<LibraryScanJob>(id);

        return Ok(
            new StatusResponseDto<List<dynamic>>
            {
                Status = "ok",
                Message = "Scanning {0} library for new items.",
                Args = [library.Title],
            }
        );
    }

    [HttpPost]
    [Route("{id:ulid}/folders")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> AddFolder(Ulid id, [FromBody] FolderRequest request)
    {
        WriteResult<FolderLibrary> result = await FormWrites.AddFolder(
            id,
            new(request.Path, request.DriverId),
            HttpContext.RequestAborted
        );

        if (!result.IsDone)
            return RefusedResponse(result);

        return Ok(
            new StatusResponseDto<FolderLibrary>
            {
                Status = "ok",
                Message = result.Message,
                Args = [.. result.Args ?? []],
                Data = result.Data!,
            }
        );
    }

    [HttpPost]
    [Route("{id:ulid}/folders/{folderId:ulid}/refresh")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> RefreshFolder(Ulid id, Ulid folderId)
    {
        (Library? library, Folder? folder) = await FindLibraryFolder(id, folderId);
        if (library is null)
            return NotFoundResponse("Library not found");
        if (folder is null)
            return NotFoundResponse("Folder not found");

        jobDispatcher.DispatchJob(new LibraryRescanJob { LibraryId = id, FolderId = folderId });

        return Ok(FolderScanResponse(folder, library));
    }

    [HttpPost]
    [Route("{id:ulid}/folders/{folderId:ulid}/scan-new")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> ScanNewFolder(Ulid id, Ulid folderId)
    {
        (Library? library, Folder? folder) = await FindLibraryFolder(id, folderId);
        if (library is null)
            return NotFoundResponse("Library not found");
        if (folder is null)
            return NotFoundResponse("Folder not found");

        jobDispatcher.DispatchJob(new LibraryScanJob { LibraryId = id, FolderId = folderId });

        return Ok(FolderScanResponse(folder, library));
    }

    // A folder can belong to several libraries, so the id alone does not prove the link.
    private async Task<(Library? Library, Folder? Folder)> FindLibraryFolder(Ulid id, Ulid folderId)
    {
        Library? library = await libraryRepository.GetLibraryByIdAsync(id);
        Folder? folder = library
            ?.FolderLibraries.FirstOrDefault(folderLibrary => folderLibrary.FolderId == folderId)
            ?.Folder;
        return (library, folder);
    }

    private static StatusResponseDto<List<dynamic>> FolderScanResponse(
        Folder folder,
        Library library
    ) =>
        new()
        {
            Status = "ok",
            Message = "Scanning {0} in {1} library.",
            Args = [folder.Path, library.Title],
        };

    [HttpPatch]
    [Route("{id:ulid}/folders/{folderId:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> UpdateFolder(
        Ulid id,
        Ulid folderId,
        [FromBody] FolderRequest request
    )
    {
        Folder? folder = await folderQueries.GetFolderByIdAsync(folderId);

        if (folder is null)
            return NotFoundResponse("Folder not found");

        LibraryFolderVerdict verdict = await libraryFolderGuard.CheckAsync(
            folder.DriverId,
            request.Path
        );
        if (!verdict.Allowed)
            return BadRequestResponse(verdict.Reason ?? "This folder cannot be a library folder.");

        try
        {
            folder.Path = request.Path;
            await folderEdits.UpdateFolderAsync(folder);

            // Update the middleware directly so it can serve files from the new path immediately
            servedFolders.Remove(folder.Id);
            servedFolders.Add(folder.Id, folder.DriverId, folder.Path);
            await UserCacheService.RefreshFolderIdsAsync(mediaContextFactory);

            await eventBus.PublishAsync(new FolderPathRemovedEvent { RequestPath = folder.Id });
            await eventBus.PublishAsync(
                new FolderPathAddedEvent
                {
                    RequestPath = folder.Id,
                    DriverId = folder.DriverId,
                    SubPath = folder.Path,
                }
            );

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Successfully updated folder {0}.",
                    Args = [folder.Path],
                }
            );
        }
        catch (Exception)
        {
            return InternalServerErrorResponse("Something went wrong updating the library folder");
        }
    }

    [HttpDelete]
    [Route("{id:ulid}/folders/{folderId:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> DeleteFolder(Ulid id, Ulid folderId)
    {
        WriteResult<string> result = await FormWrites.RemoveFolder(
            id,
            folderId,
            HttpContext.RequestAborted
        );

        return StatusAnswer(result);
    }

    [HttpPost]
    [Route("{id:ulid}/folders/{folderId:ulid}/encoder_profiles")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> AddEncoderProfile(
        Ulid id,
        Ulid folderId,
        [FromBody] ProfilesRequest request
    )
    {
        Folder? folder = await folderQueries.GetFolderByIdAsync(folderId);

        if (folder is null)
            return NotFoundResponse("Folder not found");

        try
        {
            EncodingPresetFolder[] encodingPresetFolder = request
                .Profiles.Select(profile => new EncodingPresetFolder
                {
                    FolderId = folder.Id,
                    PresetId = Ulid.Parse(profile),
                })
                .ToArray();

            await libraryRepository.AddEncodingPresetFolderAsync(encodingPresetFolder);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Successfully added encoder profile to {0} folder.",
                    Args = [folder.Path],
                }
            );
        }
        catch (Exception)
        {
            return InternalServerErrorResponse("Something went wrong adding the encoder profile");
        }
    }

    [HttpDelete]
    [Route("{id:ulid}/folders/{folderId:ulid}/encoder_profiles/{encoderProfileId:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> DeleteEncoderProfile(
        Ulid id,
        Ulid folderId,
        Ulid encoderProfileId
    )
    {
        EncodingPreset? encodingPreset = await presetQueries.GetByIdAsync(encoderProfileId);

        if (encodingPreset is null)
            return NotFoundResponse("Encoder profile not found");

        try
        {
            await libraryRepository.DeleteEncodingPresetFolderLinkAsync(folderId, encoderProfileId);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Successfully deleted encoder profile {0}.",
                    Args = [encodingPreset.Name],
                }
            );
        }
        catch (Exception)
        {
            return InternalServerErrorResponse("Something went wrong deleting the encoder profile");
        }
    }

    /// <summary>
    /// Read-only diagnostic: re-runs every existing Tv row through the
    /// shared AniList/Jikan-backed classifier and reports rows whose classification
    /// disagrees with the Type of the Library they are currently filed
    /// under. Detection only — does not move files or rewrite any row.
    /// </summary>
    [HttpGet]
    [Route("anime-classification-audit")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> AnimeClassificationAudit()
    {
        IReadOnlyList<AnimeClassificationMismatch> mismatches =
            await animeClassificationAuditService.FindMismatchesAsync(HttpContext.RequestAborted);

        return Ok(
            new StatusResponseDto<IReadOnlyList<AnimeClassificationMismatch>>
            {
                Status = "ok",
                Message = "Found {0} shows filed under the wrong library type.",
                Args = [mismatches.Count.ToString()],
                Data = mismatches,
            }
        );
    }

    [HttpPost]
    [Route("move")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Move([FromBody] MoveRequest request)
    {
        WriteResult<string> result = await FormWrites.Move(
            request.Id,
            request.FolderId,
            HttpContext.RequestAborted
        );

        return StatusAnswer(result);
    }

    private IActionResult StatusAnswer(WriteResult<string> result) =>
        result.IsDone switch
        {
            true => Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = result.Message,
                    Args = [.. result.Args ?? []],
                }
            ),
            false => RefusedResponse(result),
        };

    private LibraryFormWrites FormWrites =>
        new(
            libraryRepository,
            folderQueries,
            folderEdits,
            jobDispatcher,
            mediaContextFactory,
            activityLogger,
            defaultEncodingPresetLinker,
            fileManager,
            logger,
            eventBus,
            servedFolders,
            libraryFolderGuard,
            UserCacheService
        );
}
