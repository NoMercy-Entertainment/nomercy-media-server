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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Encoder.PostProcess;
using NoMercy.Storage;
using Serilog.Events;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.MediaProcessing.Files.Fonts;

/// <summary>
/// Rewrites one fonts.json that predates the "family" key, with only that key added.
/// The file is left alone when it needs nothing, is not a manifest, is too big, or
/// changes while this works on it. The write goes to a temp file that replaces the
/// original in one move.
/// </summary>
public static class FontManifestFileRepair
{
    private readonly record struct FileStamp(long Size, DateTimeOffset Modified);

    /// <returns>True when the file was rewritten.</returns>
    public static bool Repair(IStorage storage, string manifestPath)
    {
        if (!storage.Exists(manifestPath))
            return false;

        FileStamp before = Stamp(storage, manifestPath);
        if (before.Size is <= 0 or > FontFamilyFiller.MaxManifestBytes)
            return false;

        JArray? manifest = ReadManifest(storage, manifestPath);
        if (manifest is null || !manifest.OfType<JObject>().Any(FontFamilyFiller.NeedsFamily))
            return false;

        if (!FontFamilyFiller.Fill(storage, manifestPath, manifest, LogSkippedFont))
            return false;

        return ReplaceIfUnchanged(storage, manifestPath, before, manifest);
    }

    private static FileStamp Stamp(IStorage storage, string path) =>
        new(storage.Size(path), storage.LastModified(path));

    private static JArray? ReadManifest(IStorage storage, string manifestPath)
    {
        try
        {
            using StreamReader reader = new(storage.OpenRead(manifestPath), Encoding.UTF8);
            return JToken.Parse(reader.ReadToEnd()) as JArray;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool ReplaceIfUnchanged(
        IStorage storage,
        string manifestPath,
        FileStamp before,
        JArray manifest
    )
    {
        string temporary = $"{manifestPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            storage.Write(
                temporary,
                Encoding.UTF8.GetBytes(manifest.ToString(Formatting.Indented))
            );
            if (Stamp(storage, manifestPath) != before)
                return false;

            storage.Replace(temporary, manifestPath);
            return true;
        }
        finally
        {
            if (storage.Exists(temporary))
                storage.Delete(temporary);
        }
    }

    private static void LogSkippedFont(JObject entry, Exception exception) =>
        Logger.App(
            $"[FontManifestRepair] '{entry["file"]}' left as it was: {exception.Message}",
            LogEventLevel.Warning
        );
}
