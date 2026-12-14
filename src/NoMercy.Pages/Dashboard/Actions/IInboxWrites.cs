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

/// <summary>Where an inbox item goes and which title it is: what the old assign route takes.</summary>
public sealed record InboxAssignment(
    string Type,
    CandidateMatch Match,
    Ulid LibraryId,
    Ulid FolderId,
    Ulid ProfileId
);

/// <summary>The writes of the inbox table, with the code the old inbox routes use.</summary>
public interface IInboxWrites
{
    /// <summary>False when no such item exists.</summary>
    Task<bool> Dismiss(Ulid itemId, CancellationToken ct);

    Task<WriteResult<InboxItem>> Assign(Ulid itemId, InboxAssignment assignment, CancellationToken ct);

    /// <summary>
    /// Assigns the item to a library with the title the scan chose and the first folder of the library.
    /// </summary>
    Task<WriteResult<InboxItem>> AssignToLibrary(Ulid itemId, Ulid libraryId, CancellationToken ct);
}
