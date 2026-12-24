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

namespace NoMercy.Database.Queries.People;

/// <summary>One thing a person did for one movie or show: a part they played, or a job they had.</summary>
public sealed record PersonCredit
{
    public required string CreditId { get; init; }
    public required string Kind { get; init; }
    public required int TitleId { get; init; }
    public required string Title { get; init; }
    public required bool IsActing { get; init; }
    public bool IsAdult { get; init; }

    /// <summary>The character they played, or the job they had.</summary>
    public string? Role { get; init; }

    public DateTime? Released { get; init; }
    public int Episodes { get; init; }
    public string? Poster { get; init; }

    public string? Backdrop { get; init; }

    /// <summary>How well known the title is; the page puts the highest first in "known for".</summary>
    public double Fame { get; init; }
}
