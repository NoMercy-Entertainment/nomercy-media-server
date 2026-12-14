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

public enum PluginWriteStatus
{
    Done,
    NotFound,
    Invalid,
    Conflict,
    Forbidden,
    Unavailable,
}

/// <summary>
/// What a plugin write answered. The old route turns it into the status it always sent;
/// a page turns it into a problem with <see cref="Ensure"/>.
/// </summary>
public record PluginWrite(PluginWriteStatus Status, string Message)
{
    public bool IsDone => Status == PluginWriteStatus.Done;

    public static PluginWrite Done(string message) => new(PluginWriteStatus.Done, message);

    public static PluginWrite NotFound(string message) => new(PluginWriteStatus.NotFound, message);

    public static PluginWrite Invalid(string message) => new(PluginWriteStatus.Invalid, message);

    public static PluginWrite Conflict(string message) => new(PluginWriteStatus.Conflict, message);

    public static PluginWrite Forbidden(string message) => new(PluginWriteStatus.Forbidden, message);

    public static PluginWrite Unavailable(string message) =>
        new(PluginWriteStatus.Unavailable, message);

    /// <summary>Throws the problem that matches a refusal; a done write passes.</summary>
    public void Ensure()
    {
        if (!IsDone)
            throw new ServerError(Problem(Status), Message);
    }

    private static ProblemCode Problem(PluginWriteStatus status) =>
        status switch
        {
            PluginWriteStatus.NotFound => ProblemCatalogue.Content.NotFound,
            PluginWriteStatus.Conflict => ProblemCatalogue.Content.Conflict,
            PluginWriteStatus.Forbidden => ProblemCatalogue.Auth.Forbidden,
            PluginWriteStatus.Unavailable => ProblemCatalogue.Server.Unavailable,
            _ => ProblemCatalogue.Request.Invalid,
        };
}

/// <summary>A write that also hands back a value when it is done.</summary>
public sealed record PluginWrite<T>(PluginWriteStatus Status, string Message, T? Value)
    : PluginWrite(Status, Message);
