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

using NoMercy.Database.Models.TvShows;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What the special form changes. A null member keeps the stored value.</summary>
public sealed record SpecialEdit(
    string? Title,
    string? Overview,
    string? Poster,
    string? Backdrop,
    string? Logo
);

/// <summary>One title of a special's playlist: a movie or an episode, at a play position.</summary>
public sealed record SpecialItemChange(string MediaType, int MediaId, int Order);

/// <summary>The writes of the specials table, with the code the old specials routes use.</summary>
public interface ISpecialWrites
{
    /// <summary>Saves the form; the answer carries the title of the special.</summary>
    Task<WriteResult<string>> Update(Ulid specialId, SpecialEdit edit, CancellationToken ct);

    /// <summary>Replaces the whole playlist of a special.</summary>
    Task<WriteResult<bool>> ReplaceItems(
        Ulid specialId,
        IReadOnlyList<SpecialItemChange> items,
        CancellationToken ct
    );

    /// <summary>False when no such special exists.</summary>
    Task<bool> Delete(Ulid specialId, CancellationToken ct);

    /// <summary>False when no such special exists.</summary>
    Task<bool> Rescan(Ulid specialId, CancellationToken ct);

    /// <summary>False when no such special exists.</summary>
    Task<bool> SetOrder(Ulid specialId, int order, CancellationToken ct);

    /// <summary>Makes a new special that the user owns.</summary>
    Task<WriteResult<Special>> Create(Guid userId, CancellationToken ct);
}
