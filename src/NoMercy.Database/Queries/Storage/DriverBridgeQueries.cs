// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Storage;

public static class DriverBridgeQueries
{
    public static async Task<List<(string FolderId, string DriverId)>> SelfFoldersAsync(
        DbConnection connection
    )
    {
        List<(string FolderId, string DriverId)> selfFolders = [];

        await using (DbCommand cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, DriverId FROM Folders WHERE Id = DriverId";
            await using DbDataReader reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                string folderId = reader.GetString(0);
                string driverId = reader.GetString(1);
                selfFolders.Add((folderId, driverId));
            }
        }
        return selfFolders;
    }

    public static async Task<object?> LocalConfigAsync(DbCommand command)
    {
        command.CommandText = "SELECT Config FROM Drivers WHERE Id = @id AND Type = 'local'";
        return await command.ExecuteScalarAsync();
    }

    public static async Task<DbDataReader> LocalDriversAsync(DbCommand cmd)
    {
        cmd.CommandText = "SELECT Id, Config FROM Drivers WHERE Type = 'local'";
        return await cmd.ExecuteReaderAsync();
    }

    public static void PrepareInsert(DbCommand command)
    {
        command.CommandText =
            "INSERT OR IGNORE INTO Drivers (Id, Name, Type, Config, CreatedAt, UpdatedAt) "
            + "VALUES (@id, @name, @type, @config, @now, @now)";
    }

    public static void PrepareReassign(DbCommand command)
    {
        command.CommandText =
            "UPDATE Folders SET DriverId = @driverId, Path = @path WHERE Id = @folderId";
    }

    public static void PrepareDelete(DbCommand command)
    {
        command.CommandText = "DELETE FROM Drivers WHERE Id = @id";
    }
}
