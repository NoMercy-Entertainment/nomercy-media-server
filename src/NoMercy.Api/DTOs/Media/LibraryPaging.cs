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

namespace NoMercy.Api.DTOs.Media;

/// <summary>
/// One page while every title fits, letter pages as soon as it does not; every
/// library link and pagination field is decided here so they never disagree.
/// </summary>
public static class LibraryPaging
{
    public const string LetterPagination = "letter";
    public const string AutoPagination = "auto";

    public static bool PaginatesByLetter(int titleCount) =>
        titleCount > RuntimeServerSettings.Current.TitlesPerPage;

    public static string PaginationFor(int titleCount) =>
        PaginatesByLetter(titleCount) switch
        {
            true => LetterPagination,
            false => AutoPagination,
        };

    public static Uri LinkFor(Ulid libraryId, int titleCount) =>
        PaginatesByLetter(titleCount) switch
        {
            true => new($"/libraries/{libraryId}/letter/A", UriKind.Relative),
            false => new($"/libraries/{libraryId}", UriKind.Relative),
        };
}
