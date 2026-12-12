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

using NoMercy.NmSystem.Configuration;

namespace NoMercy.Pages.Media.Libraries;

/// <summary>Where a library row's see-all link opens: the library, or its letter pages once it outgrows one page.</summary>
internal static class LibraryLinks
{
    public static string MoreLink(Ulid libraryId, int titles, bool letterPages = true) =>
        (letterPages && titles > RuntimeServerSettings.Current.TitlesPerPage) switch
        {
            true => $"/libraries/{libraryId}/letter/A",
            false => $"/libraries/{libraryId}",
        };
}
