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

/// <summary>What a person picks to start a rip. The disc itself is probed by the server.</summary>
public sealed record RipChoice(
    string DrivePath,
    int[] TitleIndices,
    Ulid LibraryId,
    Ulid FolderId,
    string? EncodingProfileId,
    bool RawOnly
);

/// <summary>The write paths of the ripper page: the drive tray and the rip job.</summary>
public interface IRipperWrites
{
    WriteResult<string> OpenTray(string drivePath);

    WriteResult<string> CloseTray(string drivePath);

    Task<WriteResult<string>> Rip(RipChoice choice, CancellationToken ct);
}
