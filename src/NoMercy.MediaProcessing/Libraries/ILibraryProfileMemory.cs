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

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>
/// The encoder profiles the user last picked for a library type, kept on the
/// server so every client and every later session starts from that choice.
/// </summary>
public interface ILibraryProfileMemory
{
    Task<IReadOnlyList<Ulid>> RecalledAsync(string libraryType, CancellationToken ct);

    Task RememberAsync(string libraryType, IReadOnlyList<Ulid> presetIds, CancellationToken ct);
}
