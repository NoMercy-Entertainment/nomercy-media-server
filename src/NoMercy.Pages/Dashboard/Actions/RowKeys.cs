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

using NoMercy.Problems;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>Reads the key of a row id and answers the failures every row action shares as one problem each.</summary>
public static class RowKeys
{
    public const string UnknownRow = "Unknown row";

    public const string MissingValue = "This action needs a value";

    public static ServerError NoValue() => new(ProblemCatalogue.Request.Malformed, MissingValue);

    public static string ValueOf(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            return value;

        throw NoValue();
    }

    public static int IntValueOf(string? value)
    {
        if (int.TryParse(ValueOf(value), out int number))
            return number;

        throw NoValue();
    }

    public static Guid GuidOf(string key)
    {
        if (Guid.TryParse(key, out Guid id))
            return id;

        throw new ServerError(ProblemCatalogue.Request.Invalid, UnknownRow);
    }

    public static Ulid UlidOf(string key)
    {
        if (Ulid.TryParse(key, out Ulid id))
            return id;

        throw new ServerError(ProblemCatalogue.Request.Invalid, UnknownRow);
    }

    public static int IntOf(string key)
    {
        if (int.TryParse(key, out int id))
            return id;

        throw new ServerError(ProblemCatalogue.Request.Invalid, UnknownRow);
    }

    /// <summary>Throws the not-found problem when the write found no such row.</summary>
    public static void Found(bool found, string what)
    {
        if (!found)
            throw new ServerError(ProblemCatalogue.Content.NotFound, what);
    }
}
