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

using System.Text;
using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Subtitles;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Subtitles;

public sealed class SubtitlePartsTests
{
    private const string Name = "Made.Up.eng.full.ass";
    private const string Parts = Name + "/parts";

    private const string Script =
        "[Script Info]\nTitle: made up\n\n[Events]\n"
        + "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"
        + "Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,héllo, wörld\n";

    private static JObject Cases() =>
        JObject.Parse(
            File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Subtitles", "subtitle-windows.cases.json")
            )
        );

    public static TheoryData<string> CaseNames() =>
        [.. Cases()["cases"]!.Select(item => item.Value<string>("name")!)];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task Get_SharedCase_AnswersAsTheContractSays(string name)
    {
        JToken shared = Cases()["cases"]!.Single(item => item.Value<string>("name") == name);
        using SubtitlePartsFiles files = new(
            new SubtitleWindowSettings
            {
                WindowMs = shared.Value<int>("window_ms"),
                WindowBytes = shared.Value<int>("window_bytes"),
            }
        );
        files.Write(Name, shared.Value<string>("script")!);

        if (shared["header"] is JObject header)
        {
            (int status, JObject body) = await files.GetAsync(Parts);
            status.Should().Be(200);
            body.Value<string>("version").Should().NotBeNullOrEmpty();
            body.Value<long>("bytes")
                .Should()
                .Be(Encoding.UTF8.GetByteCount(shared.Value<string>("script")!));
            body.Remove("version");
            body.Remove("bytes");
            body.ToString().Should().Be(header.ToString());
        }

        foreach (JToken window in shared["windows"]!)
        {
            (int status, JObject body) = await files.GetAsync(
                Parts,
                $"?from={window.Value<int>("from")}"
            );
            status.Should().Be(200);
            body.Remove("version");
            body.ToString().Should().Be(window["answer"]!.ToString());
        }
    }

    public static TheoryData<string> Encodings() => ["utf8-bom", "utf16-le", "utf16-be", "crlf"];

    [Theory]
    [MemberData(nameof(Encodings))]
    public async Task Get_OtherEncodingsAndLineEnds_AnswerTheSameText(string kind)
    {
        using SubtitlePartsFiles files = new();
        Encoding encoding = kind switch
        {
            "utf16-le" => new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
            "utf16-be" => new UnicodeEncoding(bigEndian: true, byteOrderMark: true),
            _ => new UTF8Encoding(encoderShouldEmitUTF8Identifier: kind == "utf8-bom"),
        };
        string text = kind == "crlf" ? Script.Replace("\n", "\r\n") : Script;
        files.Write(Name, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);

        (_, JObject header) = await files.GetAsync(Parts);
        (_, JObject window) = await files.GetAsync(Parts, "?from=0");

        header.Value<string>("header").Should().StartWith("[Script Info]\nTitle: made up\n");
        window["events"]!
            .Single()
            .Value<string>("data")
            .Should()
            .Be("0,0,Default,,0,0,0,,héllo, wörld");
    }

    [Fact]
    public async Task Get_BrokenLines_AreLeftOutAndCounted()
    {
        using SubtitlePartsFiles files = new();
        files.Write(
            Name,
            Script
                + "Dialogue: 0,nonsense,0:00:02.00,Default,,0,0,0,,bad time\n"
                + "Dialogue: 0,0:00:01.00\n"
                + "what is this\n"
                + "; a note\n"
                + "Dialogue: 0,0:00:03.00,0:00:03.00,Default,,0,0,0,,never on screen\n"
                + "Dialogue: 0,0:00:04.00,0:00:05.00,Default,,0,0,0,,fine\n"
        );

        (_, JObject header) = await files.GetAsync(Parts);
        (_, JObject window) = await files.GetAsync(Parts, "?from=0");

        header.Value<int>("skipped_lines").Should().Be(3);
        header.Value<int>("events").Should().Be(2);
        window["events"]!.Select(item => item.Value<int>("number")).Should().Equal(0, 2);
    }

    [Fact]
    public async Task GetAsync_ABuildThatFailsWithNobodyWaiting_IsNotKept()
    {
        TaskCompletionSource opening = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim release = new();
        Mock<IStorage> storage = new();
        storage
            .Setup(s => s.OpenRead(It.IsAny<string>()))
            .Returns(
                (Func<string, Stream>)(
                    _ =>
                    {
                        opening.SetResult();
                        release.Wait(TimeSpan.FromSeconds(10));
                        throw new IOException("made up");
                    }
                )
            );
        SubtitleIndexStore indexes = new(
            Path.Combine(Path.GetTempPath(), $"nm-subtitle-{Guid.NewGuid():N}"),
            new()
        );
        using CancellationTokenSource leaving = new();
        Task<SubtitleIndex?> waiter = indexes.GetAsync(
            storage.Object,
            "key",
            "made.ass",
            leaving.Token
        );
        await opening.Task;
        await leaving.CancelAsync();
        Func<Task> left = () => waiter;
        await left.Should().ThrowAsync<OperationCanceledException>();

        release.Set();

        SpinWait.SpinUntil(() => indexes.Building == 0, TimeSpan.FromSeconds(10)).Should().BeTrue();
    }

    [Fact]
    public async Task Get_ALineOverTheCap_IsLeftOutAndTheNextLineIsRead()
    {
        using SubtitlePartsFiles files = new(new SubtitleWindowSettings { LineBytes = 1000 });
        files.Write(
            Name,
            Script
                + $"Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,{new string('a', 200_000)}\n"
                + "Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,after\n"
        );

        (_, JObject header) = await files.GetAsync(Parts);
        (_, JObject window) = await files.GetAsync(Parts, "?from=1000");

        header.Value<int>("skipped_lines").Should().Be(1);
        window["events"]!
            .Select(item => item.Value<string>("data"))
            .Should()
            .Equal("0,0,Default,,0,0,0,,héllo, wörld", "1,0,Default,,0,0,0,,after");
    }

    [Fact]
    public async Task Get_AFileWithoutEvents_IsUnreadable()
    {
        using SubtitlePartsFiles files = new();
        files.Write(Name, "[Script Info]\nTitle: made up\n");

        (int status, JObject body) = await files.GetAsync(Parts);

        status.Should().Be(422);
        body.Value<string>("type").Should().EndWith("/subtitle-unreadable");
    }

    [Theory]
    [InlineData("?from=abc")]
    [InlineData("?from=-1")]
    [InlineData("?from=1.5")]
    [InlineData("?from=")]
    public async Task Get_ABadPosition_IsRefused(string query)
    {
        using SubtitlePartsFiles files = new();
        files.Write(Name, Script);

        (int status, JObject body) = await files.GetAsync(Parts, query);

        status.Should().Be(400);
        body.Value<string>("type").Should().EndWith("/bad-position");
    }

    [Fact]
    public async Task Get_ARemovedFile_IsNotFoundEvenWithAnIndex()
    {
        using SubtitlePartsFiles files = new();
        files.Write(Name, Script);
        (int before, _) = await files.GetAsync(Parts);
        File.Delete(Path.Combine(files.Library, Name));

        (int status, JObject body) = await files.GetAsync(Parts, "?from=0");

        before.Should().Be(200);
        status.Should().Be(404);
        body.Value<string>("type").Should().EndWith("/subtitle-not-found");
    }

    [Fact]
    public async Task Get_PartsOfAnotherKindOfFile_IsNotFound()
    {
        using SubtitlePartsFiles files = new();
        files.Write("Made.Up.eng.full.vtt", "WEBVTT\n");

        (int status, _) = await files.GetAsync("Made.Up.eng.full.vtt/parts");

        status.Should().Be(404);
        files.Opened.Should().Be(0);
    }

    [Fact]
    public async Task Get_AChangedFile_GetsANewVersionAndTheNewLines()
    {
        using SubtitlePartsFiles files = new();
        files.Write(Name, Script);
        (_, JObject first) = await files.GetAsync(Parts);
        files.Write(Name, Script + "Dialogue: 0,0:00:03.00,0:00:04.00,Default,,0,0,0,,added\n");

        (_, JObject second) = await files.GetAsync(Parts);

        first.Value<int>("events").Should().Be(1);
        second.Value<int>("events").Should().Be(2);
        second.Value<string>("version").Should().NotBe(first.Value<string>("version"));
    }

    [Fact]
    public async Task Get_TwoRequestsAtOnceForANewFile_IndexItOnce()
    {
        using SubtitlePartsFiles files = new();
        files.Write(Name, Script);
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        files.BeforeOpen = () =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(30));
        };

        Task<(int Status, JObject Body)> first = Task.Run(() => files.GetAsync(Parts));
        entered.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue();
        Task<(int Status, JObject Body)> second = files.GetAsync(Parts);
        release.Set();
        (int Status, JObject Body)[] answers = await Task.WhenAll(first, second);

        answers.Select(answer => answer.Status).Should().Equal(200, 200);
        files.Opened.Should().Be(1);
    }

    [Fact]
    public async Task Get_AfterARestart_UsesTheStoredIndexAndWritesNothingBesideTheFile()
    {
        using SubtitlePartsFiles files = new();
        files.Write(Name, Script);
        await files.GetAsync(Parts);
        files.Indexes = new(files.CacheFolder, files.Settings);

        (int status, _) = await files.GetAsync(Parts);

        status.Should().Be(200);
        files.Opened.Should().Be(1);
        Directory.GetFileSystemEntries(files.Library).Should().ContainSingle();
        Directory.GetFiles(files.CacheFolder).Should().ContainSingle();
    }
}
