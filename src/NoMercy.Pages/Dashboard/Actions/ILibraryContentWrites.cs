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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One file to import: its path and the id of the title it matches (0 when it matches none).</summary>
public sealed record ContentFile(string Id, string Path);

/// <summary>The files an operator adds to a library folder by hand; a source driver marks files staged off the library root.</summary>
public sealed record NewContent(
    Ulid LibraryId,
    Ulid FolderId,
    string? SourceDriverId,
    IReadOnlyList<ContentFile> Files
);

/// <summary>The manual add-content write, run by the dashboard and by the old add-files route.</summary>
public interface ILibraryContentWrites
{
    /// <summary>The data is how many files were selected.</summary>
    Task<WriteResult<int>> Add(NewContent content, CancellationToken ct);
}
