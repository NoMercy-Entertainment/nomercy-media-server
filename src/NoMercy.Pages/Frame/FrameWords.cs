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

using NoMercy.Pages.Texts;
using NoMercy.Rune;

namespace NoMercy.Pages.Frame;

/// <summary>The menus bring their words, as a page does.</summary>
public static class FrameWords
{
    /// <summary>The frame with the texts of its menus in the viewer's language.</summary>
    public static FrameAnswer WithWords(this FrameAnswer frame, IPageTexts texts, string language)
    {
        Dictionary<string, string> found = KeysOf(frame)
            .Concat(AppWords.Everywhere)
            .Distinct()
            .SelectMany(key => texts.TextsOf(key, language))
            .DistinctBy(word => word.Key)
            .ToDictionary(word => word.Key, word => word.Value);

        return frame with
        {
            Words = new() { Language = language, Texts = found },
        };
    }

    private static IEnumerable<string> KeysOf(FrameAnswer frame) =>
        frame
            .Sections.SelectMany(section =>
                section.Entries.Select(entry => entry.Title).Append(section.Title)
            )
            .OfType<Text>()
            .Where(title => title.Translate)
            .Select(title => title.Key);
}
