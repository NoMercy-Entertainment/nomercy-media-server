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

using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Storage;
using NoMercy.Storage.Validation;

namespace NoMercy.Data.Repositories;

public interface ILibraryFolderGuard
{
    /// <summary>
    /// Says whether <paramref name="path"/> on the given driver may be a library folder.
    /// Only local drivers are judged; other drivers keep their own root rules.
    /// </summary>
    Task<LibraryFolderVerdict> CheckAsync(Ulid driverId, string path);
}

public sealed class LibraryFolderGuard(DriverQueries driverQueries) : ILibraryFolderGuard
{
    private const string LocalDriverType = "local";

    public async Task<LibraryFolderVerdict> CheckAsync(Ulid driverId, string path)
    {
        Driver? driver = await driverQueries.ByIdWithFolders(driverId);
        bool isLocal =
            driverId == Driver.SystemLocalDriverId
            || string.Equals(driver?.Type, LocalDriverType, StringComparison.OrdinalIgnoreCase);

        return isLocal switch
        {
            true => LibraryFolderRules.Evaluate(path),
            false => LibraryFolderVerdict.Ok,
        };
    }
}
