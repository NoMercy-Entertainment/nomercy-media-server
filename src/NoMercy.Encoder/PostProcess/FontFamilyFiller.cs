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

using Newtonsoft.Json.Linq;
using NoMercy.Storage;

namespace NoMercy.Encoder.PostProcess;

/// <summary>
/// Fills the "family" key of fonts.json entries that predate it, from the sibling
/// font files. The one copy of that fill: the manifest served to a client and the
/// repair that rewrites old manifests both call it.
/// </summary>
public static class FontFamilyFiller
{
    public const long MaxManifestBytes = 256 * 1024;
    public const int MaxFontsPerManifest = 256;

    private static readonly HashSet<string> ReadableExtensions = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ".ttf",
        ".otf",
        ".ttc",
        ".otc",
        ".woff",
    };

    public static bool NeedsFamily(JObject entry) =>
        !entry.ContainsKey("family") && entry["file"]?.Type == JTokenType.String;

    /// <summary>
    /// Adds "family" to every entry of <paramref name="manifest"/> that has none and
    /// whose font can be read. An entry whose font is missing, too big or unreadable
    /// stays as it was. A font that throws propagates, unless <paramref name="onFontError"/>
    /// is given: then that entry stays as it was and the rest are still filled.
    /// </summary>
    /// <returns>True when at least one entry changed.</returns>
    public static bool Fill(
        IStorage storage,
        string manifestPath,
        JArray manifest,
        Action<JObject, Exception>? onFontError = null
    )
    {
        string directory = DirectoryOf(manifestPath);
        bool changed = false;
        int inspected = 0;
        foreach (JObject entry in manifest.OfType<JObject>().Where(NeedsFamily))
        {
            if (++inspected > MaxFontsPerManifest)
                break;

            changed |= TryFill(storage, directory, entry, onFontError);
        }

        return changed;
    }

    private static bool TryFill(
        IStorage storage,
        string directory,
        JObject entry,
        Action<JObject, Exception>? onFontError
    )
    {
        try
        {
            return FillFromFont(storage, directory, entry);
        }
        catch (Exception ex) when (onFontError is not null)
        {
            onFontError(entry, ex);
            return false;
        }
    }

    private static bool FillFromFont(IStorage storage, string directory, JObject entry)
    {
        string? fontPath = ResolveSibling(directory, entry["file"]!.Value<string>()!);
        if (fontPath is null || !storage.Exists(fontPath))
            return false;
        if (storage.Size(fontPath) is <= 0 or > FontNameReader.MaxFontFileBytes)
            return false;

        using MemoryStream buffer = new();
        using (Stream stream = storage.OpenRead(fontPath))
            stream.CopyTo(buffer);

        IReadOnlyList<string> names = FontNameReader.ReadNames(buffer.ToArray());
        if (names.Count == 0)
            return false;

        entry["family"] = new JArray(names);
        return true;
    }

    private static string DirectoryOf(string manifestPath)
    {
        int slash = manifestPath.LastIndexOf('/');
        return (slash < 0) switch
        {
            true => "",
            false => manifestPath[..(slash + 1)],
        };
    }

    private static string? ResolveSibling(string directory, string file)
    {
        if (
            file.Length == 0
            || file.StartsWith('/')
            || file.Contains('\\')
            || file.Contains(':')
            || file.Split('/').Any(segment => segment is ".." or "." or "")
            || !ReadableExtensions.Contains(Path.GetExtension(file))
        )
            return null;

        return directory + file;
    }
}
