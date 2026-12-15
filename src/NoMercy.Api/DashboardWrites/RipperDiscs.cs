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

using NoMercy.Encoder.LiveTranscode;
using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.OpticalMedia.Live;
using NoMercy.OpticalMedia.Metadata;
using NoMercy.OpticalMedia.Sources;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The disc reads and the live play of the ripper page; the old optical route plays and stops through it too.</summary>
public sealed class RipperDiscs(
    IDriveMonitor driveMonitor,
    DiscSourceFactory discSourceFactory,
    DiscIdentificationService identificationService,
    ILiveDiscSession liveDiscSession,
    ILiveStreamingService liveStreamingService,
    ISessionManager sessionManager,
    IDiscSessionRegistry discSessionRegistry
) : IRipperDiscs
{
    public const string NoPlaylist = "playlistId must be a non-negative integer title index";
    public const string TooManySessions = "Maximum concurrent live sessions reached";

    public async Task<IReadOnlyList<DiscTitleRow>> Titles(CancellationToken ct)
    {
        List<DiscTitleRow> rows = [];
        foreach (DiscDrive drive in Loaded())
        {
            DiscInfo? info = await Probe(drive, ct);
            rows.AddRange(
                (info?.Titles ?? []).Select(title => new DiscTitleRow(
                    NameOf(drive),
                    title.Index,
                    title.Name ?? $"Title {title.Index}",
                    title.Duration.TotalSeconds,
                    title.IsMainFeature
                ))
            );
        }

        return rows;
    }

    public async Task<IReadOnlyList<DiscCandidateRow>> Candidates(CancellationToken ct)
    {
        List<DiscCandidateRow> rows = [];
        foreach (DiscDrive drive in Loaded())
        {
            DiscInfo? info = await Probe(drive, ct);
            if (info is null)
                continue;

            DiscIdentification identification = await identificationService.IdentifyAsync(info, ct);
            rows.AddRange(
                identification.Candidates.Take(5).Select(candidate => new DiscCandidateRow(
                    NameOf(drive),
                    candidate.StableId,
                    candidate.Type?.ToString().ToLowerInvariant(),
                    candidate.Title,
                    candidate.Year,
                    candidate.Confidence
                ))
            );
        }

        return rows;
    }

    public async Task<WriteResult<DiscTitleDetail>> Title(string drivePath, int titleIndex, CancellationToken ct)
    {
        if (titleIndex < 0)
            return WriteResult<DiscTitleDetail>.Refused(WriteStatus.BadRequest, "titleIndex must be a non-negative integer");

        DiscDrive? drive = FindDrive(drivePath);
        IDiscSource? source = drive switch
        {
            { HasDisc: true } => discSourceFactory.CreateFor(drive.DiscType),
            _ => null,
        };
        if (drive is null || source is null)
            return WriteResult<DiscTitleDetail>.Refused(WriteStatus.NotFound, $"No disc loaded in {drivePath}");

        DiscTitle title = await source.ProbeTitleAsync(drive, titleIndex, ct);

        return WriteResult<DiscTitleDetail>.Done(DetailOf(title), "Title probed");
    }

    public async Task<WriteResult<DiscPlayback>> Play(
        string drivePath,
        string playlistId,
        string userId,
        AudioTrackSelection[] audioTracks,
        CancellationToken ct
    )
    {
        if (!int.TryParse(playlistId, out int titleIndex) || titleIndex < 0)
            return WriteResult<DiscPlayback>.Refused(WriteStatus.BadRequest, NoPlaylist);

        DiscDrive? drive = FindDrive(drivePath);
        if (drive is null)
            return WriteResult<DiscPlayback>.Refused(WriteStatus.NotFound, $"No optical drive found at {drivePath}");

        if (!drive.HasDisc)
            return WriteResult<DiscPlayback>.Refused(WriteStatus.BadRequest, $"No disc loaded in drive {drivePath}");

        if (!sessionManager.CanStartSession(userId))
            return WriteResult<DiscPlayback>.Refused(WriteStatus.Failed, TooManySessions);

        return await Start(drive, titleIndex, userId, audioTracks, ct);
    }

    public async Task<WriteResult<string>> Stop(string drivePath)
    {
        string normalised = drivePath.TrimEnd(Path.DirectorySeparatorChar);
        if (!discSessionRegistry.TryGet(normalised, out string sessionId))
            return WriteResult<string>.Refused(WriteStatus.NotFound, $"No active live session for drive {drivePath}");

        await liveStreamingService.RemoveAsync(sessionId);
        sessionManager.RemoveSession(sessionId);
        discSessionRegistry.Remove(normalised);

        return WriteResult<string>.Done(sessionId, "Playback stopped");
    }

    private async Task<WriteResult<DiscPlayback>> Start(
        DiscDrive drive,
        int titleIndex,
        string userId,
        AudioTrackSelection[] audioTracks,
        CancellationToken ct
    )
    {
        ILiveSession session;
        try
        {
            session = await liveDiscSession.StartAsync(drive, titleIndex, TimeSpan.Zero, null, audioTracks, ct);
        }
        catch (InvalidOperationException ex)
        {
            return WriteResult<DiscPlayback>.Refused(WriteStatus.Failed, ex.Message);
        }

        sessionManager.RegisterSession(session, userId);
        discSessionRegistry.Register(NameOf(drive), session.SessionId);
        bool master =
            liveStreamingService.TryGetRuntime(session.SessionId, out LiveRuntimeSession runtime)
            && runtime.AudioRenditions.Count > 0;
        string playlist = master switch { true => "master.m3u8", false => "playlist.m3u8" };
        LiveQuality quality = session.CurrentQuality;

        return WriteResult<DiscPlayback>.Done(
            new(session.SessionId, $"/api/v1/streaming/live/sessions/{session.SessionId}/{playlist}", quality.Id, quality.Label),
            "Playback started"
        );
    }

    private static DiscTitleDetail DetailOf(DiscTitle title) =>
        new(
            title.Index,
            title.Name ?? $"Title {title.Index}",
            title.Duration.TotalSeconds,
            title.VideoStreams.Length,
            title.AudioStreams.Length,
            title.Subtitles.Length,
            title.Chapters.Length,
            title.EstimatedSizeBytes,
            title.IsMainFeature
        );

    private async Task<DiscInfo?> Probe(DiscDrive drive, CancellationToken ct)
    {
        IDiscSource? source = discSourceFactory.CreateFor(drive.DiscType);

        return source switch
        {
            null => null,
            _ => await source.ProbeAsync(drive, ct),
        };
    }

    private IEnumerable<DiscDrive> Loaded() =>
        driveMonitor.GetDrives().Where(drive => drive.HasDisc && drive.DiscType != OpticalDiscType.None);

    private static string NameOf(DiscDrive drive) => drive.Path.TrimEnd(Path.DirectorySeparatorChar);

    private DiscDrive? FindDrive(string drivePath) =>
        driveMonitor
            .GetDrives()
            .FirstOrDefault(drive => NameOf(drive).Equals(drivePath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase));
}
