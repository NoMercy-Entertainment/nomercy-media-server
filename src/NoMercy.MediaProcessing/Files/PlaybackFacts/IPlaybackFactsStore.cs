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

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>The rows that hold the playback facts of the library files.</summary>
public interface IPlaybackFactsStore
{
    /// <returns>Every file with a missing fact, the last changed first.</returns>
    Task<List<UnprobedFile>> ListUnprobedAsync(CancellationToken ct);

    /// <returns>Each music track whose file has no row for its facts yet.</returns>
    Task<List<Guid>> ListTracksWithoutRowAsync(CancellationToken ct);

    Task LinkTracksAsync(IReadOnlyList<Guid> trackIds, CancellationToken ct);

    /// <returns>Null when the file is gone, or stands in no library folder.</returns>
    Task<PlaybackFactsFile?> FindAsync(Ulid metadataId, CancellationToken ct);

    /// <returns>False when a scan changed the row after <paramref name="file"/> was read; nothing is saved then.</returns>
    Task<bool> SaveAsync(PlaybackFactsFile file, ProbedFacts facts, CancellationToken ct);
}
