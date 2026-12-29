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

using System.Text;

namespace NoMercy.Api.Services.Subtitles;

/// <summary>The index on disk, in the server's cache folder.</summary>
public static class SubtitleIndexFile
{
    // Raise it when the index or the way it is built changes, so old files are built again.
    private const int FormatVersion = 2;

    /// <summary>Null when the file is not an index this server can read.</summary>
    public static SubtitleIndexOrigin? TryReadOrigin(string path)
    {
        try
        {
            using BinaryReader reader = new(File.OpenRead(path), Encoding.UTF8);
            if (reader.ReadInt32() != FormatVersion)
                return null;

            long size = reader.ReadInt64();
            long modifiedTicks = reader.ReadInt64();
            return new(reader.ReadString(), size, modifiedTicks);
        }
        catch (Exception exception) when (exception is IOException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Null when there is no index for the file as it is now.</summary>
    public static SubtitleIndex? TryRead(string path, long size, long modifiedTicks)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            using BinaryReader reader = new(File.OpenRead(path), Encoding.UTF8);
            if (
                reader.ReadInt32() != FormatVersion
                || reader.ReadInt64() != size
                || reader.ReadInt64() != modifiedTicks
            )
                return null;

            _ = reader.ReadString(); // the key, only the sweep needs it
            int codePage = reader.ReadInt32();
            string format = reader.ReadString();
            string header = reader.ReadString();
            int skipped = reader.ReadInt32();
            SubtitleIndexEntry[] events = new SubtitleIndexEntry[reader.ReadInt32()];
            for (int i = 0; i < events.Length; i++)
                events[i] = new(
                    reader.ReadInt32(),
                    reader.ReadInt64(),
                    reader.ReadInt64(),
                    reader.ReadInt64(),
                    reader.ReadInt32(),
                    reader.ReadInt32()
                );

            return new()
            {
                Size = size,
                ModifiedTicks = modifiedTicks,
                CodePage = codePage,
                Format = format,
                Header = header,
                SkippedLines = skipped,
                Events = events,
            };
        }
        catch (Exception exception)
            when (exception is IOException or FormatException or OverflowException)
        {
            return null;
        }
    }

    public static void Write(string path, string key, SubtitleIndex index)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        string partial = $"{path}.{Guid.NewGuid():N}.tmp";
        using (BinaryWriter writer = new(File.Create(partial), Encoding.UTF8))
        {
            writer.Write(FormatVersion);
            writer.Write(index.Size);
            writer.Write(index.ModifiedTicks);
            writer.Write(key);
            writer.Write(index.CodePage);
            writer.Write(index.Format);
            writer.Write(index.Header);
            writer.Write(index.SkippedLines);
            writer.Write(index.Events.Count);
            foreach (SubtitleIndexEntry entry in index.Events)
            {
                writer.Write(entry.Number);
                writer.Write(entry.StartMs);
                writer.Write(entry.EndMs);
                writer.Write(entry.Offset);
                writer.Write(entry.Length);
                writer.Write(entry.DataBytes);
            }
        }

        File.Move(partial, path, overwrite: true);
    }
}
