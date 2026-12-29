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

namespace NoMercy.Api.Services.Subtitles;

/// <summary>What the server knows of one script after reading it once.</summary>
public sealed record SubtitleIndex
{
    public required long Size { get; init; }

    public required long ModifiedTicks { get; init; }

    public required int CodePage { get; init; }

    public required string Format { get; init; }

    public required string Header { get; init; }

    public required int SkippedLines { get; init; }

    public required IReadOnlyList<SubtitleIndexEntry> Events { get; init; }

    public string Version => $"{Size:x}-{ModifiedTicks:x}";

    public long DurationMs => Events.Count == 0 ? 0 : Events.Max(entry => entry.EndMs);
}
