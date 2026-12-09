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

using System.Globalization;
using System.Text;
using FluentAssertions;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Logging;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using Xunit;

namespace NoMercy.Tests.NmSystem.Logging;

/// <summary>A page that asks for 50 lines must not cost the whole log folder.</summary>
[Trait("Category", "Unit")]
public sealed class LogReaderNewestTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Directory
        .CreateTempSubdirectory("nm-logreader-newest-")
        .FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static IStorage Storage()
    {
        LocalStorageDriver driver = new();
        return new LocalStorage(driver, new([], driver));
    }

    private static string Line(DateTime time, string message, string type = "app") =>
        $$"""{"@t":"{{time.ToString("O", CultureInfo.InvariantCulture)}}","Type":"{{type}}","Level":"Information","Message":"{{message}}","ThreadId":1}""";

    private void Write(string file, IEnumerable<string> lines, Encoding? encoding = null) =>
        File.WriteAllLines(Path.Combine(_dir, file), lines, encoding ?? new UTF8Encoding(false));

    private Task<List<LogEntry>> Newest(int limit, Func<LogEntry, bool>? filter = null) =>
        LogReader.GetNewestLogsAsync(Storage(), _dir, limit, filter);

    [Fact]
    public async Task FiftyLines_DoNotReadTheWholeFolder()
    {
        string padding = new('x', 400);
        int file = 0;
        while (file < 4)
        {
            DateTime day = Start.AddDays(file);
            Write(
                $"run-2026010{file + 1}-100000-1.jsonl",
                Enumerable.Range(0, 20_000).Select(n => Line(day.AddSeconds(n), $"{n} {padding}"))
            );
            file++;
        }

        long before = GC.GetTotalAllocatedBytes(true);
        List<LogEntry> logs = await Newest(50);
        long allocated = GC.GetTotalAllocatedBytes(true) - before;

        logs.Should().HaveCount(50);
        logs[^1].Message.Should().StartWith("19999 ");
        logs[^1].Time.Should().Be(Start.AddDays(3).AddSeconds(19_999));
        allocated.Should().BeLessThan(20_000_000);
    }

    [Fact]
    public async Task TheNewestLines_ComeFromEveryFile_OldestFirst()
    {
        Write("run-20260101-100000-1.jsonl", [Line(Start, "a"), Line(Start.AddMinutes(2), "c")]);
        Write("run-20260101-100100-2.jsonl", [Line(Start.AddMinutes(1), "b")]);
        Write("log20260101.txt", [Line(Start.AddMinutes(3), "d")]);

        (await Newest(3)).Select(entry => entry.Message).Should().Equal("b", "c", "d");
    }

    [Fact]
    public async Task AFilter_FindsALineFarFromTheEnd_AndLinesLongerThanOneRead()
    {
        string huge = new('y', 600_000);
        Write(
            "run-20260101-100000-1.jsonl",
            [
                Line(Start, "first é needle"),
                Line(Start.AddSeconds(1), huge),
                .. Enumerable
                    .Range(2, 5_000)
                    .Select(n => Line(Start.AddSeconds(n), $"filler {n}")),
            ],
            new UTF8Encoding(true)
        );

        List<LogEntry> logs = await Newest(
            10,
            entry => entry.Message.Contains("needle") || entry.Message.Length > 100_000
        );

        logs.Select(entry => entry.Message).Should().Equal("first é needle", huge);
    }

    [Fact]
    public async Task ALineWrittenToBothFiles_IsOneLine_AndDoesNotTakeASecondPlace()
    {
        Write(
            "run-20260101-100000-1.jsonl",
            [Line(Start, "older"), Line(Start.AddSeconds(10), "twin")]
        );
        Write("log20260101.txt", [Line(Start.AddSeconds(10).AddMilliseconds(4), "twin")]);

        (await Newest(2)).Select(entry => entry.Message).Should().Equal("older", "twin");
    }

    [Fact]
    public async Task ABrokenLastLine_AndAnEmptyFile_AreSkipped()
    {
        Write("run-20260101-100000-1.jsonl", [Line(Start, "good"), "{\"@t\":\"2026-01"]);
        Write("run-20260101-110000-1.jsonl", []);

        (await Newest(5)).Select(entry => entry.Message).Should().Equal("good");
        (await Newest(0)).Should().BeEmpty();
    }
}
