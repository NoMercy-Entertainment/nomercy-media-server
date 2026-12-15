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

using NoMercy.OpticalMedia.Sources;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One title on a disc, as the cheap probe lists it. The duration is in seconds.</summary>
public sealed record DiscTitleRow(string DrivePath, int Index, string Name, double DurationSeconds, bool IsMainFeature);

/// <summary>One metadata match for a disc, best first.</summary>
public sealed record DiscCandidateRow(string DrivePath, string StableId, string? MediaType, string Title, int? Year, double Confidence);

/// <summary>What a full probe of one title found.</summary>
public sealed record DiscTitleDetail(
    int Index,
    string Name,
    double DurationSeconds,
    int VideoStreams,
    int AudioStreams,
    int Subtitles,
    int Chapters,
    long EstimatedSizeBytes,
    bool IsMainFeature
);

/// <summary>A live session of a disc title. The playlist is the address a player opens.</summary>
public sealed record DiscPlayback(string SessionId, string PlaylistUrl, string QualityId, string QualityLabel);

/// <summary>The disc reads and the live play of the ripper page, kept apart from the rip write.</summary>
public interface IRipperDiscs
{
    Task<IReadOnlyList<DiscTitleRow>> Titles(CancellationToken ct);

    Task<IReadOnlyList<DiscCandidateRow>> Candidates(CancellationToken ct);

    Task<WriteResult<DiscTitleDetail>> Title(string drivePath, int titleIndex, CancellationToken ct);

    /// <summary>A refused session start (too many sessions, no stream) comes back as <see cref="WriteStatus.Failed"/>.</summary>
    Task<WriteResult<DiscPlayback>> Play(
        string drivePath,
        string playlistId,
        string userId,
        AudioTrackSelection[] audioTracks,
        CancellationToken ct
    );

    Task<WriteResult<string>> Stop(string drivePath);
}
