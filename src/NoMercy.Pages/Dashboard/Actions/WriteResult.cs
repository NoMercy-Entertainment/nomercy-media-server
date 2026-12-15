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

/// <summary>How a shared write ended. The old route and the page each answer it in their own way.</summary>
public enum WriteStatus
{
    Done,
    BadRequest,
    NotFound,
    Conflict,
    Unprocessable,
    Failed,
}

/// <summary>The answer of a write both the old route and the page run: the status, the words and what it made.</summary>
public sealed record WriteResult<T>(
    WriteStatus Status,
    string Message,
    T? Data = default,
    IReadOnlyList<string>? Args = null,
    Exception? Error = null
)
{
    public bool IsDone => Status == WriteStatus.Done;

    public static WriteResult<T> Done(T data, string message, params string[] args) =>
        new(WriteStatus.Done, message, data, args);

    public static WriteResult<T> Refused(WriteStatus status, string message, Exception? error = null) =>
        new(status, message, Error: error);

    /// <summary>The data of a finished write; a refused write throws the problem that has the same status.</summary>
    public T OrThrow()
    {
        if (!IsDone)
            throw new ServerError(CodeOf(Status), Message);

        return Data!;
    }

    private static ProblemCode CodeOf(WriteStatus status) =>
        status switch
        {
            WriteStatus.BadRequest => ProblemCatalogue.Request.Malformed,
            WriteStatus.NotFound => ProblemCatalogue.Content.NotFound,
            WriteStatus.Conflict => ProblemCatalogue.Content.Conflict,
            WriteStatus.Unprocessable => ProblemCatalogue.Request.Invalid,
            _ => ProblemCatalogue.Job.Failed,
        };
}
