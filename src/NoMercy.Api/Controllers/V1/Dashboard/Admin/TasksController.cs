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

using System.Collections.Immutable;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Services;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.TvShows;
using NoMercy.Encoder.Execution;
using NoMercy.Encoder.Profiles;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Jobs.SegmentJobs;
using NoMercy.MediaProcessing.Jobs.SubtitleJobs;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.NewtonSoftConverters;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Queue.MediaServer.Repositories;
using NoMercyQueue;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Models;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

[ApiController]
[Tags("Dashboard Tasks")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.TasksManage)]
[Route("api/v{version:apiVersion}/dashboard/tasks", Order = 10)]
public class TasksController(
    MediaContext mediaContext,
    IQueueTaskRepository queueTaskRepository,
    IQueueCardMediaRepository queueCardMediaRepository,
    IIncompleteEncodeRepository incompleteEncodeRepository,
    IEncoderProcessRegistry processRegistry,
    ProcessThrottle processThrottle,
    IEncodingHistoryRepository historyRepository,
    IEventBus eventBus,
    QueueRunner queueRunner,
    IJobDispatcher jobDispatcher,
    RuntimeServerSettings runtimeSettings
) : BaseController
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        // Cap the load: the queue table retains history and grows unbounded, so
        // materializing every row here was seconds of work for a monitor view that
        // only shows the highest-priority pending tasks.
        List<QueueJobModel> jobs = await queueTaskRepository.GetRecentJobsAsync(
            UiLimits.MaximumTasksInList
        );

        List<TaskDto> list =
        [
            .. jobs.Select(job => new TaskDto
            {
                Id = job.Id.ToString(),
                Title = ResolveJobTitle(job),
                Value = 0,
                Type = job.Queue,
                CreatedAt = job.CreatedAt,
                UpdatedAt = job.ReservedAt ?? job.CreatedAt,
            }),
        ];

        return Ok(list);
    }

    /// <summary>
    /// The presets an encode will run with: every preset linked to its folder,
    /// narrowed to one only when the job named it.
    ///
    /// <para>This is <see cref="VideoEncodeJob.HandleInitialRunAsync"/>'s own
    /// rule, and it has to stay that way or the card describes work the encoder
    /// is not doing. A folder carrying "4K HDR HEVC" and "1080p SDR HEVC"
    /// produces both in one coordinated run, so naming either alone told half
    /// the story. <c>IsDefault</c> selects nothing here — the encoder never
    /// reads it. A named preset the folder does not link runs nothing at all,
    /// which is an empty list rather than a fallback.</para>
    /// </summary>
    private static Ulid[] PresetsFor(VideoEncodeJob job, Dictionary<Ulid, Folder> folderById)
    {
        Ulid[] linked = folderById
            .GetValueOrDefault(job.FolderId)
            ?.EncodingPresetFolders.Select(link => link.PresetId)
            .ToArray()
            ?? [];

        if (job.PresetId is not Ulid named)
            return linked;

        return linked.Contains(named) switch
        {
            true => [named],
            false => [],
        };
    }

    /// <summary>
    /// What the encode will produce, resolved once per set of presets per
    /// request — a season's worth of episodes shares one folder's presets, and
    /// resolving each walks the inheritance chain and parses JSON.
    ///
    /// <para>Several presets are one merged answer, because they are one
    /// coordinated encode: the runner shares the analysis, the audio and the
    /// subtitles across them and writes a single master playlist listing every
    /// preset's renditions.</para>
    ///
    /// <para>A preset that has been deleted, or whose chain no longer resolves,
    /// leaves the plan off the card rather than failing the whole panel: the
    /// queue is the answer this endpoint owes, and the plan is an extra on top
    /// of it. The cache holds the null too, so a broken preset is attempted
    /// once.</para>
    /// </summary>
    private static QueueJobPlanDto? ResolvePlan(
        Ulid[] presetIds,
        IPresetLookup lookup,
        Dictionary<string, QueueJobPlanDto?> cache
    )
    {
        if (presetIds.Length == 0)
            return null;

        string key = string.Join('|', presetIds);
        if (cache.TryGetValue(key, out QueueJobPlanDto? cached))
            return cached;

        QueueJobPlanDto? plan;
        try
        {
            plan = QueueJobPlanMapper.Merge([
                .. presetIds.Select(id =>
                    QueueJobPlanMapper.FromProfile(PresetResolver.Resolve(id, lookup))
                ),
            ]);
        }
        catch (Exception exception)
        {
            Logger.Encoder($"Queue card plan unavailable for {key}: {exception.Message}");
            plan = null;
        }

        cache[key] = plan;
        return plan;
    }

    /// <summary>
    /// Best-effort human-readable job type for the dashboard task list. Falls
    /// back to the raw queue name if the payload can't be deserialized to its
    /// concrete job type (e.g. a stale payload from a removed job class).
    /// </summary>
    private static string ResolveJobTitle(QueueJobModel job)
    {
        try
        {
            return SerializationHelper.Deserialize<object>(job.Payload).GetType().Name;
        }
        catch (Exception)
        {
            return job.Queue;
        }
    }

    /// <summary>
    /// There is no create/update/delete verb for the task collection itself —
    /// a task is a queue row, and the real surface for that is
    /// <c>queue/{id}</c> (update priority, delete) plus the dispatch jobs
    /// that create rows in the first place. This route never had an
    /// implementation to fall back to, so it answers honestly instead of a
    /// 200 that did nothing.
    /// </summary>
    [HttpPost]
    public IActionResult Store()
    {
        return NotImplementedResponse(
            "Creating a task directly is not supported. Dispatch a job instead."
        );
    }

    [HttpPatch]
    public IActionResult Update()
    {
        return NotImplementedResponse(
            "Updating the task collection is not supported. Use PATCH queue/{id} for a single job."
        );
    }

    [HttpDelete]
    public IActionResult Destroy()
    {
        return NotImplementedResponse(
            "Clearing the task collection is not supported. Use DELETE queue/{id} for a single job."
        );
    }

    [HttpPost]
    [Route("pause/{id:int}")]
    public IActionResult PauseTask(int id)
    {
        IReadOnlyCollection<int> pids = processRegistry.GetProcessIds(id);
        if (pids.Count == 0)
            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "not_found",
                    Message = "No running process for that task",
                }
            );

        foreach (int pid in pids)
            processThrottle.Suspend(pid);

        return Ok(new StatusResponseDto<string> { Status = "success", Message = "Task paused" });
    }

    [HttpPost]
    [Route("resume/{id:int}")]
    public IActionResult ResumeTask(int id)
    {
        IReadOnlyCollection<int> pids = processRegistry.GetProcessIds(id);
        if (pids.Count == 0)
            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "not_found",
                    Message = "No running process for that task",
                }
            );

        foreach (int pid in pids)
            processThrottle.Resume(pid);

        return Ok(new StatusResponseDto<string> { Status = "success", Message = "Task resumed" });
    }

    /// <summary>
    /// Active task-worker threads across every queue, straight from
    /// <see cref="QueueRunner.GetActiveWorkerThreads"/> — the count the
    /// dashboard's pause toggle derives its state from (workers &gt; 0 means
    /// running).
    /// </summary>
    [HttpGet]
    [Route("runners")]
    public IActionResult RunningTaskWorkers()
    {
        int workers = queueRunner.GetActiveWorkerThreads().Count;

        return Ok(new RunnersResponseDto { Status = "ok", Workers = workers });
    }

    [HttpGet]
    [Route("queue")]
    public async Task<IActionResult> EncoderQueue()
    {
        ImmutableList<QueueJobModel> jobs = await LoadEncoderQueueRowsAsync();

        // Each parsed payload stays paired with the row it came from: a payload
        // that fails to deserialize is dropped here, so indexing the unfiltered
        // row list by the parsed list's position would hand every later job the
        // preceding row's id, priority and reservation.
        //
        // Parsed once and then split. Deserializing again to find the rows that
        // are not encodes cost a second pass over every payload on the queue,
        // and this endpoint is polled.
        List<QueueJobEntry> parsedJobs =
        [
            .. jobs.Select(row => new QueueJobEntry(row, ReadEncodeJob(row.Payload))),
        ];

        List<QueueJobEntry> encoderJobs = [.. parsedJobs.Where(entry => entry.Job is not null)];

        // A music encode is an encode, but it is not a VideoEncodeJob, so it read
        // as neither one thing nor the other and was dropped from both lists.
        // Video rows further down the queue hid that until an album import put
        // thousands of music encodes above every one of them and the panel went
        // blank while the server encoded an album.
        List<MusicQueueRow> musicRows =
        [
            .. parsedJobs
                .Where(entry => entry.Job is null)
                .Select(entry => ReadMusicEncodeJob(entry.Row))
                .Where(entry => entry is not null)
                .Select(entry => entry!),
        ];

        List<QueueJobDto> musicJobs = await BuildAlbumCards(musicRows);

        HashSet<int> musicRowIds = [.. musicRows.Select(row => row.Row.Id)];

        // Maintenance work sharing the encoder queue — preview rebuilds and
        // subtitle OCR — reported as itself rather than dressed up as an encode.
        // Hours of this can be queued at once, and a panel that shows none of it
        // is telling the operator the server is idle while it works.
        List<MaintenanceJob> maintenanceJobs = MergeOcrCards([
            .. parsedJobs
                .Where(entry => entry.Job is null && !musicRowIds.Contains(entry.Row.Id))
                .Select(entry => ReadMaintenanceJob(entry.Row))
                .Where(entry => entry is not null)
                .Select(entry => entry!),
        ]);

        await EnrichMaintenanceJobsAsync(maintenanceJobs);

        (
            List<Folder> folders,
            Dictionary<Ulid, Folder> folderById,
            Dictionary<int, Movie> movieById,
            Dictionary<int, Episode> episodeById,
            Dictionary<Guid, Track> trackById
        ) = await LoadCardMediaAsync(encoderJobs);

        Dictionary<Ulid, string> presetNameById = folders
            .SelectMany(folder => folder.EncodingPresetFolders)
            .Where(link => link.Preset is not null)
            .GroupBy(link => link.PresetId)
            .ToDictionary(group => group.Key, group => group.First().Preset!.Name);

        DbPresetLookup presetLookup = new(mediaContext);
        Dictionary<string, QueueJobPlanDto?> planByPresetSet = [];

        QueueJobDto[] queueJobs =
        [
            .. encoderJobs
                .Select(entry =>
                {
                    VideoEncodeJob j = entry.Job!;
                    Ulid[] presetIds = PresetsFor(j, folderById);

                    return new QueueJobDto
                    {
                        Id = entry.Row.Id,
                        Priority = entry.Row.Priority,
                        PayloadId = j.Id,
                        Title = ResolveTitle(j, movieById, episodeById, trackById),
                        Backdrop = ResolveArtwork(j, movieById, episodeById),
                        Type = j.GetType().Name,
                        Status = IsEncodeInFlight(entry.Row.ReservedAt) switch
                        {
                            true => "running",
                            false => "pending",
                        },
                        InputFile = j.InputFile,
                        Profile = presetIds.Length switch
                        {
                            0 => null,
                            _ => string.Join(
                                ", ",
                                presetIds.Select(id =>
                                    presetNameById.GetValueOrDefault(id, id.ToString())
                                )
                            ),
                        },
                        Plan = ResolvePlan(presetIds, presetLookup, planByPresetSet),
                    };
                })
                .Concat(musicJobs)
                .Concat(maintenanceJobs.Select(entry => entry.Dto))
                // Ordered here, not in SQL: the row is rewritten in place on every
                // coordinator wake-up, so SQL can't stably sort on it mid-query.
                // Priority leads, because that is what the runner honours.
                .OrderByDescending(dto => dto.Priority)
                // Only a row ACTUALLY holding a reservation right now is really
                // ahead of everything still waiting — a row that has merely
                // decomposed is not "is running", so that can never be the
                // ranking key.
                .ThenByDescending(dto => dto.Status == "running")
                // The row's own id is the true original dispatch position and
                // never changes across the encode's whole lifetime — one job,
                // one row, from decompose through the last bundle.
                .ThenBy(dto => dto.Id),
        ];

        BroadcastInFlightCards(queueJobs, encoderJobs);

        return Ok(new DataResponseDto<QueueJobDto[]> { Data = queueJobs });
    }

    private async Task<ImmutableList<QueueJobModel>> LoadEncoderQueueRowsAsync()
    {
        // This panel polls, and the encoder queue is thousands of rows deep on a
        // library mid-encode. Tracking every one of them per poll is pure cost:
        // nothing here is written back.
        //
        // Bounded, for two failures rather than one.
        //
        // Unbounded, the sort had to buffer every matching row to order it,
        // payload included, so a full encoder queue asked SQLite to spill
        // gigabytes of temp and the poll died on "database or disk is full".
        //
        // Bounded by a single top-N, the whole panel came out of the busiest
        // priority band: an album import queues music at 5 while video encodes
        // sit at 4 and 0, so 13,779 music rows took every slot and the operator's
        // video encodes were missing from a panel that claimed to list the queue.
        // A share per band costs one small indexed query each and cannot starve.
        // MusicEncodeJob runs on encoder-cpu, not the plain 'encoder' queue video
        // uses, so every query below that used to read one queue now reads both —
        // scoped to MusicEncodeJob payloads only, so nothing else on encoder-cpu
        // leaks into this panel.
        List<int> priorities = await queueTaskRepository.GetEncoderPrioritiesAsync();

        int perBand = Math.Max(1, UiLimits.MaximumTasksInList / Math.Max(1, priorities.Count));

        List<QueueJobModel> banded = [];
        foreach (int priority in priorities)
        {
            banded.AddRange(
                await queueTaskRepository.GetEncoderJobsByPriorityAsync(priority, perBand)
            );
        }

        // Work in flight is never a candidate for omission. It is a handful of
        // rows, and a running encode missing from the panel is the one thing the
        // operator is most certainly looking for.
        List<QueueJobModel> running = await queueTaskRepository.GetRunningEncoderJobsAsync(
            UiLimits.MaximumTasksInList
        );

        // A video encode is one job/one row end to end now — the SAME row that
        // decomposed also runs every bundle's ffmpeg inline, so a runner
        // actually working an encode holds this row's own reservation for as
        // long as it runs. The "running" query above already catches every
        // in-flight encode; there is no separate child row to cross-reference.
        return [.. banded.Concat(running).GroupBy(row => row.Id).Select(group => group.First())];
    }

    /// <summary>The folders, movies, episodes and tracks the queued encodes refer to.</summary>
    private async Task<(
        List<Folder> Folders,
        Dictionary<Ulid, Folder> FolderById,
        Dictionary<int, Movie> MovieById,
        Dictionary<int, Episode> EpisodeById,
        Dictionary<Guid, Track> TrackById
    )> LoadCardMediaAsync(List<QueueJobEntry> encoderJobs)
    {
        // Parse each job id once — Id is either an int (movie/episode) or a Guid (track).
        List<int> movieOrEpisodeIds = [];
        List<Guid> trackIds = [];

        foreach (VideoEncodeJob encoderJob in encoderJobs.Select(entry => entry.Job!))
        {
            int intId = encoderJob.Id.ToInt();
            if (intId != 0)
            {
                movieOrEpisodeIds.Add(intId);
            }
            else
            {
                Guid guidId = encoderJob.Id.ToGuid();
                if (guidId != Guid.Empty)
                    trackIds.Add(guidId);
            }
        }

        List<Ulid> folderIds = [.. encoderJobs.Select(entry => entry.Job!.FolderId).Distinct()];

        // Folders — only the profile include needed for the Profile field; no library graph.
        List<Folder> folders = await queueCardMediaRepository.GetFoldersWithPresetsAsync(folderIds);

        Dictionary<Ulid, Folder> folderById = folders.ToDictionary(f => f.Id);

        // Load only the entities actually referenced by queued jobs.
        Dictionary<int, Movie> movieById = [];
        Dictionary<int, Episode> episodeById = [];
        Dictionary<Guid, Track> trackById = [];

        if (movieOrEpisodeIds.Count > 0)
        {
            List<Movie> movies = await queueCardMediaRepository.GetMoviesAsync(movieOrEpisodeIds);

            foreach (Movie movie in movies)
                movieById[movie.Id] = movie;

            // Episodes need Tv for CreateTitle (Tv.Title, SeasonNumber, EpisodeNumber).
            List<Episode> episodes = await queueCardMediaRepository.GetEpisodesWithShowAsync(
                movieOrEpisodeIds
            );

            foreach (Episode episode in episodes)
                episodeById[episode.Id] = episode;
        }

        if (trackIds.Count > 0)
        {
            // Tracks need AlbumTrack → Album for CreateName.
            List<Track> tracks = await queueCardMediaRepository.GetTracksWithAlbumAsync(trackIds);

            foreach (Track track in tracks)
                trackById[track.Id] = track;
        }

        return (folders, folderById, movieById, episodeById, trackById);
    }

    private void BroadcastInFlightCards(QueueJobDto[] queueJobs, List<QueueJobEntry> encoderJobs)
    {
        // Catch-up broadcast so a reloaded dashboard gets a card back for work
        // already in flight. Keyed off the reservation rather than the reported
        // status: a coordinator sleeping between poll wake-ups reports running
        // but has no live encoder behind it, and a card for it would only flap
        // in and out as the idle sweep collected it.
        HashSet<int> reservedRowIds =
        [
            .. encoderJobs
                .Where(entry => entry.Row.ReservedAt is not null)
                .Select(entry => entry.Row.Id),
        ];

        foreach (QueueJobDto dto in queueJobs.Where(dto => reservedRowIds.Contains(dto.Id)))
        {
            // Lower-case keys are the encoder-progress contract — every other
            // producer on this channel emits them, and the serializer has no
            // naming strategy, so an anonymous object with PascalCase members
            // reached the dashboard as {Id, Status, Title}. Reading data.status
            // off that gives undefined, which is not in-flight, so the card was
            // never restored and the miss ran the handler's removal branch
            // instead — one refetch per running row per poll, each refetch
            // re-broadcasting the same unreadable payload.
            _ = eventBus.PublishAsync(
                new EncodingProgressBroadcastedEvent
                {
                    ProgressData = new
                    {
                        id = dto.PayloadId.ToInt(),
                        status = "running",
                        title = dto.Title,
                        message = "Encoding video",
                    },
                }
            );
        }
    }

    /// <summary>
    /// The encode behind a queue row, or null when that row is not an encode.
    ///
    /// <para>The <c>encoder</c> queue is shared: subtitle OCR backfills and preview
    /// rebuilds run there too, deliberately, so maintenance work never competes with
    /// an encode for the same hardware. Deserializing straight into
    /// <see cref="VideoEncodeJob"/> did not reject those — they carry a
    /// <c>FolderId</c> of their own, so the result was a card with a real profile
    /// and nothing else: no title, no id, no artwork, no file. Payloads record
    /// their own type, so ask for it rather than assume it.</para>
    /// </summary>
    internal static VideoEncodeJob? ReadEncodeJob(string payload)
    {
        try
        {
            return SerializationHelper.Deserialize<object>(payload) as VideoEncodeJob;
        }
        catch (Exception)
        {
            // A payload written by a build that has since renamed or removed the
            // job type. Not this endpoint's problem to report.
            return null;
        }
    }

    /// <summary>
    /// A queue row read as a music encode, or null when the row is something else.
    /// </summary>
    internal static MusicQueueRow? ReadMusicEncodeJob(QueueJobModel row)
    {
        MusicEncodeJob? job;
        try
        {
            job = SerializationHelper.Deserialize<object>(row.Payload) as MusicEncodeJob;
        }
        catch (Exception)
        {
            return null;
        }

        return job switch
        {
            null => null,
            _ => new(row, job),
        };
    }

    /// <summary>
    /// A queued album as one card that fills up, rather than one card per track.
    ///
    /// <para>An album is a single piece of work to the person who asked for it. As
    /// a card per track a twenty-track release pushed everything else off the
    /// panel and each card sat at nothing until its own second of encoding, so
    /// the panel showed no movement while an album was clearly being worked
    /// through. One card counting its tracks says the same thing in one row and
    /// actually moves.</para>
    ///
    /// <para>Deliberately carries no <see cref="QueueJobDto.Kind"/>: kind is what
    /// marks a row as maintenance, and the dashboard renders any kind it does not
    /// recognise as generic maintenance — no artwork, no progress. This is an
    /// encode and reports as one.</para>
    /// </summary>
    private async Task<List<QueueJobDto>> BuildAlbumCards(List<MusicQueueRow> musicRows)
    {
        if (musicRows.Count == 0)
            return [];

        // Counted over the WHOLE queue, not over the sampled rows this listing
        // holds: the listing reads a share of each priority band, so the tracks it
        // happens to carry say nothing about how much of the album is left. A card
        // reporting "3 of 20" from a sample would count down as the panel scrolled.
        Dictionary<Guid, int> remainingByRelease =
            await queueTaskRepository.CountQueuedTracksByReleaseAsync();

        List<Guid> releaseIds = [.. musicRows.Select(row => row.Job.ReleaseId).Distinct()];

        // Encoded-so-far is the AlbumTrack link count, not Album.Tracks: the
        // metadata-declared total is set once at import from what the provider
        // says the release holds, and never moves — a card built on it could sit
        // at "44 of 44" while genuinely nothing had been encoded, or worse, look
        // complete while tracks were still queued, because the ceiling itself
        // was wrong. AlbumTrack is written per track as its recording is stored,
        // so its count is the real numerator, and total is that plus whatever is
        // still queued for the release — the pair still reaches 100% exactly
        // when the queue for it runs dry.
        Dictionary<Guid, int> encodedTracksByRelease =
            await queueCardMediaRepository.GetEncodedTrackCountsByReleaseAsync(releaseIds);

        Dictionary<Guid, string?> covers = await queueCardMediaRepository.GetAlbumCoversAsync(
            releaseIds
        );

        // The same release cover, read off the album's tracks when the album row
        // itself has none. It is one image per release and every track stores it,
        // but the album row is written before the cover-art job answers and only
        // that job fills it in — so 106 of the 885 queued albums have a blank
        // column while their own tracks carry the artwork. Still the release's
        // cover: an artist's picture would be a different album's image.
        List<Guid> uncovered = [.. releaseIds.Where(id => covers.GetValueOrDefault(id) is null)];

        if (uncovered.Count > 0)
        {
            Dictionary<Guid, string?> fallbackCovers =
                await queueCardMediaRepository.GetFallbackTrackCoversAsync(uncovered);

            foreach (KeyValuePair<Guid, string?> fallback in fallbackCovers)
                covers[fallback.Key] = fallback.Value;
        }

        return
        [
            .. musicRows
                .GroupBy(row => row.Job.ReleaseId)
                .Select(group =>
                {
                    MusicQueueRow first = group.OrderBy(row => row.Row.Id).First();
                    MusicQueueRow current = group.FirstOrDefault(row =>
                        row.Row.ReservedAt is not null
                    ) ?? first;

                    // Completed is what AlbumTrack already links (real encoded
                    // work); total adds back what is still queued for the release,
                    // so the pair reaches 100% exactly when the queue runs dry.
                    int remaining = remainingByRelease.GetValueOrDefault(group.Key, group.Count());
                    int completed = encodedTracksByRelease.GetValueOrDefault(group.Key, 0);
                    int total = completed + remaining;

                    string title = string.Join(
                        " - ",
                        new[] { first.Job.ArtistName, first.Job.ReleaseName }.Where(part =>
                            !string.IsNullOrWhiteSpace(part)
                        )
                    );

                    return new QueueJobDto
                    {
                        // The card acts on a real row — the one being encoded, or the
                        // next in line — so removing it removes work that exists.
                        Id = current.Row.Id,
                        Priority = current.Row.Priority,
                        // The release, so an album is one card. Progress events key on
                        // the track, so a live overlay finds nothing here and the
                        // track count is what moves — which is the point.
                        PayloadId = group.Key.ToString(),
                        Title = (title.Length > 0) switch
                        {
                            true => title,
                            false => Path.GetFileName(first.Job.InputFile),
                        },
                        // Rooted here, because a release's cover is not served from
                        // where a backdrop is. Every client roots this field at
                        // /images/original, so an album with perfectly good artwork
                        // drew an empty box.
                        Backdrop = covers.GetValueOrDefault(group.Key) switch
                        {
                            { } cover => $"/images/music{cover}",
                            _ => null,
                        },
                        Type = nameof(MusicEncodeJob),
                        Status = group.Any(row => row.Row.ReservedAt is not null) switch
                        {
                            true => "running",
                            false => "pending",
                        },
                        InputFile = current.Job.InputFile,
                        CompletedItems = completed,
                        TotalItems = total,
                        Progress = (total > 0) switch
                        {
                            true => Math.Round(completed * 100d / total, 1),
                            false => null,
                        },
                    };
                }),
        ];
    }

    /// <summary>
    /// A queue row that is maintenance rather than an encode, described as
    /// itself. Returns null for anything this endpoint has no name for, so an
    /// unrecognised job stays out of the panel instead of appearing as a blank.
    ///
    /// <para>The title here is the one the job carries — a folder name. It is a
    /// fallback: <see cref="EncoderQueue"/> replaces it with the library's own
    /// title, and adds the still, for every folder it can resolve.</para>
    /// </summary>
    internal static MaintenanceJob? ReadMaintenanceJob(QueueJobModel row)
    {
        object? job;
        try
        {
            job = SerializationHelper.Deserialize<object>(row.Payload);
        }
        catch (Exception)
        {
            return null;
        }

        (string kind, string title, string target, string hostFolder) = job switch
        {
            SpriteSheetUpgradeJob sprite => (
                "preview",
                sprite.Title,
                sprite.HostFolder,
                sprite.HostFolder
            ),
            SubtitleOcrBackfillJob ocr => (
                "subtitles",
                OcrCardTitle(ocr.PendingTracks()),
                string.Join(", ", ocr.PendingTracks().Select(track => track.SupName)),
                ocr.HostFolder
            ),
            // Intro / credits analysis (#598): one per season or movie, no folder.
            SegmentAnalysisJob segments => (
                "segments",
                segments.DisplayTitle,
                segments.Target,
                string.Empty
            ),
            _ => (string.Empty, string.Empty, string.Empty, string.Empty),
        };

        if (kind.Length == 0)
            return null;

        SegmentAnalysisJob? analysis = job as SegmentAnalysisJob;

        QueueJobDto dto = new()
        {
            Id = row.Id,
            Priority = row.Priority,
            // What the work is about and what does not move, which is what a list
            // key needs: the folder for a preview, the folder's sup files for OCR.
            PayloadId = target,
            Title = title,
            Type = job!.GetType().Name,
            Kind = kind,
            Status = row.ReservedAt switch
            {
                not null => "running",
                _ => "pending",
            },
            // A season or movie key is for the list, not for a reader.
            InputFile = (analysis is null && job is not SubtitleOcrBackfillJob) switch
            {
                true => target,
                false => string.Empty,
            },
            Languages = job switch
            {
                SubtitleOcrBackfillJob ocrJob =>
                [
                    .. ocrJob.PendingTracks().Select(track => track.Language).Distinct(),
                ],
                _ => null,
            },
        };

        return new(dto, hostFolder, analysis?.SeasonId, analysis?.MovieId);
    }

    /// <summary>One card per folder for OCR rows; every other row passes through.</summary>
    internal static List<MaintenanceJob> MergeOcrCards(List<MaintenanceJob> jobs)
    {
        List<MaintenanceJob> merged = [];

        foreach (
            IGrouping<string, MaintenanceJob> folder in jobs.GroupBy(job =>
                (job.Dto.Kind == "subtitles" && job.HostFolder.Length > 0) switch
                {
                    true => job.HostFolder,
                    false => $"#{job.Dto.Id}",
                }
            )
        )
        {
            List<MaintenanceJob> rows = [.. folder.OrderBy(job => job.Dto.Id)];
            if (rows.Count == 1)
            {
                merged.Add(rows[0]);
                continue;
            }

            MaintenanceJob lead = rows.FirstOrDefault(row => row.Dto.Status == "running")
                ?? rows[0];
            lead.Dto.Languages = [.. rows.SelectMany(row => row.Dto.Languages ?? []).Distinct()];
            if (rows.Any(row => row.Dto.Status == "running"))
                lead.Dto.Status = "running";
            merged.Add(lead);
        }

        return merged;
    }

    private static string OcrCardTitle(IReadOnlyList<OrphanedBitmapSubtitle> tracks) =>
        tracks.Count switch
        {
            0 => string.Empty,
            _ => tracks[0].MediaTitle,
        };

    /// <summary>
    /// Gives every maintenance row the title and the still of the file it is
    /// about. The job payload only carries a folder name, and a card built from
    /// that alone is a grey frame over a filename — for work that can occupy the
    /// server for hours. The folder is already the unique key of a
    /// <see cref="VideoFile"/>, so the picture and the proper title are one
    /// query away.
    /// </summary>
    private async Task EnrichMaintenanceJobsAsync(List<MaintenanceJob> maintenanceJobs)
    {
        List<string> hostFolders =
        [
            .. maintenanceJobs
                .Select(entry => entry.HostFolder)
                .Where(folder => folder.Length > 0)
                .Distinct(),
        ];

        if (hostFolders.Count > 0)
        {
            List<VideoFile> files = await queueCardMediaRepository.GetVideoFilesByHostFoldersAsync(
                hostFolders
            );

            Dictionary<string, VideoFile> fileByFolder = [];
            foreach (VideoFile file in files)
                fileByFolder.TryAdd(file.HostFolder, file);

            foreach (MaintenanceJob entry in maintenanceJobs)
            {
                if (fileByFolder.TryGetValue(entry.HostFolder, out VideoFile? file))
                    ApplyMediaDetails(entry.Dto, file);
            }
        }

        await EnrichSegmentJobsAsync(maintenanceJobs);
    }

    /// <summary>
    /// Title and artwork for analysis rows, one query per kind (a backfill queues thousands).
    /// </summary>
    private async Task EnrichSegmentJobsAsync(List<MaintenanceJob> maintenanceJobs)
    {
        List<int> seasonIds = [.. maintenanceJobs.Select(e => e.SeasonId).OfType<int>().Distinct()];
        List<int> movieIds = [.. maintenanceJobs.Select(e => e.MovieId).OfType<int>().Distinct()];

        if (seasonIds.Count > 0)
        {
            Dictionary<int, Season> seasonById = (
                await queueCardMediaRepository.GetSeasonsWithShowAsync(seasonIds)
            ).ToDictionary(season => season.Id);

            foreach (MaintenanceJob entry in maintenanceJobs)
            {
                if (
                    entry.SeasonId is { } id
                    && seasonById.TryGetValue(id, out Season? season)
                    && season.Tv is not null
                )
                    ApplySeasonDetails(entry.Dto, season);
            }
        }

        if (movieIds.Count > 0)
        {
            Dictionary<int, Movie> movieById = (
                await queueCardMediaRepository.GetMoviesAsync(movieIds)
            ).ToDictionary(movie => movie.Id);

            foreach (MaintenanceJob entry in maintenanceJobs)
            {
                if (entry.MovieId is { } id && movieById.TryGetValue(id, out Movie? movie))
                    ApplyMovieDetails(entry.Dto, movie);
            }
        }
    }

    internal static void ApplySeasonDetails(QueueJobDto dto, Season season)
    {
        dto.Title = $"{season.Tv.Title}, season {season.SeasonNumber}";
        dto.Backdrop = season.Poster ?? season.Tv.Backdrop;
    }

    internal static void ApplyMovieDetails(QueueJobDto dto, Movie movie)
    {
        dto.Title = QueueCardTitle(movie);
        dto.Backdrop = movie.Backdrop;
    }

    /// <summary>CreateTitle without the " NoMercy" tag, which is for file metadata only.</summary>
    internal static string QueueCardTitle(Movie movie) =>
        $"{movie.Title} ({movie.ReleaseDate.ParseYear()})";

    internal static string QueueCardTitle(Episode episode) =>
        $"{episode.Tv.Title} S{episode.SeasonNumber:00}E{episode.EpisodeNumber:00} {episode.Title}";

    /// <summary>
    /// Puts the library's own title and still onto a maintenance card. A file with
    /// neither an episode nor a movie behind it keeps the folder name the job
    /// carried: a card naming the folder still beats a card naming nothing.
    /// </summary>
    internal static void ApplyMediaDetails(QueueJobDto dto, VideoFile file)
    {
        if (file.Episode is { Tv: not null })
        {
            dto.Title = QueueCardTitle(file.Episode);
            dto.Backdrop = file.Episode.Still;
            return;
        }

        if (file.Movie is not null)
        {
            dto.Title = QueueCardTitle(file.Movie);
            dto.Backdrop = file.Movie.Backdrop;
        }
    }

    /// <summary>
    /// Whether an encode is actually being worked on, which is the line the
    /// dashboard splits "encoding now" from "waiting" on.
    ///
    /// <para>Carrying coordinator state is not that line — a coordinator
    /// stamps itself the moment it has decomposed, and with one encoder
    /// runner a dozen of those can sit behind each other having done
    /// nothing. One job runs every bundle inline on its own row now, so a
    /// runner actually working an encode holds THIS row's reservation for as
    /// long as it runs — there is no separate child row to check.</para>
    /// </summary>
    internal static bool IsEncodeInFlight(DateTime? reservedAt) => reservedAt is not null;

    /// <summary>
    /// The artwork for a queued encode — a movie's backdrop or an episode's still,
    /// the same image the encoder's progress events carry once the job is running,
    /// so the card does not change picture when it starts.
    /// </summary>
    private static string? ResolveArtwork(
        VideoEncodeJob j,
        Dictionary<int, Movie> movieById,
        Dictionary<int, Episode> episodeById
    )
    {
        int intId = j.Id.ToInt();
        if (intId == 0)
            return null;

        if (movieById.TryGetValue(intId, out Movie? movie))
            return movie.Backdrop;

        return episodeById.TryGetValue(intId, out Episode? episode) switch
        {
            true => episode.Still,
            false => null,
        };
    }

    private static string ResolveTitle(
        VideoEncodeJob j,
        Dictionary<int, Movie> movieById,
        Dictionary<int, Episode> episodeById,
        Dictionary<Guid, Track> trackById
    )
    {
        int intId = j.Id.ToInt();
        if (intId != 0)
        {
            if (movieById.TryGetValue(intId, out Movie? movie))
                return QueueCardTitle(movie);

            if (episodeById.TryGetValue(intId, out Episode? episode))
                return QueueCardTitle(episode);
        }

        Guid guidId = j.Id.ToGuid();
        if (guidId != Guid.Empty && trackById.TryGetValue(guidId, out Track? track))
            return track.CreateName();

        return string.Empty;
    }

    [HttpDelete]
    [Route("queue/{id:int}")]
    public async Task<IActionResult> DeleteTask(int id)
    {
        QueueJobModel? job = await queueTaskRepository.DeleteJobAsync(id);

        if (job is null)
            return NotFoundResponse("Job not found");

        // If the job was running, terminate the FFmpeg process(es) tracked for
        // it. Without this the ffmpeg process keeps going after the queue entry
        // is removed — V1 dashboard behavior expects the kill.
        VideoEncodeJob? payload = job.Payload.FromJson<VideoEncodeJob>();
        if (payload is not null && int.TryParse(payload.Id, out int mediaId))
            processRegistry.KillProcesses(mediaId);

        await DeleteSiblingOcrRowsAsync(job);

        return Ok(new StatusResponseDto<string> { Message = "Job removed", Status = "success" });
    }

    /// <summary>
    /// An OCR card stands for every OCR row of its folder: cancel removes the pending ones.
    /// </summary>
    private async Task DeleteSiblingOcrRowsAsync(QueueJobModel removed)
    {
        MaintenanceJob? card = ReadMaintenanceJob(removed);
        if (card is not { Dto.Kind: "subtitles" } || card.HostFolder.Length == 0)
            return;

        foreach (QueueJobModel row in await queueTaskRepository.GetEncoderQueueJobsAsync())
        {
            MaintenanceJob? other = ReadMaintenanceJob(row);
            if (other is not { Dto.Kind: "subtitles" } || other.HostFolder != card.HostFolder)
                continue;

            if (row.ReservedAt is not null)
            {
                Logger.Encoder($"OCR cancel kept running row {row.Id} of {card.HostFolder}");
                continue;
            }

            await queueTaskRepository.DeleteJobAsync(row.Id);
        }
    }

    [HttpPatch]
    [Route("queue/{id:int}")]
    public async Task<IActionResult> UpdateTask(int id, [FromBody] PatchQueueItemDto request)
    {
        bool updated = await queueTaskRepository.UpdateJobPriorityAsync(id, request.Priority);

        if (!updated)
            return NotFoundResponse("Job not found");

        return Ok(
            new StatusResponseDto<string> { Message = "Priority updated", Status = "success" }
        );
    }

    /// <summary>
    /// Stop dispatching new encoder jobs and suspend the FFmpeg processes already running.
    /// </summary>
    [HttpPost]
    [Route("pause-queue")]
    public async Task<IActionResult> PauseEncoderQueue()
    {
        foreach (string queue in EncoderQueueFamily)
            await queueRunner.Pause(queue);

        await SuspendRunningEncodes();
        return Ok(
            new StatusResponseDto<string> { Message = "Encoder queue paused", Status = "success" }
        );
    }

    /// <summary>Resume dispatching jobs from the encoder queue.</summary>
    [HttpPost]
    [Route("resume-queue")]
    public async Task<IActionResult> ResumeEncoderQueue()
    {
        ResumeRunningEncodes();

        foreach (string queue in EncoderQueueFamily)
            await queueRunner.Resume(queue);
        return Ok(
            new StatusResponseDto<string> { Message = "Encoder queue resumed", Status = "success" }
        );
    }

    /// <summary>
    /// Paused state, or false when the check itself cannot answer.
    /// <para>
    /// <see cref="QueueRunner"/> can outlive the host that built it during
    /// shutdown, in which case a call into it throws
    /// <see cref="ObjectDisposedException" />. A read-only status endpoint must
    /// not fail because the queue runner is mid-teardown; "not paused" is the
    /// same answer it already gives for a queue it does not recognise.
    /// </para>
    /// </summary>
    private bool IsQueuePausedOrFalse(string queue)
    {
        try
        {
            return queueRunner.IsPaused(queue);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Every queue an encode occupies, because pausing is a promise about the
    /// machine and not about one table.
    /// <para>Video is one job/one row now — <c>encoder</c> both decomposes and
    /// runs every bundle's ffmpeg inline, so pausing it already reaches the
    /// process. <c>encoder-gpu</c>/<c>encoder-cpu</c> stay listed for the music
    /// encoder, which still runs on its own lane. <c>encoder-task</c> is NOT
    /// listed: it has no worker pool anymore (nothing is ever dispatched to
    /// it), and <see cref="QueueRunner"/> indexes its worker dictionary
    /// directly — passing an unregistered queue name throws
    /// <see cref="KeyNotFoundException"/> rather than no-op'ing.</para>
    /// </summary>
    private static readonly string[] EncoderQueueFamily =
    [
        QueueNames.Encoder,
        QueueNames.EncoderGpu,
        QueueNames.EncoderCpu,
    ];

    /// <summary>
    /// Suspends every ffmpeg the encoder currently has running.
    /// <para>Stopping the workers only stops the NEXT job being reserved. An
    /// encode already inside ffmpeg carried on, and a single file can be an
    /// hour of it — so "paused" meant the machine stayed at full tilt and the
    /// operator watched a task complete two hundred seconds after they asked
    /// for quiet. Pause has to reach the process, which is what the per-task
    /// pause on this controller has always done; this is the same mechanism
    /// applied to everything at once.</para>
    /// <para>Suspended, not killed. The process keeps its place and its partial
    /// output, so resuming continues the encode rather than starting it
    /// again.</para>
    /// </summary>
    private async Task SuspendRunningEncodes()
    {
        List<QueueJobModel> running = await queueTaskRepository.GetRunningEncoderJobsAsync(
            UiLimits.MaximumTasksInList
        );
        processThrottle.SuspendEncodes(
            processRegistry,
            [.. running.Select(job => $"queue row {job.Id} ({job.Queue})")]
        );
    }

    /// <summary>
    /// Wakes what <see cref="SuspendRunningEncodes"/> put to sleep. Runs before
    /// the workers restart so a resumed encode is never racing a newly reserved
    /// one for the same hardware.
    /// </summary>
    private void ResumeRunningEncodes()
    {
        processThrottle.ResumeEncodes(processRegistry);
    }

    /// <summary>Source-of-truth paused state for the encoder queue. The
    /// dashboard reads this on every queue refresh so its pause/resume
    /// toggle reflects the persisted state across server restarts —
    /// previously the UI tracked it in a client-side ref that defaulted to
    /// "running" no matter what the server thought.</summary>
    [HttpGet]
    [Route("queue/status")]
    public async Task<IActionResult> EncoderQueueStatus()
    {
        bool paused = EncoderQueueFamily.All(IsQueuePausedOrFalse);

        // What is actually in the queue, which the listing cannot say. That
        // endpoint returns a bounded sample — a share of each priority band —
        // so a panel counting the cards it was handed announced 38 queued
        // encodes with 1,200 waiting. The depth is a count, it costs one query,
        // and it is the number the operator is reading the panel for.
        EncoderQueueCounts counts = await queueTaskRepository.GetEncoderQueueCountsAsync();

        // An album is one card, so it is one unit of queued work here too —
        // counting its tracks would put the panel's heading and its cards in
        // open disagreement.
        int albums = (await queueTaskRepository.CountQueuedTracksByReleaseAsync()).Count;

        return Ok(
            new DataResponseDto<object>
            {
                Data = new
                {
                    paused,
                    pending = counts.VideoPending + counts.MaintenancePending + albums,
                    running = counts.RunningTotal,
                    video = counts.VideoPending,
                    music = albums,
                    maintenance = counts.MaintenancePending,
                },
            }
        );
    }

    /// <summary>
    /// Estimated completion time for the current encoder queue. Uses each title's
    /// source duration and recent encode speed, with a historical per-item fallback,
    /// then schedules the work across each queue's configured workers. Returns zero
    /// when history is empty (no basis to extrapolate).
    /// </summary>
    [HttpGet]
    [Route("queue/eta")]
    public async Task<IActionResult> EncoderQueueEta()
    {
        List<EncodingHistory> recent = await historyRepository.GetRecentAsync(
            pageSize: 50,
            pageIndex: 0
        );

        List<QueueJobModel> jobs = await queueTaskRepository.GetEncoderQueueJobsAsync();
        int queueDepth = jobs.Count;

        if (recent.Count == 0 || queueDepth == 0)
        {
            return Ok(
                new
                {
                    queueDepth,
                    averageEncodeSeconds = 0.0,
                    estimatedSecondsRemaining = 0.0,
                    basedOnSamples = recent.Count,
                }
            );
        }

        double avgSeconds = recent.Average(h => h.DurationSeconds);
        double[] speeds = [.. recent.Where(h => h.AverageSpeed > 0).Select(h => h.AverageSpeed)];
        double averageSpeed = (speeds.Length > 0) switch
        {
            true => speeds.Average(),
            false => 0,
        };
        List<VideoEncodeJob> videoJobs =
        [
            .. jobs.Select(job => ReadEncodeJob(job.Payload))
                .Where(job => job is not null)
                .Select(job => job!),
        ];
        Dictionary<string, double> durations =
            await queueCardMediaRepository.GetVideoDurationsByInputPathsAsync([
                .. videoJobs.Select(job => job.InputFile).Distinct(),
            ]);

        double etaSeconds = 0;
        foreach (IGrouping<string, QueueJobModel> lane in jobs.GroupBy(job => job.Queue))
        {
            int workerCount = lane.Key switch
            {
                QueueNames.EncoderCpu => runtimeSettings.CpuEncoderWorkers.Value,
                _ => runtimeSettings.EncoderWorkers.Value,
            };
            List<double> itemSeconds = [];
            foreach (QueueJobModel row in lane)
            {
                VideoEncodeJob? video = ReadEncodeJob(row.Payload);
                string inputPath = video?.InputFile.Replace('\\', '/') ?? string.Empty;
                // Unknown title duration (or encode speed) uses the existing per-item average.
                double? duration = durations.TryGetValue(inputPath, out double titleSeconds) switch
                {
                    true => titleSeconds,
                    false => null,
                };
                double seconds = EstimateItemSeconds(duration, averageSpeed, avgSeconds);
                itemSeconds.Add(seconds);
            }

            etaSeconds = Math.Max(etaSeconds, EstimateQueueSeconds(itemSeconds, workerCount));
        }

        return Ok(
            new
            {
                queueDepth,
                averageEncodeSeconds = avgSeconds,
                estimatedSecondsRemaining = etaSeconds,
                basedOnSamples = recent.Count,
            }
        );
    }

    internal static double EstimateItemSeconds(
        double? titleSeconds,
        double averageSpeed,
        double averageEncodeSeconds
    ) =>
        (titleSeconds is > 0 && averageSpeed > 0) switch
        {
            true => titleSeconds.Value / averageSpeed,
            false => averageEncodeSeconds,
        };

    internal static double EstimateQueueSeconds(IReadOnlyList<double> itemSeconds, int workerCount)
    {
        double[] workerSeconds = new double[Math.Max(1, workerCount)];
        foreach (double seconds in itemSeconds)
        {
            int nextWorker = Array.IndexOf(workerSeconds, workerSeconds.Min());
            workerSeconds[nextWorker] += seconds;
        }

        return workerSeconds.Max();
    }

    /// <summary>
    /// Reorder pending items in a named queue to match the supplied ordered list of job IDs.
    /// Running items (ReservedAt != null) are never moved. IDs not found in the queue are
    /// silently ignored. Queue items whose IDs were not supplied are appended after the
    /// reordered block, preserving their relative order.
    /// </summary>
    [HttpPost]
    [Route("reorder")]
    public async Task<IActionResult> ReorderQueue([FromBody] ReorderQueueDto request)
    {
        bool queueExists = await queueTaskRepository.QueueExistsAsync(request.QueueName);

        if (!queueExists)
            return BadRequestResponse($"Queue '{request.QueueName}' does not exist");

        // Load ALL jobs for this queue so we can compute priorities without a second trip.
        List<QueueJobModel> allJobs = await queueTaskRepository.GetJobsForQueueAsync(
            request.QueueName
        );

        // Split into running (reserved) and pending.
        List<QueueJobModel> runningJobs = [.. allJobs.Where(j => j.ReservedAt != null)];
        List<QueueJobModel> pendingJobs = [.. allJobs.Where(j => j.ReservedAt == null)];

        // Build ordered list: requested IDs first (in request order), then the rest.
        HashSet<int> requestedSet = [.. request.OrderedJobIds];

        List<QueueJobModel> reordered =
        [
            .. request
                .OrderedJobIds.Select(id => pendingJobs.FirstOrDefault(j => j.Id == id))
                .Where(j => j is not null)
                .Cast<QueueJobModel>(),
            .. pendingJobs.Where(j => !requestedSet.Contains(j.Id)),
        ];

        // Assign descending priority values so the first item is dispatched first.
        // Start high enough to not collide with running jobs.
        int basePriority = reordered.Count;
        Dictionary<int, int> priorityByJobId = [];
        for (int i = 0; i < reordered.Count; i++)
        {
            reordered[i].Priority = basePriority - i;
            priorityByJobId[reordered[i].Id] = reordered[i].Priority;
        }

        await queueTaskRepository.SetPrioritiesAsync(priorityByJobId);

        // Return the new ordering of ALL jobs for the queue.
        List<QueueJobModel> resultJobs = [.. runningJobs, .. reordered];

        QueueJobDto[] result =
        [
            .. resultJobs.Select(j => new QueueJobDto
            {
                Id = j.Id,
                Priority = j.Priority,
                PayloadId = string.Empty,
                Status = j.ReservedAt switch
                {
                    not null => "running",
                    _ => "pending",
                },
            }),
        ];

        return Ok(new DataResponseDto<QueueJobDto[]> { Data = result });
    }

    [HttpPost]
    [Route("failed/retry")]
    [Route("failed/retry/{id:long?}")]
    public async Task<IActionResult> RetryFailedJobs(long? id = null)
    {
        if (id.HasValue)
        {
            FailedJobModel? failedJob = await queueTaskRepository.FindFailedJobAsync(id.Value);
            if (failedJob is null)
                return NotFoundResponse("Failed job not found");
        }

        queueRunner.Queue.RetryFailedJobs(id);

        string message = id.HasValue switch
        {
            true => "Failed job has been queued for retry",
            false => "All failed jobs have been queued for retry",
        };

        return Ok(new StatusResponseDto<string> { Message = message, Status = "success" });
    }

    [HttpGet]
    [Route("failed")]
    public async Task<IActionResult> GetFailedJobs()
    {
        List<FailedJobModel> failedJobs = await queueTaskRepository.GetFailedJobsAsync();

        return Ok(new DataResponseDto<List<FailedJobModel>> { Data = failedJobs });
    }

    [HttpGet]
    [Route("queue/incomplete")]
    public async Task<IActionResult> IncompleteEncodes()
    {
        List<IncompleteEncode> rows = await incompleteEncodeRepository.GetAllAsync();

        List<IncompleteEncodeDto> dtos =
        [
            .. rows.Select(r => new IncompleteEncodeDto
            {
                Id = r.Id,
                MediaId = r.MediaId,
                Title = r.Title,
                MissingRenditions = r.MissingRenditions.Split(
                    '\n',
                    StringSplitOptions.RemoveEmptyEntries
                ),
                LastError = r.LastError,
                AttemptsMade = r.AttemptsMade,
                LastSeenAt = r.LastSeenAt,
            }),
        ];

        return Ok(new DataResponseDto<List<IncompleteEncodeDto>> { Data = dtos });
    }

    [HttpPost]
    [Route("queue/incomplete/{id:int}/retry")]
    public async Task<IActionResult> RetryIncompleteEncode(int id)
    {
        IncompleteEncode? row = await incompleteEncodeRepository.FindAsync(id);
        if (row is null)
            return NotFoundResponse("Incomplete encode record not found");

        if (!Ulid.TryParse(row.FolderId, out Ulid folderUlid))
            return ConflictResponse("Incomplete encode folder is invalid");

        FolderLibrary? folderLibrary = await incompleteEncodeRepository.FindFolderLibraryAsync(
            folderUlid
        );
        if (folderLibrary is null)
            return ConflictResponse("Incomplete encode folder library was not found");

        int mediaId;
        try
        {
            mediaId = checked((int)row.MediaId);
        }
        catch (OverflowException)
        {
            return ConflictResponse("Incomplete encode media ID is out of range");
        }

        VideoFile? videoFile = await incompleteEncodeRepository.FindVideoFileForMediaAsync(mediaId);
        if (videoFile is null)
            return ConflictResponse("Incomplete encode video file was not found");

        string inputFile =
            videoFile.HostFolder.TrimEnd('/') + "/" + videoFile.Filename.TrimStart('/');

        try
        {
            jobDispatcher.DispatchJob<VideoEncodeJob>(
                folderLibrary.LibraryId,
                folderLibrary.FolderId,
                row.MediaId.ToString(),
                inputFile
            );
        }
        catch (InvalidOperationException)
        {
            return ConflictResponse("Encode queue is not running");
        }

        await incompleteEncodeRepository.RemoveAsync(row);

        return Ok(new StatusResponseDto<string> { Message = "Re-queued", Status = "success" });
    }

    [HttpDelete]
    [Route("queue/incomplete/{id:int}")]
    public async Task<IActionResult> DeleteIncompleteEncode(int id)
    {
        IncompleteEncode? row = await incompleteEncodeRepository.FindAsync(id);
        if (row is null)
            return NotFoundResponse("Incomplete encode record not found");

        await incompleteEncodeRepository.RemoveAsync(row);

        return Ok(
            new StatusResponseDto<string>
            {
                Message = "Incomplete encode record removed",
                Status = "success",
            }
        );
    }

    [HttpDelete]
    [Route("queue/incomplete")]
    public async Task<IActionResult> DeleteAllIncompleteEncodes()
    {
        int removedCount = await incompleteEncodeRepository.RemoveAllAsync();

        return Ok(
            new StatusResponseDto<int>
            {
                Data = removedCount,
                Message = "Incomplete encode records removed",
                Status = "success",
            }
        );
    }
}
