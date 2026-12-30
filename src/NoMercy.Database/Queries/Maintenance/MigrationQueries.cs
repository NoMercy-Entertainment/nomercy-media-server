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

namespace NoMercy.Database.Queries.Maintenance;

public static class MigrationQueries
{
    public static bool ClearLock(DbConnection connection)
    {
        using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsLock'";
        if (Convert.ToInt64(command.ExecuteScalar()) == 0)
            return false;

        command.CommandText = "DELETE FROM \"__EFMigrationsLock\"";
        return command.ExecuteNonQuery() > 0;
    }

    public static bool HasHistory(DbConnection connection)
    {
        using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory'";
        return Convert.ToInt64(command.ExecuteScalar()) > 0;
    }

    public static void ReadTables(DbConnection connection, HashSet<string> tables)
    {
        using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
        using DbDataReader reader = command.ExecuteReader();
        while (reader.Read())
            tables.Add(reader.GetString(0));
    }

    public static bool ObjectExists(DbConnection connection, string type, string name)
    {
        using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = @type AND name = @name";
        DbParameter typeParameter = command.CreateParameter();
        typeParameter.ParameterName = "@type";
        typeParameter.Value = type;
        command.Parameters.Add(typeParameter);
        DbParameter nameParameter = command.CreateParameter();
        nameParameter.ParameterName = "@name";
        nameParameter.Value = name;
        command.Parameters.Add(nameParameter);
        return Convert.ToInt64(command.ExecuteScalar()) > 0;
    }

    public static void Configure(DbContext context)
    {
        context.Database.ExecuteSqlRaw("PRAGMA journal_mode = WAL;");
        context.Database.ExecuteSqlRaw("PRAGMA encoding = 'UTF-8'");
    }

    public static void Unstamp(DbContext context, string migrationId)
    {
        context.Database.ExecuteSqlRaw(
            "DELETE FROM __EFMigrationsHistory WHERE MigrationId = {0}",
            migrationId
        );
    }

    public static void Stamp(DbContext context, string migrationId)
    {
        context.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS __EFMigrationsHistory (MigrationId TEXT NOT NULL CONSTRAINT PK___EFMigrationsHistory PRIMARY KEY, ProductVersion TEXT NOT NULL)"
        );
        string version = context.GetType().Assembly.GetName().Version?.ToString() ?? "1.0.0";
        context.Database.ExecuteSqlRaw(
            "INSERT OR IGNORE INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ({0}, {1})",
            [migrationId, version]
        );
    }

    public static DbDataReader TableInfo(DbCommand command, string name)
    {
        command.CommandText = $"PRAGMA table_info(\"{name.Replace("\"", "\"\"")}\")";
        return command.ExecuteReader();
    }

    public static DbDataReader IndexInfo(DbCommand command, string name)
    {
        command.CommandText = $"PRAGMA index_info(\"{name.Replace("\"", "\"\"")}\")";
        return command.ExecuteReader();
    }

    public static DbDataReader IndexList(DbCommand command, string name)
    {
        command.CommandText = $"PRAGMA index_list(\"{name.Replace("\"", "\"\"")}\")";
        return command.ExecuteReader();
    }
}
