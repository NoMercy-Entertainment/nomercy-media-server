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

namespace NoMercy.NmSystem.Information;

public enum ServiceDataMigrationOutcome
{
    NotNeeded,
    Moved,
    Busy,
    Failed,
}

/// <summary>
/// One-time move of a service's data from the LocalSystem profile folder to ProgramData.
/// Copies, verifies, then renames the old folder. It never deletes the old data.
/// On Busy or Failed the caller keeps using the old root, which stays untouched.
/// Runs at boot before storage exists, so it uses System.IO directly like AppFiles.
/// </summary>
public sealed class ServiceDataMigration(Action<string> log)
{
    private static readonly byte[] SqliteHeader = "SQLite format 3\0"u8.ToArray();

    // Replaced by tests to force a copy failure.
    internal Action<string, string> CopyFile { get; init; } =
        (source, destination) => File.Copy(source, destination, false);

    internal Func<DateTime> Now { get; init; } = () => DateTime.Now;

    public ServiceDataMigrationOutcome Run(string oldRoot, string newRoot)
    {
        if (
            !Directory.Exists(oldRoot)
            || AppDataRoot.HasData(newRoot)
            || !AppDataRoot.HasData(oldRoot)
        )
            return ServiceDataMigrationOutcome.NotNeeded;

        log($"Service data move: {oldRoot} -> {newRoot}");

        string oldData = Path.Combine(oldRoot, "data");
        if (Directory.Exists(oldData))
        {
            foreach (string database in Directory.EnumerateFiles(oldData, "*.db"))
            {
                if (IsOpenElsewhere(database))
                {
                    log($"Service data move skipped: {database} is open by another process");
                    return ServiceDataMigrationOutcome.Busy;
                }
            }
        }

        List<string> copied = [];
        List<string> skipped = [];
        try
        {
            Directory.CreateDirectory(newRoot);
            foreach (
                string directory in Directory.EnumerateDirectories(
                    oldRoot,
                    "*",
                    SearchOption.AllDirectories
                )
            )
                Directory.CreateDirectory(
                    Path.Combine(newRoot, Path.GetRelativePath(oldRoot, directory))
                );

            foreach (
                string source in Directory.EnumerateFiles(oldRoot, "*", SearchOption.AllDirectories)
            )
            {
                string destination = Path.Combine(newRoot, Path.GetRelativePath(oldRoot, source));
                if (File.Exists(destination))
                {
                    skipped.Add(source);
                    continue;
                }
                CopyFile(source, destination);
                copied.Add(destination);
            }

            Verify(oldRoot, newRoot, skipped);
            log($"Service data move: copied {copied.Count} files, verified");
        }
        catch (Exception exception)
        {
            log($"Service data move failed, the old folder stays in use: {exception.Message}");
            foreach (string file in copied)
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception cleanup)
                {
                    log($"Service data move cleanup could not remove {file}: {cleanup.Message}");
                }
            }
            return ServiceDataMigrationOutcome.Failed;
        }

        Retire(oldRoot);
        return ServiceDataMigrationOutcome.Moved;
    }

    private static void Verify(string oldRoot, string newRoot, List<string> skipped)
    {
        int expected = 0;
        int found = 0;
        foreach (
            string source in Directory.EnumerateFiles(oldRoot, "*", SearchOption.AllDirectories)
        )
        {
            if (skipped.Contains(source))
                continue;

            expected++;
            string destination = Path.Combine(newRoot, Path.GetRelativePath(oldRoot, source));
            if (!File.Exists(destination))
                throw new IOException($"Missing after copy: {destination}");
            if (new FileInfo(source).Length != new FileInfo(destination).Length)
                throw new IOException($"Size differs after copy: {destination}");
            if (
                source.EndsWith(".db", StringComparison.OrdinalIgnoreCase)
                && !IsSqlite(destination)
            )
                throw new IOException($"Database does not open after copy: {destination}");
            found++;
        }

        if (expected != found)
            throw new IOException($"File count differs: {expected} expected, {found} found");
    }

    private void Retire(string oldRoot)
    {
        string target = $"{oldRoot}.moved-{Now():yyyyMMdd}";
        for (int index = 2; Directory.Exists(target); index++)
            target = $"{oldRoot}.moved-{Now():yyyyMMdd}-{index}";

        try
        {
            Directory.Move(oldRoot, target);
            log($"Service data move: old folder renamed to {target}");
        }
        catch (Exception exception)
        {
            log(
                $"Service data move: the old folder could not be renamed and stays: {exception.Message}"
            );
        }
    }

    private static bool IsOpenElsewhere(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static bool IsSqlite(string path)
    {
        byte[] header = new byte[SqliteHeader.Length];
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return stream.Read(header, 0, header.Length) == header.Length
            && header.AsSpan().SequenceEqual(SqliteHeader);
    }
}
