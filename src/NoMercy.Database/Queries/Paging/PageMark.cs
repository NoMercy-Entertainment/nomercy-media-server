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

using System.Buffers.Text;
using System.Text;

namespace NoMercy.Database.Queries.Paging;

/// <summary>The opaque text a place in a list travels as, safe in a link.</summary>
public static class PageMark
{
    public static string Of(string place) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(place));

    /// <summary>The place a mark holds; empty for no mark, or for text that is no mark.</summary>
    public static string PlaceOf(string? mark)
    {
        try
        {
            return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(mark ?? string.Empty));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }
}
