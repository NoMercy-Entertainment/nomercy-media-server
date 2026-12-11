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

namespace NoMercy.Problems;

/// <summary>The one failure new code throws; the page, endpoint and realtime filters answer it as a problem.</summary>
public sealed class ServerError(
    ProblemCode code,
    string? detail = null,
    IReadOnlyDictionary<string, string>? context = null
) : Exception(detail ?? code.Title)
{
    public ProblemCode Code { get; } = code;

    public string? Detail { get; } = detail;

    public IReadOnlyDictionary<string, string> Context { get; } =
        context ?? new Dictionary<string, string>();
}
