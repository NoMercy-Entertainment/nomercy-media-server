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

using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Rune;

namespace NoMercy.Pages.Texts;

/// <summary>
/// The words of every page, one list per language in this folder. A page sends its keys with the texts
/// from here, so a new or changed word needs no release of an app.
/// </summary>
public sealed class PageTexts : IPageTexts
{
    /// <summary>The language of a viewer whose own language has no list.</summary>
    public const string Fallback = "en";

    // "time.*": every word below "time.".
    private const string Family = ".*";
    private const string ListSuffix = ".json";

    private static readonly string[] Counts = ["_zero", "_one", "_two", "_few", "_many", "_other"];

    private static readonly Assembly Home = typeof(PageTexts).Assembly;

    private static readonly FrozenDictionary<string, FrozenDictionary<string, string>> Lists =
        Home.GetManifestResourceNames()
            .Where(name => name.StartsWith(ListPrefix, StringComparison.Ordinal))
            .ToFrozenDictionary(name => name[ListPrefix.Length..^ListSuffix.Length], Read);

    private static string ListPrefix => $"{typeof(PageTexts).Namespace}.";

    /// <summary>The languages the server has the words of its pages in.</summary>
    public static IReadOnlyCollection<string> Languages => Lists.Keys;

    /// <inheritdoc />
    public string? TextOf(string key, string language) => ListOf(language).GetValueOrDefault(key);

    /// <summary>Every key the list of this language has a text for.</summary>
    public static IReadOnlyCollection<string> KeysOf(string language) => ListOf(language).Keys;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> TextsOf(string key, string language)
    {
        FrozenDictionary<string, string> list = ListOf(language);

        if (key.EndsWith(Family, StringComparison.Ordinal))
            return Below(list, key[..^1]);

        return Counts
            .Select(count => key + count)
            .Prepend(key)
            .Where(list.ContainsKey)
            .ToDictionary(form => form, form => list[form]);
    }

    private static Dictionary<string, string> Below(
        FrozenDictionary<string, string> list,
        string family
    ) =>
        list.Where(word => word.Key.StartsWith(family, StringComparison.Ordinal))
            .ToDictionary(word => word.Key, word => word.Value);

    private static FrozenDictionary<string, string> ListOf(string language) =>
        Lists.GetValueOrDefault(language) ?? Lists[Fallback];

    private static FrozenDictionary<string, string> Read(string resource)
    {
        using Stream stream = Home.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException(
                $"The word list {resource} is not in the build."
            );
        using StreamReader reader = new(stream);
        using JsonTextReader json = new(reader);

        // The file is nested by group; the path of a text is its key: "music.favorite_albums".
        return JObject
            .Load(json)
            .Descendants()
            .OfType<JValue>()
            .ToFrozenDictionary(
                text => text.Path,
                text => text.ToString(CultureInfo.InvariantCulture),
                StringComparer.Ordinal
            );
    }
}
