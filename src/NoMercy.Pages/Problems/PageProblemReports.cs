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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NoMercy.Problems;

namespace NoMercy.Pages.Problems;

/// <summary>One thing an app could not draw: the engine's code, the page, the place on it and what is wrong.</summary>
public sealed record PageProblemReport(string? Code, string? Page, string? Where, string? Message);

/// <summary>Writes what the apps could not draw to the server log, each mistake once per run, for the owner and the maker of a plugin.</summary>
public sealed class PageProblemReports(ILogger<PageProblemReports> logger)
{
    /// <summary>The most reports one call may bring; the rest is left out.</summary>
    public const int MostPerCall = 50;

    /// <summary>The most mistakes one run remembers and writes, so an app in a loop cannot fill the log.</summary>
    public const int MostPerRun = 1000;

    private const int LongestText = 300;

    private const string NoPage = "(not named)";

    private static readonly Dictionary<string, ProblemCode> Codes = new()
    {
        ["unknownComponent"] = ProblemCatalogue.Page.UnknownComponent,
        ["unknownField"] = ProblemCatalogue.Page.UnknownField,
        ["badField"] = ProblemCatalogue.Page.BadField,
        ["badChild"] = ProblemCatalogue.Page.BadChild,
        ["unknownIcon"] = ProblemCatalogue.Page.UnknownIcon,
    };

    private readonly ConcurrentDictionary<PageProblemReport, bool> _written = new();

    public void Write(IReadOnlyList<PageProblemReport> reports)
    {
        foreach (PageProblemReport report in reports.Take(MostPerCall))
            Write(report);
    }

    private void Write(PageProblemReport given)
    {
        if (!Codes.TryGetValue(given.Code ?? string.Empty, out ProblemCode? code))
            return;

        PageProblemReport report = new(
            code.Code,
            PageName(given.Page),
            Clean(given.Where),
            Clean(given.Message)
        );

        if (_written.Count >= MostPerRun || !_written.TryAdd(report, true))
            return;

        logger.LogWarning(
            "{Title} ({Code}) on page {Page} at {Where}: {Message}. {Suggestion}",
            code.Title,
            report.Code,
            report.Page,
            report.Where,
            report.Message,
            code.Suggestion
        );
    }

    /// <summary>The page of a report; an icon belongs to the whole app, so its report names none.</summary>
    private static string PageName(string? page) =>
        Clean(page) switch
        {
            "" => NoPage,
            string name => name,
        };

    /// <summary>A text of an app on one line of the log, cut to a fixed length.</summary>
    private static string Clean(string? text) =>
        string.Concat(
            (text ?? string.Empty).Where(sign => !char.IsControl(sign)).Take(LongestText)
        );
}
