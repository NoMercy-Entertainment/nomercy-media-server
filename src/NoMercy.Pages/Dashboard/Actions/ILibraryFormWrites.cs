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

using NoMercy.Database.Models.Libraries;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One folder a library reads: the path on a driver.</summary>
public sealed record NewFolder(string Path, Ulid DriverId);

/// <summary>What the create form of a library holds. A blank title and a blank type take the defaults.</summary>
public sealed record NewLibrary(
    string? Title,
    string? Type,
    IReadOnlyList<NewFolder> Folders,
    IReadOnlyList<Guid> Access
);

/// <summary>The form writes of the libraries page, with the code the old libraries routes use.</summary>
public interface ILibraryFormWrites
{
    Task<WriteResult<Library>> Create(NewLibrary library, Guid userId, CancellationToken ct);

    Task<WriteResult<FolderLibrary>> AddFolder(Ulid libraryId, NewFolder folder, CancellationToken ct);

    Task<WriteResult<string>> RemoveFolder(Ulid libraryId, Ulid folderId, CancellationToken ct);

    /// <summary>Moves the files of one item to a folder of another library.</summary>
    Task<WriteResult<string>> Move(int itemId, Ulid folderId, CancellationToken ct);
}
