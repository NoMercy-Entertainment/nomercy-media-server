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

public enum ProblemSeverity
{
    Info = 1,
    Warning = 2,
    Error = 3,
    Fatal = 4,
}

/// <summary>One entry of problems.json. Title and suggestion are English text keys, translated at the client.</summary>
public sealed record ProblemCode(
    string Code,
    int Id,
    string Family,
    ProblemSeverity Severity,
    int Status,
    string Title,
    string Suggestion
);
