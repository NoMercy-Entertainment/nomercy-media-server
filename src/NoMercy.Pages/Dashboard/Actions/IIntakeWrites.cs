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

/// <summary>What intake is set to: the folder it watches and whether a webhook token exists.</summary>
public sealed record IntakeState(string? DropFolder, bool HasToken);

/// <summary>The intake settings the dashboard reads and writes. The old intake route shares the one implementation.</summary>
public interface IIntakeWrites
{
    Task<IntakeState> State(CancellationToken cancellationToken);

    /// <summary>Sets the drop folder, or clears it for a blank path. Refused unless the folder belongs to an Inbox library.</summary>
    Task<WriteResult<string?>> SetDropFolder(string? path, CancellationToken cancellationToken);

    /// <summary>Issues a new webhook token; the old token stops working.</summary>
    Task<string> IssueToken(CancellationToken cancellationToken);
}
