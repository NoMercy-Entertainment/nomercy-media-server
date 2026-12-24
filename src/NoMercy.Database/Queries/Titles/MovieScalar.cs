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

using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The facts of a movie that one row can hold: its file lengths travel as one joined text.</summary>
internal class MovieScalar
{
    public const char Divider = '|';

    private const int SecondsPerMinute = 60;

    public int Id { get; init; }
    public DateTime? Date { get; init; }
    public int? StoredMinutes { get; init; }
    public double? Vote { get; init; }
    public string? Imdb { get; init; }
    public int FileCount { get; init; }
    public string? Durations { get; init; }
    public bool Watched { get; init; }
    public bool Favorite { get; init; }
    public string? Rating { get; init; }

    // A joined empty text cannot tell no file from one file without a length, so the count says.
    protected List<string?> Files =>
        FileCount switch
        {
            0 => [],
            _ => [.. (Durations ?? "").Split(Divider)],
        };

    // One file averages its length; with none the stored length stands.
    public virtual TitleHeadFacts ToFacts() =>
        new()
        {
            Year = Date.ParseYear(),
            DurationSeconds = Files.Count switch
            {
                0 => (StoredMinutes ?? 0) * SecondsPerMinute,
                _ => (int)Files.Average(duration => duration.ToSeconds()),
            },
            VoteAverage = Vote ?? 0,
            ImdbId = Imdb,
            Watched = Watched,
            Favorite = Favorite,
            Certification = Rating,
        };
}
