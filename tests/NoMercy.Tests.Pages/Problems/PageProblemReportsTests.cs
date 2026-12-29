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

using Microsoft.Extensions.Logging;
using NoMercy.Pages.Problems;
using Xunit;

namespace NoMercy.Tests.Pages.Problems;

[Trait("Category", "Unit")]
public sealed class PageProblemReportsTests
{
    private sealed class Lines : ILogger<PageProblemReports>
    {
        public List<string> Written { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Written.Add($"{logLevel}: {formatter(state, exception)}");
    }

    private readonly Lines _lines = new();

    private void Report(params PageProblemReport[] reports) =>
        new PageProblemReports(_lines).Write(reports);

    [Theory]
    [InlineData("unknownComponent", "server:page/unknown-component")]
    [InlineData("unknownField", "server:page/unknown-field")]
    [InlineData("badField", "server:page/bad-field")]
    [InlineData("badChild", "server:page/bad-child")]
    [InlineData("unknownIcon", "server:page/unknown-icon")]
    public void EveryCodeOfAnApp_IsWrittenWithItsCatalogueCodeItsPageAndItsPlace(
        string sent,
        string code
    )
    {
        Report(new PageProblemReport(sent, "home", "slots[0].title", "is a number"));

        string line = Assert.Single(_lines.Written);
        Assert.StartsWith("Warning: ", line);
        Assert.Contains($"({code}) on page home at slots[0].title: is a number.", line);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void AReportWithoutAPage_SaysSo(string? page)
    {
        Report(new PageProblemReport("unknownIcon", page, "spaceRocket", "no such icon"));

        string line = Assert.Single(_lines.Written);
        Assert.Contains("on page (not named) at spaceRocket: no such icon.", line);
    }

    [Fact]
    public void TheSameMistake_IsWrittenOnce()
    {
        PageProblemReport mistake = new("badField", "home", "slots[0]", "is a number");

        Report(mistake, mistake, mistake with { Page = "libraries" });

        Assert.Equal(2, _lines.Written.Count);
    }

    [Fact]
    public void AnUnknownCode_IsNotWritten()
    {
        Report(
            new PageProblemReport("somethingElse", "home", "x", "y"),
            new PageProblemReport(null, null, null, null)
        );

        Assert.Empty(_lines.Written);
    }

    [Fact]
    public void ATextOfAnApp_StaysOnOneLineAndIsCut()
    {
        Report(new PageProblemReport("badField", "home\r\nfake line", "x", new string('a', 5000)));

        string line = Assert.Single(_lines.Written);
        Assert.DoesNotContain('\n', line);
        Assert.InRange(line.Length, 300, 700);
    }

    [Fact]
    public void AnAppInALoop_CannotFillTheLog()
    {
        PageProblemReports reports = new(_lines);

        for (int call = 0; call < 40; call++)
            reports.Write([
                .. Enumerable
                    .Range(0, 60)
                    .Select(at => new PageProblemReport("badField", $"{call}", $"{at}", "wrong")),
            ]);

        Assert.Equal(PageProblemReports.MostPerRun, _lines.Written.Count);
    }
}
