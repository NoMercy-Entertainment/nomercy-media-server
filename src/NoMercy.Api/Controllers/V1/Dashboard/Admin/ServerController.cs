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

using System.Collections.Concurrent;
using Asp.Versioning;
using ImageMagick;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Api.DTOs.Management;
using NoMercy.Api.Services;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Activity;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Intake;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Monitoring;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Status;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.NmSystem.Wallpaper;
using NoMercy.Providers.AcoustId;
using NoMercy.Providers.Helpers;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Setup.Server;
using NoMercy.Storage;
using NoMercyQueue;
using Serilog.Events;
using HttpClient = System.Net.Http.HttpClient;
using IJobDispatcher = NoMercy.MediaProcessing.Jobs.IJobDispatcher;
using Image = NoMercy.Database.Models.Media.Image;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

[ApiController]
[Tags("Dashboard Server Management")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/dashboard/server", Order = 10)]
public partial class ServerController(
    ILogger<ServerController> logger,
    ResourceMonitor resourceMonitor,
    IUpdateChecker updateChecker,
    IUpdateStatus updateStatus,
    IHostApplicationLifetime appLifetime,
    IServerConfigurationRepository serverConfiguration,
    FileRepository fileRepository,
    IFileListService fileListService,
    IJobDispatcher jobDispatcher,
    QueueRunner queueRunner,
    IEventBus eventBus,
    IWallpaperService wallpaperService,
    INetworkDiscovery networkDiscovery,
    IHttpClientFactory httpClientFactory,
    IStorageDriver storageDriver,
    IStorageFactory storageFactory,
    ILibraryRepository libraryRepository,
    IFolderRepository folderRepository,
    IImageRepository imageRepository,
    IAuthTokenStore authTokenStore,
    IAudioFingerprinter audioFingerprinter,
    IActivityLogger activityLogger,
    IFilenameParserPipeline filenameParser,
    IServerRestarter serverRestarter,
    IServerWorkloadReader serverWorkload,
    RuntimeServerSettings runtimeSettings,
    SingleFlightCache<List<StorageDto>>? storageUsage = null
) : BaseController
{
    private IHostApplicationLifetime ApplicationLifetime { get; } = appLifetime;

    [HttpGet]
    [Authorize(Policy = MediaPermissionKeys.ServerStatus)]
    public IActionResult Index()
    {
        return Ok();
    }

    [HttpGet]
    [Route("setup")]
    [Authorize(Policy = MediaPermissionKeys.ServerStatus)]
    public async Task<IActionResult> Setup()
    {
        Guid userId = User.UserId();

        List<Library> libraries = await libraryRepository.GetLibraries(userId);

        int libraryCount = libraries.Count;

        int folderCount = libraries
            .SelectMany(library => library.FolderLibraries)
            .Select(folderLibrary => folderLibrary.Folder)
            .Count();

        int encoderProfileCount = libraries
            .SelectMany(library => library.FolderLibraries)
            .Select(folderLibrary => folderLibrary.Folder)
            .Count(folder => folder.EncodingPresetFolders.Count > 0);

        return Ok(
            new StatusResponseDto<SetupResponseDto>
            {
                Status = "ok",
                Data = new()
                {
                    SetupComplete = libraryCount > 0 && folderCount > 0 && encoderProfileCount > 0,
                },
            }
        );
    }

    [HttpPost]
    [Route("start")]
    [Authorize(Policy = MediaPermissionKeys.ServerPower)]
    public IActionResult StartServer()
    {
        return NotImplementedResponse("Starting the server via the API is not implemented.");
    }

    [HttpPost]
    [Route("stop")]
    [Authorize(Policy = MediaPermissionKeys.ServerPower)]
    public IActionResult StopServer()
    {
        ApplicationLifetime.StopApplication();
        return Content("Done");
    }

    public class InvalidateRequest
    {
        [JsonProperty("queryKey")]
        public dynamic[] QueryKey { get; set; } = [];
    }

    [HttpPost]
    [Route("invalidate")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> Invalidate([FromBody] InvalidateRequest request)
    {
        await eventBus.PublishAsync(new LibraryRefreshedEvent { QueryKey = request.QueryKey });

        return Content("Done");
    }

    [HttpPost]
    [Route("restart")]
    [Authorize(Policy = MediaPermissionKeys.ServerPower)]
    [ProducesResponseType(typeof(ServerRestartResponseDto), StatusCodes.Status202Accepted)]
    public IActionResult RestartServer()
    {
        ServerRestartOutcome outcome = serverRestarter.Begin();
        if (outcome.Error is not null)
        {
            logger.LogError("Server restart refused: {Reason}", outcome.Error);
            return InternalServerErrorResponse(
                $"The server could not restart and keeps running: {outcome.Error}"
            );
        }

        // Stop only after the response is sent, so the caller gets its answer.
        Response.OnCompleted(() =>
        {
            serverRestarter.Complete(outcome);
            return Task.CompletedTask;
        });

        return Accepted(new ServerRestartResponseDto { Mode = outcome.Mode });
    }

    [HttpGet]
    [Route("activity")]
    [Authorize(Policy = MediaPermissionKeys.ServerWorkload)]
    [ProducesResponseType(typeof(ManagementActivityDto), StatusCodes.Status200OK)]
    public IActionResult GetActivity()
    {
        return Ok(serverWorkload.Read());
    }

    /// <summary>
    /// Whether an update is available, for every signed-in user. Only a moderator's call
    /// may make the server ask GitHub again, and then at most once per
    /// <see cref="UpdateChecker.MinimumRefreshInterval"/>; anyone else reads the last
    /// known status, which the scheduled check keeps fresh.
    /// </summary>
    [HttpGet("update/check")]
    [ProducesResponseType(typeof(ServerUpdateCheckDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> CheckForUpdate()
    {
        bool updateAvailable = AuthPolicy.Holds(User, MediaPermissionKeys.ServerConfigure) switch
        {
            true => await updateChecker.RefreshAsync(),
            false => updateStatus.UpdateAvailable,
        };

        ServerDeployment deployment = ServerDeploymentDetector.Detect(
            Screen.IsDocker,
            AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable
        );

        return Ok(
            new ServerUpdateCheckDto
            {
                UpdateAvailable = updateAvailable,
                LatestVersion = updateStatus.LatestVersion,
                CurrentVersion = Software.GetReleaseVersion(),
                Channel = runtimeSettings.UpdateChannel.ToString().ToLowerInvariant(),
                RestartNeeded = updateStatus.RestartNeeded,
                CanInstall = AuthPolicy.Holds(User, MediaPermissionKeys.ServerPower),
                Deployment = ServerDeploymentDetector.Name(deployment),
            }
        );
    }

    [HttpPost]
    [Route("shutdown")]
    [Authorize(Policy = MediaPermissionKeys.ServerPower)]
    public IActionResult Shutdown()
    {
        ApplicationLifetime.StopApplication();
        return Content("Done");
    }

    [HttpPost]
    [Route("loglevel")]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public async Task<IActionResult> LogLevel(LogEventLevel level)
    {
        Logger.SetLogLevel(level);

        await serverConfiguration.SetValueAsync("logLevel", level.ToString(), User.UserId());

        return Content("Log level set to " + level);
    }

    [HttpPost]
    [Route("addfiles")]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public async Task<IActionResult> AddFiles([FromBody] AddFilesRequest request)
    {
        if (request.Files is not { Length: > 0 })
            return BadRequestResponse("Select at least one file or album to import.");
        if (request.Files.Any(file => file is null || string.IsNullOrWhiteSpace(file.Path)))
            return BadRequestResponse("Every selected file or album must have a source path.");

        Library? library = await libraryRepository.GetLibraryByIdLiteAsync(request.LibraryId);

        if (library == null)
            return NotFoundResponse("Library not found");

        // Determine whether the folder lives on a remote driver. When it does,
        // the path from filelist is already driver-relative — do not call
        // Path.GetFullPath, which would prepend the process working directory.
        Folder? folder = await folderRepository.GetFolderByIdAsync(request.FolderId);

        bool isRemoteDriver =
            folder?.Driver is not null
            && !string.Equals(folder.Driver.Type, "local", StringComparison.OrdinalIgnoreCase);

        // When source_driver_id is provided (NFS/SMB source different from the
        // destination library folder), the path is driver-relative and must not
        // be expanded via Path.GetFullPath.
        Ulid? sourceDriverId = null;
        bool isRemoteSource = false;
        if (!string.IsNullOrWhiteSpace(request.SourceDriverId))
        {
            if (Ulid.TryParse(request.SourceDriverId, out Ulid parsedSourceDriver))
            {
                sourceDriverId = parsedSourceDriver;
                isRemoteSource = true;
            }
        }

        try
        {
            if (library.Type == "music")
            {
                logger.LogTrace("Adding music files to library");
                // Resolve every source before dispatch, so an invalid later path
                // cannot leave only part of the selection queued.
                var albums = request
                    .Files.Select(file => new
                    {
                        ReleaseId = file.Id.ToGuid(),
                        Path = (isRemoteDriver || isRemoteSource) switch
                        {
                            true => file.Path,
                            false => Path.GetFullPath(file.Path),
                        },
                    })
                    .ToArray();
                foreach (var album in albums)
                    jobDispatcher.DispatchJob<ReleaseImportJob>(
                        library.Id,
                        request.FolderId,
                        album.ReleaseId,
                        album.Path
                    );

                return Ok(new AddFilesResponse(request));
            }

            // Manual "add files" is a deliberate operator action to import and
            // process the selected files — typically staged in a download/source
            // location off the library root (source_driver_id set). It always
            // encodes the explicit file: FileRescanJob only re-walks existing
            // library folders and cannot see a file staged elsewhere, so routing
            // a manual import through it silently drops it. Library.AutoEncodeOnScan
            // gates only the automatic file-watcher path (AutoEncodeSubscriber),
            // never this manual import. A configured EncodePresetId narrows the
            // encode to that one preset; a null value keeps the folder's presets.

            bool isShowLibrary =
                library.Type is MediaTypes.TvMediaType or MediaTypes.AnimeMediaType;
            ILookup<bool, AddFile> byMatch = request.Files.ToLookup(file => HasMatch(file.Id));
            List<string> unmatched = [];

            // One file per episode: see EpisodeClaims for why a declared episode wins.
            (List<AddFile> selected, List<string> collided) = EpisodeClaims.PickOnePerEpisode(
                byMatch[true],
                file => $"{file.Id}",
                file => file.Path
            );

            // A show file without an id claims no episode, and its name can still place it.
            // A movie file without an id has no movie to import or encode against.
            if (isShowLibrary)
                selected.AddRange(byMatch[false]);
            else
                unmatched.AddRange(byMatch[false].Select(file => Path.GetFileName(file.Path)));

            List<EncodeAfterImportFile> toEncode =
            [
                .. selected.Select(file => new EncodeAfterImportFile
                {
                    Id = file.Id,
                    InputFile = (isRemoteDriver || isRemoteSource) switch
                    {
                        true => file.Path,
                        false => Path.GetFullPath(file.Path),
                    },
                    FolderId = request.FolderId,
                    SourceDriverId = sourceDriverId,
                    PresetId = library.EncodePresetId,
                }),
            ];

            // A show the server does not hold has no episode rows to encode against.
            // Import it once per show and let that import queue the selected files.
            if (isShowLibrary)
            {
                await using MediaContext context = new();
                List<int> ids =
                [
                    .. toEncode
                        .Select(file =>
                            int.TryParse(file.Id, out int id) switch
                            {
                                true => id,
                                false => 0,
                            }
                        )
                        .Where(id => id != 0),
                ];
                HashSet<int> held =
                [
                    .. await context
                        .Episodes.AsNoTracking()
                        .Where(episode => ids.Contains(episode.Id))
                        .Select(episode => episode.Id)
                        .ToListAsync(),
                ];

                toEncode = await UnheldShowImports.DispatchAsync(
                    jobDispatcher,
                    filenameParser,
                    library,
                    toEncode,
                    held
                );

                // A file the name could not place has no episode to encode against.
                unmatched.AddRange(
                    toEncode
                        .Where(file => !HasMatch(file.Id))
                        .Select(file => Path.GetFileName(file.InputFile))
                );
                toEncode.RemoveAll(file => !HasMatch(file.Id));
            }

            // A movie the server does not hold has no row to encode against: import it
            // first and let that import queue the selected file.
            if (library.Type == MediaTypes.MovieMediaType)
            {
                await using MediaContext context = new();
                List<int> ids =
                [
                    .. toEncode
                        .Select(file =>
                            int.TryParse(file.Id, out int id) switch
                            {
                                true => id,
                                false => 0,
                            }
                        )
                        .Where(id => id != 0),
                ];
                HashSet<int> held =
                [
                    .. await context
                        .Movies.IgnoreQueryFilters()
                        .AsNoTracking()
                        .Where(movie => ids.Contains(movie.Id))
                        .Select(movie => movie.Id)
                        .ToListAsync(),
                ];

                toEncode = UnheldMovieImports.Dispatch(jobDispatcher, library, toEncode, held);
            }

            foreach (EncodeAfterImportFile file in toEncode)
            {
                VideoEncodeJob job = new()
                {
                    LibraryId = library.Id,
                    FolderId = file.FolderId,
                    Id = file.Id,
                    InputFile = file.InputFile,
                    SourceDriverId = file.SourceDriverId,
                    PresetId = file.PresetId,
                };
                jobDispatcher.Dispatch(job, job.QueueName, job.Priority);
            }

            // Never silently. A file that was selected and did not get queued is
            // the operator's to place, and a count they cannot see reads as an
            // import that covered everything.
            if (collided.Count > 0)
            {
                logger.LogWarning(
                    "Add files: {Count} file(s) skipped because another selected file already claimed the same episode — {Files}",
                    collided.Count,
                    string.Join(", ", collided)
                );
            }

            if (unmatched.Count > 0)
            {
                logger.LogWarning(
                    "Add files: {Count} file(s) skipped because they have no match — {Files}",
                    unmatched.Count,
                    string.Join(", ", unmatched)
                );
            }

            // Logged as its own type rather than the watcher's, because the question the
            // activity log gets asked about a new file is "did someone add that, or did the
            // server find it".
            await activityLogger.LogSystemAsync(
                ActivityCategory.Library,
                "library.content_added_manually",
                metadata: new { library = library.Title, files = request.Files.Count() }
            );

            return Ok(new AddFilesResponse(request));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to add file to library");
            return BadRequestResponse(e.Message);
        }
    }

    // The picker sends id 0 for a file it found no match for.
    private static bool HasMatch(string? id) => int.TryParse(id, out int number) && number > 0;

    [HttpPost]
    [Route("directorytree")]
    [Authorize(Policy = MediaPermissionKeys.StorageBrowse)]
    public IActionResult DirectoryTree([FromBody] PathRequest request)
    {
        try
        {
            List<DirectoryTree> array = fileRepository.GetDirectoryTree(request.Folder);

            return Ok(new StatusResponseDto<List<DirectoryTree>> { Status = "ok", Data = array });
        }
        catch (Exception)
        {
            return InternalServerErrorResponse(
                "Something went wrong retrieving the directory tree"
            );
        }
    }

    // Synthetic folder ID for ad-hoc filelist browse — mirrors StorageBrowserController's pattern.
    private static Ulid SyntheticFileListFolderId(Ulid driverId) => driverId;

    [HttpPost]
    [Route("filelist")]
    [Authorize(Policy = MediaPermissionKeys.StorageBrowse)]
    public async Task<IActionResult> FileList([FromBody] FileListRequest request)
    {
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        logger.LogInformation(
            "[FileList] folder={Folder} type={Type} driver={DriverId}",
            request.Folder,
            request.Type,
            request.DriverId
        );

        IStorage? resolvedStorage = null;
        if (!string.IsNullOrWhiteSpace(request.DriverId))
        {
            if (!Ulid.TryParse(request.DriverId, out Ulid driverId))
                return BadRequestResponse("driver_id is not a valid ULID.");

            resolvedStorage = storageFactory.For(
                folderId: SyntheticFileListFolderId(driverId),
                driverId: driverId,
                subPath: string.Empty
            );
        }

        if (request.Type == "music")
        {
            IStorageDriver effectiveDriver = resolvedStorage switch
            {
                not null => FileRepository.StorageDriverFromStorage(resolvedStorage),
                _ => fileRepository.StorageDriver,
            };

            // MediaScan resolves through the raw driver, whose local GetFullPath
            // canonicalizes against the process working directory. Handing it the
            // browser's scope-relative key ("Download/complete/<album>") scanned a
            // directory that does not exist and returned "no results" in 40ms without
            // touching the disk. The video branch never hit this because it keeps the
            // scoped IStorage.
            string scanRoot = resolvedStorage?.ResolveBackendPath(request.Folder) ?? request.Folder;

            List<FileItem> fileList = await FileRepository.GetMusicBrainzReleasesInDirectory(
                scanRoot,
                effectiveDriver,
                audioFingerprinter
            );

            logger.LogInformation(
                "[FileList] returned {Count} entries in {ElapsedMilliseconds}ms (music)",
                fileList.Count,
                sw.ElapsedMilliseconds
            );

            return Ok(
                new DataResponseDto<FileListResponseDto>
                {
                    Data = new() { Status = "ok", Files = SortFileList(fileList) },
                }
            );
        }
        else
        {
            List<FileItem> fileList = resolvedStorage switch
            {
                not null => await fileListService.GetFilesInDirectory(
                    request.Folder,
                    request.Type,
                    resolvedStorage
                ),
                _ => await fileListService.GetFilesInDirectory(request.Folder, request.Type),
            };

            logger.LogInformation(
                "[FileList] returned {Count} entries in {ElapsedMilliseconds}ms",
                fileList.Count,
                sw.ElapsedMilliseconds
            );

            return Ok(
                new DataResponseDto<FileListResponseDto>
                {
                    Data = new() { Status = "ok", Files = SortFileList(fileList) },
                }
            );
        }
    }

    // Order by show → season → episode → path so SxxExx files line up the way
    // the operator expects (S01E01 before S01E10 before S02E01); falls back to
    // Path string for files without a season/episode match.
    private static List<FileItem> SortFileList(List<FileItem> files) =>
        files
            .OrderBy(f => f.Parsed?.Title ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Parsed?.Season ?? int.MaxValue)
            .ThenBy(f => f.Parsed?.Episode ?? int.MaxValue)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

    [HttpGet]
    [Route("info")]
    [ResponseCache(NoStore = true)]
    [Authorize(Policy = MediaPermissionKeys.ServerInfo)]
    public async Task<IActionResult> ServerInfo()
    {
        bool setupComplete = await libraryRepository.HasCompletedSetupAsync();

        return Ok(
            new StatusResponseDto<ServerInfoDto>
            {
                Status = "ok",
                Data = new()
                {
                    Server = await serverConfiguration.GetServerNameAsync(),
                    Cpu = Info.CpuNames,
                    Gpu = Info.GpuNames,
                    Os = $"{Info.Platform.ToTitleCase()} {Info.OsVersion}",
                    Arch = Info.Architecture,
                    Version = Software.GetReleaseVersion(),
                    BootTime = Info.StartTime,
                    SetupComplete = setupComplete,
                },
            }
        );
    }

    [HttpPatch]
    [Route("info")]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public async Task<IActionResult> UpdateServerInfo([FromBody] ServerUpdateRequest request)
    {
        Guid userId = User.UserId();

        try
        {
            await serverConfiguration.SetValueAsync(
                ServerConfigurationKeys.ServerName,
                request.Name,
                userId
            );

            HttpClient client = httpClientFactory.CreateClient(HttpClientNames.General);
            client.BaseAddress = new(ExternalServicesConfig.Current.ApiServerBaseUrl);

            string? token = authTokenStore.AccessToken;
            if (string.IsNullOrEmpty(token))
            {
                return ServiceUnavailableResponse("Re-authentication in progress");
            }

            client.DefaultRequestHeaders.Authorization = new("Bearer", token);

            HttpRequestMessage httpRequestMessage = new(HttpMethod.Patch, "name")
            {
                Content = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["id"] = Info.DeviceId.ToString(),
                        ["name"] = request.Name,
                    }
                ),
            };

            using HttpResponseMessage httpResponse = await client.SendAsync(httpRequestMessage);
            string response = await httpResponse.Content.ReadAsStringAsync();

            StatusResponseDto<string>? data = JsonConvert.DeserializeObject<
                StatusResponseDto<string>
            >(response);

            if (data == null)
                return UnprocessableEntityResponse("Server name could not be updated");

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = data.Status,
                    Message = data.Message,
                    Args = [],
                }
            );
        }
        catch (Exception e)
        {
            return UnprocessableEntityResponse(
                LogUnexpectedFailure(e, "Server name could not be updated.")
            );
        }
    }

    [HttpGet]
    [Route("resources")]
    [ResponseCache(NoStore = true)]
    [Authorize(Policy = MediaPermissionKeys.ServerStatus)]
    public IActionResult Resources()
    {
        Resource? resource;
        try
        {
            resource = resourceMonitor.Monitor();
        }
        catch (Exception e)
        {
            return UnprocessableEntityResponse(
                "Resource monitor could not be started: " + e.Message
            );
        }

        List<ResourceMonitorDto> storage = StorageMonitor.Main();

        return Ok(
            new ResourceInfoDto
            {
                Cpu = resource.Cpu,
                Gpu = resource.Gpu,
                Memory = resource.Memory,
                Storage = storage,
            }
        );
    }

    [HttpGet]
    [Route("paths")]
    [ResponseCache(Duration = 3600)]
    [Authorize(Policy = MediaPermissionKeys.ServerStatus)]
    public IActionResult ServerPaths()
    {
        List<ServerPathsDto> list =
        [
            new() { Key = "Cache", Value = AppFiles.CachePath },
            new() { Key = "Logs", Value = AppFiles.LogPath },
            new() { Key = "Transcodes", Value = AppFiles.TranscodePath },
            new() { Key = "Configs", Value = AppFiles.ConfigPath },
        ];

        return Ok(list);
    }

    [HttpGet]
    [Route("files/{depth:int}/{*path}")]
    [Authorize(Policy = MediaPermissionKeys.StorageBrowse)]
    public async Task<IActionResult> Files(string? path, int depth)
    {
        // Like the folder picker this browses outside library roots, so it scans
        // through the raw IStorageDriver; the one structural rule is that a path
        // may not climb out of the folder it names.
        if (string.IsNullOrWhiteSpace(path))
            return BadRequestResponse("path is required");

        if (path.Split('/', '\\').Contains(".."))
            return BadRequestResponse("path may not contain '..' segments");

        try
        {
            await using MediaScan mediaScan = new(storageDriver);

            ConcurrentBag<MediaFolderExtend> folders = await mediaScan
                .EnableFileListing()
                .Process(path, depth);

            return Ok(folders);
        }
        catch (UnauthorizedAccessException e)
        {
            return UnauthorizedResponse(e.Message);
        }
        catch (IOException e)
        {
            return BadRequestResponse(e.Message);
        }
    }

    [HttpPatch]
    [Route("workers/{worker}/{count:int:min(0)}")]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public async Task<IActionResult> UpdateWorkers(string worker, int count)
    {
        Guid userId = User.UserId();

        if (!await queueRunner.SetWorkerCount(worker, count, userId))
            return BadRequestResponse($"{worker} worker count could not be set to {count}");

        // Belt-and-suspenders persist: SetWorkerCount resizes the live queue
        // but does not write the Configuration table, so the count reverts to
        // the default on next boot without this write (mirrors
        // ConfigurationController.PersistWorkerCount).
        await serverConfiguration.SetValueAsync($"{worker}Runners", count.ToString(), userId);

        return Ok($"{worker} worker count set to {count}");
    }

    [HttpGet]
    [Route("storage")]
    [Authorize(Policy = MediaPermissionKeys.ServerStatus)]
    public async Task<IActionResult> Storage()
    {
        // One recursive walk of every library at a time, reused for ten minutes.
        // Each dashboard refresh used to start its own walk; over SMB nine ran at
        // once, held ~200k folder handles and starved every other share access.
        List<StorageDto> storage = await (storageUsage ?? SharedStorageUsage).GetAsync(() =>
            Task.Run(ComputeStorageUsageAsync)
        );
        return Ok(storage);
    }

    // Controllers are created per request, so the default cache lives for the
    // process; a test passes its own.
    private static readonly SingleFlightCache<List<StorageDto>> SharedStorageUsage = new(
        TimeSpan.FromMinutes(10)
    );

    // A share that never answers must not hold the dashboard open: null means the folder is skipped.
    private async Task<List<StorageEntry>?> WalkFolderFilesAsync(Folder folder)
    {
        int limitSeconds = runtimeSettings.StorageUsageFolderSeconds;
        try
        {
            IStorage folderStorage = storageFactory.For(folder.Id, folder.DriverId, folder.Path);
            using CancellationTokenSource walkLimit = new(TimeSpan.FromSeconds(limitSeconds));
            return await ReadFilesAsync(folderStorage, walkLimit.Token);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "Storage usage for {Folder} took longer than {Seconds}s and was skipped",
                folder.Path,
                limitSeconds
            );
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not read storage usage for {Folder}", folder.Path);
        }
        return null;
    }

    private static async Task<List<StorageEntry>> ReadFilesAsync(IStorage storage, CancellationToken ct)
    {
        List<StorageEntry> files = [];
        await foreach (
            StorageEntry entry in storage.ListAsync(string.Empty, pattern: null, recursive: true, ct)
        )
        {
            if (!entry.IsDirectory)
                files.Add(entry);
        }
        return files;
    }

    private async Task<List<StorageDto>> ComputeStorageUsageAsync()
    {
        List<Folder> folders = await folderRepository.GetStorageFoldersAsync();
        List<StorageDto> storage = [];

        foreach (Folder folder in folders.Where(folder => folder.FolderLibraries.Count > 0))
        {
            List<StorageEntry>? files = await WalkFolderFilesAsync(folder);
            if (files is null)
                continue;

            string[] types = folder
                .FolderLibraries.Select(link => link.Library.Type)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            long used = files.Sum(entry => entry.SizeBytes);
            long mediaBytes = 0;
            if (types.Length == 1)
            {
                switch (types[0])
                {
                    case MediaTypes.MovieMediaType:
                    case MediaTypes.TvMediaType:
                    case MediaTypes.AnimeMediaType:
                        mediaBytes = files
                            .Where(entry =>
                                Path.GetExtension(entry.Path).ToLowerInvariant()
                                    is ".mp4"
                                        or ".mkv"
                                        or ".avi"
                                        or ".webm"
                                        or ".mov"
                                        or ".m3u8"
                            )
                            .Sum(entry => entry.SizeBytes);
                        break;
                    case MediaTypes.MusicMediaType:
                        mediaBytes = files
                            .Where(entry =>
                                Path.GetExtension(entry.Path).ToLowerInvariant()
                                    is ".mp3"
                                        or ".flac"
                                        or ".opus"
                                        or ".wav"
                                        or ".m4a"
                            )
                            .Sum(entry => entry.SizeBytes);
                        break;
                }
            }
            Usage usage = new()
            {
                Used = used,
                Movies = types switch
                {
                    [MediaTypes.MovieMediaType] => mediaBytes,
                    _ => 0,
                },
                Shows = types switch
                {
                    [MediaTypes.TvMediaType] or [MediaTypes.AnimeMediaType] => mediaBytes,
                    _ => 0,
                },
                Music = types switch
                {
                    [MediaTypes.MusicMediaType] => mediaBytes,
                    _ => 0,
                },
                Other = used - mediaBytes,
            };

            storage.Add(new() { Path = folder.Path, Data = usage });
        }

        return storage;
    }

    [HttpPost]
    [Route("wallpaper")]
    [Authorize(Policy = MediaPermissionKeys.ServerWallpaper)]
    public async Task<IActionResult> SetWallpaper([FromBody] WallpaperRequest request)
    {
        if (!wallpaperService.IsSupported)
            return BadRequestResponse("Wallpaper setting is not supported on this platform");

        Image? wallpaper = await imageRepository.GetImageByFilePathAsync(request.Path);

        if (wallpaper?.FilePath is null)
            return NotFoundResponse("Wallpaper not found");

        string path = Path.Combine(
            AppFiles.ImagesPath,
            "original",
            wallpaper.FilePath.Replace("/", "")
        );

        // The originals cache fills on demand, like the image route does. A
        // missing file made Windows show only the background color while this
        // endpoint still answered success.
        if (!System.IO.File.Exists(path))
        {
            try
            {
                using MagickImage? _ = await (
                    TmdbImageClient.Download(wallpaper.FilePath)
                    ?? Task.FromResult<MagickImage?>(null)
                );
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Could not download wallpaper {Path}",
                    wallpaper.FilePath
                );
            }

            if (!System.IO.File.Exists(path))
                return NotFoundResponse("Wallpaper image could not be downloaded");
        }

        string color;
        if (string.IsNullOrWhiteSpace(request.Color))
        {
            color = WallpaperColor.ToHex(await GetDominantColorAsync(path)) ?? "#000000";
        }
        else
        {
            string? parsed = WallpaperColor.ToHex(request.Color);
            if (parsed is null)
                return BadRequestResponse("Color must be a hex color or rgb()");
            color = parsed;
        }

        bool applied = wallpaperService.SetSilent(path, request.Style, color);
        if (!applied)
            return InternalServerErrorResponse("The desktop did not accept the wallpaper");

        return Ok(
            new StatusResponseDto<string> { Status = "ok", Message = "Wallpaper set successfully" }
        );
    }

    private static readonly ConcurrentDictionary<string, string> DominantColorCache = new();

    private static async Task<string> GetDominantColorAsync(string path)
    {
        if (DominantColorCache.TryGetValue(path, out string? cached))
            return cached;

        string color = await Task.Run(() =>
        {
            using MagickImage image = new(path);
            image.FilterType = FilterType.Point;
            image.Resize(100, 0);
            image.Quantize(new QuantizeSettings { Colors = 1, DitherMethod = DitherMethod.No });

            using IPixelCollection<byte> pixels = image.GetPixelsUnsafe();
            IMagickColor<byte> dominant = pixels.GetPixel(0, 0).ToColor() ?? MagickColors.Black;

            // Same shape as before the Magick.NET move: "RRGGBB" without a '#'.
            return $"{dominant.R:X2}{dominant.G:X2}{dominant.B:X2}";
        });

        DominantColorCache.TryAdd(path, color);
        return color;
    }

    [HttpPost]
    [Route("changeIp")]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public async Task<IActionResult> ChangeIp([FromBody] ChangeIpRequest request)
    {
        if (string.IsNullOrEmpty(request.Ip))
            return BadRequestResponse("New IP address is required");

        logger.LogInformation("Changing IP address to {Ip}", request.Ip);

        networkDiscovery.InternalIp = request.Ip;

        await serverConfiguration.SetValueAsync("internalIp", request.Ip, User.UserId());

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = $"IP address changed to {request.Ip}",
            }
        );
    }

    public class ChangeIpRequest
    {
        public string Ip { get; set; } = string.Empty;
    }
}
