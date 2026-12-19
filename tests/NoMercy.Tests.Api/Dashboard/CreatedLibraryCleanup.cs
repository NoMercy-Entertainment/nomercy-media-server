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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>Removes a library the create-library endpoint added to the shared test database, so later tests do not list it.</summary>
internal static class CreatedLibraryCleanup
{
    public static async Task RemoveAsync(string responseBody)
    {
        using JsonDocument doc = JsonDocument.Parse(responseBody);
        Ulid id = Ulid.Parse(doc.RootElement.GetProperty("data").GetProperty("id").GetString()!);

        await using MediaContext context = new();
        await context.LibraryUser.Where(link => link.LibraryId == id).ExecuteDeleteAsync();
        await context.FolderLibrary.Where(link => link.LibraryId == id).ExecuteDeleteAsync();
        await context.Libraries.Where(library => library.Id == id).ExecuteDeleteAsync();
    }
}
