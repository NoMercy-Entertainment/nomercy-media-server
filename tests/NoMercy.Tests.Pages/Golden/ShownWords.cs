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

using System.Reflection;
using Newtonsoft.Json.Linq;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>What a page shows for translation is in its word table: no client has a file of its own to look it up in.</summary>
internal static class ShownWords
{
    public static void AssertInTheTable(Type page, JObject shown)
    {
        IEnumerable<string> missing = KeysIn(shown).Union(LabelsIn(shown)).Except(TableOf(page));

        Assert.True(
            !missing.Any(),
            $"{page.Name} shows words that are not in its table: {string.Join(", ", missing)}"
        );
    }

    private static IEnumerable<string> TableOf(Type page) =>
        page
            .Assembly.GetCustomAttributes<PageWordTableAttribute>()
            .Where(entry => entry.Page == page.FullName)
            .SelectMany(entry =>
                (IReadOnlyList<string>)
                    entry.Table.GetProperty(nameof(IPageWords.PageWords))!.GetValue(null)!
            )
            .Concat(AppWords.Everywhere);

    // A text that is not for translation also carries "translate": false.
    private static IEnumerable<string> KeysIn(JObject shown) =>
        shown
            .Descendants()
            .OfType<JObject>()
            .Where(node => node.Properties().All(field => field.Name is "key" or "values"))
            .Select(node => (string?)node["key"])
            .OfType<string>();

    // A table takes the label of a column or an action as a plain string: it is one of our keys.
    private static IEnumerable<string> LabelsIn(JObject shown) =>
        shown
            .Descendants()
            .OfType<JValue>()
            .Select(value => value.Value)
            .OfType<string>()
            .Intersect(PageTexts.KeysOf(PageTexts.Fallback));
}
